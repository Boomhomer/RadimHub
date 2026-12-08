using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using RadimHub.Contracts;
using RadimHub.ImageProcessing;
using RadimHub.Modules.ImageConverter;
using static ImageWorkspaceTests;

/// <summary>
/// IC-D D5: the user interface of the graphic library, the "Insert graphic" step editor and the target file size on the
/// format page; a batch with a graphic started from the workspace. Only isolated temporary data folders are used.
/// </summary>
internal static class IcdPanelTests
{
    internal static void Register(Action<string, Action> run, string? screenshots)
    {
        run("IC-D D5 target size: lossy formats only, units, fields per option, problems, restore and the profile mirror", TargetSize);
        run("IC-D D5 library page: import, preview, rename, category, usage and removal; empty library and refusals", Library);
        run("IC-D D5 graphic step editor: add, per-instance values, modes, offsets, opacity, missing asset, draft and cancel", OverlayEditor);
        run("IC-D D5 workspace: removal blocked by the draft, batch with a graphic and a target size from the user interface", WorkspaceBatch);
        if (screenshots is not null) run("IC-D D5 captures: library, graphic step, target size in Light and Dark, the smallest window", () => Captures(screenshots));
    }

    private static void Check(bool condition, string message = "Assertion failed") { if (!condition) throw new InvalidOperationException(message); }
    private static T Find<T>(Control root, string name) where T : Control => root.Controls.Find(name, true).OfType<T>().Single();
    private static bool Shown(Control root, string name) => Find<Control>(root, name).Visible;
    private static void Click(Control root, string name)
    {
        var button = Find<Button>(root, name);
        Check(button.Enabled && button.Visible, name + " is not available");
        button.PerformClick(); Application.DoEvents();
    }

    private sealed class Fixture : IDisposable
    {
        internal readonly string Root = Directory.CreateTempSubdirectory("RadimHub-ICD-UI-").FullName;
        internal readonly Form Host;
        internal readonly ConverterSettingsPanel Panel = new();
        internal readonly PrismAssetLibrary Assets;
        internal Fixture()
        {
            Assets = new(Path.Combine(Root, "data"));
            Host = new Form { ClientSize = new(460, 900), StartPosition = FormStartPosition.Manual, Location = new(30, 30), ShowInTaskbar = false };
            Host.Controls.Add(Panel);
            Panel.UseAssets(Assets);
            Host.Show(); Application.DoEvents();
        }
        internal void Tab(string text)
        {
            var tabs = Panel.Controls.OfType<RadimHub.Controls.FluentTabControl>().Single();
            tabs.SelectedIndex = tabs.TabPages.Cast<TabPage>().ToList().FindIndex(page => page.Text == text);
            Application.DoEvents();
        }
        internal string File(string name, byte[] content)
        {
            string path = Path.Combine(Root, "originals", name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            System.IO.File.WriteAllBytes(path, content);
            return path;
        }
        public void Dispose()
        {
            Host.Dispose();
            try { Directory.Delete(Root, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private static void Tab(Control root, string text)
    {
        var tabs = root.Controls.Find("ConverterSettings", true).Concat(root is ConverterSettingsPanel ? [root] : []).First()
            .Controls.OfType<RadimHub.Controls.FluentTabControl>().Single();
        tabs.SelectedIndex = tabs.TabPages.Cast<TabPage>().ToList().FindIndex(page => page.Text == text);
        Application.DoEvents();
    }

    private static void Import(PrismAssetPanel library, params string[] paths)
    {
        var task = library.ImportFilesAsync(paths, "Logo");
        Pump(() => task.IsCompleted, 60);
        task.GetAwaiter().GetResult();
    }

    private static void TargetSize()
    {
        using var f = new Fixture();
        var panel = f.Panel;
        f.Tab("Formát a kvalita");
        var format = Find<ComboBox>(panel.Basic, "OutputFormat");
        foreach (var (value, lossless, supported) in new[] { (ImageFileFormat.Png, false, false), (ImageFileFormat.Tiff, false, false), (ImageFileFormat.Gif, false, false),
            (ImageFileFormat.WebP, true, false), (ImageFileFormat.WebP, false, true), (ImageFileFormat.Avif, false, true), (ImageFileFormat.Jpeg, false, true) })
        {
            format.SelectedIndex = (int)value; Find<CheckBox>(panel, "WebPLossless").Checked = lossless; Application.DoEvents();
            Check(Shown(panel, "TargetSizeEnabled") == supported, $"{value} lossless={lossless}: target shown {Shown(panel, "TargetSizeEnabled")}");
        }
        Check(!Shown(panel, "TargetSizeValue") && panel.Settings.TargetSize is null, "fields or target without the option");
        Find<CheckBox>(panel, "TargetSizeEnabled").Checked = true;
        Check(Shown(panel, "TargetSizeValue") && Shown(panel, "TargetSizeUnit") && Shown(panel, "TargetMinQuality") && Shown(panel, "TargetPolicy") &&
            !Shown(panel, "TargetMaxQuality") && !Shown(panel, "TargetMinScale") && Shown(panel, "TargetSizeHelp"), "fields of the enabled target");
        Check(panel.Settings.TargetSize == new ImageTargetSize { MaxBytes = 250_000 }, "default target: " + panel.Settings.TargetSize);

        // Units: the size stays when the unit changes; 1 kB = 1 000 B, 1 MB = 1 000 000 B.
        Find<NumericUpDown>(panel, "TargetSizeValue").Value = 1500;
        Check(panel.Settings.TargetSize!.MaxBytes == 1_500_000, "kB value");
        Find<ComboBox>(panel, "TargetSizeUnit").SelectedIndex = 1;
        Check(Find<NumericUpDown>(panel, "TargetSizeValue").Value == 1.5m && panel.Settings.TargetSize!.MaxBytes == 1_500_000, "unit change changed the size");
        Find<NumericUpDown>(panel, "TargetSizeValue").Value = 2;
        Check(panel.Settings.TargetSize!.MaxBytes == 2_000_000, "MB value");

        Find<CheckBox>(panel, "TargetMaxQualityEnabled").Checked = true; Find<NumericUpDown>(panel, "TargetMaxQuality").Value = 85;
        Find<NumericUpDown>(panel, "TargetMinQuality").Value = 50;
        Find<CheckBox>(panel, "TargetAllowDownscale").Checked = true; Find<NumericUpDown>(panel, "TargetMinScale").Value = 60;
        Find<ComboBox>(panel, "TargetPolicy").SelectedIndex = 1;
        var expected = new ImageTargetSize { MaxBytes = 2_000_000, MinQuality = 50, MaxQuality = 85, AllowDownscale = true, MinScalePercent = 60, Policy = TargetSizePolicy.Fail };
        Check(Shown(panel, "TargetMaxQuality") && Shown(panel, "TargetMinScale") && panel.Settings.TargetSize == expected, "options: " + panel.Settings.TargetSize);

        // A minimum above the start quality is explained and stops Apply through the workspace validation.
        Find<NumericUpDown>(panel, "TargetMinQuality").Value = 90;
        Check(Shown(panel, "TargetSizeProblem") && Find<Label>(panel, "TargetSizeProblem").Text.Contains("Minimální kvalita"), Find<Label>(panel, "TargetSizeProblem").Text);
        Find<NumericUpDown>(panel, "TargetMinQuality").Value = 50;
        Check(!Shown(panel, "TargetSizeProblem"), "problem stays");

        // A lossless format carries no target; the values come back with a lossy format.
        format.SelectedIndex = (int)ImageFileFormat.Png;
        Check(panel.Settings.TargetSize is null && !Shown(panel, "TargetSizeEnabled"), "target kept for PNG");
        format.SelectedIndex = (int)ImageFileFormat.Jpeg;
        Check(panel.Settings.TargetSize == expected, "values lost");

        // Restore shows a stored target in the unit with the exact value; the panel mirrors ConverterRules.Effective.
        foreach (var target in new[] { expected with { MaxBytes = 1234, MaxQuality = null }, expected with { MaxBytes = 300_000 }, expected with { MaxBytes = 1_250_000 } })
        {
            var saved = new ImageBatchSettings { Conversion = new() { Format = ImageFileFormat.Jpeg, Quality = 90 }, TargetSize = target };
            panel.Restore(saved);
            Check(panel.Settings.TargetSize == target, $"restore {target.MaxBytes}: {panel.Settings.TargetSize}");
            Check(ConverterProfile.From(panel.ForStorage(panel.Settings)) == ConverterRules.Effective(saved), "panel and Effective differ");
        }
        Check(Find<ComboBox>(panel, "TargetSizeUnit").SelectedIndex == 1 && Find<NumericUpDown>(panel, "TargetSizeValue").Value == 1.25m, "MB display");
        var png = new ImageBatchSettings { Conversion = new() { Format = ImageFileFormat.Png }, TargetSize = expected };
        panel.Restore(png);
        Check(panel.Settings.TargetSize is null && ConverterProfile.From(panel.ForStorage(panel.Settings)) == ConverterRules.Effective(png), "PNG restore");

        // Cancel of the draft returns the target, also after a unit change.
        panel.Restore(new ImageBatchSettings { Conversion = new() { Format = ImageFileFormat.Jpeg }, TargetSize = expected with { MaxBytes = 300_000 } });
        panel.BeginEdit(null);
        Find<ComboBox>(panel, "TargetSizeUnit").SelectedIndex = 1;
        Find<NumericUpDown>(panel, "TargetSizeValue").Value = 5;
        Find<CheckBox>(panel, "TargetSizeEnabled").Checked = false;
        panel.EndEdit(false);
        Check(panel.Settings.TargetSize == expected with { MaxBytes = 300_000 } && Find<ComboBox>(panel, "TargetSizeUnit").SelectedIndex == 0, "cancel: " + panel.Settings.TargetSize);
    }

    private static void Library()
    {
        using var f = new Fixture();
        var panel = f.Panel;
        var library = panel.Library;
        f.Tab("Úpravy obrazu");
        // An empty library: the step cannot be added and the library page explains why.
        Click(panel, "AddOverlayStep");
        Check(panel.Steps.Count == 2 && library.Visible && library.MessageText.Contains("Knihovna je prázdná"), "empty library: " + library.MessageText);
        Check(!Find<Button>(library, "RemoveAsset").Enabled && Find<Button>(library, "ImportAssets").Enabled, "buttons of an empty library");

        string logo = f.File("logo.png", IcdPrismTests.Png(120, 60, Color.FromArgb(200, 200, 30, 30)));
        string copy = f.File("kopie.png", File.ReadAllBytes(logo));
        string text = f.File("readme.png", "není obrázek"u8.ToArray());
        string label = f.File("štítek.png", IcdPrismTests.Png(40, 40, Color.SeaGreen));
        byte[] original = File.ReadAllBytes(logo);
        Import(library, logo, copy, text);
        Check(library.Assets.Count == 1 && library.MessageText.Contains("Přidáno: 1") && library.MessageText.Contains("stejný obsah): 1") &&
            library.MessageText.Contains("readme.png"), library.MessageText);
        Check(File.ReadAllBytes(logo).AsSpan().SequenceEqual(original), "original changed");
        Check(Find<Label>(library, "AssetDetails").Text.Contains("120 × 60 px") && Find<Label>(library, "AssetDetails").Text.Contains("s průhledností"),
            Find<Label>(library, "AssetDetails").Text);
        Import(library, label);
        Check(library.Assets.Count == 2 && library.Selected?.Name == "štítek", "selection after import: " + library.Selected?.Name);

        // Rename and category; a duplicate name is refused with an explanation.
        Find<TextBox>(library, "AssetName").Text = "Zelený štítek";
        Find<TextBox>(library, "AssetCategory").Text = "Štítek";
        Click(library, "SaveAssetDetails");
        Check(library.Selected is { Name: "Zelený štítek", Category: "Štítek" }, "rename: " + library.MessageText);
        Find<TextBox>(library, "AssetName").Text = "LOGO";
        Click(library, "SaveAssetDetails");
        Check(library.MessageText.StartsWith("Nelze uložit") && library.Selected?.Name == "Zelený štítek", "duplicate: " + library.MessageText);

        // Usage and removal (without profiles or a workspace nothing uses it here); a confirmation can decline.
        Click(library, "AssetUsage");
        Check(library.MessageText.Contains("nikde nepoužívá"), library.MessageText);
        library.ConfirmForTest = _ => false;
        Click(library, "RemoveAsset");
        Check(library.Assets.Count == 2, "removed without confirmation");
        library.ConfirmForTest = _ => true;
        Click(library, "RemoveAsset");
        Check(library.Assets.Count == 1 && library.Assets[0].Name == "logo" && library.MessageText.Contains("odstraněn"), library.MessageText);
    }

    private static void OverlayEditor()
    {
        using var f = new Fixture();
        var panel = f.Panel;
        Import(panel.Library, f.File("logo.png", IcdPrismTests.Png(100, 50, Color.Red)), f.File("vodoznak.png", IcdPrismTests.Png(80, 80, Color.FromArgb(128, 0, 0, 255))));
        var logo = panel.Library.Assets.Single(a => a.Name == "logo");
        var mark = panel.Library.Assets.Single(a => a.Name == "vodoznak");
        f.Tab("Úpravy obrazu");
        var list = Find<ListBox>(panel, "PipelineSteps");

        Click(panel, "AddOverlayStep");
        Check(panel.Steps.Count == 3 && panel.Steps[2] is OverlayOperation { SizeMode: OverlaySizeMode.PercentOfImage, Percent: 20, Anchor: CropAnchor.BottomRight } first
            && (first.AssetId == logo.Id || first.AssetId == mark.Id), "added step: " + panel.Steps[^1]);
        Check(Shown(panel, "OverlayAsset") && Shown(panel, "OverlayPercent") && Shown(panel, "OverlayReference") && !Shown(panel, "OverlayWidth") &&
            Shown(panel, "OverlayAnchor") && Shown(panel, "OverlayOffsetReference") && Shown(panel, "StepEnabled") && !Shown(panel, "ResizeMode") && !Shown(panel, "CropMode"),
            "fields of the graphic step");
        Check(panel.Settings.Pipeline?.Operations.OfType<OverlayOperation>().Count() == 1, "not in the pipeline");

        // Choose the logo, pixels, anchor, offsets in px, opacity and clipping.
        var asset = Find<ComboBox>(panel, "OverlayAsset");
        asset.SelectedIndex = asset.Items.Cast<object>().ToList().FindIndex(item => item.ToString()!.StartsWith("logo"));
        Find<ComboBox>(panel, "OverlaySizeMode").SelectedIndex = (int)OverlaySizeMode.Pixels;
        Check(Shown(panel, "OverlayWidth") && Shown(panel, "OverlayHeight") && !Shown(panel, "OverlayPercent") && !Shown(panel, "OverlayReference"), "pixel fields");
        Find<NumericUpDown>(panel, "OverlayWidth").Value = 120; Find<NumericUpDown>(panel, "OverlayHeight").Value = 0;
        Find<AnchorPicker>(panel, "OverlayAnchor").Value = CropAnchor.TopLeft;
        Find<ComboBox>(panel, "OverlayOffsetUnit").SelectedIndex = 0;
        Check(!Shown(panel, "OverlayOffsetReference"), "offset reference shown for px");
        Find<NumericUpDown>(panel, "OverlayOffsetX").Value = 10; Find<NumericUpDown>(panel, "OverlayOffsetY").Value = -4;
        Find<NumericUpDown>(panel, "OverlayOpacity").Value = 70;
        Find<CheckBox>(panel, "OverlayClip").Checked = true;
        Check(panel.Steps[2] is OverlayOperation { SizeMode: OverlaySizeMode.Pixels, Width: 120, Height: null, Percent: 0, Reference: OverlayReference.ImageWidth,
            Anchor: CropAnchor.TopLeft, OffsetUnit: GeometryUnit.Pixels, OffsetX: 10, OffsetY: -4, OffsetReference: OverlayOffsetReference.MatchingSide,
            Opacity: 70, Overflow: OverlayOverflow.Clip } o && o.AssetId == logo.Id, "written step: " + panel.Steps[2]);
        Check(list.Items[2]!.ToString()!.StartsWith("Grafika „logo“ šířka 120 px, vlevo nahoře, odsazení 10 / -4 px, krytí 70 %, přesah oříznout"),
            "list text: " + list.Items[2]);
        Check(Find<Label>(panel, "OverlayAssetInfo").Text.Contains("100 × 50 px"), Find<Label>(panel, "OverlayAssetInfo").Text);

        // Percent of the image with the measured height; percentages of the asset; the filter only for a changed size.
        Find<ComboBox>(panel, "OverlaySizeMode").SelectedIndex = (int)OverlaySizeMode.PercentOfImage;
        Find<NumericUpDown>(panel, "OverlayPercent").Value = 30;
        Find<ComboBox>(panel, "OverlayReference").SelectedIndex = (int)OverlayReference.LongerSide;
        Find<ComboBox>(panel, "OverlayMeasured").SelectedIndex = (int)OverlayDimension.Height;
        Find<ComboBox>(panel, "OverlayOffsetUnit").SelectedIndex = 1;
        Find<ComboBox>(panel, "OverlayOffsetReference").SelectedIndex = (int)OverlayOffsetReference.ShorterSide;
        Find<NumericUpDown>(panel, "OverlayOffsetX").Value = 2.5m;
        Check(panel.Steps[2] is OverlayOperation { SizeMode: OverlaySizeMode.PercentOfImage, Percent: 30, Width: null, Reference: OverlayReference.LongerSide,
            Measured: OverlayDimension.Height, OffsetUnit: GeometryUnit.Percent, OffsetX: 2.5, OffsetReference: OverlayOffsetReference.ShorterSide }, "percent step: " + panel.Steps[2]);
        Find<ComboBox>(panel, "OverlaySizeMode").SelectedIndex = (int)OverlaySizeMode.Original;
        Check(!Shown(panel, "OverlayFilter") && !Shown(panel, "OverlayPercent") && panel.Steps[2] is OverlayOperation { Percent: 0, Reference: OverlayReference.ImageWidth,
            Measured: OverlayDimension.Width }, "original size: " + panel.Steps[2]);
        Find<ComboBox>(panel, "OverlaySizeMode").SelectedIndex = (int)OverlaySizeMode.PercentOfAsset;
        Check(Shown(panel, "OverlayFilter") && Shown(panel, "OverlayPercent") && !Shown(panel, "OverlayReference"), "asset percent fields");

        // A second graphic is an independent instance; switching back loads the first one's values.
        Click(panel, "AddOverlayStep");
        Check(panel.Steps.Count == 4 && panel.SelectedStepIndex == 3 && Find<ComboBox>(panel, "OverlaySizeMode").SelectedIndex == (int)OverlaySizeMode.PercentOfImage, "second step");
        asset.SelectedIndex = asset.Items.Cast<object>().ToList().FindIndex(item => item.ToString()!.StartsWith("vodoznak"));
        Check(panel.Steps[3] is OverlayOperation { AssetId: var markId } && markId == mark.Id && panel.Steps[2] is OverlayOperation { AssetId: var logoId } && logoId == logo.Id);
        list.SelectedIndex = 2; Application.DoEvents();
        Check(Find<ComboBox>(panel, "OverlaySizeMode").SelectedIndex == (int)OverlaySizeMode.PercentOfAsset && asset.Text.StartsWith("logo"), "first step not loaded");

        // Switched off: the step stays and is marked; a rename in the library renames the list text.
        Find<CheckBox>(panel, "StepEnabled").Checked = false;
        Check(panel.Steps[2] is OverlayOperation { Enabled: false } && list.Items[2]!.ToString()!.EndsWith("· vypnuto"), "disabled: " + list.Items[2]);
        panel.OpenLibrary();
        panel.Library.Reload(logo.Id);
        Find<TextBox>(panel.Library, "AssetName").Text = "Firemní logo";
        Click(panel.Library, "SaveAssetDetails");
        Check(list.Items[2]!.ToString()!.Contains("„Firemní logo“"), "renamed text: " + list.Items[2]);

        // A step whose asset is not in the library keeps the reference and says so; the panel validation still passes.
        var unknown = Guid.NewGuid();
        panel.Restore(new ImageBatchSettings
        {
            Conversion = new() { Format = ImageFileFormat.Png },
            Pipeline = new([new OverlayOperation(Guid.NewGuid(), unknown) { SizeMode = OverlaySizeMode.Original }]),
        });
        f.Tab("Úpravy obrazu");
        Check(asset.Text.StartsWith("Chybí v knihovně") && panel.Steps[0] is OverlayOperation { AssetId: var kept } && kept == unknown &&
            Find<Label>(panel, "OverlayAssetInfo").Text.Contains("není"), "missing asset: " + asset.Text);
        Check(list.Items[0]!.ToString()!.Contains("chybějící podklad"), "missing list text: " + list.Items[0]);

        // Cancel of the draft removes an added graphic step.
        panel.BeginEdit(null);
        Click(panel, "AddOverlayStep");
        Check(panel.Steps.Count == 2, "not added in the draft");
        panel.EndEdit(false);
        Check(panel.Steps.Count == 1, "cancel kept the step");
    }

    private static void WorkspaceBatch()
    {
        using var s = new Session();
        Load(s, new ImageBatchInput(s.Images));
        Find<ComboBox>(s.View, "OutputLocation").SelectedIndex = 0;
        Find<TextBox>(s.View, "OutputDirectory").Text = Path.Combine(s.Root, "output");
        Find<Button>(s.View, "AdvancedSettings").PerformClick(); Application.DoEvents();
        var panel = Find<Panel>(s.View, "AdvancedSettingsPanel");
        var library = Find<PrismAssetPanel>(s.View, "AssetLibrary");
        string logoPath = Path.Combine(s.Root, "logo.png");
        File.WriteAllBytes(logoPath, IcdPrismTests.Png(40, 20, Color.FromArgb(255, 0, 255, 0)));
        Import(library, logoPath);
        var logo = library.Assets.Single();
        Tab(panel, "Úpravy obrazu");
        Click(panel, "AddOverlayStep");
        Find<ComboBox>(panel, "OverlaySizeMode").SelectedIndex = (int)OverlaySizeMode.Original;
        Find<AnchorPicker>(panel, "OverlayAnchor").Value = CropAnchor.TopLeft;
        Find<NumericUpDown>(panel, "OverlayOffsetX").Value = 0; Find<NumericUpDown>(panel, "OverlayOffsetY").Value = 0;
        Find<ComboBox>(s.View, "OutputFormat").SelectedIndex = (int)ImageFileFormat.Jpeg;
        Find<CheckBox>(panel, "TargetSizeEnabled").Checked = true;
        Find<NumericUpDown>(panel, "TargetSizeValue").Value = 100;

        // The unapplied draft already blocks removing its asset.
        library.ConfirmForTest = _ => true;
        Tab(panel, "Grafika");
        Click(library, "RemoveAsset");
        Check(library.Assets.Count == 1 && library.MessageText.Contains("nelze odstranit") && library.MessageText.Contains("neuložené změny"), library.MessageText);

        Click(panel, "ApplySettings");
        Check(!s.View.AdvancedOpen && s.View.Settings.Pipeline?.Operations.OfType<OverlayOperation>().Single().AssetId == logo.Id &&
            s.View.Settings.TargetSize?.MaxBytes == 100_000, "applied settings");
        Find<Button>(s.View, "StartBatch").PerformClick();
        Pump(() => s.View.LastBatchRequest is not null || !s.View.ResolvingAssets, 60);
        Pump(() => !s.View.ResolvingAssets && !s.View.BatchRunning && s.Tasks.IsQuiescent, 120);
        Check(s.View.LastBatchResult is not null && s.View.Outcomes.Count == 2 &&
            s.View.Outcomes.Values.All(r => r.Result.State == BatchItemState.Completed && r.Result.Image!.TargetSize is { Met: true }), "batch: " +
            Find<Label>(s.View, "WorkspaceStatus").Text + " | " +
            string.Join(" | ", s.View.Outcomes.Values.Select(r => r.Result.State + " " + r.Result.Error?.Message)));
        // IC-D7 (P2-02): the batch used the snapshot (the graphic is in the outputs below); once it finished, the decoded data
        // is released and the request and the results keep only the steps.
        Check(s.View.LastBatchRequest!.Settings.Pipeline is { Assets.Count: 0 } released &&
            released.Operations.OfType<OverlayOperation>().Single().AssetId == logo.Id, "the finished batch keeps the decoded assets");
        Check(s.View.Outcomes.Values.All(r => r.Settings.Pipeline is { Assets.Count: 0 }), "results keep the decoded assets");
        foreach (var row in s.View.Outcomes.Values)
        {
            using var image = new Bitmap(row.Result.Image!.OutputPath!);
            var pixel = image.GetPixel(5, 5);
            Check(pixel.G > 200 && pixel.R < 80 && pixel.B < 80, "graphic missing in the output: " + pixel);
        }
        string details = ConverterWorkspaceDetails(s);
        Check(details.Contains("Cílová velikost nejvýše 100 kB: splněna"), details);
        s.SameSources();
    }

    private static string ConverterWorkspaceDetails(Session s)
    {
        var method = typeof(ConverterWorkspace).GetMethod("FullDetails", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        return (string)method.Invoke(s.View, [s.View.Items[0]])!;
    }

    private static void Captures(string directory)
    {
        Directory.CreateDirectory(directory);
        using var s = new Session();
        Load(s, new ImageBatchInput(s.Images));
        var normal = s.Shell.ClientSize;
        Find<Button>(s.View, "AdvancedSettings").PerformClick(); Application.DoEvents();
        var panel = Find<Panel>(s.View, "AdvancedSettingsPanel");
        var library = Find<PrismAssetPanel>(s.View, "AssetLibrary");
        string logo = Path.Combine(s.Root, "Black Friday.png"), mark = Path.Combine(s.Root, "vodoznak.png");
        File.WriteAllBytes(logo, IcdPrismTests.Png(160, 60, Color.FromArgb(255, 20, 20, 20)));
        File.WriteAllBytes(mark, IcdPrismTests.Png(90, 90, Color.FromArgb(110, 0, 90, 200)));
        Import(library, logo, mark);
        var tabs = panel.Controls.Find("ConverterSettings", true).Single().Controls.OfType<RadimHub.Controls.FluentTabControl>().Single();
        Tab(panel, "Úpravy obrazu");
        Click(panel, "AddOverlayStep");
        Find<ComboBox>(s.View, "OutputFormat").SelectedIndex = (int)ImageFileFormat.Jpeg;
        Find<CheckBox>(panel, "TargetSizeEnabled").Checked = true;
        Find<CheckBox>(panel, "TargetAllowDownscale").Checked = true;
        try
        {
            foreach (var theme in new[] { HubTheme.Light, HubTheme.Dark })
            {
                s.Shell.SetTheme(theme);
                string t = theme.ToString().ToLowerInvariant();
                s.Shell.ClientSize = normal; Application.DoEvents();
                tabs.SelectedIndex = 0; Save(s, directory, $"target-size-{t}");
                tabs.SelectedIndex = 1; Save(s, directory, $"step-overlay-{t}");
                Fields(Find<Control>(panel, "PipelineSteps").Parent!);
                var page = (ScrollableControl)Find<Control>(panel, "PipelineSteps").Parent!;
                page.ScrollControlIntoView(Find<Control>(panel, "OverlayHelp")); Application.DoEvents();
                Save(s, directory, $"step-overlay-fields-{t}");
                page.AutoScrollPosition = new(0, 0);
                tabs.SelectedTab = tabs.TabPages.Cast<TabPage>().Single(p => p.Text == "Grafika");
                Save(s, directory, $"library-{t}");
                s.Shell.Size = s.Shell.MinimumSize; Application.DoEvents();
                Check(panel.Dock == DockStyle.Fill && Find<Button>(panel, "ApplySettings").Visible, "smallest window");
                var list = Find<Control>(library, "AssetList");
                Check(list.Width <= panel.Width && list.Visible, "library list does not fit");
                Save(s, directory, $"library-minimum-{t}");
                tabs.SelectedIndex = 1; Save(s, directory, $"step-overlay-minimum-{t}");
            }
        }
        finally { if (s.View.AdvancedOpen) Find<Button>(panel, "CloseAdvancedSettings").PerformClick(); }
        s.Shell.ClientSize = normal; Application.DoEvents();
    }

    /// <summary>Every visible field follows its own caption: late-created combo boxes must not move in the flow.</summary>
    private static void Fields(Control page)
    {
        var visible = page.Controls.Cast<Control>().Where(c => c.Visible).ToList();
        for (int i = 0; i < visible.Count; i++)
            if (visible[i] is ComboBox or NumericUpDown or AnchorPicker or FillColorPicker)
                Check(i > 0 && visible[i - 1] is Label, $"{visible[i].Name} has no caption above it");
        Check(visible.Select(c => c.Top).SequenceEqual(visible.Select(c => c.Top).Order()), "Fields are not in flow order");
    }

    private static void Save(Session s, string directory, string name)
    {
        s.Shell.Refresh(); Application.DoEvents();
        using var image = new Bitmap(s.Shell.ClientSize.Width, s.Shell.ClientSize.Height);
        using (var graphics = Graphics.FromImage(image))
        {
            nint dc = graphics.GetHdc();
            try { Check(PrintWindow(s.Shell.Handle, dc, 3), "Live screenshot failed"); } finally { graphics.ReleaseHdc(dc); }
        }
        image.Save(Path.Combine(directory, name + ".png"), ImageFormat.Png);
    }
    [DllImport("user32.dll")] private static extern bool PrintWindow(nint window, nint dc, uint flags);
}
