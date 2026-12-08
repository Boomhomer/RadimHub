using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Core;
using RadimHub.Integration;
using RadimHub.Modules.ImageConverter;
using RadimHub.Restore;
using RadimHub.Shell;
using RadimHub.Shell.UI;
using static ImageWorkspaceTests;

/// <summary>SPB-07C.3.3: shared services of Image Converter, its production provider and central profile management.</summary>
internal static class ImageConverterCentralTests
{
    internal static void Register(Action<string, Action> run, string? screenshots)
    {
        run("SPB-07C.3 services: the store and the shared library join one lease of the non-reentrant restore gate", SharedGate);
        run("SPB-07C.3 registration: production provider is required and registers without reading or creating data", Registration);
        run("SPB-07C.3 central: Profily manages the module's profiles through the one shared library", CentralProfiles);
        if (screenshots is not null) run("SPB-07C.3 UI: central Profily page of Image Converter in both themes", () => Screenshots(screenshots));
    }

    private static void Check(bool condition, string message = "Assertion failed")
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static T Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T error) { return error; }
        throw new InvalidOperationException("Expected " + typeof(T).Name);
    }

    private static T Find<T>(Control root, string name) where T : Control => root.Controls.Find(name, true).OfType<T>().Single();

    private static void Click(Control root, string name)
    {
        var button = Find<HubButton>(root, name);
        Check(button.Enabled && button.Visible, $"{name} is unavailable (enabled={button.Enabled}, visible={button.Visible})");
        button.PerformClick();
        Application.DoEvents();
    }

    private static void Commit(ComboBox combo, string prefix)
    {
        combo.SelectedIndex = combo.Items.Cast<object>().ToList().FindIndex(item => item.ToString()!.StartsWith(prefix, StringComparison.Ordinal));
        Check(combo.SelectedIndex >= 0, "Missing choice " + prefix);
        typeof(ComboBox).GetMethod("OnSelectionChangeCommitted", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(combo, [EventArgs.Empty]);
        Application.DoEvents();
    }

    private static void Confirm(DialogResult result, Action body)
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

    private static string NewRoot()
    {
        string root = Path.Combine(Path.GetTempPath(), "RadimHub-SPB07C3-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    private static void Delete(string root)
    {
        Check(Path.GetFileName(root).StartsWith("RadimHub-SPB07C3-", StringComparison.Ordinal));
        if (Directory.Exists(root)) Directory.Delete(root, true);
    }

    private static ConverterState WithQuality(int quality) =>
        ConverterState.Factory with { Draft = ConverterRules.Factory with { Conversion = ConverterRules.Factory.Conversion with { Quality = quality } } };

    private static void SharedGate()
    {
        string root = NewRoot();
        try
        {
            string directory = new HubPaths(root).ModuleDirectory(BackupComponentIds.ImageConverter);
            var gate = new RestoreGate(Path.Combine(root, "recovery")) { WriterWait = TimeSpan.FromMilliseconds(200) };
            var services = new ImageConverterServices(directory, gate.EnterWriter);
            var store = new ConverterSettingsStore(services);
            var profiles = store.Profiles ?? throw new InvalidOperationException("Library not opened: " + store.ProfilesError);
            Check(ReferenceEquals(profiles, services.Profiles), "Store opened its own library");
            Check(store.Load().Kind == ConverterLoadKind.Fresh);
            using (gate.EnterExclusive())
            {
                Check(!store.Save(WithQuality(60), out string? error) && error!.Contains("obnov"), "Busy gate let the draft be saved: " + error);
                Throws<IOException>(() => services.Library.Create("Tisk"));
                Check(!Directory.Exists(directory), "A refused writer created data");
            }
            // The first save writes the initial profile and the workspace under one lease of the non-reentrant gate.
            Check(store.Save(WithQuality(60), out var saved, out string? failure) && saved.ProfileId is not null, "First save failed: " + failure);
            var created = services.Library.Create("Tisk");
            var selection = services.Library.Inspect();
            Check(selection.Profiles.Count == 2 && profiles.Inspect().Profiles.Any(profile => profile.Id == created.Id),
                "The module's store does not see the central change");
            var draft = services.Library.BeginDraft(created.Id);
            Check(!services.Library.CanEditContent && draft.Content.Contains("kvalita") && draft.Content.Contains("Výstup:") && !draft.IsDirty,
                "Central draft is not a read-only summary: " + draft.Content);
            Throws<InvalidOperationException>(() => draft.Content = "{}");
            Check(profiles.BeginDraft(created.Id).Value == ConverterRules.Factory, "Central creation did not use factory values");

            // An unreadable library is reported through every central operation, never replaced.
            string other = Path.Combine(root, "broken");
            string library = Path.Combine(other, "profiles", "component-imageconverter", "kind-conversion.json");
            Directory.CreateDirectory(Path.GetDirectoryName(library)!);
            File.WriteAllText(library, "{");
            var broken = new ImageConverterServices(other);
            Check(Throws<InvalidDataException>(() => broken.Library.Inspect()).Message.Contains("není čitelná"), "Unreadable library not reported");
            Check(File.ReadAllText(library) == "{", "Unreadable library was changed");
        }
        finally { Delete(root); }
    }

    private static void Registration()
    {
        string root = NewRoot();
        try
        {
            var paths = new HubPaths(Path.Combine(root, "data"));
            Check(HubComponents.Required.Contains(BackupComponentIds.ImageConverter), "Image Converter is not required");
            var registry = new ComponentRegistry(HubComponents.Providers(paths, Path.Combine(root, "rozcestnik", "links.json")));
            Check(registry.Backups.DefaultSelection.Contains(BackupComponentIds.ImageConverter), "Image Converter is not exported by default");
            var targets = ((IEnumerable<IRestoreTarget>)typeof(ComponentRegistry).GetProperty("Targets",
                BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(registry)!).Where(target => target.ComponentId == BackupComponentIds.ImageConverter)
                .Select(target => target.TargetId).Order(StringComparer.Ordinal).ToArray();
            // IC-D adds the asset library as the third target of the component.
            Check(targets.SequenceEqual([ImageConverterTransfer.AssetsTargetId, ImageConverterTransfer.ProfilesTargetId, ImageConverterTransfer.WorkspaceTargetId]),
                "Restore targets missing");
            string output = Path.Combine(root, "export.json");
            new BackupEngine(registry.Backups).ExportManualAsync(output).GetAwaiter().GetResult();
            Check(!Directory.Exists(paths.Root), "Registration or export created module data");
            var families = HubComponents.Families(new ImageConverterServices(paths.ModuleDirectory(BackupComponentIds.ImageConverter)));
            Check(families.Single().ModuleId == "ImageConverter" && !families.Single().Library.CanEditContent && !Directory.Exists(paths.Root),
                "Central family is wrong or opening it created data");
        }
        finally { Delete(root); }
    }

    private sealed class Central : IDisposable
    {
        internal string Root { get; } = NewRoot();
        internal TaskService Tasks { get; } = new();
        internal ImageConverterServices Services { get; }
        internal ImageConverterModule Module { get; }
        internal ModuleHost Host { get; }
        internal MainForm Form { get; }
        internal ConverterWorkspace View => (ConverterWorkspace)Module.Screen;

        internal Central()
        {
            var paths = new HubPaths(Root);
            Services = new(paths.ModuleDirectory(BackupComponentIds.ImageConverter));
            Module = new(Services);
            Host = new([Module], paths, Tasks);
            Form = new(Host, Tasks, new(paths.ShellDirectory), null, HubComponents.Families(Services))
            {
                ClientSize = new(1180, 800), StartPosition = FormStartPosition.Manual, Location = new(20, 20)
            };
            Form.Show();
            Form.OpenModule("ImageConverter");
            Application.DoEvents();
        }

        internal void Settings()
        {
            Click(Form, "ShellSettings");
            Click(Form, "SettingsSection3");
        }

        public void Dispose()
        {
            if (!Form.IsDisposed) { Form.Close(); Pump(() => Form.IsDisposed, 30); }
            Form.Dispose(); Host.Dispose(); Module.Dispose(); Tasks.Dispose();
            Delete(Root);
        }
    }

    /// <summary>The settings workspace; the module has controls with the same names.</summary>
    private static Control Page(Central c) => c.Form.Controls.Find("SettingsWorkspace", true).Single();

    private static TrackBar Quality(ConverterWorkspace view) => Find<TrackBar>(view, "Quality");
    private static void Autosave(ConverterWorkspace view) =>
        typeof(ConverterWorkspace).GetMethod("SaveSettings", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(view, [view.Settings]);

    private static void CentralProfiles()
    {
        using var c = new Central();
        var view = c.View;
        Check(ReferenceEquals(view.Store.Profiles, c.Services.Profiles), "Module and central management use different libraries");
        Quality(view).Value = 60;
        Autosave(view);
        Guid initial = view.ActiveProfileId ?? throw new InvalidOperationException("First save attached no profile");

        c.Settings();
        Check(Find<ComboBox>(Page(c), "ProfileModule").Text == "Prism" && Find<ComboBox>(Page(c), "ProfileFamily").Text == "Profily konverze",
            "Image Converter family is not offered");
        var editor = Find<TextBox>(Page(c), "ProfileDraft");
        Check(Find<ComboBox>(Page(c), "ProfileSelection").Text.StartsWith("Výchozí · výchozí · poslední aktivní", StringComparison.Ordinal) &&
            editor.ReadOnly && editor.Text.Contains("Výstup:") && !Find<HubButton>(Page(c), "ProfileSave").Enabled &&
            Find<Label>(Page(c), "ProfileState").Text.Contains("v modulu"), "Initial profile is not shown read-only");

        Find<TextBox>(Page(c), "ProfileName").Text = "Tisk";
        Click(Page(c), "ProfileCreate");
        Commit(Find<ComboBox>(Page(c), "ProfileSelection"), "Výchozí");
        Find<TextBox>(Page(c), "ProfileName").Text = "Hlavní";
        Click(Page(c), "ProfileRename");
        Find<TextBox>(Page(c), "ProfileName").Text = "Hlavní 2";
        Click(Page(c), "ProfileDuplicate");
        Commit(Find<ComboBox>(Page(c), "ProfileSelection"), "Tisk");
        Confirm(DialogResult.Yes, () => Click(Page(c), "ProfileDelete"));
        var names = c.Services.Library.Inspect().Profiles.Select(profile => profile.Name).ToArray();
        Check(names.SequenceEqual(["Hlavní", "Hlavní 2"]), "Central operations: " + string.Join(", ", names));

        // Back in the module, the shared library shows the central changes and keeps the active profile.
        Click(c.Form, "HomeButton");
        Check(c.Form.ActiveModuleId == "ImageConverter" && view.ActiveProfileId == initial && view.ActiveProfileName == "Hlavní",
            "Module did not follow the rename: " + view.ActiveProfileName);
        var choice = Find<ComboBox>(view, "ProfileChoice");
        Check(choice.Items.Cast<string>().SequenceEqual(["Hlavní", "Hlavní 2"]), "Module list: " + string.Join(", ", choice.Items.Cast<string>()));
        Check(view.ProfileDirty && Quality(view).Value == 60, "Module draft changed through central management");

        // Removing the active profile centrally detaches the draft without losing it.
        c.Settings();
        Commit(Find<ComboBox>(Page(c), "ProfileSelection"), "Hlavní ·");
        Confirm(DialogResult.Yes, () => Click(Page(c), "ProfileDelete"));
        Click(c.Form, "HomeButton");
        Check(view.ActiveProfileId is null && Quality(view).Value == 60 && Find<Label>(view, "WorkspaceStatus").Text.Contains("odstraněn"),
            "Removed active profile was not detached");
        Check(view.SelectProfile(c.Services.Library.Inspect().Profiles.Single().Id) && view.ActiveProfileName == "Hlavní 2",
            "Module cannot use a centrally created profile");
    }

    private static void Screenshots(string directory)
    {
        Directory.CreateDirectory(directory);
        foreach (var (theme, small) in new[] { (HubTheme.Dark, false), (HubTheme.Light, false), (HubTheme.Dark, true), (HubTheme.Light, true) })
        {
            using var c = new Central();
            c.Form.SetTheme(theme);
            Quality(c.View).Value = 82;
            Autosave(c.View);
            c.Services.Library.Create("Tisk A4");
            c.Settings();
            if (small) c.Form.ClientSize = new(840, 600);
            c.Form.PerformLayout();
            Application.DoEvents();
            Save(Capture(c.Form), directory, $"central-profiles-{theme.ToString().ToLowerInvariant()}{(small ? "-small" : "")}");
        }
    }

    private static void Save(Bitmap image, string directory, string name)
    {
        using (image) image.Save(Path.Combine(directory, name + ".png"), ImageFormat.Png);
    }

    private static Bitmap Capture(Form form)
    {
        form.Refresh(); Application.DoEvents();
        var bitmap = new Bitmap(form.ClientSize.Width, form.ClientSize.Height);
        using var graphics = Graphics.FromImage(bitmap);
        nint dc = graphics.GetHdc();
        try { Check(PrintWindow(form.Handle, dc, 1), "Live PrintWindow capture failed"); }
        finally { graphics.ReleaseHdc(dc); }
        return bitmap;
    }

    [DllImport("user32.dll")] private static extern bool PrintWindow(nint form, nint dc, uint flags);
}
