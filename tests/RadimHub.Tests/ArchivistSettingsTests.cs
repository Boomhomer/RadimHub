using RadimHub.Archivist;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Modules.Archivist.UI;

/// <summary>AR-07A: the settings page of the module and what it says about the disk.</summary>
internal static partial class ArchivistTests
{
    private static SettingsView OpenSettings(Session session)
    {
        Find<ModuleNavigationItem>(session.View, "ArchivistNavSettings").PerformClick();
        session.Settle();
        Pump(() => !session.View.SettingsPage.Reading);
        return session.View.SettingsPage;
    }

    /// <summary>They were a part of the opening before; made later they have to look the same in every scale of the screen.</summary>
    private static void LatePages()
    {
        foreach (float scale in new[] { 1f, 1.5f, 2f })
        {
            using var env = new Env();
            using var dpi = new SystemDpi(scale);
            using var session = new Session(env, size: new((int)(1280 * scale), (int)(860 * scale)));
            session.Import(env.Copy("typical.json"), "Pozdní stránky");
            Check(!All(session.View).Any(c => c is SettingsView or LabelPrintView), "a page is made before anybody asks for it");
            session.Shell.SetTheme(HubTheme.Light);
            var light = new DialogTheme(false).Tokens;
            int height = Find<FluentButton>(session.View, "ArchivistMenu").Height; // 34 in the design
            var settings = OpenSettings(session);
            Check(settings.Visible && settings.Choose.Height == (int)Math.Round(32 * height / 34d) && settings.Choose.Width == (int)(96 * scale) && settings.ClientRectangle.Width >= 900 * scale, $"the settings ×{scale}: {settings.Choose.Size}, {height}, {settings.Size}");
            Check(settings.BackColor == light.Canvas || settings.BackColor == light.Panel, "the theme of the settings " + settings.BackColor);
            var labels = OpenPrintPage(session);
            var print = Find<FluentButton>(labels, "ArchivistLabelPrintButton");
            Check(labels.Visible && !settings.Visible && print.Width == (int)(96 * scale) && print.Enabled, $"the print ×{scale}: {print.Size}");
            Check(labels.BackColor == light.Canvas || labels.BackColor == light.Panel, "the theme of the print " + labels.BackColor);
            Check(ReferenceEquals(settings, OpenSettings(session)) && settings.Visible && !labels.Visible && All(session.View).Count(c => c is SettingsView or LabelPrintView) == 2, "a page is made twice");
            if (_screenshots != null && scale != 1) { Capture(session.Shell, $"ar08-pozdni-nastaveni-{scale * 100:0}"); OpenPrintPage(session); Capture(session.Shell, $"ar08-pozdni-tisk-{scale * 100:0}"); }
        }
    }

    private static string Said(Control page, string name) => All(page).Single(c => c.Name == "ArchivistSettings" + name).Text;

    private static void SettingsWork()
    {
        using var env = new Env();
        string photos = Path.Combine(env.Root, "Originály – žluťoučký kůň");
        Directory.CreateDirectory(photos);
        File.WriteAllText(Path.Combine(photos, "a.jpg"), "synthetic");
        string originals = Snapshot(photos);
        using (var session = new Session(env))
        {
            var view = session.View;
            // Before the first catalogue: the page is there, says what is to come and creates nothing.
            var page = OpenSettings(session);
            Check(view.Shown == ArchivistWorkspace.Place.Settings && page.Visible && !Find<Control>(view, "ArchivistEmpty").Visible && !page.Choose.Enabled, "the page without a catalogue");
            Check(Said(page, "DataState") == "Zatím tu žádný katalog není." && Said(page, "ThumbsState") == "Prázdná" && Said(page, "Mode") == "Jen katalog (výchozí)" && Said(page, "MediaState").Contains("Nejprve otevřete katalog", StringComparison.Ordinal), page.All);
            Check(Snapshot(env.Module).Length == 0 && !Directory.Exists(Path.Combine(env.Module, "managed")), "looking at the settings created data");
            // Nothing here promises a backup of the media that nobody turned on.
            Check(All(page).OfType<ButtonBase>().Single(b => b.Visible) == page.Choose && Said(page, "ModeNote").Contains("RadimNexus nezálohuje", StringComparison.Ordinal), "an active choice without its function");
            Find<ModuleNavigationItem>(view, "ArchivistNavCatalog").PerformClick();
            Check(view.Shown == ArchivistWorkspace.Place.Catalog && Find<Control>(view, "ArchivistEmpty").Visible && !page.Visible, "the way back");

            session.Import(env.Copy("typical.json"), "Sbírka");
            page = OpenSettings(session);
            Check(Said(page, "DataPath") == Held(env) && Said(page, "DataState").StartsWith("Dostupná · 1 katalog · ", StringComparison.Ordinal) && page.Choose.Enabled && Said(page, "MediaState").Contains("„Sbírka“", StringComparison.Ordinal), page.All);
            Check(All(page).OfType<TextBox>().All(b => b.ReadOnly) && !Find<Control>(view, "ArchivistCreate").Visible, "only to read");
            view.PickFolder = _ => photos;
            session.Dialog<MediaDialog>(dialog =>
            {
                Pump(() => !dialog.Working);
                Find<FluentButton>(dialog, "ArchivistMediaBrowse").PerformClick();
                Pump(() => !dialog.Working);
            });
            page.Choose.PerformClick();
            Pump(() => !page.Reading);
            Check(Said(page, "MediaPath") == photos && Said(page, "MediaState") == "Složka je dostupná.", page.All);
            // The folder disappears: the page says so and keeps the setting.
            Directory.Move(photos, photos + " x");
            view.Navigate(ArchivistWorkspace.Place.Catalog); page = OpenSettings(session);
            Check(Said(page, "MediaPath") == photos && Said(page, "MediaState").Contains("teď není dostupná", StringComparison.Ordinal), page.All);
            Directory.Move(photos + " x", photos);
            // A disk that does not answer holds neither the page nor the window; the other facts are there.
            using var answer = new ManualResetEventSlim();
            view.CheckMedia = f => { answer.Wait(TimeSpan.FromSeconds(30)); return MediaFolderState.Available; };
            view.Navigate(ArchivistWorkspace.Place.Catalog);
            Find<ModuleNavigationItem>(view, "ArchivistNavSettings").PerformClick();
            Pump(() => Said(page, "DataState").StartsWith("Dostupná", StringComparison.Ordinal));
            Check(page.Reading && Said(page, "MediaState") == "Ověřuji dostupnost…", page.All);
            view.Navigate(ArchivistWorkspace.Place.Catalog);
            answer.Set(); Application.DoEvents();
            Check(!page.Reading, "the page was left");
            view.CheckMedia = CatalogStore.CheckMediaFolder;
            // An unfinished draft is asked about before the page.
            session.Await(view.StartNew());
            Input<TextBox>(session, "title").Text = "Rozepsané";
            var asked = Answer(session, "Stay");
            Find<ModuleNavigationItem>(view, "ArchivistNavSettings").PerformClick(); session.Settle();
            Check(asked() == 1 && view.Editing && view.Shown == ArchivistWorkspace.Place.Catalog, "the draft was left");
            Answer(session, "Discard");
            Find<ModuleNavigationItem>(view, "ArchivistNavSettings").PerformClick(); session.Settle();
            Check(page.Visible && !view.Editing, $"after the decision: {page.Visible} {view.Editing} {view.Shown} {view.NoticeText}");
        }
        // A chosen repository that is not there: said openly, nothing is created and the choice stays.
        var store = new CatalogStore(env.Module);
        string target = Path.Combine(env.Root, "zálohy médií");
        Check(store.SetMediaBackup(new(MediaBackupMode.CatalogAndMedia, target)), "mode B");
        using (var session = new Session(env))
        {
            session.Settle();
            var page = OpenSettings(session); Pump(() => !page.ReadingMedia);
            Check(Said(page, "Mode") == "Katalog a média" && Said(page, "RepositoryState").StartsWith("Teď není dostupné", StringComparison.Ordinal) && !Directory.Exists(target), page.All);
            Check(store.MediaBackup.Mode == MediaBackupMode.CatalogAndMedia && Snapshot(photos) == originals, "looking changed the choice");
        }
        // A damaged list of catalogues is explained on the first page and in the settings, and nothing is written over it.
        string index = Path.Combine(Held(env), CatalogSet.IndexName);
        File.WriteAllText(index, "{");
        using (var session = new Session(env))
        {
            session.Settle();
            var page = OpenSettings(session);
            Check(Said(page, "DataState").Contains("Obnovte katalogy ze zálohy", StringComparison.Ordinal), page.All);
            session.View.Navigate(ArchivistWorkspace.Place.Catalog);
            Check(All(Find<Control>(session.View, "ArchivistEmpty")).OfType<Label>().Any(l => l.Text.Contains("Obnovte katalogy ze zálohy", StringComparison.Ordinal)) && File.ReadAllText(index) == "{", "the first page");
        }
    }

    /// <summary>What Windows draws, which is not always what <see cref="ScrollProperties.Visible"/> says.</summary>
    private static bool SidewaysBar(Control page) => (GetWindowLong(page.Handle, -16) & 0x00100000) != 0;
    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(nint window, int index);

    private static void OpeningAfterRestore()
    {
        // What a restore leaves: the catalogues of the backup and the own notes of this computer about another catalogue.
        using var env = new Env();
        var store = new CatalogStore(env.Module);
        store.CreateEmpty("Z jiného počítače");
        using (var session = new Session(env)) Check(session.View.Catalog?.Name == "Z jiného počítače", "a computer without a note: " + session.View.NoticeText);
        string note = Path.Combine(env.Module, "workspace.json");
        void Forget() { var root = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(note))!; root["catalog"] = "Místní"; File.WriteAllText(note, root.ToJsonString()); }
        Forget();
        Check(new CatalogStore(env.Module).Last is "Místní", "the note " + File.ReadAllText(note));
        using (var session = new Session(env)) Check(session.View is { Catalog.Name: "Z jiného počítače", NoticeText: null }, "the only one: " + session.View.NoticeText);
        store.CreateEmpty("Druhý");
        Forget();
        using (var session = new Session(env))
            Check(session.View is { Catalog: null, NoticeText: "Naposledy otevřený katalog „Místní“ v tomto profilu už není. Otevřete jiný." } && Find<Label>(session.View, "ArchivistNoticeText").Tag is false && Find<FluentButton>(session.View, "ArchivistWelcomeOpen").Enabled, "several: " + session.View.NoticeText);
        // A restored backup may hold no catalogue at all. That is no failure either.
        using var none = new Env();
        new CatalogStore(none.Module).Gallery = new(120, CatalogSort.Id, false);
        File.WriteAllText(Path.Combine(none.Module, "workspace.json"), """{"catalog":"Místní"}""");
        using (var session = new Session(none))
            Check(session.View is { Catalog: null, NoticeText: "Naposledy otevřený katalog „Místní“ v tomto profilu už není. Není tu teď žádný katalog." } && Find<Label>(session.View, "ArchivistNoticeText").Tag is false && Find<FluentButton>(session.View, "ArchivistWelcomeNew").Enabled, "none: " + session.View.NoticeText);
    }

    private static void SettingsLayout()
    {
        using var env = new Env();
        string photos = Path.Combine(env.Root, "originály");
        Directory.CreateDirectory(photos);
        // The first layout of a page in a window that nobody resizes, with a catalogue and a folder from the start.
        using (var made = new Env())
        {
            using (var earlier = new Session(made)) { earlier.Import(made.Copy("edge-cases.json"), "Sbírka"); earlier.View.Store.SetMediaFolder("Sbírka", photos); }
            using var fresh = new Session(made);
            fresh.Settle();
            var first = OpenSettings(fresh);
            Check(!SidewaysBar(first), $"the first look is wider than the window: {first.ClientSize} {first.Controls[0].Size} {first.DisplayRectangle}");
        }
        using var session = new Session(env, size: new(1280, 860));
        foreach (bool filled in new[] { false, true })
        {
            if (filled)
            {
                session.Import(env.Copy("edge-cases.json"), "Příbor – pohlednice a dokumenty");
                session.View.Store.SetMediaFolder("Příbor – pohlednice a dokumenty", photos);
            }
            foreach (bool dark in new[] { true, false })
                foreach (var size in new[] { new Size(1280, 860), new Size(840, 600) })
                {
                    session.Shell.SetTheme(dark ? HubTheme.Dark : HubTheme.Light);
                    session.Shell.Size = size;
                    session.View.Navigate(ArchivistWorkspace.Place.Catalog);
                    var page = OpenSettings(session);
                    Application.DoEvents();
                    string where = $"{(dark ? "dark" : "light")} {size} {filled}";
                    Check(!SidewaysBar(page) && !page.HorizontalScroll.Visible && page.Controls[0].Width <= page.ClientSize.Width, where + ": wider than the window");
                    foreach (var control in All(page).Where(c => c is Label or TextBox or ButtonBase && c.Visible))
                    {
                        page.ScrollControlIntoView(control);
                        var bounds = page.RectangleToClient(control.RectangleToScreen(control.ClientRectangle));
                        Check(bounds.Left >= 0 && bounds.Right <= page.ClientSize.Width && bounds.Top >= -1 && bounds.Bottom <= page.ClientSize.Height + 1, $"{where}: {control.Name} {control.Text} {bounds} of {page.ClientSize}");
                        if (control is Label label) Check(label.PreferredHeight <= label.Height + 1 && Contrast(label.BackColor, label.ForeColor) >= 4.5, $"{where}: {label.Text}");
                    }
                    page.AutoScrollPosition = Point.Empty;
                    var painted = System.Diagnostics.Stopwatch.StartNew(); while (painted.ElapsedMilliseconds < 400) { Application.DoEvents(); Thread.Sleep(5); } // the frames of the fields come with the next painting
                    Capture(session.Shell, $"ar07a-nastaveni-{(filled ? "katalog" : "prazdne")}-{(dark ? "dark" : "light")}-{size.Width}x{size.Height}");
                }
        }
    }
}
