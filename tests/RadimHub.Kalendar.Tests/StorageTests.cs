using System.Diagnostics;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Storage;

internal static class StorageTests
{
    public static void Register(Action<string, Action> run)
    {
        run("Storage: writer lease excludes another process and retry detects stale revision", CrossProcess);
        run("Storage: migration retains exact original bytes before publication", MigrationCopy);
        run("Storage: failed recovery copy and stale revision prevent migration", RefusedMigration);
        run("Storage: failed migration publication retains both original and recovery copy", FailedPublication);
        run("Storage: a short foreign handle on the target delays publication", TransientHolder);
        run("Storage: a lasting foreign handle fails publication after bounded retries", LastingHolder);
        run("Storage: a foreign change while publication waits is detected", ChangeWhileWaiting);
    }

    public static int WriterChild(string root)
    {
        using var lease = new FileStream(Path.Combine(root, CalendarStore.FileName + ".write.lock"),
            FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        Console.WriteLine("ready");
        Console.ReadLine();
        return 0;
    }

    private static void CrossProcess()
    {
        using var temp = new TempFolder();
        var store = new CalendarStore(temp.Root);
        var stale = new CalendarStore(temp.Root);
        Assert.True(store.Load().CanSave && stale.Load().CanSave);
        var start = new ProcessStartInfo(Environment.ProcessPath!)
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardInput = true
        };
        if (Path.GetFileNameWithoutExtension(start.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(typeof(StorageTests).Assembly.Location);
        start.ArgumentList.Add("--storage-writer-child");
        start.ArgumentList.Add(temp.Root);
        using var child = Process.Start(start)!;
        try
        {
            Assert.Equal("ready", child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult());
            Assert.True(!store.Save(CalendarDocument.Empty, out _) && store.CanSave);
            Assert.True(!File.Exists(temp.File));
        }
        finally
        {
            child.StandardInput.Close();
            Assert.True(child.WaitForExit(10_000), "Writer child did not exit");
        }
        Assert.Equal(0, child.ExitCode);

        Assert.True(store.Save(CalendarDocument.Empty, out _));
        byte[] original = File.ReadAllBytes(temp.File);
        Assert.True(!stale.Save(CalendarDocument.Empty, out _) && !stale.CanSave);
        Assert.SameBytes(original, temp.File);
    }

    private static void MigrationCopy()
    {
        using var temp = new TempFolder();
        var file = new DocumentFile(temp.File);
        var initial = file.Write(file.Read().Revision, [0xEF, 0xBB, 0xBF, 0x31]);
        var migrated = file.WriteMigration(initial, [0x32], Path.Combine(temp.Root, "recovery"));
        Assert.SameBytes([0xEF, 0xBB, 0xBF, 0x31], migrated.RecoveryFile);
        Assert.SameBytes([0x32], temp.File);
        Assert.Equal(migrated.Revision, file.Read().Revision);
    }

    private static void RefusedMigration()
    {
        using var temp = new TempFolder();
        var file = new DocumentFile(temp.File);
        var original = file.Write(file.Read().Revision, [1]);
        ExpectIo(() => file.WriteMigration(original, [2], temp.File));
        Assert.SameBytes([1], temp.File);
        File.WriteAllBytes(temp.File, [3]);
        string recovery = Path.Combine(temp.Root, "recovery");
        ExpectIo(() => file.WriteMigration(original, [2], recovery));
        Assert.True(!Directory.Exists(recovery));
        Assert.SameBytes([3], temp.File);
    }

    private static void FailedPublication()
    {
        using var temp = new TempFolder();
        var file = new DocumentFile(temp.File);
        var original = file.Write(file.Read().Revision, [1]);
        string recovery = Path.Combine(temp.Root, "recovery");
        File.SetAttributes(temp.File, FileAttributes.ReadOnly);
        ExpectIo(() => file.WriteMigration(original, [2], recovery));
        Assert.SameBytes([1], temp.File);
        Assert.SameBytes([1], Directory.GetFiles(recovery).Single());
        Assert.True(!Directory.GetFiles(temp.Root, "*.tmp", SearchOption.AllDirectories).Any());
    }

    // A real-time scanner opens a freshly written file for a few milliseconds. Replacing a file with
    // any open handle fails with ERROR_ACCESS_DENIED even when the handle shares delete access.
    private static FileStream Scanner(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    private static void TransientHolder()
    {
        using var temp = new TempFolder();
        var file = new DocumentFile(temp.File);
        var original = file.Write(file.Read().Revision, [1]);
        var holder = Scanner(temp.File);
        string probe = temp.File + ".probe";
        System.IO.File.WriteAllBytes(probe, [9]);
        try { System.IO.File.Move(probe, temp.File, overwrite: true); throw new InvalidOperationException("Replace over an open file unexpectedly succeeded."); }
        catch (UnauthorizedAccessException) { System.IO.File.Delete(probe); }
        var release = Task.Run(async () => { await Task.Delay(40); holder.Dispose(); });
        var written = file.Write(original, [2]);
        release.GetAwaiter().GetResult();
        Assert.SameBytes([2], temp.File);
        Assert.Equal(written, file.Read().Revision);
        Assert.True(!Directory.GetFiles(temp.Root, "*.tmp").Any());
    }

    private static void LastingHolder()
    {
        using var temp = new TempFolder();
        var file = new DocumentFile(temp.File);
        var original = file.Write(file.Read().Revision, [1]);
        var watch = Stopwatch.StartNew();
        using (Scanner(temp.File))
        {
            try { file.Write(original, [2]); throw new InvalidOperationException("Publication over a held file succeeded."); }
            catch (UnauthorizedAccessException) { }
        }
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5), "Retries are not bounded");
        Assert.SameBytes([1], temp.File);
        Assert.Equal(original, file.Read().Revision);
        Assert.True(!Directory.GetFiles(temp.Root, "*.tmp").Any());
    }

    private static void ChangeWhileWaiting()
    {
        using var temp = new TempFolder();
        var file = new DocumentFile(temp.File);
        var original = file.Write(file.Read().Revision, [1]);
        var holder = Scanner(temp.File);
        var foreign = Task.Run(async () =>
        {
            await Task.Delay(25);
            System.IO.File.WriteAllBytes(temp.File, [7]);
            await Task.Delay(400);
            holder.Dispose();
        });
        try { file.Write(original, [2]); throw new InvalidOperationException("A stale revision was published."); }
        catch (DocumentChangedException) { }
        finally { foreign.GetAwaiter().GetResult(); }
        Assert.SameBytes([7], temp.File);
        Assert.True(!Directory.GetFiles(temp.Root, "*.tmp").Any());
    }

    private static void ExpectIo(Action action)
    {
        try { action(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return; }
        throw new InvalidOperationException("Expected a storage failure.");
    }
}
