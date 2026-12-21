using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Core;
using RadimHub.Modules.Archivist.UI;
using RadimHub.Shell;
using RadimHub.Shell.UI;

internal static partial class ArchivistTests
{
    /// <summary>
    /// Turn 13 of the published hook (HER-DETAIL): the views of the mock-ups straight from the candidate, on the synthetic
    /// records of <see cref="HerDetailFixture"/> in the isolated profile. The small map uses the tile service of the
    /// candidate, which draws only from its cache: in a fresh profile that is the schematic map.
    /// </summary>
    private static void AttachHerDetailShots(string evidence)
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
                string media = Path.Combine(home, "synteticka-detail");
                if (view.Catalog == null)
                {
                    Check(view.Store.Names().Count == 0, "unexpected profile contents");
                    string fixture = HerDetailFixture(media);
                    view.PickFile = _ => fixture;
                    var drive = DriveImport();
                    Find<FluentButton>(view, "ArchivistWelcomeImport").PerformClick();
                    await drive;
                    await Until(() => !view.Busy, () => "import");
                    view.Store.SetMediaFolder(CandidateCatalog, media);
                    view.Thumbnails!.ClearMemory();
                }
                Check(view.Catalog?.Name == CandidateCatalog && view.Selection.Results.Count == 15, "synthetic profile");
                if (view.NoticeText != null) Press(view, "ArchivistDismiss");
                var gallery = view.Gallery;
                var profile = Find<RecordProfile>(view, "RecordProfile");
                _screenshots = evidence;

                async Task Shot(string name)
                {
                    await Task.Delay(200);
                    await Until(() => !view.Busy && !view.Searching && !profile.Stage.Loading, () => name);
                    Capture(shell, "kandidat-" + name);
                    log.Add(name);
                }
                async Task Open(string id)
                {
                    if (view.PaneOpen) Press(view, "ArchivistBack");
                    view.Pick(id);
                    Key(gallery, Keys.Enter);
                    await Until(() => profile.Item?.Id == id && !profile.Stage.Loading, () => "detail " + id);
                }
                foreach (var theme in new[] { HubTheme.Light, HubTheme.Dark })
                {
                    string t = theme.ToString().ToLowerInvariant();
                    shell.SetTheme(theme);
                    shell.WindowState = FormWindowState.Normal;
                    shell.Size = new(1280, 860);
                    await Open("P000001");
                    await Shot($"detail-1280-{t}");
                    foreach (var (id, name) in new[] { ("P000002", "na-vysku"), ("P000003", "jen-lic"), ("P000004", "bez-snimku"), ("P000005", "hledam"), ("P000007", "chybi-soubor"), ("P000008", "dlouhy-nazev") })
                    {
                        await Open(id);
                        await Shot($"{name}-1280-{t}");
                    }
                    await Open("P000006");
                    profile.Stage.Step(1);
                    await Shot($"vicedilny-2-1280-{t}");
                    await Open("P000001");
                    typeof(LinkLabel).GetMethod("OnLinkClicked", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                        .Invoke(profile.Info.AllFields, [new LinkLabelLinkClickedEventArgs(profile.Info.AllFields.Links[0])]);
                    profile.Scroller.AutoScrollPosition = new(0, profile.Scroller.DisplayRectangle.Height);
                    await Shot($"vsechna-pole-1280-{t}");
                    shell.Size = new(840, 600);
                    await Open("P000001");
                    await Shot($"detail-840-{t}");
                    profile.Scroller.AutoScrollPosition = new(0, profile.Scroller.DisplayRectangle.Height);
                    await Shot($"detail-840-konec-{t}");
                    Press(view, "ArchivistBack");
                    await Shot($"galerie-po-navratu-840-{t}");
                }
                shell.SetTheme(HubTheme.Light);
                log.Add("PASS");
            }
            catch (Exception error) { log.Add("FAIL " + error); }
            File.WriteAllLines(Path.Combine(evidence, "turn-13.txt"), log);
            shell.Close();
        }
    }
}
