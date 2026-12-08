using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;
using RadimHub.Contracts;
using RadimHub.FileNaming;
using RadimHub.ImageProcessing;
using RadimHub.Modules.ImageConverter;
using static ImageWorkspaceTests;

/// <summary>
/// IC-E3: output name templates in Prism (profile, panel, batch order and retry) and the rename without conversion (plan,
/// chains, swaps and cycles through a temporary name, never replacing, changes after the plan, locked files, the dialog
/// and the list following the files). Only isolated temporary folders are used.
/// </summary>
internal static class IceNamingUiTests
{
    internal static void Register(Action<string, Action> run, string? screenshots)
    {
        run("IC-E3 rename plan: names, sequence, case, duplicates, existing targets, missing files and refused rules", RenamePlanStates);
        run("IC-E3 rename execution: chains, swap, three-cycle and case-only without temporary leftovers", RenameChainsAndCycles);
        run("IC-E3 rename safety: change after plan, new target, locked files in a cycle, cancellation", RenameSafety);
        run("IC-E3 profile: optional naming, unchanged default, validation and the panel mirror", ProfileNaming);
        run("IC-E3 Prism batch: template names in the displayed order and a retry keeps number and date", BatchNames);
        run("IC-E3 rename dialog: live plan, stale plan refused, confirmation, results and the list follows", RenameDialog);
        if (screenshots is not null) run("IC-E3 captures: output template and rename dialog in Light and Dark", () => Captures(screenshots));
    }

    private static void Check(bool condition, string message = "Assertion failed") { if (!condition) throw new InvalidOperationException(message); }
    private static T Find<T>(Control root, string name) where T : Control => root.Controls.Find(name, true).OfType<T>().Single();
    private static readonly DateOnly Day = new(2026, 12, 8);

    /// <summary>A temporary folder with files whose content is their original name, removed afterwards.</summary>
    private sealed class Folder : IDisposable
    {
        internal string Root { get; } = Path.Combine(Path.GetTempPath(), "RadimHub-E3-" + Guid.NewGuid().ToString("N"));
        internal Folder(params string[] names) { Directory.CreateDirectory(Root); foreach (string name in names) Add(name); }
        internal string Add(string name) { string path = P(name); File.WriteAllText(path, name); return path; }
        internal string P(string name) => Path.Combine(Root, name);
        internal string Content(string name) => File.ReadAllText(P(name));
        internal string[] Names() => Directory.GetFiles(Root).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToArray()!;
        public void Dispose()
        {
            Check(Path.GetFileName(Root).StartsWith("RadimHub-E3-", StringComparison.Ordinal) &&
                Path.GetFullPath(Root).StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase));
            Directory.Delete(Root, true);
        }
    }

    private static RenameEntry Entry(RenamePlan plan, string folderPath) => plan.Entries.Single(e => e.Source == folderPath);

    private static void RenamePlanStates()
    {
        using var f = new Folder("a.png", "b.png", "c.jpg", "p-b.png");
        string a = f.P("a.png"), b = f.P("b.png"), c = f.P("c.jpg");
        var plan = PrismRenamer.Plan([a, b, c], new() { Prefix = "p-" }, Day);
        Check(Entry(plan, a) is { State: RenameState.Ready } ea && ea.Target == f.P("p-a.png") && ea.Identity is not null, "prefix");
        Check(Entry(plan, b).State == RenameState.Blocked && Entry(plan, b).Message.Contains("existuje"), "existing target replaced");
        Check(Entry(plan, c).Target == f.P("p-c.jpg") && plan.Ready == 2 && plan.Blocked == 1, "extension kept");

        plan = PrismRenamer.Plan([c, a, b], new() { Template = "img-{Counter}-{Date}", CounterStart = 7, CounterDigits = 2 }, Day);
        Check(Entry(plan, c).Target == f.P("img-07-2026-12-08.jpg") && Entry(plan, a).Target == f.P("img-08-2026-12-08.png") &&
            Entry(plan, b).Target == f.P("img-09-2026-12-08.png"), "sequence follows the list");

        plan = PrismRenamer.Plan([a, b], new() { Template = "same" }, Day);
        Check(plan.Entries.All(e => e.State == RenameState.Blocked && e.Message.Contains("Stejný nový název")), "duplicate names");

        plan = PrismRenamer.Plan([a, b], new() { Find = "zzz", Replace = "y" }, Day);
        Check(plan.Entries.All(e => e.State == RenameState.Unchanged) && plan.Ready == 0, "unchanged names");

        plan = PrismRenamer.Plan([a], new() { Case = FileNameCase.Upper }, Day);
        Check(Entry(plan, a) is { State: RenameState.Ready } upper && upper.Target == f.P("A.png") && upper.Message.Contains("velikost"), "case only");

        plan = PrismRenamer.Plan([a, f.P("missing.png")], new() { Suffix = "-x" }, Day);
        Check(Entry(plan, f.P("missing.png")).State == RenameState.Blocked && Entry(plan, a).Target == f.P("a-x.png"), "missing file");

        foreach (var rule in new FileRenameRule[] { new() { Template = "{Name}-{Width}" }, new() { Template = "{Format}" }, new() { Template = "x/{Name}" },
            new() { Prefix = "a:b" }, new() { Template = "{Unknown}" }, new() { Template = "..." } })
        {
            plan = PrismRenamer.Plan([a, b], rule, Day);
            Check(plan.Ready == 0 && plan.Entries.All(e => e.State == RenameState.Blocked && e.Message.Length > 0), "refused rule " + rule.Template + rule.Prefix);
        }
        Check(f.Names().SequenceEqual(["a.png", "b.png", "c.jpg", "p-b.png"]), "planning wrote to the disk");
    }

    private static void RenameChainsAndCycles()
    {
        // Swap: the list order [f-002, f-001] numbers them the other way round.
        using (var f = new Folder("f-001.png", "f-002.png"))
        {
            var plan = PrismRenamer.Plan([f.P("f-002.png"), f.P("f-001.png")], new() { Template = "f-{Counter}" }, Day);
            Check(plan.Ready == 2, "swap plan");
            var results = PrismRenamer.Execute(plan);
            Check(results.All(r => r.State == RenameState.Renamed && r.Actual == r.Target), "swap results");
            Check(f.Content("f-001.png") == "f-002.png" && f.Content("f-002.png") == "f-001.png" && f.Names().Length == 2, "swap content");
        }
        // Three-cycle and a chain into a free name.
        using (var f = new Folder("f-001.png", "f-002.png", "f-003.png", "g-002.png", "g-003.png"))
        {
            var plan = PrismRenamer.Plan([f.P("f-002.png"), f.P("f-003.png"), f.P("f-001.png")], new() { Template = "f-{Counter}" }, Day);
            var results = PrismRenamer.Execute(plan);
            Check(results.All(r => r.State == RenameState.Renamed), "cycle results");
            Check(f.Content("f-001.png") == "f-002.png" && f.Content("f-002.png") == "f-003.png" && f.Content("f-003.png") == "f-001.png", "cycle content");
            plan = PrismRenamer.Plan([f.P("g-002.png"), f.P("g-003.png")], new() { Template = "g-{Counter}" }, Day);
            var chain = PrismRenamer.Execute(plan);
            Check(chain.All(r => r.State == RenameState.Renamed) && f.Content("g-001.png") == "g-002.png" && f.Content("g-002.png") == "g-003.png" &&
                !File.Exists(f.P("g-003.png")), "chain");
            Check(!f.Names().Any(n => n.StartsWith(PrismRenamer.TempPrefix, StringComparison.Ordinal)), "temporary name left");
        }
        using (var f = new Folder("photo.png"))
        {
            var results = PrismRenamer.Execute(PrismRenamer.Plan([f.P("photo.png")], new() { Case = FileNameCase.Upper }, Day));
            Check(results.Single().State == RenameState.Renamed && f.Names().SequenceEqual(["PHOTO.png"]), "case-only rename: " + string.Join(",", f.Names()));
        }
    }

    private static void RenameSafety()
    {
        // A file changed after the plan is not renamed; a target created after the plan is never replaced.
        using (var f = new Folder("a.png", "b.png", "c.png"))
        {
            var plan = PrismRenamer.Plan([f.P("a.png"), f.P("b.png"), f.P("c.png")], new() { Prefix = "n-" }, Day);
            File.AppendAllText(f.P("a.png"), " changed");
            File.WriteAllText(f.P("n-b.png"), "foreign");
            var results = PrismRenamer.Execute(plan);
            Check(results[0].State == RenameState.Skipped && File.Exists(f.P("a.png")) && results[0].Actual is null, "changed source renamed");
            Check(results[1].State == RenameState.Failed && f.Content("n-b.png") == "foreign" && f.Content("b.png") == "b.png", "new target replaced");
            Check(results[2].State == RenameState.Renamed && f.Content("n-c.png") == "c.png", "independent file");
            Check(!PrismRenamer.Plan([f.P("a.png")], new() { Prefix = "n-" }, Day).SameAs(PrismRenamer.Plan([f.P("a.png")], new() { Prefix = "m-" }, Day)), "SameAs");
        }
        // A locked file in a swap: the other file returns to its own name, nothing stays under a temporary name.
        using (var f = new Folder("f-001.png", "f-002.png"))
        {
            var plan = PrismRenamer.Plan([f.P("f-002.png"), f.P("f-001.png")], new() { Template = "f-{Counter}" }, Day);
            IReadOnlyList<RenameEntry> results;
            using (new FileStream(f.P("f-001.png"), FileMode.Open, FileAccess.Read, FileShare.Read)) results = PrismRenamer.Execute(plan);
            Check(results.All(r => r.State == RenameState.Failed), "locked swap: " + string.Join(" | ", results.Select(r => r.State + " " + r.Message)));
            Check(f.Content("f-001.png") == "f-001.png" && f.Content("f-002.png") == "f-002.png" && f.Names().Length == 2, "swap not restored");
            Check(results[0].Message.Contains("původním názvem"), results[0].Message);
            // The parked file itself locked: it cannot step aside, the other one keeps its name.
            using (new FileStream(f.P("f-002.png"), FileMode.Open, FileAccess.Read, FileShare.Read)) results = PrismRenamer.Execute(plan);
            Check(results.All(r => r.State == RenameState.Failed) && f.Content("f-001.png") == "f-001.png" && f.Names().Length == 2, "locked parked file");
        }
        // Cancellation before the start renames nothing.
        using (var f = new Folder("a.png", "b.png"))
        {
            using var cancel = new CancellationTokenSource(); cancel.Cancel();
            var results = PrismRenamer.Execute(PrismRenamer.Plan([f.P("a.png"), f.P("b.png")], new() { Prefix = "x-" }, Day), cancel.Token);
            Check(results.All(r => r.State == RenameState.Skipped) && f.Names().SequenceEqual(["a.png", "b.png"]), "cancel");
        }
    }

    private static void ProfileNaming()
    {
        var plain = new ImageBatchSettings { Conversion = new() { Format = ImageFileFormat.Jpeg } };
        var profile = ConverterProfile.From(plain);
        Check(profile.Output.Naming is null && !JsonSerializer.Serialize(profile).Contains("Naming"), "default stored");
        Check(ConverterProfile.From(plain with { Naming = new() }).Output.Naming is null, "explicit default stored");
        var named = plain with { Naming = new() { Template = "produkt-{Counter}", CounterStart = 10, CounterDigits = 4, Date = Day } };
        profile = ConverterProfile.From(named);
        Check(profile.Output.Naming == new ConverterNaming("produkt-{Counter}", 10, 4), "naming lost");
        var back = profile.ToSettings(ConverterBatch.Default);
        Check(back.Naming == named.Naming! with { Date = null }, "date stored or values lost: " + back.Naming);
        var json = JsonSerializer.Serialize(profile);
        Check(JsonSerializer.Deserialize<ConverterProfile>(json) == profile, "round trip");
        ConverterRules.ValidateProfile(profile);
        foreach (var bad in new ImageOutputNaming[] { new() { Template = "{Nope}" }, new() { Template = "a{Counter}", CounterDigits = 12 },
            new() { Template = "x\\y" } })
        {
            bool refused = false;
            try { ConverterRules.ValidateValues(ConverterProfile.From(plain with { Naming = bad })); }
            catch (InvalidDataException) { refused = true; }
            Check(refused, "invalid template accepted: " + bad.Template);
        }
        // Dimensions with a content trim are refused for the profile and the batch alike.
        var trim = plain with { Conversion = plain.Conversion with { WhiteBorderTrim = new() { Enabled = true } }, Naming = new() { Template = "{Name}-{Width}" } };
        Check(trim.Naming!.Problem(trim) is not null, "dimensions with trim");

        using var s = new Session();
        var panel = Find<ConverterSettingsPanel>(s.View, "ConverterSettings");
        foreach (var saved in new[] { plain, named, plain with { Naming = new() { Template = "{Name}_{Date}" } } })
        {
            panel.Restore(saved);
            Check(panel.Settings.Naming == (saved.Naming is null ? null : saved.Naming with { Date = null }), "restore " + saved.Naming?.Template);
            Check(ConverterProfile.From(panel.ForStorage(panel.Settings)) == ConverterRules.Effective(saved), "panel and Effective differ");
        }
    }

    /// <summary>A file may be open for a moment by its preview (read without write sharing); a user repeats the step.</summary>
    private static void WhenFree(Action write)
    {
        for (int attempt = 0; ; attempt++)
        {
            try { write(); return; }
            catch (IOException) when (attempt < 50) { Application.DoEvents(); Thread.Sleep(100); }
        }
    }

    private static bool Shown(Control root, string name) => Find<Control>(root, name) is { Visible: true };

    private static void BatchNames()
    {
        using var s = new Session();
        string c = Path.Combine(s.Images, "cizí obrázek.png");
        File.Copy(s.A, c);
        Load(s, new ImageBatchInput(s.Images));
        var panel = Find<ConverterSettingsPanel>(s.View, "ConverterSettings");
        var template = Find<TextBox>(panel, "NameTemplate");
        Check(template.Text == FileNameTemplate.Default && s.View.Settings.Naming is null, "default template");
        string extension = ImageFormats.Extension(s.View.Settings.Conversion.Format);
        template.Text = "produkt-{Counter}_{Format}"; Application.DoEvents();
        // The panel is closed here: a shown field is the enabled one (ShowField sets both), a shown label has text.
        Check(Find<Control>(panel, "CounterStart").Enabled && Find<Control>(panel, "CounterDigits").Enabled &&
            Find<Label>(panel, "NameExample").Text.Contains($"produkt-001_{extension[1..]}{extension}"),
            "example: " + Find<Label>(panel, "NameExample").Text);
        Find<NumericUpDown>(panel, "CounterStart").Value = 5; Find<NumericUpDown>(panel, "CounterDigits").Value = 2;
        template.Text = "{Name}-{Bad}"; Application.DoEvents();
        Check(Find<Label>(panel, "NameProblem").Text.Contains("{Bad}") && !Find<Button>(s.View, "StartBatch").Enabled, "invalid template allowed a batch");
        template.Text = "foto-{Counter}"; Application.DoEvents();
        Check(Find<Label>(panel, "NameProblem").Text.Length == 0 && Find<Label>(panel, "NameExample").Text.Contains("foto-05" + extension), "example");
        template.Text = "foto"; Application.DoEvents();
        Check(Find<Label>(panel, "NameExample").Text.Contains("stejný název"), "warning about equal names");
        template.Text = "foto-{Counter}"; Application.DoEvents();

        // The numbers follow the list as displayed: sorted by name descending.
        s.View.SortBy(0); s.View.SortBy(0); Application.DoEvents();
        var shown = s.View.VisibleItems.Select(i => i.Path).ToArray();
        Find<ComboBox>(s.View, "OutputLocation").SelectedIndex = 0;
        string output = Path.Combine(s.Root, "out");
        Find<TextBox>(s.View, "OutputDirectory").Text = output;
        Find<ComboBox>(s.View, "CollisionPolicy").SelectedIndex = (int)BatchCollisionPolicy.Number;
        s.View.StartBatch();
        Pump(() => !s.View.BatchRunning && s.Tasks.IsQuiescent, 120);
        for (int i = 0; i < shown.Length; i++)
        {
            var row = s.View.Outcomes[shown[i]];
            Check(row.Result.State == BatchItemState.Completed && Path.GetFileName(row.Result.Image!.OutputPath) == $"foto-{5 + i:D2}{extension}" && row.Ordinal == i,
                $"name {i}: {row.Result.Image?.OutputPath} / {row.Ordinal}");
        }
        Check(s.View.LastBatchRequest!.Settings.Naming!.Date == DateOnly.FromDateTime(DateTime.Now), "batch date");

        // A retry of the second file keeps its number although it is now the only one.
        string second = shown[1];
        File.Delete(s.View.Outcomes[second].Result.Image!.OutputPath!);
        WhenFree(() => File.WriteAllText(second, "broken"));
        template.Text = "foto-{Counter}"; s.View.StartBatch(); Pump(() => !s.View.BatchRunning && s.Tasks.IsQuiescent, 120);
        Check(s.View.Outcomes[second].Result.State == BatchItemState.Failed, "broken source converted");
        WhenFree(() => File.Copy(s.B, second, true));
        Select(s, Array.IndexOf(s.View.VisibleItems.Select(i => i.Path).ToArray(), second));
        s.View.StartBatch(retry: true); Pump(() => !s.View.BatchRunning && s.Tasks.IsQuiescent, 120);
        var retried = s.View.Outcomes[second];
        Check(retried.Result.State == BatchItemState.Completed && s.View.LastBatchRequest!.Inputs.Single().Ordinal == 1 &&
            Path.GetFileName(retried.Result.Image!.OutputPath) == "foto-06" + extension && retried.Ordinal == 1, "retry name " + retried.Result.Image?.OutputPath);
    }

    private static void RenameDialog()
    {
        using var s = new Session();
        Load(s, new ImageBatchInput(s.Images));
        s.View.SortBy(0); Application.DoEvents();
        var before = s.View.VisibleItems.Select(i => i.Path).ToArray();
        Select(s, 1);
        // The preview reads the files; the rename waits until both previews are done.
        Pump(() => s.View.PreviewImage is not null && !s.View.ResultPending, 120);
        PrismRenameDialog? seen = null;
        s.View.RenameDialogShownForTest = dialog =>
        {
            seen = dialog;
            var scope = Find<ComboBox>(dialog, "RenameScope");
            Check(scope.Items.Count == 2 && dialog.Scope.SequenceEqual([before[1]]), "selected scope");
            scope.SelectedIndex = 1; Application.DoEvents();
            Check(dialog.Scope.SequenceEqual(before), "all scope");
            Find<TextBox>(dialog, "RenameTemplate").Text = "obrazek-{Counter}";
            Find<TextBox>(dialog, "RenamePrefix").Text = "Ž-";
            dialog.Replan();
            var list = Find<ListView>(dialog, "RenamePlan");
            Check(list.VirtualListSize == 2 && dialog.Plan!.Ready == 2 && list.Items[0].SubItems[1].Text == "Ž-obrazek-001.png" &&
                Find<Button>(dialog, "RenameExecute").Enabled && Find<Label>(dialog, "RenameSummary").Text.Contains("Přejmenuje se 2"), "plan");
            Check(Shown(dialog, "RenameCounterStart"), "counter fields");

            // A file changed after the plan: the plan is refused and shown again, nothing renamed.
            File.AppendAllBytes(before[0], [0]);
            bool asked = false;
            dialog.Confirm = (_, _) => asked = true;
            Until(dialog.ExecuteAsync());
            Check(!asked && dialog.Results is null && Find<Label>(dialog, "RenameSummary").Text.Contains("změnil"), "stale plan executed");

            dialog.Confirm = (_, _) => false;
            Until(dialog.ExecuteAsync());
            Check(dialog.Results is null && File.Exists(before[0]), "declined confirmation renamed");
            dialog.Confirm = (_, _) => true;
            Until(dialog.ExecuteAsync());
            Check(dialog.Results is { Count: 2 } r && r.All(e => e.State == RenameState.Renamed) && !Find<Button>(dialog, "RenameExecute").Enabled &&
                !Find<TextBox>(dialog, "RenameTemplate").Enabled && list.Items[0].SubItems[2].Text == "Přejmenováno", "results");
            dialog.Close();
        };
        s.View.OpenRename();
        Check(seen is not null, "dialog not shown");
        var after = s.View.Items.Select(i => i.Path).Order(StringComparer.Ordinal).ToArray();
        Check(after.SequenceEqual([Path.Combine(s.Images, "Ž-obrazek-001.png"), Path.Combine(s.Images, "Ž-obrazek-002.png")]) &&
            after.All(File.Exists) && !before.Any(File.Exists), "list does not follow: " + string.Join(", ", after));
        Pump(() => s.View.PreviewPath is not null && after.Contains(s.View.PreviewPath));
        Check(s.View.VisibleItems.Count == 2 && s.List.SelectedIndices.Count == 1, "selection lost");
    }

    private static void Captures(string directory)
    {
        Directory.CreateDirectory(directory);
        using var s = new Session();
        Load(s, new ImageBatchInput(s.Images));
        Select(s, 0);
        s.View.OpenAdvanced(); Application.DoEvents();
        var panel = Find<ConverterSettingsPanel>(s.View, "ConverterSettings");
        var tabs = panel.Controls.OfType<RadimHub.Controls.FluentTabControl>().Single();
        tabs.SelectedIndex = tabs.TabPages.Cast<TabPage>().ToList().FindIndex(page => page.Text == "Výstup");
        Find<TextBox>(panel, "NameTemplate").Text = "produkt-{Counter}_{Width}x{Height}"; Application.DoEvents();
        var example = Find<Label>(panel, "NameExample");
        ((ScrollableControl)example.Parent!).ScrollControlIntoView(example); Application.DoEvents();
        foreach (var theme in new[] { HubTheme.Light, HubTheme.Dark })
        {
            s.Shell.SetTheme(theme); Application.DoEvents();
            Save(s.Shell, directory, "output-template-" + theme.ToString().ToLowerInvariant());
        }
        s.Shell.Size = s.Shell.MinimumSize; Application.DoEvents();
        Save(s.Shell, directory, "output-template-smallest");
        s.View.CloseAdvanced(false); s.Shell.ClientSize = new(1280, 820); Application.DoEvents();
        File.WriteAllText(Path.Combine(s.Images, "atelier-002_web.png"), "occupied");
        foreach (var theme in new[] { HubTheme.Light, HubTheme.Dark })
        {
            s.Shell.SetTheme(theme); Application.DoEvents();
            s.View.RenameDialogShownForTest = dialog =>
            {
                Find<ComboBox>(dialog, "RenameScope").SelectedIndex = Find<ComboBox>(dialog, "RenameScope").Items.Count - 1;
                Find<TextBox>(dialog, "RenameTemplate").Text = "atelier-{Counter}";
                Find<TextBox>(dialog, "RenameSuffix").Text = "_web";
                Find<ComboBox>(dialog, "RenameCase").SelectedIndex = 1;
                dialog.Replan(); Application.DoEvents();
                Save(dialog, directory, "rename-dialog-" + theme.ToString().ToLowerInvariant());
                if (theme == HubTheme.Dark)
                {
                    dialog.ClientSize = dialog.MinimumSize - (dialog.Size - dialog.ClientSize); Application.DoEvents();
                    Save(dialog, directory, "rename-dialog-smallest");
                }
                dialog.Close();
            };
            s.View.OpenRename();
        }
    }

    private static void Save(Form form, string directory, string name)
    {
        form.Refresh(); Application.DoEvents();
        using var image = new Bitmap(form.ClientSize.Width, form.ClientSize.Height);
        using (var graphics = Graphics.FromImage(image))
        {
            nint dc = graphics.GetHdc();
            try { Check(PrintWindow(form.Handle, dc, 3), "Live screenshot failed"); } finally { graphics.ReleaseHdc(dc); }
        }
        image.Save(Path.Combine(directory, name + ".png"), ImageFormat.Png);
    }
    [DllImport("user32.dll")] private static extern bool PrintWindow(nint window, nint dc, uint flags);
}
