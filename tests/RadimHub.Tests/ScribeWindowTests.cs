using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Modules.PdfConverter;
using RadimHub.Modules.PdfConverter.Data;
using RadimHub.Modules.PdfConverter.UI;
using RadimHub.PdfProcessing;
using RadimHub.Shell;
using RadimHub.Shell.UI;

/// <summary>The window of Scribe in the production Shell over an isolated profile.</summary>
internal static partial class ScribeTests
{
    private static void RegisterWindow(Action<string, Action> run, string? screenshots)
    {
        run("Scribe: an active Home card replaces the placeholder and opens the module", Registration);
        run("Scribe: a batch from the window (names, page counts, Czech errors, log, untouched sources, remembered folder)", Batch);
        run("Scribe: an unexpected error stays with one file and an error found before survives a refused batch", InspectionErrors);
        run("Scribe: cancel leaves only complete images and keeps the application responsive", CancelBatch);
        run("Scribe: a running batch blocks the tab and a restore; closing the application ends it safely", CloseWhileRunning);
        run("Scribe: profiles in the window (validation, save as, save changes, changes from Settings)", ProfilesInWindow);
        run("Scribe: layout at common and minimum size", () => Layout(screenshots));
        run("Scribe: layout at 150 % scale", () => ScaledLayout(screenshots));
        run("Scribe: own controls use system colours in high contrast (emulated)", () => Contrast(screenshots));
    }

    private static string Fixture(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", "Pdf", name + ".pdf");
    private static IEnumerable<Control> All(Control root) => root.Controls.Cast<Control>().SelectMany(c => All(c).Prepend(c));
    private static T Named<T>(Control root, string name) where T : Control => All(root).OfType<T>().Single(c => c.Name == name);

    private static ScribeWorkspace Open(Session session)
    {
        All(session.Form).OfType<ModuleCard>().Single(card => card.Module.Id == ScribeModule.Id).PerformClick();
        Application.DoEvents();
        return All(session.Form).OfType<ScribeWorkspace>().Single();
    }

    private static void Add(ScribeWorkspace view, params string[] paths)
    {
        var task = view.AddAsync(paths);
        Pump(() => task.IsCompleted, "files were not inspected");
        task.GetAwaiter().GetResult();
    }

    /// <summary>A real click; the batch runs until the window returns to rest.</summary>
    private static void Convert(ScribeWorkspace view)
    {
        var button = Named<FluentButton>(view, "ScribeConvert");
        Check(button.Enabled, "the batch cannot start: " + view.StatusText);
        button.PerformClick(); // a small batch can end before the click returns
        Pump(() => !view.IsRunning, "the batch did not end");
    }

    private static string[] Copies(string folder, params (string Fixture, string Name)[] files)
    {
        Directory.CreateDirectory(folder);
        return [.. files.Select(f => { string path = Path.Combine(folder, f.Name + ".pdf"); File.Copy(Fixture(f.Fixture), path); return path; })];
    }

    private static string Hash(string folder) => string.Join("|", Directory.EnumerateFiles(folder, "*", SearchOption.TopDirectoryOnly).Order()
        .Select(file => Path.GetFileName(file) + System.Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)))));

    private static void Registration()
    {
        using var temp = new TestDirectory();
        using var session = new Session(temp.Root);
        var home = All(session.Form).OfType<HubHome>().Single();
        var card = home.Cards.Single(c => c.Module.Id == ScribeModule.Id);
        Check(card.Module is { Name: "Scribe" } && card.Module.Version == ComponentVersion.Of(typeof(ScribeModule)), "module info");
        Check(home.PlannedCards.All(c => c.Module.Id != ScribeModule.Id), "the placeholder is still there");
        Check(card.VisualProfile.Artwork == ModuleArtwork.Scribe && card.VisualProfile.Accent == Color.FromArgb(0xB5, 0x7C, 0xF2) &&
            card.VisualProfile.LightAccent == Color.FromArgb(0x7A, 0x35, 0xC2), "identity");
        string[] order = [.. home.Cards.Select(c => c.Module.Id)];
        Check(Array.IndexOf(order, ScribeModule.Id) == Array.IndexOf(order, "XmlFeedExplorer") + 1, "order on Home: " + string.Join(",", order));
        var view = Open(session);
        Check(!Named<FluentButton>(view, "ScribeConvert").Enabled && !Named<FluentButton>(view, "ScribeOpen").Enabled &&
            Named<Label>(view, "ScribeEmpty").Visible && Named<Label>(view, "ScribeOutput").Text == "vedle prvního souboru", "empty state");
        Check(Directory.Exists(Path.Combine(AppContext.BaseDirectory, "ThirdPartyNotices", "PDFium")) &&
            Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "ThirdPartyNotices", "PDFium")).Length == 22 &&
            Directory.EnumerateFiles(AppContext.BaseDirectory, "pdfium.dll", SearchOption.AllDirectories).Any(), "pdfium.dll or its licences are not in the output");
    }

    private static void Batch()
    {
        using var temp = new TestDirectory();
        string input = Path.Combine(temp.Root, "Štítky"), twin = Path.Combine(temp.Root, "druhá");
        string[] files = Copies(input, ("stitek", "a-lednice č. 1"), ("heslo", "b-smlouva"), ("poskozeny", "c-vadný"), ("dvacet-stran", "d-návod"));
        string same = Copies(twin, ("stitek_2", "a-lednice č. 1"))[0];
        File.WriteAllText(Path.Combine(input, "poznámka.txt"), "není PDF");
        string before = Hash(input);
        using var session = new Session(temp.Root);
        var view = Open(session);
        Add(view, input, same, files[0], Path.Combine(input, "poznámka.txt"));
        Check(view.Items.Select(i => i.Path).SequenceEqual([.. files, same]) && view.StatusText.Contains("Vynecháno, není PDF: 1 soubor"), "added files: " + view.StatusText);
        Check(view.Items.Select(i => i.Pages).SequenceEqual([3, 0, 0, 20, 1]) && view.Items[1] is { Failed: true, Error: { } password } &&
            password.Contains("chráněné heslem") && view.Items[2].Failed, "page counts and early errors");
        var list = Named<ListView>(view, "ScribeFiles");
        Check(list.Items[1].ToolTipText.Contains(view.Items[1].Error!) && list.Items[3].SubItems.Cast<ListViewItem.ListViewSubItem>().Select(s => s.Text).SequenceEqual(["d-návod.pdf", "20", "Čeká", ""]), "row text");
        var shown = Named<Label>(view, "ScribeOutput");
        Check(shown.Text == Path.Combine(input, "Scribe_<datum a čas>") && view.Tip(shown) == shown.Text, "planned output");

        Convert(view);
        string output = view.LastFolder!;
        Check(Path.GetDirectoryName(output) == input && Named<Label>(view, "ScribeOutput").Text == output, "output folder next to the first PDF");
        string[] expected = ["a-lednice č. 1.jpg", "a-lednice č. 1_2.jpg", "a-lednice č. 1_3.jpg", "a-lednice č. 1 (2).jpg", "d-návod.jpg", .. Enumerable.Range(2, 19).Select(n => $"d-návod_{n}.jpg"), ScribeWorkspace.LogName];
        Check(Directory.GetFiles(output).Select(Path.GetFileName).Order(StringComparer.Ordinal).SequenceEqual(expected.Order(StringComparer.Ordinal)), "output names: " + string.Join(", ", Directory.GetFiles(output).Select(Path.GetFileName)));
        using (var image = Image.FromFile(Path.Combine(output, "a-lednice č. 1.jpg"))) Check(image.Width > 100 && image.RawFormat.Equals(ImageFormat.Jpeg), "image");
        Check(view.Items.Select(i => i.StateText).SequenceEqual(["✓ Hotovo", "! Chyba", "! Chyba", "✓ Hotovo", "✓ Hotovo"]) && view.Items[3].Details == "20 obrázků", "states");
        var rest = Stopwatch.StartNew();
        Pump(() => !All(All(session.Form).OfType<HubStatusBar>().Single()).Any(c => c.Text.Contains("Probíhá") || c.Text == "Pracuji"), "the status bar still reports a running task");
        Check(rest.ElapsedMilliseconds < 1000, $"the status bar changed after {rest.ElapsedMilliseconds} ms");
        Check(view.StatusText == "Hotovo: převedeno 3 z 5 souborů, 24 obrázků · 2 chyby", view.StatusText);
        string log = File.ReadAllText(Path.Combine(output, ScribeWorkspace.LogName));
        Check(log.Contains("Profil: Energetické štítky · JPEG · 200 DPI · kvalita 90") && log.Contains("chráněné heslem") && log.Contains("d-návod_20.jpg") && log.Contains(view.StatusText), "log: " + log);
        Check(Hash(input) == before, "a source changed");
        // The window ends a moment before the service writes the final state.
        Pump(() => session.Composition.Tasks.Snapshot.Single(t => t.ModuleId == ScribeModule.Id).State != WorkState.Running, "task still runs");
        Check(session.Composition.Tasks.Snapshot.Single(t => t.ModuleId == ScribeModule.Id) is { State: WorkState.Failed, Progress: 1 }, "task state");

        // The second batch goes to the remembered folder and the first output stays.
        string kept = Hash(output), chosen = Path.Combine(temp.Root, "výstup");
        Directory.CreateDirectory(chosen);
        view.SetOutput(chosen);
        Convert(view);
        Check(Path.GetDirectoryName(view.LastFolder) == chosen && Hash(output) == kept, "second batch");
        string? opened = null;
        view.OpenFolder = folder => { opened = folder; return null; };
        Named<FluentButton>(view, "ScribeOpen").PerformClick();
        Pump(() => opened is not null, "output was not opened");
        Check(opened == view.LastFolder && new ScribeServices(session.Data).ReadSettings().OutputDirectory == chosen, "open and remember");

        // A missing output folder is explained; nothing is created.
        Directory.Delete(chosen, true);
        Named<FluentButton>(view, "ScribeConvert").PerformClick();
        Pump(() => !view.IsRunning, "the refused batch did not end");
        Check(view.StatusText.Contains("neexistuje") && !Directory.Exists(chosen) && view.Items.All(i => i.State is null) && Directory.Exists(output), "missing output: " + view.StatusText);
    }

    private static void InspectionErrors()
    {
        using var temp = new TestDirectory();
        string[] files = Copies(Path.Combine(temp.Root, "vstup"), ("stitek", "a"), ("stitek_2", "b"), ("heslo", "c"), ("dvacet-stran", "d"));
        using var session = new Session(temp.Root);
        var view = Open(session);
        var count = view.CountPages;
        view.CountPages = path => Path.GetFileName(path) == "a.pdf" ? throw new OutOfMemoryException("zkušební chyba") : count(path);
        Add(view, files);
        Check(view.Items.Select(i => i.Pages).SequenceEqual([0, 1, 0, 20]) && view.Items[0] is { Failed: true, Error: { } unexpected } &&
            unexpected.Contains("zkušební chyba") && view.Items[2].Failed && !view.Items[3].Failed, "an unexpected error ended the inspection");

        string password = view.Items[2].Error!, missing = Path.Combine(temp.Root, "není");
        view.SetOutput(missing);
        Named<FluentButton>(view, "ScribeConvert").PerformClick();
        Pump(() => !view.IsRunning && view.Items.All(i => i.Inspected), "the refused batch did not end");
        Check(view.StatusText.Contains("neexistuje") && !Directory.Exists(missing), "refusal: " + view.StatusText);
        Check(view.Items[0].Failed && view.Items[2] is { State: null, StateText: "! Chyba" } && view.Items[2].Error == password &&
            view.Items[1].StateText == "Čeká" && Named<ListView>(view, "ScribeFiles").Items[2].SubItems[3].Text == password, "the error disappeared");
    }

    private static void CancelBatch()
    {
        using var temp = new TestDirectory();
        string input = Path.Combine(temp.Root, "vstup");
        string[] files = Copies(input, [.. Enumerable.Range(1, 6).Select(i => ("dvacet-stran", "soubor" + i))]);
        using var session = new Session(temp.Root);
        var view = Open(session);
        Add(view, files);
        Named<FluentButton>(view, "ScribeConvert").PerformClick();
        Pump(() => view.Items[0].Done > 0, "no page was finished");
        Check(!Named<FluentButton>(view, "ScribeAdd").Enabled && !Named<FluentTextBox>(view, "ScribeDpi").Enabled, "inputs stay editable");
        // The longest gap between two turns of the message loop while the batch works.
        var turn = Stopwatch.StartNew(); long longest = 0; var watch = Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < 400 && view.IsRunning) { Application.DoEvents(); longest = Math.Max(longest, turn.ElapsedMilliseconds); turn.Restart(); Thread.Sleep(5); }
        Check(view.IsRunning, "the batch ended before it could be canceled");
        Named<FluentButton>(view, "ScribeCancel").PerformClick();
        Pump(() => !view.IsRunning, "cancel did not end the batch");
        Check(longest < 500, $"the window did not respond for {longest} ms");
        string[] images = Directory.GetFiles(view.LastFolder!, "*.jpg");
        Check(Directory.GetFiles(view.LastFolder!, "*.tmp").Length == 0 && images.Length > 0 && images.Length == view.Items.Sum(i => i.Done) && images.Length < 120, "images after cancel");
        foreach (string file in images) using (Image.FromFile(file)) { }
        Check(view.StatusText.StartsWith("Zrušeno: ") && view.Items[^1].StateText == "Zrušeno" &&
            view.Items[0].Done > 0, "canceled state: " + view.StatusText);
        Pump(() => session.Composition.Tasks.Snapshot.Single(t => t.ModuleId == ScribeModule.Id).State == WorkState.Canceled, "task state after cancel");
    }

    private static void CloseWhileRunning()
    {
        using var temp = new TestDirectory();
        string[] files = Copies(Path.Combine(temp.Root, "vstup"), [.. Enumerable.Range(1, 8).Select(i => ("dvacet-stran", "soubor" + i))]);
        string output;
        using (var session = new Session(temp.Root))
        {
            var view = Open(session);
            Add(view, files);
            Named<FluentButton>(view, "ScribeConvert").PerformClick();
            Pump(() => view.Items[0].Done > 0, "no page was finished");
            output = view.LastFolder!;
            Check(session.Composition.RestoreEditors!.TryFreeze(["Shell"]) is null &&
                session.Composition.RestoreEditors.Refusal!.Contains("Scribe právě převádí PDF"), "a restore may freeze a running batch");

            var plan = session.Form.ShutdownPlan!;
            var choice = ShutdownWorkChoice.KeepWorking;
            int asked = 0;
            session.Form.ShutdownPlan = new ShellShutdownPlan
            {
                CheckBlockers = plan.CheckBlockers, FlushAutoSavedAsync = plan.FlushAutoSavedAsync, InspectDirtyEditors = plan.InspectDirtyEditors,
                SaveDirtyEditorsAsync = plan.SaveDirtyEditorsAsync, DiscardDirtyEditors = plan.DiscardDirtyEditors,
                ChooseWorkAction = _ => { asked++; return choice; }, ChooseDraftAction = plan.ChooseDraftAction, NotifyRefusal = _ => { }
            };
            session.Form.Close();
            Application.DoEvents();
            Check(asked == 1 && !session.Form.IsDisposed && view.IsRunning, "Keep working ended the batch");
            choice = ShutdownWorkChoice.CancelAndExit;
            session.Form.Close();
            Pump(() => session.Form.IsDisposed, "the application did not close");
        }
        string[] images = Directory.GetFiles(output, "*.jpg");
        Check(Directory.GetFiles(output, "*.tmp").Length == 0 && images.Length is > 0 and < 160 && File.Exists(Path.Combine(output, ScribeWorkspace.LogName)), "output after closing");
        foreach (string file in images) using (Image.FromFile(file)) { }

        // The tab can be closed at rest and opened again with a fresh window.
        using var next = new Session(temp.Root);
        var first = Open(next);
        using (var frozen = next.Composition.RestoreEditors!.TryFreeze(["Shell"])) Check(frozen is not null && !first.Enabled, "freeze at rest");
        Check(first.Enabled, "release after freeze");
    }

    private static void ProfilesInWindow()
    {
        using var temp = new TestDirectory();
        using (var session = new Session(temp.Root))
        {
            var view = Open(session);
            var dpi = Named<FluentTextBox>(view, "ScribeDpi");
            var quality = Named<FluentTextBox>(view, "ScribeQuality");
            var profile = Named<FluentComboBox>(view, "ScribeProfile");
            var change = Named<FluentButton>(view, "ScribeSaveChanges");
            Check(profile.Text == "Energetické štítky" && dpi.Text == "200" && quality.Text == "90" && !change.Visible, "built-in profile");
            Add(view, Fixture("stitek"));
            foreach (string bad in new[] { "35", "1201", "", "abc" })
            {
                dpi.Text = bad;
                Check(dpi.InvalidInput && !Named<FluentButton>(view, "ScribeConvert").Enabled && !Named<FluentButton>(view, "ScribeSaveAs").Enabled, "DPI accepted: " + bad);
            }
            dpi.Text = "96"; quality.Text = "70";
            Check(Named<FluentButton>(view, "ScribeConvert").Enabled && !change.Visible, "the built-in profile offers saving changes");
            Check(view.SaveProfile("energetické štítky", new(96, 70)) is not null && view.SaveProfile("  ", new(96, 70)) is not null && profile.Items.Count == 1, "bad name");
            Check(view.SaveProfile("Náhledy", new(96, 70)) is null && profile.Text == "Náhledy" && !change.Visible, "save as");
            Check(view.SaveProfile("náhledy", new(96, 70)) is { } duplicate && duplicate.Contains("existuje"), "duplicate name");
            quality.Text = "75";
            Check(change.Visible, "changed own profile");
            change.PerformClick();
            Check(!change.Visible && view.StatusText == "Profil uložen.", "saved changes");
            // Settings rename the profile and then remove it.
            var library = session.Composition.Scribe.Library;
            library.Rename(library.Inspect().Profiles.Single().Id, "Malé náhledy");
            session.Form.ShowHome(); Application.DoEvents(); session.Form.OpenModule(ScribeModule.Id); Application.DoEvents();
            Check(profile.Text == "Malé náhledy" && quality.Text == "75", "renamed in Settings");
        }
        using (var session = new Session(temp.Root))
        {
            var view = Open(session);
            var profile = Named<FluentComboBox>(view, "ScribeProfile");
            Check(profile.Text == "Malé náhledy" && Named<FluentTextBox>(view, "ScribeDpi").Text == "96" && Named<FluentTextBox>(view, "ScribeQuality").Text == "75", "own profile after restart");
            session.Composition.Scribe.Library.Remove(session.Composition.Scribe.Library.Inspect().Profiles.Single().Id);
            session.Form.ShowHome(); Application.DoEvents(); session.Form.OpenModule(ScribeModule.Id); Application.DoEvents();
            Check(profile.Text == "Energetické štítky" && Named<FluentTextBox>(view, "ScribeDpi").Text == "200", "removed in Settings");
        }
    }

    [DllImport("user32.dll")] private static extern bool PrintWindow(nint window, nint context, uint flags);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(nint window, int index);

    private static void Shot(Form form, string? folder, string name)
    {
        if (folder is null) return;
        Directory.CreateDirectory(folder);
        form.PerformLayout(); form.Refresh(); Application.DoEvents();
        using var bitmap = new Bitmap(form.Width, form.Height);
        using (var g = Graphics.FromImage(bitmap))
        {
            nint context = g.GetHdc();
            try { Check(PrintWindow(form.Handle, context, 2), "PrintWindow"); } finally { g.ReleaseHdc(context); }
        }
        bitmap.Save(Path.Combine(folder, name + ".png"), ImageFormat.Png);
    }

    private static void Layout(string? screenshots)
    {
        using var temp = new TestDirectory();
        string[] files = Copies(Path.Combine(temp.Root, "Štítky"), ("stitek", "lednice-EL-2041"), ("stitek_2", "mycka-DW-88"), ("dvacet-stran", "pracka-WM-700"),
            ("heslo", "smlouva-heslo"), ("stitek", "trouba-OV-12"), ("stitek_2", "televize-QX-55"));
        using var session = new Session(temp.Root);
        var form = session.Form;
        foreach (var theme in new[] { HubTheme.Dark, HubTheme.Light })
        {
            form.SetTheme(theme);
            Application.DoEvents();
            Shot(form, screenshots, $"scribe-home-{theme}".ToLowerInvariant());
        }
        var view = Open(session);
        void Both(string state)
        {
            foreach (var theme in new[] { HubTheme.Dark, HubTheme.Light })
                foreach (var size in new[] { new Size(1280, 860), new Size(840, 600) })
                {
                    form.SetTheme(theme); form.Size = size; form.PerformLayout(); Application.DoEvents();
                    Inside(view, state + " " + size);
                    Shot(form, screenshots, $"scribe-{state}-{theme}-{size.Width}".ToLowerInvariant());
                }
        }
        Both("empty");
        Add(view, files);
        Both("waiting");
        // The running state in both themes: each takes its own batch at a high resolution.
        form.Size = new(1280, 860);
        Named<FluentTextBox>(view, "ScribeDpi").Text = "600";
        foreach (var theme in new[] { HubTheme.Dark, HubTheme.Light })
        {
            form.SetTheme(theme);
            Named<FluentButton>(view, "ScribeConvert").PerformClick();
            Pump(() => view.Items[2].Done > 2, "the third file did not start");
            Shot(form, screenshots, $"scribe-running-{theme}".ToLowerInvariant());
            Named<FluentButton>(view, "ScribeCancel").PerformClick();
            Pump(() => !view.IsRunning, "cancel");
        }
        Named<FluentTextBox>(view, "ScribeDpi").Text = "200";
        Convert(view);
        Both("done");
        // A batch in the small window scrolls the list; the rows have to come back when the window grows.
        form.Size = new(840, 600); Application.DoEvents();
        Named<FluentTextBox>(view, "ScribeDpi").Text = "36";
        Convert(view);
        Inside(view, "a scrolled list");
        foreach (var size in new[] { new Size(1280, 860), new Size(840, 600), new Size(1000, 700), new Size(1280, 860) })
        {
            form.Size = size; Application.DoEvents();
            Inside(view, "after scrolling " + size);
        }
        Shot(form, screenshots, "scribe-enlarged-light");
        Named<FluentTextBox>(view, "ScribeDpi").Text = "20";
        form.Size = new(1280, 860);
        Shot(form, screenshots, "scribe-invalid-light");
    }

    private static string[] Mixed(string root) => Copies(Path.Combine(root, "Štítky"), ("stitek", "lednice-EL-2041"), ("stitek_2", "mycka-DW-88"),
        ("heslo", "smlouva-heslo"), ("dvacet-stran", "pracka-WM-700"), ("stitek", "trouba-OV-12"), ("stitek_2", "televize-QX-55"));

    private static void ScaledLayout(string? screenshots)
    {
        using var scale = new RadimNexusTests.ScaledSystem(1.5f);
        using var temp = new TestDirectory();
        using var session = new Session(temp.Root, new(1920, 1290));
        var form = session.Form;
        var view = Open(session);
        Check(view.DeviceDpi == 144, "scale of the window");
        void Both(string state)
        {
            foreach (var theme in new[] { HubTheme.Dark, HubTheme.Light })
                foreach (var size in new[] { new Size(1920, 1290), new Size(1260, 900) })
                {
                    form.SetTheme(theme); form.Size = size; form.PerformLayout(); Application.DoEvents();
                    Inside(view, state + " 150 % " + size);
                    Shot(form, screenshots, $"scribe150-{state}-{theme}-{size.Width}".ToLowerInvariant());
                }
        }
        Both("empty");
        Add(view, Mixed(temp.Root));
        Convert(view);
        Both("done");
        // The smallest window of the Shell is not scaled, so the module has to ask for the space it needs.
        form.Size = new(300, 300); form.PerformLayout(); Application.DoEvents();
        Check(form.Width >= 1200 && form.Width <= 1260, $"the smallest window at 150 %: {form.Size}");
        Inside(view, "the smallest window at 150 %");
        Named<FluentTextBox>(view, "ScribeDpi").Text = "20";
        form.Size = new(1920, 1290); Application.DoEvents();
        Shot(form, screenshots, "scribe150-invalid-light");
    }

    private static void Contrast(string? screenshots)
    {
        using var temp = new TestDirectory();
        try
        {
            ScribeLook.ContrastForTests = true;
            using var session = new Session(temp.Root);
            var view = Open(session);
            Add(view, Mixed(temp.Root));
            Convert(view);
            foreach (var size in new[] { new Size(1280, 860), new Size(840, 600) })
            {
                session.Form.Size = size; session.Form.PerformLayout(); Application.DoEvents();
                Inside(view, "contrast " + size);
                Shot(session.Form, screenshots, $"scribe-kontrast-{size.Width}");
            }
            var list = Named<ListView>(view, "ScribeFiles");
            // The native list is created again with its rows, as when Windows changes the theme.
            typeof(Control).GetMethod("RecreateHandle", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(list, null);
            session.Form.Size = new(1280, 860); Application.DoEvents();
            Inside(view, "a list created again");
            Check(list.BackColor.IsSystemColor && list.ForeColor.IsSystemColor && Named<Label>(view, "ScribeStatus").ForeColor.IsSystemColor &&
                Named<Label>(view, "ScribeOutput").ForeColor.IsSystemColor, "a fixed colour in high contrast");
            Switch(view, ScribeMode.Compose);
            Add(view, Mixed(Path.Combine(temp.Root, "složit")));
            Inside(view, "contrast of the ordered list");
            Shot(session.Form, screenshots, "scribe-kontrast-slozit");
        }
        finally { ScribeLook.ContrastForTests = null; }
    }

    /// <summary>No control of the main area overlaps another one or leaves the area, and no button text is cut.</summary>
    private static void Inside(ScribeWorkspace view, string state)
    {
        var area = Named<PdfTable>(view, "ScribeTable").Parent!;
        Control[] controls = [.. area.Controls.Cast<Control>().Where(c => c.Visible && c.Width > 0)];
        // The settings follow each other as they were added.
        var side = Named<Label>(view, "ScribeNames").Parent!;
        Control[] fields = [.. side.Controls.Cast<Control>().Where(c => c.Visible)];
        Check(fields.Zip(fields.Skip(1)).All(pair => pair.First.Bottom <= pair.Second.Top) &&
            fields.TakeWhile(c => c.Name != "ScribeProfile").Count() == 2 && fields.Where(c => c is FluentTextBox or FluentComboBox).All(c => fields[Array.IndexOf(fields, c) - 1] is Label || c.Name == "ScribeRange"), "order of the settings at " + state);
        var list = Named<ListView>(view, "ScribeFiles");
        int rows = list.Items.Count * (list.Items.Count > 0 ? list.GetItemRect(0).Height : 0);
        Check(list.Columns.Cast<ColumnHeader>().Sum(c => c.Width) <= list.ClientSize.Width && (GetWindowLong(list.Handle, -16) & 0x100000) == 0, "horizontal scroll bar at " + state);
        int first = list.Items.Count > 0 ? list.GetItemRect(0).Y : 0;
        Check(first <= 0 && (first == 0 || rows > list.Height), $"the rows start at {first} at " + state);
        Check(rows <= list.Height || rows > 0 && list.Height % list.GetItemRect(0).Height == 0, "a cut row at " + state);
        Check(rows <= list.Height || view.FindForm()!.Height < 860 * view.DeviceDpi / 96, "a needless scroll bar at " + state);
        // The buttons of the list and the main action.
        foreach (var name in new[] { "ScribeHeader", "ScribePanel" })
        {
            var holder = All(view).Single(c => c.Name == name);
            Control[] parts = [.. holder.Controls.Cast<Control>().Where(c => c.Visible)];
            foreach (var part in parts)
            {
                Check(holder.ClientRectangle.Contains(part.Bounds) && parts.All(other => other == part || !other.Bounds.IntersectsWith(part.Bounds)), $"{part.Name} at {state}: {part.Bounds} in {holder.ClientSize}");
                if (part is FluentButton) Check(TextRenderer.MeasureText(part.Text, part.Font).Width <= part.Width, $"{part.Name} cut at {state}");
            }
        }
        foreach (var name in new[] { "ScribeChange", "ScribeOpen", "ScribeSaveAs" })
            Check(Named<FluentButton>(view, name) is var button && TextRenderer.MeasureText(button.Text, button.Font).Width <= button.Width, $"{name} cut at {state}");
        foreach (var control in controls)
        {
            Check(area.ClientRectangle.Contains(control.Bounds) || control is Label && control.Text.Length == 0, $"{control.Name} outside at {state}: {control.Bounds} in {area.ClientSize}");
            Check(controls.All(other => other == control || !other.Bounds.IntersectsWith(control.Bounds)), $"{control.Name} overlaps at {state}");
            if (control is FluentButton) Check(TextRenderer.MeasureText(control.Text, control.Font).Width <= control.Width, $"{control.Name} cut at {state}");
        }
    }
}
