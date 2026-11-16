using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using RadimHub.Contracts;
using RadimHub.Modules.Rozcestnik;
using Rozcestnik;

internal static class RozcestnikIntegrationTests
{
    public static void Register(Action<string, Action> run)
    {
        run("Rozcestnik: schema 4 reads unchanged and persists links, groups and views", RoundTrip);
        run("Rozcestnik: old schema is refused without migration", () => Refused(3));
        run("Rozcestnik: future schema is refused unchanged", () => Refused(5));
        run("Rozcestnik: corrupt data cannot be overwritten", Corrupt);
        run("Rozcestnik: another process holding the lease prevents loading and writing", OtherProcess);
    }
    private static void Check(bool value) { if (!value) throw new InvalidOperationException("Integration assertion failed"); }
    private static T Field<T>(object target, string name) => (T)target.GetType().GetField(name,
        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(target)!;
    private static object? Call(object target, string name, params object[] args) => target.GetType().GetMethod(name,
        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(target, args);
    public static void Workspace()
    {
        WithFile(path =>
        {
            using var tasks = new RadimHub.Core.TaskService();
            using var module = new RozcestnikModule(path);
            using var host = new RadimHub.Core.ModuleHost([module], new(Path.GetDirectoryName(path)!), tasks);
            using var shell = new RadimHub.Shell.MainForm(host, tasks, new(Path.Combine(Path.GetDirectoryName(path)!, "shell")));
            shell.Show(); shell.OpenModule("Rozcestnik");
            UserControl view = module.Screen;
            AppData data = Field<AppData>(view, "_appData");
            var groups = Field<FlowLayoutPanel>(view, "_groupsPanel");
            groups.Controls.OfType<Button>().Single(button => (string)button.Tag! == "work").PerformClick();
            Check(Field<string>(view, "_selectedGroupId") == "work");
            using var timer = new System.Windows.Forms.Timer { Interval = 20 };
            bool edited = false;
            timer.Tick += (_, _) =>
            {
                GroupManagerDialog? dialog = Application.OpenForms.OfType<GroupManagerDialog>().FirstOrDefault();
                if (dialog is null) return;
                Field<TextBox>(dialog, "_nameBox").Text = "Práce upravená";
                edited = true; timer.Stop(); Call(dialog, "Confirm");
            };
            timer.Start(); Call(view, "OpenGroupManager"); timer.Stop();
            Check(edited && data.Groups.Any(group => group.Name == "Práce upravená"));
            LinkItem[] added = [LinkItem.Create("Integrovaný odkaz", "calc.exe", "work", ItemIconType.File)];
            Check((bool)Call(view, "AddNewItems", (object)added)!);
            Field<Button>(view, "_condensedViewButton").PerformClick();
            Check(data.Settings.GetGroupView("work").ViewMode == ItemViewMode.Condensed);
            shell.ShowHome(); shell.OpenModule("Rozcestnik");
            Check(ReferenceEquals(view, module.Screen) && data.Links.Count == 2);
            AppData saved = new LinkStore(path).LoadOrCreate().Data!;
            Check(saved.SchemaVersion == 4 && saved.Links.Count == 2 &&
                saved.Settings.GetGroupView("work").ViewMode == ItemViewMode.Condensed);
            shell.Close();
            var watch = Stopwatch.StartNew();
            while (!shell.IsDisposed)
            {
                Check(watch.Elapsed < TimeSpan.FromSeconds(8)); Application.DoEvents(); Thread.Sleep(2);
            }
        });
    }
    public static void CreateFile(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var data = new AppData { Groups = LinkGroups.CreateDefaults(),
            Links = [LinkItem.Create("Kalkulačka", "calc.exe", LinkGroups.WorkId, ItemIconType.File, "blue")] };
        data.Normalize();
        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        File.WriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(data, options));
    }
    private static void RoundTrip()
    {
        WithFile(path =>
        {
            byte[] before = File.ReadAllBytes(path);
            var store = new LinkStore(path);
            var loaded = store.LoadOrCreate();
            Check(loaded.CanEdit && before.AsSpan().SequenceEqual(File.ReadAllBytes(path)));
            AppData data = loaded.Data!;
            data.Groups.Add(LinkGroup.Create("Česká skupina", GroupIconType.Work, "new"));
            data.Links.Add(LinkItem.Create("Nový odkaz", "calc.exe", "new", ItemIconType.File));
            data.Settings.GetGroupView("new").ViewMode = ItemViewMode.Condensed;
            Check(store.TrySave(data, out _));
            AppData again = new LinkStore(path).LoadOrCreate().Data!;
            Check(again.SchemaVersion == 4 && again.Groups.Any(group => group.Id == "new") &&
                again.Links.Any(item => item.Name == "Nový odkaz") &&
                again.Settings.GetGroupView("new").ViewMode == ItemViewMode.Condensed);
        });
    }
    private static void Refused(int version)
    {
        WithFile(path =>
        {
            string text = File.ReadAllText(path).Replace("\"schemaVersion\":4", "\"schemaVersion\":" + version);
            File.WriteAllText(path, text);
            byte[] bytes = File.ReadAllBytes(path);
            var store = new LinkStore(path);
            Check(!store.LoadOrCreate().CanEdit && !store.TrySave(new AppData(), out _));
            Check(bytes.AsSpan().SequenceEqual(File.ReadAllBytes(path)));
        });
    }
    private static void Corrupt()
    {
        WithFile(path =>
        {
            File.WriteAllText(path, "{broken");
            byte[] bytes = File.ReadAllBytes(path);
            var store = new LinkStore(path);
            Check(!store.LoadOrCreate().CanEdit && !store.TrySave(new AppData(), out _));
            Check(bytes.AsSpan().SequenceEqual(File.ReadAllBytes(path)));
        });
    }
    private static string MutexFor(string path) => @"Local\RadimHub.Rozcestnik.Test-" +
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(path).ToUpperInvariant())));
    public static int HoldLease(string path)
    {
        using var mutex = new Mutex(true, MutexFor(path), out bool created);
        if (!created) return 1;
        Console.WriteLine("READY");
        Console.Out.Flush();
        Console.ReadLine();
        mutex.ReleaseMutex();
        return 0;
    }
    private static void OtherProcess()
    {
        WithFile(path =>
        {
            byte[] bytes = File.ReadAllBytes(path);
            var start = new ProcessStartInfo(Environment.ProcessPath!)
            { UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true, CreateNoWindow = true };
            if (string.Equals(Path.GetFileNameWithoutExtension(Environment.ProcessPath), "dotnet", StringComparison.OrdinalIgnoreCase))
                start.ArgumentList.Add(typeof(RozcestnikIntegrationTests).Assembly.Location);
            start.ArgumentList.Add("--hold-rozcestnik-lease"); start.ArgumentList.Add(path);
            using Process child = Process.Start(start)!;
            try
            {
                Check(child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)).GetAwaiter().GetResult() == "READY");
                using var module = new RozcestnikModule(path);
                try { module.Initialize(new(Path.GetDirectoryName(path)!, new DummyTasks(), CancellationToken.None)); throw new Exception("Lease bypassed"); }
                catch (IOException) { }
                Check(bytes.AsSpan().SequenceEqual(File.ReadAllBytes(path)));
            }
            finally { child.StandardInput.WriteLine(); Check(child.WaitForExit(5000)); }
            using var reopened = new RozcestnikModule(path);
            reopened.Initialize(new(Path.GetDirectoryName(path)!, new DummyTasks(), CancellationToken.None));
            reopened.ShutdownAsync(CancellationToken.None).GetAwaiter().GetResult();
        });
    }
    private static void WithFile(Action<string> test)
    {
        string root = Path.Combine(Path.GetTempPath(), "RadimHub-integration-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try { string path = Path.Combine(root, "links.json"); CreateFile(path); test(path); }
        finally { Directory.Delete(root, true); }
    }
    private sealed class DummyTasks : ITaskService
    {
        public IReadOnlyList<WorkInfo> Snapshot => [];
        public bool Cancel(Guid id) => false;
        public Guid Start(string moduleId, string name, Func<CancellationToken,IProgress<double>,Task> operation) =>
            throw new NotSupportedException();
    }
}
