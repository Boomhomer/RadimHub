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
        run("SPB-06: isolated profile CRUD, exchange and draft prompts", ProfilesInSettings);
        run("SPB-06: isolated manual and scheduled backup results", BackupsInSettings);
        run("SPB-06: restore compatibility, conflicts, remapping and confirmation", RestoreInSettings);
        run("SPB-06: task cancellation, rollback and blocked writing", () => RestoreOutcomes(screenshots));
        run("SPB-07E.6: keyboard reaches the restore conflict resolution and confirmation in a resized Shell",
            () => RestoreKeyboard(screenshots));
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
            Check(Find<HubButton>(form, "SettingsSection3").Focused, "Tab did not move between sections");
            Check(Find<ComboBox>(form, "SettingsTheme").Visible, "Appearance was not the default");
            message.Invoke(Find<HubButton>(form, "SettingsSection3"), [Keys.Enter]);
            Check(!Find<ComboBox>(form, "SettingsTheme").Visible, "Enter did not switch pages");
            Click(form, "SettingsSection1");
            Find<ComboBox>(form, "SettingsTheme").SelectedIndex = 1;
            Click(form, "SettingsApplyTheme");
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

    private static void BackupsInSettings() => WithSettings(true, (form, fixture) =>
    {
        OpenBackup(form, 0);
        Set(form, "BackupLocal", Path.Combine(fixture.Root, "manual.json"));
        Set(form, "BackupExternal", Path.Combine(fixture.Root, "missing"));
        Find<CheckBox>(form, "BackupComponentOther").Checked = false;
        Click(form, "BackupRun");
        Pump(() => Find<Label>(form, "BackupStatus").Text.Contains("nepodařilo ověřit"));
        Has(form, "BackupStatus", "Místní záloha byla ověřena");
        Check(fixture.Adapters!.Backup.ValidateFile(Path.Combine(fixture.Root, "manual.json")).Components.Single().Id == "Fake", "Selection ignored");
        OpenBackup(form, 1, reopen: false);
        Check(!Find<CheckBox>(form, "ScheduleEnabled").Checked && Find<NumericUpDown>(form, "ScheduleDays").Value == 1 &&
            Find<NumericUpDown>(form, "ScheduleRetention").Value == 10, "Schedule defaults wrong");
        Click(form, "ScheduleCheck");
        Pump(() => Find<Label>(form, "ScheduleStatus").Text == "Plán je vypnutý.");
        Find<CheckBox>(form, "ScheduleEnabled").Checked = true;
        Click(form, "ScheduleCheck");
        Pump(() => Find<Label>(form, "ScheduleStatus").Text.Contains("Místní záloha byla ověřena"));
    });

    private static void RestoreInSettings() => WithSettings(true, (form, fixture) =>
    {
        OpenBackup(form, 2);
        string invalid = Path.Combine(fixture.Root, "invalid.json");
        File.WriteAllText(invalid, "{}");
        Set(form, "RestoreFile", invalid);
        Click(form, "RestoreVerify");
        Pump(() => Find<Label>(form, "RestoreStatus").Text.Contains("neplatná"));
        LoadRestore(form, fixture.Input!);
        Check(!Find<CheckBox>(form, "RestoreComponentFuture").Enabled && !Find<CheckBox>(form, "RestoreComponentOther").Enabled,
            "Incompatible components were selectable");
        var supported = Find<CheckBox>(form, "RestoreComponentFake");
        Check(supported.Text == fixture.Module.Info.Name && supported.AccessibleName == supported.Text &&
            Find<CheckBox>(form, "RestoreComponentFuture").Text == "Neznámá komponenta", "Restore exposed internal component IDs");
        supported.Checked = false;
        Check(!Find<HubButton>(form, "RestorePreview").Enabled, "Empty selection allows preview");
        supported.Checked = true;
        Plan(form, "konflikty");
        Check(Find<ComboBox>(form, "RestoreConflict").Text.StartsWith(fixture.Module.Info.Name, StringComparison.Ordinal),
            "The conflict does not name its module");
        Check(!Find<HubButton>(form, "RestoreApply").Enabled, "Conflicts allow applying");
        Find<ComboBox>(form, "RestoreChoice").SelectedIndex = 1;
        Pump(() => Find<HubButton>(form, "RestoreResolve").Enabled && Find<HubButton>(form, "RestoreResolve").Visible);
        Click(form, "RestoreResolve");
        Pump(() => Find<CheckBox>(form, "RestoreConfirmed").Enabled);
        Find<CheckBox>(form, "RestoreConfirmed").Checked = true;
        Find<ComboBox>(form, "RestoreMode").SelectedIndex = 1;
        Check(!Find<CheckBox>(form, "RestoreConfirmed").Checked && !Find<HubButton>(form, "RestoreApply").Enabled, "Mode did not invalidate confirmation");
        Set(form, "RestoreFrom", @"C:\Previous");
        Set(form, "RestoreTo", @"D:\Moved");
        Click(form, "RestoreRule");
        Plan(form, "potvrďte plán");
        Check(Find<TextBox>(form, "RestoreChanges").Text.Contains("Odstranit"), "Replace did not preview removal");
        Check(Find<TextBox>(form, "RestoreChanges").Text.Contains("Podmínky testu:" + Environment.NewLine + "  • položky mimo zálohu se odstraní"),
            "The preview did not show the component's section: " + Find<TextBox>(form, "RestoreChanges").Text);
        Check(Find<TextBox>(form, "RestoreChanges").Text.StartsWith(fixture.Module.Info.Name, StringComparison.Ordinal),
            "The changes do not name their module");
        Find<CheckBox>(form, "RestoreConfirmed").Checked = true;
        Click(form, "RestoreApply");
        try { Pump(() => Find<Label>(form, "RestoreStatus").Text.StartsWith("Committed", StringComparison.Ordinal)); }
        catch (InvalidOperationException error)
        {
            string status = Find<Label>(form, "RestoreStatus").Text;
            string tasks = string.Join(", ", fixture.Tasks.Snapshot.Select(job => $"{job.Name}={job.State}"));
            throw new InvalidOperationException($"Restore status: {status}. Tasks: {tasks}", error);
        }
        Has(form, "RestoreStatus", "Committed");
        Check(fixture.Target!.Items.Single().Path!.Value == @"D:\Moved\feed", "Path rule was not applied");
    });

    private static void RestoreOutcomes(string? screenshots)
    {
        foreach (bool block in new[] { false, true })
            WithSettings(true, (form, fixture) =>
            {
                OpenBackup(form, 2);
                LoadRestore(form, fixture.Input!);
                Find<ComboBox>(form, "RestoreMode").SelectedIndex = 1;
                Plan(form, "potvrďte plán");
                using var entered = new ManualResetEventSlim();
                using var release = new ManualResetEventSlim();
                fixture.Target!.AfterApply = () =>
                {
                    if (block) { fixture.Target.Seed([Item("Cizí změna")]); throw new IOException("Synthetic conflict"); }
                    entered.Set();
                    if (!release.Wait(TimeSpan.FromSeconds(10))) throw new IOException("Test checkpoint expired");
                };
                Find<CheckBox>(form, "RestoreConfirmed").Checked = true;
                Click(form, "RestoreApply");
                if (!block)
                {
                    try
                    {
                        Pump(() => entered.IsSet);
                        Check(fixture.Tasks.Snapshot.Any(job => job.Name == "Obnovení zálohy" && job.State == WorkState.Running), "Work was not tracked");
                        Click(form, "RestoreCancel");
                        Check(Find<HubButton>(form, "RestoreCancel").Enabled && !Find<HubButton>(form, "RestoreApply").Enabled,
                            "Cancellation prematurely unlocked the operation");
                    }
                    finally { release.Set(); }
                }
                Pump(() => Find<Label>(form, "RestoreStatus").Text.StartsWith(block ? "Blocked" : "RolledBack", StringComparison.Ordinal));
                string status = Find<Label>(form, "RestoreStatus").Text;
                var job = fixture.Tasks.Snapshot.Single(item => item.Name == "Obnovení zálohy");
                Check(job.State == (block ? WorkState.Failed : WorkState.Canceled) && fixture.Tasks.GetDetail(job.Id) == status,
                    "TaskService and the restore wizard disagree");
                var statusBar = Descendants(form).OfType<HubStatusBar>().Single().Controls.OfType<Label>()
                    .Select(label => label.Text).ToArray();
                Check(statusBar.Any(message => message.Contains(status, StringComparison.Ordinal)),
                    $"The Shell status bar shows an outdated outcome: {string.Join(" | ", statusBar)}");
                if (screenshots is not null)
                {
                    Directory.CreateDirectory(screenshots);
                    Capture(form, Path.Combine(screenshots, block ? "restore-blocked.png" : "restore-rolled-back.png"));
                }
                Check(fixture.Target.Items.Any(item => item.Name == (block ? "Cizí změna" : "Místní záznam")), "Wrong state after recovery");
                if (block)
                {
                    OpenBackup(form, 0, reopen: false);
                    Set(form, "BackupLocal", Path.Combine(fixture.Root, "blocked.json"));
                    Check(!Find<HubButton>(form, "BackupRun").Enabled, "Blocked outcome allowed a new write");
                }
                Click(form, "SettingsSection6");
                Check(Find<Label>(form, "SettingsDiagnostics").Text == status, "Diagnostics and the restore wizard disagree");
                if (block && screenshots is not null) Capture(form, Path.Combine(screenshots, "diagnostics-blocked.png"));
            });
    }

    private static void RestoreKeyboard(string? screenshots) => WithSettings(true, (form, fixture) =>
    {
        OpenBackup(form, 1);
        var tabs = Find<TabControl>(form, "SettingsBackupTabs");
        Check(tabs.Focus(), "Backup tabs cannot receive focus");
        SendMessage(tabs.Handle, 0x100, (nint)Keys.Right, 0);
        SendMessage(tabs.Handle, 0x101, (nint)Keys.Right, 0);
        Check(tabs.SelectedIndex == 2, "Right Arrow did not open Restore");
        LoadRestore(form, fixture.Input!);
        Plan(form, "konflikty");
        form.Size = form.MinimumSize;
        Application.DoEvents();

        var resolve = Find<HubButton>(form, "RestoreResolve");
        CheckPage(resolve);
        var choice = Find<ComboBox>(form, "RestoreChoice");
        choice.SelectedIndex = 1;
        Check(choice.Focus(), "The conflict choice cannot receive focus");
        FocusByTab(choice, resolve);
        if (screenshots is not null)
        {
            Directory.CreateDirectory(screenshots);
            Capture(form, Path.Combine(screenshots, "restore-conflict-keyboard.png"));
        }
        DialogKey(resolve, Keys.Enter);
        Pump(() => Find<CheckBox>(form, "RestoreConfirmed").Enabled);

        var confirmation = Find<CheckBox>(form, "RestoreConfirmed");
        var apply = Find<HubButton>(form, "RestoreApply");
        var preview = Find<TextBox>(form, "RestoreChanges");
        Check(preview.Focus(), "The preview cannot receive focus");
        FocusByTab(preview, confirmation);
        Key(confirmation, Keys.Space);
        Check(confirmation.Checked && apply.Enabled, "Space did not confirm the restore plan");
        FocusByTab(confirmation, apply);
        DialogKey(apply, Keys.Enter);
        Pump(() => Find<Label>(form, "RestoreStatus").Text.StartsWith("Committed", StringComparison.Ordinal));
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

    private static void OpenBackup(MainForm form, int tab, bool reopen = true)
    {
        if (reopen) { Click(form, "ShellSettings"); Click(form, "SettingsSection4"); }
        Find<TabControl>(form, "SettingsBackupTabs").SelectedIndex = tab;
        Application.DoEvents();
    }
    private static void LoadRestore(Form form, string path)
    {
        Set(form, "RestoreFile", path);
        Click(form, "RestoreVerify");
        Pump(() => Find<Label>(form, "RestoreStatus").Text.StartsWith("Integrita ověřena", StringComparison.Ordinal));
    }
    private static void Plan(Form form, string state)
    {
        var status = Find<Label>(form, "RestoreStatus");
        bool completed = false;
        void Changed(object? sender, EventArgs e) => completed = status.Text.Contains(state, StringComparison.OrdinalIgnoreCase);
        status.TextChanged += Changed;
        try
        {
            Click(form, "RestorePreview");
            Pump(() => completed);
        }
        finally { status.TextChanged -= Changed; }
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
            Target = new TestTarget(Path.Combine(root, "live.json"));
            Target.Seed([Item("Místní záznam"), Item("K odstranění") with { Id = Guid.NewGuid() }]);
            var selected = BackupAdapter.Create<TestPayload>("Fake", 1, _ => ValueTask.FromResult(new TestPayload([Item("Importovaný záznam", @"C:\Previous\feed")])));
            var other = BackupAdapter.Create<TestPayload>("Other", 1, _ => ValueTask.FromResult(new TestPayload([])));
            var backup = new BackupEngine(new([selected, other]));
            var planner = new RestorePlanner(backup, [Target]);
            Adapters = new([new("Fake", "Pracovní profily", new ProfileLibrary<SettingsProfileData>(() => store, data => data.Text,
                () => new(""), text => new(text)))], backup, ["Fake", "Other"],
                new(backup, Path.Combine(root, "auto")), planner,
                SettingsRestoreRunner.Direct(new(new(Path.Combine(root, "private")), planner)));
            var incompatible = new BackupEngine(new([selected,
                BackupAdapter.Create<TestPayload>("Other", 2, _ => ValueTask.FromResult(new TestPayload([]))),
                BackupAdapter.Create<TestPayload>("Future", 1, _ => ValueTask.FromResult(new TestPayload([])))]));
            Input = Path.Combine(root, "restore.json");
            incompatible.ExportManualAsync(Input).GetAwaiter().GetResult();
        }
        public string Root { get; }
        public SettingsModule Module { get; }
        public TaskService Tasks { get; }
        public SettingsAdapters? Adapters { get; }
        public ProfileStore<SettingsProfileData>? Store { get; }
        public TestTarget? Target { get; }
        public string? Input { get; }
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
