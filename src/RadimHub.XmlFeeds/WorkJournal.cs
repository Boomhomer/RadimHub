using System.ComponentModel;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace RadimHub.XmlFeeds;

public sealed record RecoveryFinding(string File, string Code, string? SnapshotHash);

internal sealed class WorkJournal(FeedCatalog catalog,string staging,string snapshots)
{
    [StructLayout(LayoutKind.Sequential)]
    private struct HandleInfo
    {
        internal uint Attributes;
        internal System.Runtime.InteropServices.ComTypes.FILETIME Created, Accessed, Written;
        internal uint Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }

    [DllImport("kernel32.dll", SetLastError=true)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle file,out HandleInfo info);

    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, ExactSpelling=true, SetLastError=true)]
    private static extern SafeFileHandle CreateFileW(string name,uint access,FileShare share,nint security,
        FileMode creation,uint flags,nint template);

    [DllImport("kernel32.dll", SetLastError=true)]
    private static extern bool SetFileInformationByHandle(SafeFileHandle handle,int kind,byte[] data,uint size);

    // Bind the mutation to the same file handle whose identity was checked. Never reopen by name to delete.
    private static void SetInfo(FileStream stream,int kind,byte[] data)
    {
        if (!SetFileInformationByHandle(stream.SafeFileHandle,kind,data,(uint)data.Length))
            throw new IOException("Cannot reconcile work file",new Win32Exception(Marshal.GetLastWin32Error()));
    }
    internal static void Delete(FileStream stream) => SetInfo(stream,4,[1]); // FileDispositionInfo
    internal static void MoveNew(FileStream stream,string destination)
    {
        byte[] name = Encoding.Unicode.GetBytes(destination);
        int lengthOffset = 2*IntPtr.Size; // FILE_RENAME_INFO: flags, aligned HANDLE, DWORD, WCHAR[]
        var info = new byte[lengthOffset + sizeof(int) + name.Length + sizeof(char)];
        BinaryPrimitives.WriteUInt32LittleEndian(info.AsSpan(lengthOffset),(uint)name.Length);
        name.CopyTo(info,lengthOffset + sizeof(int));
        // FileRenameInfo preserves the verified file handle and fails if the name exists or is on another volume.
        if (!SetFileInformationByHandle(stream.SafeFileHandle,3,info,(uint)info.Length))
            throw new IOException("Cannot rename work file",Marshal.GetHRForLastWin32Error());
    }

    internal static string Identity(FileStream stream)
    {
        if (!GetFileInformationByHandle(stream.SafeFileHandle,out var info)) throw new Win32Exception();
        return $"{info.Volume:X8}:{info.IndexHigh:X8}{info.IndexLow:X8}:{info.Created.dwHighDateTime:X8}{info.Created.dwLowDateTime:X8}";
    }

    internal FileStream Create(string path)
    {
        var stream = new FileStream(path,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,65536,true);
        try
        {
            string identity = Identity(stream);
            catalog.Use(s=>{ s.Exec("INSERT INTO WorkFiles(stage,identity) VALUES($p0,$p1)",Path.GetFileName(path),identity); return true; });
            return stream;
        }
        catch { stream.Dispose(); throw; } // A crash before registration leaves an unclaimed file for inspection.
    }

    internal void Publishing(string path,string hash) => catalog.Use(s=>
    {
        s.Exec("UPDATE WorkFiles SET hash=$p1 WHERE stage=$p0",Path.GetFileName(path),hash);
        if ((long)s.One("SELECT changes()")! != 1) throw new IOException("UnregisteredStage");
        return true;
    });

    private void Forget(string stage) => catalog.Use(s=>{ s.Exec("DELETE FROM WorkFiles WHERE stage=$p0",stage); return true; });
    private void Mark(string stage,string issue) => catalog.Use(s=>
    { s.Exec("UPDATE WorkFiles SET issue=$p1 WHERE stage=$p0",stage,issue); return true; });

    internal static FileStream? Open(string path,bool mutable=false,bool exclusive=false)
    {
        Paths.CheckLinks(path);
        if (mutable)
        {
            var handle = CreateFileW(path,0x80010000,exclusive?FileShare.None:FileShare.Read,0,FileMode.Open,0x00200000,0);
            if (!handle.IsInvalid)
            {
                try
                {
                    if (exclusive && (File.GetAttributes(handle) & (FileAttributes.Directory | FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0)
                        throw new InvalidDataException("InvalidWorkFile");
                    return new FileStream(handle,FileAccess.Read);
                }
                catch { handle.Dispose(); throw; }
            }
            int error = Marshal.GetLastWin32Error();
            handle.Dispose();
            if (error is 2 or 3) return null;
            throw new IOException("Cannot open work file",new Win32Exception(error));
        }
        try { return new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete); }
        catch (FileNotFoundException) { return null; }
    }

    internal async Task<IReadOnlyList<RecoveryFinding>> Findings(CancellationToken ct)
    {
        var owned = catalog.Use(s=>
        {
            using var c = s.Command("SELECT stage,issue,hash FROM WorkFiles");
            using var r = c.ExecuteReader();
            var rows = new Dictionary<string,RecoveryFinding?>(StringComparer.OrdinalIgnoreCase);
            while (r.Read()) rows.Add(r.GetString(0),r.IsDBNull(1)?null:new(r.GetString(0),r.GetString(1),r.IsDBNull(2)?null:r.GetString(2)));
            return rows;
        },false);
        var findings = owned.Values.OfType<RecoveryFinding>().ToList();
        foreach (string path in Directory.EnumerateFiles(staging))
        {
            ct.ThrowIfCancellationRequested();
            string name = Path.GetFileName(path);
            if (name.EndsWith(".pending",StringComparison.OrdinalIgnoreCase))
            {
                string hash = Path.GetFileNameWithoutExtension(name);
                string code = "LegacyMarker";
                if (hash.Length==64 && hash.All(char.IsAsciiHexDigit))
                {
                    hash = hash.ToUpperInvariant();
                    bool known = catalog.Use(s=>s.One("SELECT 1 FROM Snapshots WHERE hash=$p0",hash)!=null,false);
                    using var target = Open(Path.Combine(snapshots,hash+".xml"));
                    string state = target==null ? "Missing" :
                        Convert.ToHexString(await SHA256.HashDataAsync(target,ct))==hash ? "Intact" : "Corrupt";
                    code = (known ? "LegacyCatalogued" : "LegacyUnclaimed")+state;
                }
                findings.Add(new(name,code,hash));
            }
            else if (name.EndsWith(".rhstage",StringComparison.OrdinalIgnoreCase) && !owned.ContainsKey(name))
                findings.Add(new(name,"UnclaimedStage",null));
        }
        string quarantine = Path.Combine(staging,"quarantine");
        Paths.CheckLinks(quarantine);
        if (Directory.Exists(quarantine))
            foreach (var saved in Directory.EnumerateFiles(quarantine,"*.replaced"))
                findings.Add(new(Path.GetFileName(saved),"PreservedReplacement",null));
        return findings;
    }

    internal async Task Recover(string stage,CancellationToken ct)
    {
        if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(stage),"N",out _) ||
            stage!=Path.GetFileName(stage) || !stage.EndsWith(".rhstage",StringComparison.Ordinal))
            throw new InvalidDataException("InvalidJournal");
        var row = catalog.Use(s=>
        {
            using var c=s.Command("SELECT identity,hash,issue FROM WorkFiles WHERE stage=$p0",stage);
            using var r=c.ExecuteReader();
            return r.Read()?(r.GetString(0),r.IsDBNull(1)?null:r.GetString(1),r.IsDBNull(2)?null:r.GetString(2)):default;
        },false);
        if (row.Item1 == null) return;
        var (identity,hash,issue) = row;
        string source = Path.Combine(staging,stage);
        using var staged = Open(source,mutable:true);
        if (staged != null)
        {
            if (Identity(staged)!=identity) { Mark(stage,"StageIdentityChanged"); return; }
            Delete(staged);
        }
        if (hash == null) { Forget(stage); return; }
        if (hash.Length!=64 || !hash.All(char.IsAsciiHexDigit)) throw new InvalidDataException("InvalidJournal");
        string quarantine = Paths.DirectoryUnder(staging,"quarantine");
        string saved = Path.Combine(quarantine,stage+".corrupt");
        using var moved = Open(saved);
        if (moved!=null)
        {
            Mark(stage,Identity(moved)==identity?"Quarantined":"QuarantineConflict");
            return;
        }
        string target = Path.Combine(snapshots,hash+".xml");
        bool known = catalog.Use(s=>s.One("SELECT 1 FROM Snapshots WHERE hash=$p0",hash)!=null,false);
        using var published = Open(target,mutable:!known);
        if (published == null)
        {
            if (!known && (staged!=null || issue=="Discarding")) Forget(stage);
            else Mark(stage,known?"KnownMissing":"PublicationMissing");
            return;
        }
        if (!known && Identity(published)!=identity) { Mark(stage,"UnclaimedTarget"); return; }
        bool intact = Convert.ToHexString(await SHA256.HashDataAsync(published,ct))==hash;
        if (known)
        {
            if (intact) Forget(stage); else Mark(stage,"KnownCorrupt");
            return;
        }
        if (!intact)
        {
            MoveNew(published,saved);
            Mark(stage,"Quarantined");
            return;
        }
        Mark(stage,"Discarding");
        Delete(published);
        Forget(stage);
    }
}
