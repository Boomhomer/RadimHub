using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Restore;

/// <summary>RH-077 CAL-S2, CAL-R09: fyzicky nepřístupné preference rozložení při obnově. Jen syntetická data.</summary>
internal static partial class TransferTests
{
    private static void RegisterAccess(Action<string, Action> run)
    {
        run("CAL-R09: corrupt workspace.json stays unchanged and notes restore", AccessCorrupt);
        run("CAL-R09: workspace.json locked by another process refuses the restore with a clear message", AccessLocked);
        run("CAL-R09: workspace.json without read permission refuses the restore", AccessDenied);
        run("CAL-R09: offline or redirected workspace.json refuses the restore", AccessRedirected);
        run("CAL-R09: lock taken between preview and apply rolls back without change", AccessLockedAtApply);
    }

    private sealed class AccessFixture : IDisposable
    {
        public readonly TempFolder Temp = new();
        public readonly string Target;
        public readonly byte[] Backup, Calendar, Layout;
        public string LayoutPath => CalendarLayoutStore.PathOf(Target);

        public AccessFixture(byte[]? layout = null)
        {
            string source = Path.Combine(Temp.Root, "source");
            Target = Path.Combine(Temp.Root, "target");
            Save(source, CalendarDocument.Create([Timed(1, "Ze zálohy", Slot, "Detail")], 2));
            SaveLayout(source, 70);
            Backup = Export(Temp, source);
            Save(Target, CalendarDocument.Create([Note(1, "Místní")], 2));
            if (layout is null) SaveLayout(Target, 30); else File.WriteAllBytes(LayoutPath, layout);
            Calendar = File.ReadAllBytes(CalendarTransfer.FilePath(Target));
            Layout = File.ReadAllBytes(LayoutPath);
        }

        public void Unchanged()
        {
            Assert.SameBytes(Calendar, CalendarTransfer.FilePath(Target));
            Assert.SameBytes(Layout, LayoutPath);
        }

        public void Dispose() => Temp.Dispose();
    }

    private static void RefusedClearly(AccessFixture fixture)
    {
        try
        {
            PreviewBoth(fixture.Target, fixture.Backup, RestoreMode.Replace);
        }
        catch (InvalidDataException error)
        {
            Assert.True(error.Message == CalendarLayoutRestoreTarget.Unavailable, "Unexpected message: " + error.Message);
            Assert.True(!error.Message.Contains(fixture.Temp.Root, StringComparison.OrdinalIgnoreCase), "Message leaks the path");
            return;
        }
        throw new InvalidOperationException("Inaccessible preferences must refuse the restore");
    }

    private static void AccessCorrupt()
    {
        using var fixture = new AccessFixture("{\"schemaVersion\":1,"u8.ToArray());
        var preview = PreviewBoth(fixture.Target, fixture.Backup, RestoreMode.Replace);
        Assert.True(LayoutPreview(preview.Plan).Changes.Single().AfterName!.Contains("nečitelný"), "Corrupt content must be explained");
        Assert.Equal(RestoreOutcome.Committed, Outcome(fixture.Temp, preview));
        Assert.SameBytes(fixture.Layout, fixture.LayoutPath);
        Assert.True(CalendarTransfer.Read(fixture.Target).Notes.Single().Text == "Ze zálohy", "Notes not restored");
    }

    private static void AccessLocked()
    {
        using var fixture = new AccessFixture();
        using (new FileStream(fixture.LayoutPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            RefusedClearly(fixture);
        fixture.Unchanged();
        Assert.Equal(RestoreOutcome.Committed, Outcome(fixture.Temp, PreviewBoth(fixture.Target, fixture.Backup, RestoreMode.Replace)));
        Assert.Equal(70, new CalendarLayoutStore(fixture.Target).Load().Layout.WeekPercent);
    }

    private static void AccessDenied()
    {
        using var fixture = new AccessFixture();
        var file = new FileInfo(fixture.LayoutPath);
        SecurityIdentifier user = WindowsIdentity.GetCurrent().User!;
        var rule = new FileSystemAccessRule(user, FileSystemRights.ReadData, AccessControlType.Deny);
        FileSecurity security = file.GetAccessControl();
        security.AddAccessRule(rule);
        file.SetAccessControl(security);
        try
        {
            RefusedClearly(fixture);
        }
        finally
        {
            security = file.GetAccessControl();
            security.RemoveAccessRule(rule);
            file.SetAccessControl(security);
        }
        fixture.Unchanged();
    }

    private static void AccessRedirected()
    {
        using (var offline = new AccessFixture())
        {
            File.SetAttributes(offline.LayoutPath, File.GetAttributes(offline.LayoutPath) | FileAttributes.Offline);
            try { RefusedClearly(offline); }
            finally { File.SetAttributes(offline.LayoutPath, FileAttributes.Normal); }
            offline.Unchanged();
        }
        using var junction = new AccessFixture();
        string lockPath = junction.LayoutPath + ".write.lock", elsewhere = Directory.CreateDirectory(Path.Combine(junction.Temp.Root, "elsewhere")).FullName;
        if (File.Exists(lockPath)) File.Delete(lockPath);
        using (var process = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{lockPath}\" \"{elsewhere}\"")
            { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!)
        {
            process.WaitForExit();
            Assert.True(process.ExitCode == 0 && Directory.Exists(lockPath), "Junction not created");
        }
        try { RefusedClearly(junction); }
        finally { Directory.Delete(lockPath); }
        junction.Unchanged();
    }

    private static void AccessLockedAtApply()
    {
        using var fixture = new AccessFixture();
        var preview = PreviewBoth(fixture.Target, fixture.Backup, RestoreMode.Replace);
        // Koordinátor ověřuje revize všech cílů před přípravou kopií; nečitelný soubor obnovu odmítne bez jakékoli změny.
        using (new FileStream(fixture.LayoutPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            try
            {
                ApplyWith(fixture.Temp, preview);
                throw new InvalidOperationException("Locked preferences must not commit");
            }
            catch (IOException error)
            {
                Assert.Equal(CalendarLayoutRestoreTarget.Unavailable, error.Message);
            }
        }
        fixture.Unchanged();
        Assert.True(!Directory.Exists(Path.Combine(fixture.Temp.Root, "Recovery", "pending")) ||
            Directory.GetFileSystemEntries(Path.Combine(fixture.Temp.Root, "Recovery", "pending")).Length == 0, "Refusal left a pending restore");
        Assert.Equal(RestoreOutcome.Committed, Outcome(fixture.Temp, PreviewBoth(fixture.Target, fixture.Backup, RestoreMode.Replace)));
    }
}
