using System.Buffers.Binary;
using System.Text;
using Microsoft.Data.Sqlite;

namespace RadimHub.XmlFeeds;

// A random directory is claimed before its database exists. Windows releases the claim when the process exits.
internal sealed class AnalyticalStore : IDisposable
{
    internal const int PageLimit=49_152;
    private const int ApplicationId=0x52484131;
    private const string Claim="owner.lock", Database="analysis.db";
    private readonly string directory;
    private readonly FileStream owner;
    internal Session Session {get;}
    internal long Bytes => (long)Session.One("PRAGMA page_count")!*4096;

    private AnalyticalStore(string directory, FileStream owner,Session session)
    { this.directory=directory;this.owner=owner;Session=session; }

    internal static AnalyticalStore Open(string catalogRoot)
    {
        string parent=Paths.DirectoryUnder(Path.Combine(catalogRoot,"staging"),"analysis");
        Sweep(parent);
        string directory=Paths.DirectoryUnder(parent,Guid.NewGuid().ToString("N"));
        string claim=Path.Combine(directory,Claim), database=Path.Combine(directory,Database);
        var owner=new FileStream(claim,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None);
        Session? session=null;
        try
        {
            owner.Write(Marker(directory));
            owner.Flush(true);
            Paths.CheckLinks(database);
            session=new(new SqliteConnectionStringBuilder {DataSource=database,Pooling=false}.ToString());
            session.Exec($"""
                PRAGMA page_size=4096; PRAGMA journal_mode=MEMORY; PRAGMA synchronous=OFF;
                PRAGMA application_id={ApplicationId}; PRAGMA temp_store=FILE; PRAGMA cache_size=-4096; PRAGMA max_page_count={PageLimit};
                """);
            return new(directory,owner,session);
        }
        catch(Exception error)
        {
            try {session?.Dispose();}
            catch(Exception cleanup) {error.Data["AnalyticalStoreClose"]=cleanup.GetType().Name;}
            try {EraseDatabase(directory);}
            catch(Exception cleanup) {error.Data["AnalyticalStoreDelete"]=cleanup.GetType().Name;}
            finally {owner.Dispose();}
            try {EraseClaim(directory);}
            catch(Exception cleanup) {error.Data["AnalyticalClaimDelete"]=cleanup.GetType().Name;}
            throw;
        }
    }

    internal static void Sweep(string parent)
    {
        Paths.CheckLinks(parent);
        Span<byte> actual=stackalloc byte[64];
        foreach(string path in Directory.EnumerateDirectories(parent).Take(256))
        {
            if(!Guid.TryParseExact(Path.GetFileName(path),"N",out _)) continue;
            try
            {
                string claim=Path.Combine(path,Claim);
                Paths.CheckLinks(claim);
                using(var lease=new FileStream(claim,FileMode.Open,FileAccess.Read,FileShare.None))
                {
                    byte[] expected=Marker(path);
                    if(lease.Length!=expected.Length) continue;
                    lease.ReadExactly(actual[..expected.Length]);
                    if(!actual[..expected.Length].SequenceEqual(expected)) continue;
                    if(!EraseDatabase(path)) continue;
                }
                EraseClaim(path);
            }
            catch(IOException) { } // An active writer or a renamed directory remains untouched.
            catch(UnauthorizedAccessException) { }
        }
    }

    private static byte[] Marker(string path)=>Encoding.ASCII.GetBytes("RadimHub-Analysis-1/"+Path.GetFileName(path));

    private static bool EraseDatabase(string directory)
    {
        string file=Path.Combine(directory,Database);
        Paths.CheckLinks(file);
        if(!File.Exists(file)) return true;
        using(var input=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.None))
        {
            if(input.Length!=0)
            {
                Span<byte> header=stackalloc byte[72];
                if(input.Length<header.Length) return false;
                input.ReadExactly(header);
                if(!header[..16].SequenceEqual("SQLite format 3\0"u8) || BinaryPrimitives.ReadInt32BigEndian(header[68..])!=ApplicationId)
                    return false;
            }
        }
        Paths.CheckLinks(file);
        File.Delete(file);
        return true;
    }

    private static void EraseClaim(string directory)
    {
        string claim=Path.Combine(directory,Claim);
        Paths.CheckLinks(claim);
        File.Delete(claim);
        if(!Directory.EnumerateFileSystemEntries(directory).Any()) Directory.Delete(directory);
    }

    internal T Chunk<T>(CancellationToken token,Func<T> write)
    {
        var transaction=Session.Db.BeginTransaction();
        Session.Tx=transaction;
        try
        {
            T result=write();
            token.ThrowIfCancellationRequested();
            transaction.Commit();
            transaction.Dispose();
            return result;
        }
        catch(Exception error)
        {
            ClearInterrupt();
            try {transaction.Dispose();}
            catch(Exception cleanup) {error.Data["AnalyticalRollback"]=cleanup.GetType().Name;}
            throw;
        }
        finally {Session.Tx=null;}
    }

    internal void Interrupt(CancellationToken token,Action? step=null) =>
        SQLitePCL.raw.sqlite3_progress_handler(Session.Db.Handle,step==null?1000:1,_=>
        {
            step?.Invoke();
            return token.IsCancellationRequested?1:0;
        },null);

    internal void ClearInterrupt()=>SQLitePCL.raw.sqlite3_progress_handler(Session.Db.Handle,0,null,null);

    public void Dispose()
    {
        bool erased=false;
        try
        {
            Session.Dispose();
            erased=EraseDatabase(directory);
        }
        finally {owner.Dispose();}
        if(erased) EraseClaim(directory);
    }
}
