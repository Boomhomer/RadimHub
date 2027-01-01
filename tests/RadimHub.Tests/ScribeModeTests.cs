using System.Drawing.Imaging;
using System.Text.Json;
using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Modules.PdfConverter;
using RadimHub.Modules.PdfConverter.Data;
using RadimHub.Modules.PdfConverter.UI;
using RadimHub.PdfProcessing;
using RadimHub.Profiles;
using RadimHub.Restore;
using RadimHub.Shell.UI;

/// <summary>Scribe 0.2.0: the modes, their profiles and the conversion of data saved by 0.1.0.</summary>
internal static partial class ScribeTests
{
    private static void RegisterModes(Action<string, Action> run, string? screenshots)
    {
        run("Scribe modes: profiles and settings of 0.1.0 stay and get the new values", OldData);
        run("Scribe modes: a backup of 0.1.0 is restored, a newer one is refused", OldBackup);
        run("Scribe modes: profile values are validated, the default profile counts only in its mode", ModeProfiles);
        void Window(string name, Action test) => run("Scribe modes: " + name, () => { using var ui = new RadimNexusTests.UiContext(); test(); });
        Window("each mode keeps its files and profile, the last one is remembered", SwitchModes);
        Window("images as PNG from a page range", RangeInWindow);
        Window("files are joined in the chosen order to one PDF", ComposeOne);
        Window("a bad file stops the common PDF until it is removed", ComposeFailure);
        Window("each file becomes its own PDF", ComposeEach);
        Window("stored images are taken out of PDF files", Extract);
        Window("layout of every mode in both themes and sizes", () => ModeLayout(screenshots));
        Window("layout of every mode at 150 % scale", () => ModeScaledLayout(screenshots));
    }

    /// <summary>The profile as version 0.1.0 wrote it.</summary>
    public sealed record OldProfile(int Dpi, int Quality);
    private static ProfileFamily<OldProfile> OldFamily => new(ScribeServices.ComponentId, "convert", 1, _ => { });

    private static void OldData()
    {
        using var temp = new TestDirectory();
        var old = new ProfileStore<OldProfile>(temp.Root, OldFamily);
        var own = old.Create("Náhledy", new(96, 70));
        old.SetLastActive(own.Id);
        File.WriteAllText(ScribeServices.SettingsPath(temp.Root), """{ "schemaVersion": 1, "outputDirectory": "D:\\Štítky" }""");

        var services = new ScribeServices(temp.Root);
        Check(services.LastProfile(ScribeMode.PdfToImages) == own.Id && services.LastProfile(ScribeMode.Compose) is null, "last profile");
        var value = services.Profiles.BeginDraft(own.Id).Value;
        Check(value == new ScribeProfile(96, 70) && value is { Mode: ScribeMode.PdfToImages, Format: PdfImageFormat.Jpeg, Pages: "" }, "converted profile " + value);
        Check(services.ReadSettings() is { OutputDirectory: @"D:\Štítky", Mode: ScribeMode.PdfToImages }, "converted settings");

        // The next save writes the new version and nothing is lost.
        services.SaveMode(ScribeMode.Compose);
        services.Profiles.Create("Nabídka", ScribeProfile.BuiltInOf(ScribeMode.Compose) with { Margin = 0 });
        var next = new ScribeServices(temp.Root);
        Check(next.ReadSettings() is { OutputDirectory: @"D:\Štítky", Mode: ScribeMode.Compose } && next.Profiles.Inspect().Profiles.Count == 2 &&
            next.Profiles.BeginDraft(own.Id).Value == value, "after the next save");
    }

    private static void OldBackup()
    {
        using var temp = new TestDirectory();
        var id = Guid.NewGuid();
        // The payload of 0.1.0, written with the old profile type.
        var payload = JsonSerializer.SerializeToElement(new { schemaVersion = 1, profiles = new { profiles = new[] { new { id, name = "Náhledy", value = new { dpi = 96, quality = 70 } } }, defaultId = (Guid?)null, lastActiveId = (Guid?)id }, outputDirectory = temp.Root });
        BackupComponent Component(int version) => new(ScribeServices.ComponentId, version, payload, BackupComponentStatus.Supported);
        var services = new ScribeServices(temp.Root);
        services.Profiles.Create("Místní", new(150, 80));
        services.SaveMode(ScribeMode.Compose);
        TargetPreview Plan(IRestoreTarget target, int version) => target.Plan(Component(version), RestoreMode.Replace, [], new PathRemapper([]));
        var targets = ScribeTransfer.Restore(temp.Root);
        File.WriteAllBytes(services.Profiles.FilePath, Plan(targets[0], 1).Candidate);
        File.WriteAllBytes(ScribeServices.SettingsPath(temp.Root), Plan(targets[1], 1).Candidate);
        var restored = new ScribeServices(temp.Root);
        Check(restored.Profiles.Inspect().Profiles.Single().Name == "Náhledy" && restored.Profiles.BeginDraft(id).Value == new ScribeProfile(96, 70), "restored profile");
        Check(restored.ReadSettings() is { Mode: ScribeMode.Compose } settings && settings.OutputDirectory == temp.Root, "the local mode stays, the folder is restored");
        Check(targets.All(target => Fails(() => Plan(target, ScribeTransfer.PayloadVersion + 1)) is InvalidDataException), "a newer payload was accepted");
    }

    private static void ModeProfiles()
    {
        using var temp = new TestDirectory();
        var services = new ScribeServices(temp.Root);
        var compose = ScribeProfile.BuiltInOf(ScribeMode.Compose);
        foreach (var bad in new[] { ScribeProfile.BuiltIn with { Pages = "3-1" }, ScribeProfile.BuiltIn with { Pages = "a" }, compose with { Margin = 51 }, compose with { Margin = -1 },
            compose with { MinSize = 0 }, compose with { Mode = (ScribeMode)9 }, compose with { PageSize = (PdfPageSize)5 } })
            Check(Fails(() => services.Profiles.Create("Chybný", bad)) is InvalidDataException, "accepted " + bad);
        var values = compose with { OnePdf = false, PageSize = PdfPageSize.ByImage, Margin = 0 };
        var own = services.Profiles.Create("Fotky", values);
        services.Profiles.SetDefault(own.Id);
        Check(new ScribeServices(temp.Root).Profiles.BeginDraft(own.Id).Value == values, "saved values");
        Check(services.LastProfile(ScribeMode.Compose) == own.Id && services.LastProfile(ScribeMode.PdfToImages) is null && services.LastProfile(ScribeMode.ExtractImages) is null, "default in its mode");
        var extract = services.Profiles.Create("Velké", ScribeProfile.BuiltInOf(ScribeMode.ExtractImages) with { MinSize = 500 });
        services.SaveLastProfile(ScribeMode.ExtractImages, extract.Id);
        Check(services.LastProfile(ScribeMode.ExtractImages) == extract.Id && services.Profiles.Inspect().LastActiveId is null, "last profile of a mode");
        Check(services.Library.Inspect().Profiles.Count == 2 && values.Describe().Contains("PDF") && extract.Name == "Velké", "library");
    }

    private static void Switch(ScribeWorkspace view, ScribeMode mode)
    {
        Named<ModuleNavigationItem>(view, "ScribeMode" + mode).PerformClick();
        Application.DoEvents();
        Check(view.Mode == mode, "mode " + mode);
    }

    /// <summary>A PDF, a photo and an image with transparency; the names test the order of Windows Explorer.</summary>
    private static string[] Sources(string folder)
    {
        Directory.CreateDirectory(folder);
        string Photo(string name, int width, int height, ImageFormat format, Color color)
        {
            string path = Path.Combine(folder, name);
            using var image = new Bitmap(width, height, format.Equals(ImageFormat.Png) ? PixelFormat.Format32bppArgb : PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(image)) { if (!format.Equals(ImageFormat.Png)) g.Clear(color); g.FillEllipse(Brushes.SteelBlue, width / 4, height / 4, width / 2, height / 2); }
            image.Save(path, format);
            return path;
        }
        string pdf = Path.Combine(folder, "nabídka.pdf");
        File.Copy(Fixture("stitek"), pdf);
        return [Photo("foto2.jpg", 1200, 800, ImageFormat.Jpeg, Color.Khaki), Photo("foto10.jpg", 800, 1200, ImageFormat.Jpeg, Color.LightGreen), pdf,
            Photo("schéma.png", 600, 400, ImageFormat.Png, Color.Empty)];
    }

    private static string[] Order(ScribeWorkspace view) => [.. view.Items.Select(item => Path.GetFileName(item.Path))];

    private static void SwitchModes()
    {
        using var temp = new TestDirectory();
        string[] files = Sources(Path.Combine(temp.Root, "vstup"));
        using (var session = new Session(temp.Root))
        {
            var view = Open(session);
            var profile = Named<FluentComboBox>(view, "ScribeProfile");
            Check(view.Mode == ScribeMode.PdfToImages && Named<FluentButton>(view, "ScribeConvert").Text == "Převést" && !Named<FluentButton>(view, "ScribeUp").Visible, "first mode");
            Add(view, files);
            Check(view.Items.Count == 1 && view.StatusText.Contains("Vynecháno, není PDF: 3 soubory"), "images in the first mode: " + view.StatusText);
            Named<FluentTextBox>(view, "ScribeDpi").Text = "150";

            Switch(view, ScribeMode.Compose);
            Check(view.Items.Count == 0 && profile.Text == "Dokument A4" && profile.Items.Count == 1 && !Named<FluentTextBox>(view, "ScribeDpi").Visible &&
                Named<FluentTextBox>(view, "ScribeMargin").Visible && Named<FluentButton>(view, "ScribeConvert").Text == "Vytvořit PDF", "compose mode");
            Add(view, files);
            Named<FluentTextBox>(view, "ScribeMargin").Text = "5";
            Check(view.SaveProfile("dokument a4", ScribeProfile.BuiltInOf(ScribeMode.Compose)) is not null && view.SaveProfile("Energetické štítky", ScribeProfile.BuiltInOf(ScribeMode.Compose)) is not null, "a built-in name was accepted");
            Check(view.SaveProfile("Nabídka", ScribeProfile.BuiltInOf(ScribeMode.Compose) with { Margin = 5 }) is null && profile.Text == "Nabídka" && profile.Items.Count == 2, "own profile");
            foreach (string bad in new[] { "51", "-1", "" })
            {
                Named<FluentTextBox>(view, "ScribeMargin").Text = bad;
                Check(!Named<FluentButton>(view, "ScribeConvert").Enabled, "margin accepted: " + bad);
            }
            // A hidden field does not block the batch.
            Named<FluentComboBox>(view, "ScribePageSize").SelectedIndex = 1;
            Check(Named<FluentButton>(view, "ScribeConvert").Enabled && !Named<FluentTextBox>(view, "ScribeMargin").Visible, "hidden margin");
            Named<FluentTextBox>(view, "ScribeName").Text = "a:b";
            Check(!Named<FluentButton>(view, "ScribeConvert").Enabled, "bad name");
            Named<FluentTextBox>(view, "ScribeName").Text = "";

            Switch(view, ScribeMode.ExtractImages);
            Check(view.Items.Count == 0 && profile.Items.Count == 1 && Named<FluentTextBox>(view, "ScribeMinSize").Text == "100", "extract mode");
            Switch(view, ScribeMode.PdfToImages);
            Check(view.Items.Count == 1 && profile.Items.Count == 1 && Named<FluentTextBox>(view, "ScribeDpi").Text == "150" && view.StatusText.Contains("Vynecháno"), "back in the first mode");
            Switch(view, ScribeMode.Compose);
            Check(view.Items.Count == 4 && profile.Text == "Nabídka", "back in compose");
        }
        using (var session = new Session(temp.Root))
        {
            var view = Open(session);
            Check(view.Mode == ScribeMode.Compose && Named<FluentComboBox>(view, "ScribeProfile").Text == "Nabídka" && Named<FluentTextBox>(view, "ScribeMargin").Text == "5", "after restart");
            Switch(view, ScribeMode.PdfToImages);
            Add(view, Copies(Path.Combine(temp.Root, "dlouhé"), ("dvacet-stran", "a"), ("dvacet-stran", "b"), ("dvacet-stran", "c")));
            Named<FluentButton>(view, "ScribeConvert").PerformClick();
            Check(view.IsRunning && !Named<ModuleNavigationItem>(view, "ScribeModeCompose").Enabled, "the mode can change during a batch");
            view.SetMode(ScribeMode.Compose);
            Check(view.Mode == ScribeMode.PdfToImages, "the mode changed during a batch");
            Named<FluentButton>(view, "ScribeCancel").PerformClick();
            Pump(() => !view.IsRunning, "cancel");
            Check(Named<ModuleNavigationItem>(view, "ScribeModeCompose").Enabled, "modes after a batch");
        }
    }

    private static void RangeInWindow()
    {
        using var temp = new TestDirectory();
        string[] files = Copies(Path.Combine(temp.Root, "vstup"), ("dvacet-stran", "návod"), ("stitek_2", "štítek"));
        using var session = new Session(temp.Root);
        var view = Open(session);
        Add(view, files);
        Named<FluentComboBox>(view, "ScribeFormat").SelectedIndex = 1;
        Check(!Named<FluentTextBox>(view, "ScribeQuality").Visible && !Named<FluentTextBox>(view, "ScribeRange").Visible, "PNG has no quality");
        Named<FluentComboBox>(view, "ScribePages").SelectedIndex = 2;
        var range = Named<FluentTextBox>(view, "ScribeRange");
        Check(range.Visible && !Named<FluentButton>(view, "ScribeConvert").Enabled, "an empty range");
        range.Text = "2-1";
        Check(range.InvalidInput && !Named<FluentButton>(view, "ScribeConvert").Enabled, "a wrong range");
        range.Text = "1, 3 - 4";
        Named<FluentTextBox>(view, "ScribeDpi").Text = "50";
        Convert(view);
        Check(Directory.GetFiles(view.LastFolder!, "*.png").Select(Path.GetFileName).Order(StringComparer.Ordinal).SequenceEqual(["návod.png", "návod_3.png", "návod_4.png", "štítek.png"]), "names: " + string.Join(", ", Directory.GetFiles(view.LastFolder!).Select(Path.GetFileName)));
        Check(view.Items[0] is { Pages: 20, Details: "3 obrázky" } && view.StatusText == "Hotovo: převedeno 2 ze 2 souborů, 4 obrázky", view.StatusText + view.Items[0].Details);
        Check(File.ReadAllText(Path.Combine(view.LastFolder!, ScribeWorkspace.LogName)).Contains("PNG · 50 DPI · stránky 1, 3-4"), "log");
        Named<FluentComboBox>(view, "ScribePages").SelectedIndex = 1;
        Convert(view);
        Check(Directory.GetFiles(view.LastFolder!, "*.png").Length == 2, "first pages");
    }

    private static void ComposeOne()
    {
        using var temp = new TestDirectory();
        string input = Path.Combine(temp.Root, "vstup");
        string[] files = Sources(input);
        File.WriteAllText(Path.Combine(input, "poznámka.txt"), "nic");
        string before = Hash(input);
        using var session = new Session(temp.Root);
        var view = Open(session);
        Switch(view, ScribeMode.Compose);
        Add(view, [.. files.Reverse(), Path.Combine(input, "poznámka.txt")]);
        Check(Order(view).SequenceEqual(["foto2.jpg", "foto10.jpg", "nabídka.pdf", "schéma.png"]) && view.StatusText.Contains("není PDF ani obrázek: 1 soubor"), "natural order: " + string.Join(", ", Order(view)) + view.StatusText);
        Check(view.Items.Select(i => i.Pages).SequenceEqual([1, 1, 3, 1]) && view.Items[0].Details == "1200 × 800 px" && view.Items[3].Details == "600 × 400 px, průhledné na bílé", "details: " + string.Join("|", view.Items.Select(i => i.Details)));
        var list = Named<ListView>(view, "ScribeFiles");
        FluentButton up = Named<FluentButton>(view, "ScribeUp"), down = Named<FluentButton>(view, "ScribeDown");
        Check(!up.Enabled && !down.Enabled && list.Items[1].Text == "2. foto10.jpg", "nothing selected");
        list.Items[2].Selected = true; Application.DoEvents();
        up.PerformClick(); up.PerformClick();
        Check(Order(view)[0] == "nabídka.pdf" && list.SelectedIndices.Cast<int>().SequenceEqual([0]) && !up.Enabled && down.Enabled && list.Items[0].Text == "1. nabídka.pdf", "moved to the top");
        list.Items[1].Selected = true; Application.DoEvents();
        down.PerformClick(); down.PerformClick(); down.PerformClick();
        Check(Order(view).SequenceEqual(["foto10.jpg", "schéma.png", "nabídka.pdf", "foto2.jpg"]) && !down.Enabled, "two rows at the end: " + string.Join(", ", Order(view)));
        view.MoveTo([view.Items[3]], 0);
        view.MoveTo([view.Items[0]], 0);
        view.MoveTo([view.Items[1], view.Items[2]], 4);
        Check(Order(view).SequenceEqual(["foto2.jpg", "nabídka.pdf", "foto10.jpg", "schéma.png"]), "dragged rows: " + string.Join(", ", Order(view)));
        var table = Named<PdfTable>(view, "ScribeTable");
        var row = list.GetItemRect(1);
        Check(table.InsertionAt(list.PointToScreen(new(20, row.Top + 4))) == 1 && table.InsertionAt(list.PointToScreen(new(20, row.Bottom - 4))) == 2 && table.InsertionAt(list.PointToScreen(new(20, 5000))) == 4, "place of a drop");

        Check(Named<Label>(view, "ScribeOutput").Text == Path.Combine(input, "Scribe_<datum a čas>", "foto2.pdf"), "planned file");
        Named<FluentTextBox>(view, "ScribeName").Text = "Nabídka pračky";
        Convert(view);
        string pdf = Path.Combine(view.LastFolder!, "Nabídka pračky.pdf");
        Check(Directory.GetFiles(view.LastFolder!).Select(Path.GetFileName).Order().SequenceEqual(new[] { "Nabídka pračky.pdf", ScribeWorkspace.LogName }.Order()) && Named<Label>(view, "ScribeOutput").Text == pdf, "output");
        Check(view.StatusText == "Hotovo: PDF ze 4 souborů, 6 stránek" && view.Items.All(i => i.StateText == "✓ Hotovo"), view.StatusText);
        string pages = Path.Combine(temp.Root, "stránky");
        Directory.CreateDirectory(pages);
        var images = Finish(PdfBatch.RunAsync([pdf], pages, new() { Dpi = 36 })).Files[0].Outputs.Select(path => { using var image = Image.FromFile(path); return image.Size; }).ToArray();
        // A4 pages follow the images: the first is wide, the fifth is high.
        Check(images.Length == 6 && images[0].Width > images[0].Height && images[4].Height > images[4].Width && images[5].Width > images[5].Height, "order of the pages");
        string log = File.ReadAllText(Path.Combine(view.LastFolder!, ScribeWorkspace.LogName));
        Check(log.Contains("Dokument A4 · jedno PDF") && log.Contains(pdf) && log.IndexOf("foto2.jpg", StringComparison.Ordinal) < log.IndexOf("foto10.jpg", StringComparison.Ordinal), "log: " + log);
        Check(new DirectoryInfo(input).EnumerateFiles().Count() == 5 && Hash(input) == before, "a source changed");
    }

    private static void ComposeFailure()
    {
        using var temp = new TestDirectory();
        string input = Path.Combine(temp.Root, "vstup");
        string[] files = [.. Sources(input), .. Copies(input, ("heslo", "smlouva"))];
        using var session = new Session(temp.Root);
        var view = Open(session);
        Switch(view, ScribeMode.Compose);
        Add(view, files);
        Convert(view);
        Check(view.StatusText.StartsWith("PDF nevzniklo: 1 chyba") && view.LastFolder is null && Directory.GetDirectories(input).Length == 0 && !Named<FluentButton>(view, "ScribeOpen").Enabled, "a PDF without one file: " + view.StatusText);
        var bad = view.Items.Single(i => i.Failed);
        Check(bad.Error!.Contains("heslem") && view.Items.Where(i => i != bad).All(i => i.StateText == "Nepoužito"), "states");
        var list = Named<ListView>(view, "ScribeFiles");
        list.Items[view.Items.ToList().IndexOf(bad)].Selected = true;
        typeof(Control).GetMethod("OnKeyDown", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(list, [new KeyEventArgs(Keys.Delete)]);
        Check(view.Items.Count == 4, "removed");
        Convert(view);
        Check(view.StatusText.StartsWith("Hotovo: PDF ze 4 souborů") && File.Exists(Path.Combine(view.LastFolder!, "foto2.pdf")), "after removing the bad file: " + view.StatusText);
    }

    private static void ComposeEach()
    {
        using var temp = new TestDirectory();
        string input = Path.Combine(temp.Root, "vstup");
        string[] files = Sources(input);
        using var session = new Session(temp.Root);
        var view = Open(session);
        Switch(view, ScribeMode.Compose);
        Add(view, files);
        Named<FluentComboBox>(view, "ScribeResult").SelectedIndex = 1;
        Named<FluentComboBox>(view, "ScribePageSize").SelectedIndex = 1;
        Check(!Named<FluentTextBox>(view, "ScribeName").Visible && Named<Label>(view, "ScribeOutput").Text == Path.Combine(input, "Scribe_<datum a čas>"), "no common name");
        Convert(view);
        Check(view.StatusText == "Hotovo: vytvořeno 4 ze 4 PDF" && Directory.GetFiles(view.LastFolder!, "*.pdf").Length == 4 &&
            File.ReadAllBytes(Path.Combine(view.LastFolder!, "nabídka.pdf")).SequenceEqual(File.ReadAllBytes(files[2])), view.StatusText);
        Check(view.Items.Single(i => i.Path == files[2]).Details == "zkopírováno beze změny", "details of a copy");
    }

    private static void Extract()
    {
        using var temp = new TestDirectory();
        string[] files = Copies(Path.Combine(temp.Root, "vstup"), ("obrazky", "katalog"), ("heslo", "smlouva"), ("dvacet-stran", "návod"));
        using var session = new Session(temp.Root);
        var view = Open(session);
        Switch(view, ScribeMode.ExtractImages);
        Add(view, files);
        Convert(view);
        int count = Directory.GetFiles(view.LastFolder!, "katalog_*").Length;
        Check(count > 1 && view.Items[0].Images == count && view.Items[0].Details.Contains("menších než 100 px vynecháno"), "extracted " + count + " " + view.Items[0].Details);
        Check(view.Items[1].Failed && view.Items[2].Details == "žádné obrázky" && view.StatusText.StartsWith("Hotovo: ") && view.StatusText.EndsWith("ze 3 souborů · 1 chyba"), view.StatusText + view.Items[2].Details);
        Named<FluentTextBox>(view, "ScribeMinSize").Text = "1";
        Convert(view);
        Check(Directory.GetFiles(view.LastFolder!, "katalog_*").Length > count, "small images");
    }

    /// <summary>The empty and the finished state of the new modes; the first mode has its own layout tests.</summary>
    private static void EveryMode(Session session, string root, string prefix, Size large, Size small, string? screenshots)
    {
        var form = session.Form;
        var view = Open(session);
        void Both(string state)
        {
            foreach (var theme in new[] { HubTheme.Dark, HubTheme.Light })
                foreach (var size in new[] { large, small })
                {
                    form.SetTheme(theme); form.Size = size; form.PerformLayout(); Application.DoEvents();
                    Inside(view, state + " " + size);
                    Shot(form, screenshots, $"{prefix}-{state}-{theme}-{size.Width}".ToLowerInvariant());
                }
        }
        string[] files = [.. Sources(Path.Combine(root, "Nabídka")), .. Copies(Path.Combine(root, "Nabídka"), ("formular", "záruční-list"))];
        Switch(view, ScribeMode.Compose);
        Both("slozit-prazdne");
        Add(view, files);
        Named<ListView>(view, "ScribeFiles").Items[2].Selected = true;
        Both("slozit");
        Convert(view);
        Both("slozit-hotovo");
        Add(view, Copies(Path.Combine(root, "Smlouvy"), ("heslo", "smlouva")));
        Convert(view);
        Both("slozit-chyba");
        Switch(view, ScribeMode.ExtractImages);
        Add(view, Copies(Path.Combine(root, "Katalogy"), ("obrazky", "katalog-2026"), ("dvacet-stran", "návod")));
        Convert(view);
        Both("vytahnout-hotovo");
        Switch(view, ScribeMode.PdfToImages);
        Add(view, Copies(Path.Combine(root, "Štítky"), ("stitek", "lednice"), ("dvacet-stran", "pračka")));
        Named<FluentComboBox>(view, "ScribeFormat").SelectedIndex = 1;
        Named<FluentComboBox>(view, "ScribePages").SelectedIndex = 2;
        Named<FluentTextBox>(view, "ScribeRange").Text = "1-3";
        Both("obrazky-rozsah");
    }

    private static void ModeLayout(string? screenshots)
    {
        using var temp = new TestDirectory();
        using var session = new Session(temp.Root);
        EveryMode(session, temp.Root, "scribe", new(1280, 860), new(840, 600), screenshots);
    }

    private static void ModeScaledLayout(string? screenshots)
    {
        using var scale = new RadimNexusTests.ScaledSystem(1.5f);
        using var temp = new TestDirectory();
        using var session = new Session(temp.Root, new(1920, 1290));
        EveryMode(session, temp.Root, "scribe150", new(1920, 1290), new(1260, 900), screenshots);
    }
}
