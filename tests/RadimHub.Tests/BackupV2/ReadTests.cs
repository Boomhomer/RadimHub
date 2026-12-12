using RadimHub.Shell.BackupV2;
using RadimHub.Backup;
using RadimHub.Restore;
using System.Security.AccessControl;
using System.Security.Cryptography;

internal static partial class BackupLab
{
    private static string Audit(string root)
    {
        var rows = new List<string>();
        Visit(new DirectoryInfo(root));
        return string.Join("\n", rows);

        void Visit(FileSystemInfo item)
        {
            if (item.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new InvalidDataException();
            var path = item.FullName;
            string acl = (item is DirectoryInfo dir ? (FileSystemSecurity)dir.GetAccessControl() :
                ((FileInfo)item).GetAccessControl()).GetSecurityDescriptorSddlForm(AccessControlSections.All);
            using var handle = item is DirectoryInfo ? LocalBackupFile.HoldDirectory(path) :
                File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var identity = LocalBackupFile.Identify(handle, path, item is DirectoryInfo);
            // Directory enumeration can return a cached parent timestamp just after fixture creation.
            item.Refresh();
            rows.Add($"{path}|{identity}|{acl}|{item.Attributes}|{item.LastWriteTimeUtc.Ticks}");
            if (item is DirectoryInfo folder)
                foreach (var child in folder.GetFileSystemInfos().OrderBy(x => x.Name)) Visit(child);
            else
            {
                using var input = File.OpenRead(path);
                rows.Add(Convert.ToHexString(SHA256.HashData(input)));
            }
        }
    }

    private static void ReadTests()
    {
        using var lab = Lab.Create();
        var reader = new V2Context.Reader(lab);
        string before = Audit(lab.Root);
        Require(reader.Journal().Value is { Reason: "Clean", Advice: RecoveryAdvice.None }, "clean");
        Require(reader.Inventory().Value!.Contains(RecoveryArtifactKind.Unclassified), "lock");
        lab.Work.Blocked = true;
        Require(reader.Journal().Value?.Reason == "Clean" && lab.Work.Blocked, "blocked read");
        Reject(() => lab.Check());
        Require(Audit(lab.Root) == before, "metadata");
        Reject(() => lab.RequireOwned(lab.Root + @"\."));
        Reject(() => lab.RequireOwned(Lab.Output));
        Require(CreateHardLinkW(Path.Combine(lab.Target, "alias"), lab.Calendar, 0), "fixture");
        Require(reader.Inventory().Value == null && reader.Journal().Value == null, "hardlink");
        lab.Dispose();
        Require(reader.Journal().Value == null, "disposed");
    }
}
