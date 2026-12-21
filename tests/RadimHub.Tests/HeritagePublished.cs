using RadimHub.Archivist;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Core;
using RadimHub.Modules.Archivist.UI;
using RadimHub.Shell;
using RadimHub.Shell.UI;

internal static partial class ArchivistTests
{
    // Only installed by the AR-09 published-test hook, after the EXE verified its compiled-in isolated root.
    private static void AttachHeritage(string evidence, int turn)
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
                shell.Size = new(1280,860);
                All(shell).OfType<ModuleCard>().Single(c => c.Module.Id == "Archivist").PerformClick();
                var view = All(shell).OfType<ArchivistWorkspace>().Single();
                await Until(() => !view.Busy, () => "open");
                string media = Path.Combine(home, "synthetic");
                if (turn == 6 && view.Catalog == null)
                {
                    Check(view.Store.Names().Count == 0, "unexpected profile contents");
                    string fixture = Path.Combine(media, "fixture.json");
                    if (!File.Exists(fixture)) fixture = HeritageFixture(media, 30);
                    view.PickFile = _ => fixture;
                    var drive = DriveImport();
                    Find<FluentButton>(view, "ArchivistWelcomeImport").PerformClick();
                    await drive;
                    await Until(() => !view.Busy, () => "import");
                    view.Store.SetMediaFolder(CandidateCatalog, media);
                    view.Thumbnails!.ClearMemory();
                }
                Check(view.Catalog?.Name == CandidateCatalog && view.Selection.Results.Count == 30 &&
                    view.Store.MediaFolder(CandidateCatalog) == media, "synthetic profile");
                if (view.NoticeText != null) Press(view, "ArchivistDismiss");
                var gallery = view.Gallery;
                var profile = Find<RecordProfile>(view,"RecordProfile");
                var scale = Find<FluentSlider>(view,"ArchivistCardSize");
                var set = new CatalogSet(view.Store.ModuleDirectory);
                var file = set.Place(set.Read().Single(c => c.Name == CandidateCatalog).Id).At("catalog.json");
                byte[] original = File.ReadAllBytes(file);
                _screenshots = evidence;
                if (turn == 6)
                {
                    foreach (var size in new Size[] { new(1280,860), new(840,600) })
                    foreach (var theme in new[] { HubTheme.Light, HubTheme.Dark })
                    {
                        shell.Size = size;
                        shell.SetTheme(theme);
                        string suffix = size.Width + "-" + theme;
                        async Task Shot(string page)
                        {
                            await Task.Delay(120);
                            await Until(() => !view.Busy && !view.Searching && !view.Thumbnails!.Pending, () => page);
                            Capture(shell, $"her-{page}-{suffix}");
                        }
                        view.Navigate(false);
                        await Until(() => !view.Searching, () => "catalogue");
                        view.Pick("P000002");
                        view.Pick("P000001", true);
                        scale.Value = 100;
                        await Shot("gallery");
                        log.Add($"{suffix}: {gallery.Shown(0).Size}");
                        scale.Value = 140;
                        await Shot("large");
                        log.Add($"140%: {gallery.Shown(0).Size}");
                        scale.Value = 100;
                        Key(gallery, Keys.Enter);
                        await Until(() => profile.PictureCount == 2, () => "both sides");
                        await Shot("profile");
                        if (size.Width == 840)
                        {
                            var pictures = All(profile).OfType<PictureBox>().ToArray();
                            Check(pictures[0].Top != pictures[1].Top, "narrow profile");
                            profile.ScrollControlIntoView(pictures[1]);
                            await Shot("reverse");
                        }
                        if (size.Width == 1280 && theme == HubTheme.Light)
                        {
                            var viewer = InspectViewer();
                            Press(profile,"ProfileZoom0");
                            await viewer;
                            async Task InspectViewer()
                            {
                                await Task.Yield();
                                await Until(() => Application.OpenForms.OfType<ImageViewerForm>().Any(v => v.HasImage), () => "viewer");
                                var v = Application.OpenForms.OfType<ImageViewerForm>().Single();
                                Press(v,"ViewerZoomIn");
                                Check(!v.FitMode, "zoom");
                                Capture(v,"her-viewer");
                                Press(v,"ViewerNext");
                                await Until(() => v.CurrentIndex == 1 && v.HasImage, () => "next");
                                Press(v,"ViewerClose");
                            }
                        }
                        Press(view, "ArchivistEditRecord");
                        await Shot("editor");
                        Press(view, "ArchivistCancelEdit");
                        Press(view, "ArchivistBack");
                        Check(view.Selection.Count == 2 && gallery.Visible, "lost catalogue state");
                        view.Navigate(ArchivistWorkspace.Place.Collections);
                        await Shot("portfolio");
                        Find<Button>(view, "Cover.S0001").PerformClick();
                        await Shot("members");
                        Press(view,"PortfolioBack");
                        view.ShowWishlist();
                        await Until(() => !view.Searching, () => "wishlist");
                        scale.Value = 140;
                        await Shot("wanted");
                        scale.Value = 100;
                        await Shot("compact");
                        view.Navigate(ArchivistWorkspace.Place.Tags);
                        Row(view.TagPage, "náměstí");
                        await Shot("styles");
                        view.Navigate(false);
                        view.Ask(new());
                        await Until(() => !view.Searching, () => "clear");
                    }
                    shell.Size = new(1280,860);
                    for (int series = 0; series < 2; series++)
                    {
                        view.Pick("P000001");
                        Key(gallery, Keys.Enter);
                        for (int i = 0; i < 20; i++)
                        {
                            Press(view, i % 2 == 0 ? "ProfileNext" : "ProfilePrevious");
                            await Task.Yield();
                            var front = Find<PictureBox>(profile, "ProfileSide0").Image;
                            if (front != null) Check((front.Width < front.Height) == (i % 2 == 0) && Math.Max(front.Width, front.Height) <= 1536, "wrong image during switch");
                        }
                        await Until(() => profile.PictureCount == 2, () => "last record");
                        Check(Find<PictureBox>(profile, "ProfileSide0").Image!.Width > Find<PictureBox>(profile, "ProfileSide0").Image!.Height, "wrong final image");
                        Press(view,"ArchivistBack");
                        Check(profile.PictureCount == 0, "held bitmap after close");
                    }
                    foreach (var id in new[] { "P000006", "P000007" })
                    {
                        view.Pick(id);
                        Key(gallery, Keys.Enter);
                        await Task.Delay(350);
                        Check(profile.PictureCount == (id == "P000006" ? 1 : 0), "unavailable image");
                        Capture(shell,"her-missing-" + id);
                        Press(view,"ArchivistBack");
                    }
                    Check(original.SequenceEqual(File.ReadAllBytes(file)), "reading wrote to JSON");
                    view.Pick("P000001");
                    Key(gallery, Keys.Enter);
                    view.StartEdit();
                    Find<TextBox>(view.Editor,"ArchivistEdit.notes").AppendText("  Ověřeno na syntetické sadě.");
                    Check(await view.SaveDraft(), "save");
                    Press(view,"ArchivistBack");
                }
                Check(view.Catalog!.Catalog.Items.First(i => i.Id == "P000001").Text("extraField") == "zachovat" &&
                    view.Catalog.Catalog.Items.First(i => i.Id == "P000001").Text("notes").Contains("Ověřeno"), "restart or unknown field");
                log.Add("PASS");
            }
            catch (Exception error) { log.Add("FAIL " + error); }
            File.WriteAllLines(Path.Combine(evidence, $"turn-{turn}.txt"), log);
            shell.Close();
        }
    }
}
