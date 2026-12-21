using System.Text.Json.Nodes;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Core;
using RadimHub.Modules.Archivist.UI;
using RadimHub.Shell;
using RadimHub.Shell.UI;

internal static partial class ArchivistTests
{
    /// <summary>
    /// HER-12-REVIEW-FIX: the Heritage fixture with the hard cases of the review: an empty title (P000003), a long record with
    /// many fields and a long note (P000009), a long title with many tags (P000010) and a postcard without its back (P000008).
    /// </summary>
    internal static string Her12Fixture(string root)
    {
        string path = HeritageFixture(root, 30);
        var data = JsonNode.Parse(File.ReadAllText(path))!;
        var cards = data["postcards"]!.AsArray();
        JsonObject Card(string id) => cards.Single(c => (string?)c!["id"] == id)!.AsObject();
        Card("P000003")["title"] = "";
        var longRecord = Card("P000009");
        longRecord["title"] = "Lázeňská kolonáda s hudebním pavilonem";
        longRecord["notes"] = string.Join("\n", Enumerable.Range(1, 9).Select(i =>
            $"Řádek poznámky {i}: rukou psaný pozdrav z lázní, zmínka o počasí, o cestě vlakem a o návštěvě pramene; text pokračuje až k okraji lístku."));
        longRecord["publisher"] = "Nakladatelství Vzorov a synové";
        longRecord["printTechnique"] = "Světlotisk, ručně kolorováno";
        longRecord["components"]!.AsArray().Add(JsonNode.Parse("""{"id":"letter","componentType":"attachment","label":"Dopis v obálce","pages":[{"id":"l1","pageLabel":"List 1","relativePath":"3.jpg"},{"id":"l2","pageLabel":"List 2","relativePath":"4.jpg"}]}"""));
        var longTitle = Card("P000010");
        longTitle["title"] = "Velmi dlouhý název pohlednice s pohledem na hlavní náměstí, radnici, kašnu a kostel svatého Jakuba v letním odpoledni";
        longTitle["tags"] = new JsonArray("náměstí", "kostel", "Litografie", "Vzorov", "Dlouhý název štítku", "Hory", "radnice", "kašna", "léto", "Jakub", "procesí", "trh");
        var noBack = Card("P000008");
        foreach (string prop in noBack.Select(p => p.Key).Where(k => k.StartsWith("imageBack", StringComparison.Ordinal)).ToArray()) noBack.Remove(prop);
        File.WriteAllText(path, data.ToJsonString());
        return path;
    }

    /// <summary>Turn 12 of the published hook: screenshots of the gallery, the detail and the editor straight from the candidate.</summary>
    private static void AttachHer12Shots(string evidence)
    {
        Application.Idle += Start;
        async void Start(object? sender, EventArgs e)
        {
            if (Application.OpenForms.OfType<MainForm>().FirstOrDefault() is not { Visible: true } shell) return;
            Application.Idle -= Start;
            var log = new List<string> { Environment.ProcessId.ToString() };
            try
            {
                var paths = (HubPaths)AppContext.GetData(RadimHub.Shell.Program.IsolatedDataRoot)!;
                string home = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, ".."));
                Check(paths != null && paths.Root == Path.Combine(home, "data") &&
                    paths.Root == Environment.GetEnvironmentVariable(RootVariable) &&
                    shell.Text.Contains("izolovaný profil", StringComparison.Ordinal), "profile guard");
                shell.WindowState = FormWindowState.Normal;
                shell.Size = new(1280, 860);
                All(shell).OfType<ModuleCard>().Single(c => c.Module.Id == "Archivist").PerformClick();
                var view = All(shell).OfType<ArchivistWorkspace>().Single();
                await Until(() => !view.Busy, () => "open");
                string media = Path.Combine(home, "synteticka-her12");
                if (view.Catalog == null)
                {
                    Check(view.Store.Names().Count == 0, "unexpected profile contents");
                    string fixture = Her12Fixture(media);
                    view.PickFile = _ => fixture;
                    var drive = DriveImport();
                    Find<FluentButton>(view, "ArchivistWelcomeImport").PerformClick();
                    await drive;
                    await Until(() => !view.Busy, () => "import");
                    view.Store.SetMediaFolder(CandidateCatalog, media);
                    view.Thumbnails!.ClearMemory();
                }
                Check(view.Catalog?.Name == CandidateCatalog && view.Selection.Results.Count == 30, "synthetic profile");
                if (view.NoticeText != null) Press(view, "ArchivistDismiss");
                var gallery = view.Gallery;
                var profile = Find<RecordProfile>(view, "RecordProfile");
                var scale = Find<FluentSlider>(view, "ArchivistCardSize");
                _screenshots = evidence;
                var windows = new (string Name, Action Apply)[]
                {
                    ("1280", () => { shell.WindowState = FormWindowState.Normal; shell.Size = new(1280, 860); }),
                    ("min", () => { shell.WindowState = FormWindowState.Normal; shell.Size = shell.MinimumSize; }),
                    ("max", () => shell.WindowState = FormWindowState.Maximized),
                };
                foreach (var (window, apply) in windows)
                foreach (var theme in new[] { HubTheme.Light, HubTheme.Dark })
                {
                    apply();
                    shell.SetTheme(theme);
                    string suffix = window + "-" + theme.ToString().ToLowerInvariant();
                    async Task Shot(string page)
                    {
                        await Task.Delay(150);
                        await Until(() => !view.Busy && !view.Searching && !view.Thumbnails!.Pending, () => page);
                        Capture(shell, $"her12-{page}-{suffix}");
                    }
                    async Task Detail(string id, string page, bool end)
                    {
                        view.Pick(id);
                        Key(gallery, Keys.Enter);
                        await Task.Delay(400);
                        await Shot(page);
                        if (end)
                        {
                            profile.Scroller.AutoScrollPosition = new(0, profile.Scroller.DisplayRectangle.Height);
                            await Shot(page + "-konec");
                        }
                        Press(view, "ArchivistBack");
                    }
                    view.Navigate(false);
                    await Until(() => !view.Searching, () => "catalogue");
                    view.Pick("P000002");
                    view.Pick("P000001", true);
                    foreach (int percent in new[] { 80, 100, 140 })
                    {
                        scale.Value = percent;
                        await Shot($"galerie-{percent}");
                    }
                    scale.Value = 100;
                    view.Pick("P000010", true);
                    await Shot("galerie-dlouhe");
                    await Detail("P000002", "detail", false);
                    await Detail("P000009", "detail-dlouhy", true);
                    await Detail("P000008", "detail-bez-rubu", false);
                    await Detail("P000010", "detail-dlouhy-nazev", true);
                    view.Pick("P000009");
                    Key(gallery, Keys.Enter);
                    Press(view, "ArchivistEditRecord");
                    await Shot("editor");
                    var fields = Find<Panel>(view.Editor, "ArchivistEditorFields");
                    fields.AutoScrollPosition = new(0, fields.DisplayRectangle.Height);
                    await Shot("editor-konec");
                    Press(view, "ArchivistCancelEdit");
                    Press(view, "ArchivistBack");
                    view.Navigate(ArchivistWorkspace.Place.Collections);
                    Find<Button>(view, "Cover.S0001").PerformClick();
                    await Shot("kolekce");
                    Press(view, "PortfolioBack");
                    view.ShowWishlist();
                    await Until(() => !view.Searching, () => "wishlist");
                    await Shot("wishlist");
                    view.Navigate(false);
                    view.Ask(new());
                    await Until(() => !view.Searching, () => "clear");
                    log.Add(suffix + " " + shell.Size);
                }
                log.Add("PASS");
            }
            catch (Exception error) { log.Add("FAIL " + error); }
            File.WriteAllLines(Path.Combine(evidence, "turn-12.txt"), log);
            shell.Close();
        }
    }
}
