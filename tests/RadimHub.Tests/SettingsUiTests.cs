using System.Security.Cryptography;
using System.Reflection;
using System.Text.Json;
using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Profiles;
using RadimHub.Restore;
using RadimHub.Shell;
using RadimHub.Shell.UI;
using RadimHub.Storage;

internal static partial class ShellUiTests
{
    internal static void RegisterSettings(Action<string, Action> run, string? screenshots)
    {
        run("ST-B: veto tray exit with unsaved draft", TrayDraft);
        run("SPB-06: isolated profile CRUD, exchange and draft prompts", ProfilesInSettings);
        // SPB-V2-CLEANUP: the V1 backup and restore pages left Settings; the V2 tabs are covered by the V2 lab.
    }

    private static void Settings() => WithSettings(false, (form, fixture) =>
    {
        form.OpenModule(fixture.Module.Info.Id);
        fixture.Module.Editor.Text = "Rozpracovaná práce";
        using var release = new ManualResetEventSlim();
        fixture.Tasks.Start("test", "Background", (token, _) => { release.Wait(token); return Task.CompletedTask; });
        try
        {
            form.Activate();
            Click(form, "ShellSettings");
            Check(Find<HubButton>(form, "SettingsSection1").Focused, "Settings navigation was not focused");
            var message = typeof(Control).GetMethod("ProcessDialogKey", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            message.Invoke(Find<HubButton>(form, "SettingsSection1"), [Keys.Tab]);
            // SET-12: Tab leaves Vzhled for another menu item (the flat menu keeps every item a Tab stop).
            var next = Descendants(form).OfType<SettingsNavItem>().SingleOrDefault(item => item.Focused);
            Check(next is not null && next.Name != "SettingsSection1", "Tab did not move between sections");
            Check(Find<ComboBox>(form, "SettingsTheme").Visible, "Appearance was not the default");
            message.Invoke(next!, [Keys.Enter]);
            Check(!Find<ComboBox>(form, "SettingsTheme").Visible, "Enter did not switch pages");
            Click(form, "SettingsSection1");
            Find<ComboBox>(form, "SettingsTheme").SelectedIndex = 1;
            Check(fixture.Module.Theme == HubTheme.Light, "Theme was not propagated");
            Click(form, "SettingsSection7");
            var module = Find<Label>(form, "SettingsModuleFake");
            Check(module.Visible && module.Text.Contains(fixture.Module.Info.Version) &&
                module.Text.Contains(fixture.Module.Info.Name) && module.Text.Contains(fixture.Module.Info.Description), "Module metadata missing");
            var versions = Find<Label>(form, "SettingsAboutVersions");
            Check(versions.Visible && versions.Text.Contains(ComponentVersion.Of(typeof(MainForm))), "About metadata missing");
            foreach (int section in new[] { 3, 4 })
            {
                Click(form, "SettingsSection" + section);
                Check(Descendants(form).OfType<Label>().Any(label => label.Visible && label.Name == "SettingsUnavailable"), "Missing integration status");
                Check(!Descendants(form).Any(control => control.Visible && control.Name is "BackupRun" or "RestoreApply" or "ProfileCreate"),
                    "Production exposed a write action");
            }
            Click(form, "HomeButton");
            Check(form.ActiveModuleId == "Fake" && fixture.Module.Editor.Visible && fixture.Module.Editor.Text == "Rozpracovaná práce",
                "Active module or its working state was lost");
            Check(fixture.Tasks.Snapshot.Any(job => job.Name == "Background" && job.State == WorkState.Running), "Settings interrupted a running task");
        }
        finally { release.Set(); }
    });

    private static void TrayDraft() => WithSettings(true, (form, fixture) =>
    {
        Click(form, "ShellSettings");
        Click(form, "SettingsSection3");
        Set(form, "ProfileName", "Test");
        Set(form, "ProfileDraft", "Původní");
        Click(form, "ProfileCreate");
        Set(form, "ProfileDraft", "Rozepsáno");
        form.Hide();
        ChoosePrompt(form, DialogResult.Cancel, () => form.TrayIcon.ContextMenuStrip!.Items[4].PerformClick());
        Check(form.Visible && form.TrayIcon.Visible && Find<TextBox>(form, "ProfileDraft").Text == "Rozepsáno", "Draft lost");
        ChoosePrompt(form, DialogResult.No, () => Click(form, "SettingsSection1"));
    });

    private static void ProfilesInSettings() => WithSettings(true, (form, fixture) =>
    {
        Click(form, "ShellSettings");
        Click(form, "SettingsSection3");
        Set(form, "ProfileName", "První");
        Set(form, "ProfileDraft", "Výchozí text");
        Click(form, "ProfileCreate");
        Guid first = fixture.Store!.Inspect().Profiles.Single().Id;
        Click(form, "ProfileDefault");
        Click(form, "ProfileActive");
        Check(fixture.Store.Inspect().PreferredId == first && fixture.Store.Inspect().DefaultId == first, "Default or active profile not saved");
        Set(form, "ProfileDraft", "Neuložený text");
        Has(form, "ProfileState", "Neuložené");
        ChoosePrompt(form, DialogResult.Cancel, () => Click(form, "SettingsSection1"));
        Check(Find<TextBox>(form, "ProfileDraft").Visible, "Stay was ignored");
        ChoosePrompt(form, DialogResult.No, () => Click(form, "SettingsSection1"));
        Click(form, "SettingsSection3");
        Check(Find<TextBox>(form, "ProfileDraft").Text == "Výchozí text", "Discard did not restore the draft");
        Set(form, "ProfileDraft", "Uložené změny");
        ChoosePrompt(form, DialogResult.Yes, () => Click(form, "SettingsSection1"));
        Check(fixture.Store.BeginDraft(first).Value.Text == "Uložené změny", "Save did not persist the draft");
        Click(form, "SettingsSection3");
        Set(form, "ProfileName", "Přejmenovaný");
        Click(form, "ProfileRename");
        Check(fixture.Store.Inspect().Profiles.Single().Name == "Přejmenovaný", "Rename failed");
        Set(form, "ProfileName", "Kopie");
        Click(form, "ProfileDuplicate");
        Check(fixture.Store.Inspect().Profiles.Count == 2, "Duplicate failed");
        Set(form, "ProfileFile", Path.Combine(fixture.Root, "profile.json"));
        Click(form, "ProfileExport");
        Pump(() => Find<Label>(form, "ProfileState").Text.Contains("exportován"));
        Set(form, "ProfileName", "Importovaná kopie");
        ChoosePrompt(form, DialogResult.No, () =>
        {
            Click(form, "ProfileImport");
            Pump(() => fixture.Store.Inspect().Profiles.Count == 3);
        });
        ChoosePrompt(form, DialogResult.Yes, () => Click(form, "ProfileDelete"));
        Check(fixture.Store.Inspect().Profiles.Count == 2, "Delete failed");
        form.Size = form.MinimumSize;
        Application.DoEvents();
        var import = Find<HubButton>(form, "ProfileImport");
        Check(SettingsViewport(import).VerticalScroll.Visible, "The Profiles page did not expose vertical scroll at minimum size");
        CheckPage(import);
    });


    internal static void CheckPage(Control child)
    {
        var viewport = SettingsViewport(child);
        var controls = Descendants(viewport).Where(control => control.Visible &&
            control is Label or ButtonBase or TextBoxBase or ComboBox or NumericUpDown).ToArray();
        foreach (var control in controls)
        {
            viewport.ScrollControlIntoView(control);
            Application.DoEvents();
            CheckInViewport(control, viewport);
            if (control is Label label)
                Check(ModuleIdentityTests.Ratio(label.ForeColor, label.BackColor) >= 4.5, $"Low contrast in {label.Name}: {label.Text}");
        }
        viewport.ScrollControlIntoView(child);
    }

    private static void CheckInViewport(Control control, ScrollableControl viewport)
    {
        var visible = viewport.RectangleToScreen(viewport.ClientRectangle);
        for (Control? ancestor = viewport.Parent; ancestor is not null; ancestor = ancestor.Parent)
            visible.Intersect(ancestor.RectangleToScreen(ancestor.ClientRectangle));
        var bounds = control.RectangleToScreen(control.ClientRectangle);
        if (viewport.RectangleToScreen(viewport.ClientRectangle) == visible && bounds.Width > 0 && bounds.Height > 0 &&
            visible.Contains(bounds)) return;
        var layout = new List<string>();
        for (Control? ancestor = control; ancestor is not null && ancestor != viewport; ancestor = ancestor.Parent)
        {
            string columns = ancestor is TableLayoutPanel table ? $" columns [{string.Join(", ", table.GetColumnWidths())}]" : "";
            layout.Add($"{ancestor.GetType().Name} {ancestor.Bounds} max {ancestor.MaximumSize}{columns}");
        }
        throw new InvalidOperationException($"{control.Name} ({control.Text}) is clipped: {bounds}, viewport {visible}, " +
            $"scroll {viewport.AutoScrollPosition}, layout {string.Join(" / ", layout)}");
    }

    internal static ScrollableControl SettingsViewport(Control child)
    {
        for (Control? ancestor = child.Parent; ancestor is not null; ancestor = ancestor.Parent)
            if (ancestor is ScrollableControl { AutoScroll: true } viewport) return viewport;
        throw new InvalidOperationException("The Settings page has no scrollable viewport.");
    }

    internal static void FocusByTab(Control from, Control target)
    {
        Control current = from;
        for (int i = 0; i < 10 && !target.Focused; i++)
        {
            DialogKey(current, Keys.Tab);
            current = Descendants(from.FindForm()!).FirstOrDefault(control => control.Focused) ?? current;
        }
        Check(target.Focused, $"Tab from {from.Name} did not reach {target.Name}, focus on {current.Name}");
        CheckInViewport(target, SettingsViewport(target));
    }

    private static void Key(Control control, Keys key)
    {
        SendMessage(control.Handle, 0x100, (nint)key, 0);
        SendMessage(control.Handle, 0x101, (nint)key, 0);
        Application.DoEvents();
    }

    private static void DialogKey(Control control, Keys key)
    {
        typeof(Control).GetMethod("ProcessDialogKey", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(control, [key]);
        Application.DoEvents();
    }

    private static void ChoosePrompt(Form owner, DialogResult result, Action body)
    {
        bool confirmed = false;
        using var timer = new System.Windows.Forms.Timer { Interval = 20 };
        timer.Tick += (_, _) =>
        {
            var dialog = Application.OpenForms.Cast<Form>().FirstOrDefault(window => window.Name == "SettingsConfirmation");
            if (dialog is null) return;
            confirmed = true;
            Click(dialog, "SettingsConfirm" + result);
        };
        timer.Start();
        body();
        timer.Stop();
        Check(confirmed, "Confirmation prompt was not reached");
    }

    private static void Set(Control form, string name, string text) => Find<TextBox>(form, name).Text = text;
    private static void Has(Control form, string label, string text)
    {
        string actual = Find<Label>(form, label).Text;
        Check(actual.Contains(text), label + " expected " + text + ", got " + actual);
    }
    private static void Click(Control form, string name)
    {
        var button = Find<HubButton>(form, name);
        Check(button.Enabled && button.Visible, $"{name} is unavailable (enabled={button.Enabled}, visible={button.Visible})");
        button.PerformClick();
        Application.DoEvents();
    }

    private static void WithSettings(bool synthetic, Action<MainForm, SettingsFixture> run)
    {
        string root = Path.Combine(Path.GetTempPath(), "RadimHub-settings-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        using var tasks = new TaskService();
        var module = new SettingsModule();
        using var host = new ModuleHost([module], new(root), tasks);
        var fixture = new SettingsFixture(root, module, tasks, synthetic);
        using var form = new MainForm(host, tasks, new(Path.Combine(root, "shell")), fixture.Adapters);
        try { form.Show(); Application.DoEvents(); run(form, fixture); }
        finally { form.Close(); Pump(() => form.IsDisposed); Directory.Delete(root, true); }
    }

    private static readonly Guid SettingsId = Guid.Parse("75a5940c-767c-4c69-b0fe-5ee0d72221e0");
    private static RestoreItem Item(string title, string? path = null) =>
        new(SettingsId, title, "synthetic", path is null ? null : new WindowsAbsolutePath(path), []);

    private sealed class SettingsFixture
    {
        public SettingsFixture(string root, SettingsModule module, TaskService tasks, bool synthetic)
        {
            Root = root;
            Module = module;
            Tasks = tasks;
            if (!synthetic) return;
            var store = new ProfileStore<SettingsProfileData>(root, new("Fake", "work", 1, _ => { }));
            Store = store;
            Adapters = new([new("Fake", "Pracovní profily", new ProfileLibrary<SettingsProfileData>(() => store, data => data.Text,
                () => new(""), text => new(text)))]);
        }
        public string Root { get; }
        public SettingsModule Module { get; }
        public TaskService Tasks { get; }
        public SettingsAdapters? Adapters { get; }
        public ProfileStore<SettingsProfileData>? Store { get; }
    }

    internal sealed record TestPayload(RestoreItem[] Items);

    internal sealed class TestTarget(string path) : IRestoreTarget
    {
        private readonly DocumentFile _file = new(path);
        private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        public string ComponentId => "Fake";
        public string TargetId => "fake";
        public string StorageIdentity => _file.FilePath;
        internal Action? AfterApply { get; set; }
        internal RestoreItem[] Items => ItemsFrom(_file.Read().Bytes!);
        internal void Seed(RestoreItem[] items) => _file.Write(_file.Read().Revision, JsonSerializer.SerializeToUtf8Bytes(items, Json));
        public TargetPreview Plan(BackupComponent input, RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions, PathRemapper paths)
        {
            byte[] original = _file.Read().Bytes!;
            var graph = RestoreGraph.Plan(TargetId, ItemsFrom(original), input.Payload.Deserialize<TestPayload>(Json)!.Items, mode, resolutions, paths);
            // A replace describes one fact beyond its item changes, as a component's preview section (SPB-07D.5.4).
            return new(Revision(original), JsonSerializer.SerializeToUtf8Bytes(graph.Candidate, Json), graph.Changes, graph.Conflicts,
                mode == RestoreMode.Replace ? [new RestorePreviewSection("Podmínky testu", ["položky mimo zálohu se odstraní"])] : null);
        }
        public RestoreRevision ReadRevision() => Revision(_file.Read().Bytes!);
        public RestoreRevision ExpectedRevision(ReadOnlyMemory<byte> candidate, Guid operationId) => Revision(candidate.Span);
        public long Preflight(ReadOnlyMemory<byte> candidate) => candidate.Length + new FileInfo(path).Length;
        public void CreateRecoveryCopy(string copy) => File.Copy(path, copy);
        public void VerifyRecoveryCopy(string copy, RestoreRevision original) => Check(Revision(File.ReadAllBytes(copy)) == original, "Copy mismatch");
        public void Apply(ReadOnlyMemory<byte> candidate, RestoreRevision original, Guid operationId)
        { Write(original, candidate.Span); AfterApply?.Invoke(); }
        public void RestoreOriginal(VerifiedRecoveryCopy? copy, RestoreRevision expected, RestoreRevision original) => Write(expected, copy!.ReadAllBytes());
        private void Write(RestoreRevision expected, ReadOnlySpan<byte> bytes)
        {
            var snapshot = _file.Read();
            Check(Revision(snapshot.Bytes!) == expected, "Source revision changed");
            _file.Write(snapshot.Revision, bytes);
        }
        private static RestoreItem[] ItemsFrom(byte[] bytes) => JsonSerializer.Deserialize<RestoreItem[]>(bytes, Json)!;
        private static RestoreRevision Revision(ReadOnlySpan<byte> bytes) => new(true, Convert.ToHexString(SHA256.HashData(bytes)));
    }

    private sealed class SettingsModule : IModule
    {
        public ModuleInfo Info { get; } = new("Fake", "Modul s dlouhým názvem pro ověření pracovní plochy nastavení", "Pracovní plocha pro izolované ověření.", "F", "8.9.1", ModuleApi.Version);
        public UserControl Screen { get; } = new();
        public TextBox Editor { get; } = new() { Dock = DockStyle.Top };
        public HubTheme Theme { get; private set; }
        public void Initialize(ModuleContext context) => Screen.Controls.Add(Editor);
        public void ApplyTheme(HubTheme theme) => Theme = theme;
        public Task ShutdownAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        public void Dispose() => Screen.Dispose();
    }
}
