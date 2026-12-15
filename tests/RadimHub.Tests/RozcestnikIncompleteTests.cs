using System.Diagnostics;
using System.Reflection;
using System.Text;
using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Restore;
using Rozcestnik;

/// <summary>SPB-07B.3.1: conservative target policy, import policy, persistent incomplete mark and its UI.</summary>
internal static class RozcestnikIncompleteTests
{
    private const string Mark = RozcestnikTransfer.RedactedValue;

    internal static void Register(Action<string, Action> run, string? screenshots)
    {
        run("SPB-07B.3.1 policy: allowlist classification keeps only clearly harmless targets, idempotently", Classification);
        run("SPB-07B.3.1 import: unredacted or inconsistently marked targets refuse the component", ImportPolicy);
        run("SPB-07B.3.1 mark: incomplete targets persist in schema 4, export redacted and clear on edit", Marker);
        run("SPB-07B.3.1 preview: change kind comes from model values, not from the redacted text", ModelChanges);
        run("SPB-07B.3.1 UI: incomplete link is marked on cards and never launched", () => Cards(screenshots));
    }

    private static void Classification()
    {
        (string Target, string Expected)[] cases =
        [
            // Kept unchanged.
            (@"D:\Data\Projekt", @"D:\Data\Projekt"),
            (@"\\server\share\slozka", @"\\server\share\slozka"),
            ("calc.exe", "calc.exe"),
            (@"%USERPROFILE%\Documents", @"%USERPROFILE%\Documents"),
            ("https://example.com/", "https://example.com/"),
            ("https://www.example/search?q=sleva&page=2", "https://www.example/search?q=sleva&page=2"),
            ("https://example.com/docs/2026-12-02-report", "https://example.com/docs/2026-12-02-report"),
            ("mailto:radim@example.cz", "mailto:radim@example.cz"),
            ("ms-settings:display", "ms-settings:display"),
            // Credentials, unknown parameters and fragments.
            ("https://jan:Heslo123@intranet.example/a", $"https://{Mark}@intranet.example/a"),
            ("https://api.example/x?lang=cs&customer=12345&page=2", $"https://api.example/x?lang=cs&customer={Mark}&page=2"),
            ("https://api.example/x?access_token=TAJNE456", $"https://api.example/x?access_token={Mark}"),
            ("https://app.example/#section", $"https://app.example/#{Mark}"),
            ("https://app.example/?q=AbCdEf123456GhIjKl", $"https://app.example/?q={Mark}"),
            ("https://app.example/?AbCdEf123456", $"https://app.example/?{Mark}"),
            // Tokens in the path redact the rest of the path.
            ("https://hooks.example/services/T0AbCdEf/B0GhIjKl/xYz123AbC456dEf789/send",
                $"https://hooks.example/services/T0AbCdEf/B0GhIjKl/{Mark}"),
            ("https://files.example/d/3f2a9c4e7b1d4e8f9a6b2c5d8e1f4a7b/view", $"https://files.example/d/{Mark}"),
            ("https://api.example/v1/eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxIn0.abc/x", $"https://api.example/v1/{Mark}"),
            // Custom schemes follow the same rules.
            ("aplikace:open?klic=tajne", $"aplikace:open?klic={Mark}"),
            ("aplikace:AbCdEf123456GhIjKl", $"aplikace:{Mark}")
        ];
        foreach (var (target, expected) in cases)
        {
            string actual = RozcestnikTransfer.Redact(target, out bool redacted);
            Check(actual == expected, $"Classification of {target}: {actual}");
            Check(redacted == expected.Contains(Mark), "Redaction flag of " + target);
            Check(RozcestnikTransfer.Redact(actual, out bool again) == actual && again == redacted, "Not idempotent: " + target);
        }
    }

    private static void ImportPolicy()
    {
        RozcestnikPortable Portable(string target, bool redacted) => new("nameAscending", new("tiles", 3, 1, 1), new("tiles", 3, 1, 1),
            [new("work", "Práce", "work", new("tiles", 3, 1, 1))],
            [new("a1", "Odkaz", target, redacted, "work", "file", "blue")]);
        RozcestnikTransfer.Validate(Portable("https://example.com/", false));
        RozcestnikTransfer.Validate(Portable($"https://api.example/x?access_token={Mark}", true));
        foreach (var (target, redacted) in new[]
        {
            ("https://api.example/x?access_token=TAJNE456", false),       // plain secret
            ("https://jan:Heslo123@intranet.example/a", false),            // plain credentials
            ("https://api.example/x?customer=12345", false),               // unknown parameter
            ($"https://api.example/x?access_token={Mark}", false),         // mark without flag
            ("https://example.com/", true),                                 // flag without mark
            ($"https://jan:Heslo123@api.example/x?access_token={Mark}", true) // marked but credentials left
        })
        {
            var error = Throws<InvalidDataException>(() => RozcestnikTransfer.Validate(Portable(target, redacted)));
            Check(error.Message.Contains("nelze z této zálohy obnovit") && !error.Message.Contains("Heslo123") &&
                !error.Message.Contains("TAJNE456"), "Refusal must explain without echoing the secret: " + target);
        }
    }

    private static void Marker()
    {
        string root = Path.Combine(Path.GetTempPath(), "rh07b31-" + Guid.NewGuid().ToString("N"));
        try
        {
            string source = Path.Combine(root, "source", "links.json"), target = Path.Combine(root, "target", "links.json");
            AppData data = RozcestnikTransferTests.Sample();
            data.Links.Add(Link("s1", "Token", "https://api.example/x?access_token=TAJNE456"));
            RozcestnikTransferTests.Write(source, data);
            byte[] backup = Export(root, source);
            var gate = new RestoreGate(Path.Combine(root, "recovery"));
            var planner = new RestorePlanner(new BackupEngine(new BackupRegistry([RozcestnikTransfer.Backup(target)])),
                [RozcestnikTransfer.Restore(target)]);
            var plan = planner.Preview(backup, [BackupComponentIds.Rozcestnik], RestoreMode.Replace);
            Check(new RestoreCoordinator(gate, planner).Apply(plan, plan.ConfirmationHash).Outcome == RestoreOutcome.Committed);

            string text = File.ReadAllText(target);
            Check(!text.Contains("TAJNE456") && text.Contains("\"incompleteTarget\": true"), "Mark was not stored");
            var store = new LinkStore(target);
            AppData loaded = store.LoadOrCreate().Data!;
            LinkItem incomplete = loaded.Links.Single(link => link.Id == "s1");
            Check(incomplete.IncompleteTarget && loaded.Links.Where(link => link.Id != "s1").All(link => !link.IncompleteTarget),
                "Only the redacted link may be incomplete");
            Check(RozcestnikTransfer.Read(target).Links.Single(link => link.Id == "s1").TargetRedacted, "Incomplete link must export redacted");

            // A locally marked link without the redaction mark still exports as incomplete.
            incomplete.Path = "https://api.example/x";
            Check(store.TrySave(loaded, out _));
            var exported = RozcestnikTransfer.Read(target).Links.Single(link => link.Id == "s1");
            Check(exported.TargetRedacted && exported.Target == Mark, "Marked link leaked as complete");

            // The user's edit of the target completes the link; other edits keep the mark.
            LinkItem renamed = incomplete.CreateEditedCopy("Jiný název", incomplete.Path, incomplete.GroupId, incomplete.IconType, incomplete.ColorId);
            LinkItem completed = incomplete.CreateEditedCopy(incomplete.Name, "https://api.example/x?access_token=NOVY", incomplete.GroupId,
                incomplete.IconType, incomplete.ColorId);
            Check(renamed.IncompleteTarget && !completed.IncompleteTarget && completed.AdditionalData is null, "Edit handling of the mark");

            // The classified mark alone never blocks a replace that removes the link.
            data.Links.RemoveAll(link => link.Id == "s1");
            RozcestnikTransferTests.Write(source, data);
            var replace = planner.Preview(Export(root, source), [BackupComponentIds.Rozcestnik], RestoreMode.Replace);
            Check(replace.CanApply, "Incomplete mark must not block replace");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    private static void ModelChanges()
    {
        var group = new RozcestnikTransfer.GroupData("work", "Práce", GroupIconType.Work, new(ItemViewMode.Tiles, 3, 1, 1));
        var settings = new RozcestnikTransfer.SettingsData(LinkSortMode.NameAscending, group.View, group.View);
        var link = new RozcestnikTransfer.LinkData("a1", "Odkaz", "https://api.example/x?access_token=AAA", "work", ItemIconType.File, "blue", false);
        RestoreChange Change(RozcestnikTransfer.LinkData after) => RozcestnikRestorePlanner.Changes(
            new(settings, [group], [link]), new(settings, [group], [after]), true).Single(change => change.ItemId == RozcestnikTransfer.LinkKey("a1"));

        var secret = Change(link with { Target = "https://api.example/x?access_token=BBB" });
        Check(secret.Kind == RestoreChangeKind.Changed && secret.BeforeName == secret.AfterName &&
            !secret.AfterName!.Contains("BBB") && !secret.BeforeName!.Contains("AAA"), "Secret-only difference must be Changed and redacted");
        var placeholder = Change(link with { Target = $"https://api.example/x?access_token={Mark}", Redacted = true });
        Check(placeholder.Kind == RestoreChangeKind.Changed && placeholder.AfterName!.Contains("doplňte ho ručně"));
        Check(Change(link).Kind == RestoreChangeKind.Preserved, "Identical values must be Preserved");
    }

    private static void Cards(string? screenshots)
    {
        string root = Path.Combine(Path.GetTempPath(), "rh07b31-ui-" + Guid.NewGuid().ToString("N"));
        try
        {
            string path = Path.Combine(root, "links.json");
            AppData data = RozcestnikTransferTests.Sample();
            data.Links.Add(Link("s1", "Firemní API", $"https://api.example/x?access_token={Mark}", incomplete: true));
            data.Links.Add(Link("s2", "Velmi dlouhý název neúplného odkazu, který se do kompaktní karty nevejde celý",
                $"https://{Mark}@intranet.example/a", incomplete: true));
            data.Links.ForEach(item => item.Favorite = true);
            RozcestnikTransferTests.Write(path, data);
            var store = new LinkStore(path);
            var loaded = store.LoadOrCreate();
            var provider = new FolderMetadataProvider((_, _) => new FolderMetadata(3, 5, 123456, true, false), TimeProvider.System, _ => false);
            using var window = new Form { ClientSize = new Size(1220, 780), ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(40, 40) };
            var form = new Form1(store, loaded, provider, systemIntegration: false) { Dock = DockStyle.Fill };
            window.Controls.Add(form);
            window.Show();
            Pump(form);

            var prompts = new List<string>();
            var launches = new List<string>();
            form.IncompletePrompt = message => { prompts.Add(message); return DialogResult.No; };
            form.Launch = info => launches.Add(info.FileName);
            MethodInfo open = typeof(Form1).GetMethod("OpenItem", BindingFlags.Instance | BindingFlags.NonPublic)!;
            AppData live = Field<AppData>(form, "_appData");
            open.Invoke(form, [live.Links.Single(link => link.Id == "s1")]);
            Check(prompts.Count == 1 && prompts[0].Contains("neúplný") && launches.Count == 0, "Incomplete link must not launch");
            open.Invoke(form, [live.Links.Single(link => link.Id == "a3")]);
            Check(launches.SequenceEqual(["https://example.com/"]) && prompts.Count == 1, "Complete link must launch normally");

            foreach (var theme in new[] { HubTheme.Dark, HubTheme.Light })
            foreach (string view in new[] { "_gridViewButton", "_listViewButton", "_condensedViewButton" })
            {
                form.ApplyTheme(theme);
                Field<Button>(form, view).PerformClick();
                Pump(form);
                var cards = Field<System.Collections.IList>(form, "_displayedItemControls").Cast<ItemCard>().ToArray();
                ItemCard card = cards.Single(card => card.Item.Id == "s1");
                Check(card.AccessibleName!.Contains("neúplný odkaz") && !cards.Single(c => c.Item.Id == "a3").AccessibleName!.Contains("neúplný"));
                ItemCardPart part = view == "_condensedViewButton" ? ItemCardPart.Name : ItemCardPart.Path;
                Check(card.GetToolTip(part)!.StartsWith(ItemCard.IncompleteToolTip, StringComparison.Ordinal), "Tooltip of " + view);
                if (screenshots is not null) Capture(window, screenshots, $"{view.Trim('_').Replace("ViewButton", "")}-{theme.ToString().ToLowerInvariant()}");
            }
            if (screenshots is not null)
            {
                window.ClientSize = new Size(640, 520);
                foreach (var theme in new[] { HubTheme.Dark, HubTheme.Light })
                {
                    form.ApplyTheme(theme);
                    Field<Button>(form, "_listViewButton").PerformClick();
                    Pump(form);
                    Capture(window, screenshots, $"small-list-{theme.ToString().ToLowerInvariant()}");
                }
            }
            form.StopMetadataAsync().GetAwaiter().GetResult();
            window.Close();
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    private static void Capture(Form window, string directory, string name)
    {
        Directory.CreateDirectory(directory);
        using var bitmap = new Bitmap(window.ClientSize.Width, window.ClientSize.Height);
        window.DrawToBitmap(bitmap, new Rectangle(Point.Empty, window.ClientSize));
        bitmap.Save(Path.Combine(directory, name + ".png"), System.Drawing.Imaging.ImageFormat.Png);
    }

    private static void Pump(Control control)
    {
        var watch = Stopwatch.StartNew();
        while (watch.Elapsed < TimeSpan.FromMilliseconds(700)) { Application.DoEvents(); Thread.Sleep(5); }
        control.Refresh();
    }

    private static byte[] Export(string root, string links)
    {
        string path = Path.Combine(root, $"backup-{Guid.NewGuid():N}.json");
        new BackupEngine(new BackupRegistry([RozcestnikTransfer.Backup(links)])).ExportManualAsync(path).GetAwaiter().GetResult();
        return File.ReadAllBytes(path);
    }

    private static LinkItem Link(string id, string name, string path, bool incomplete = false) =>
        new() { Id = id, Name = name, Path = path, GroupId = "work", IconType = ItemIconType.File, ColorId = "purple", IncompleteTarget = incomplete };

    private static T Field<T>(object target, string name) => (T)target.GetType().GetField(name,
        BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(target)!;

    private static void Check(bool condition, string message = "Incomplete link assertion failed.")
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static T Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T error) { return error; }
        throw new InvalidOperationException("Expected " + typeof(T).Name);
    }
}
