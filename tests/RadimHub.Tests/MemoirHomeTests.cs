using System.Diagnostics;
using System.Drawing.Imaging;
using System.Text;
using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Modules.ImageConverter;
using RadimHub.Modules.Kalendar;
using RadimHub.Modules.Memoir;
using RadimHub.Modules.Memoir.Data;
using RadimHub.Modules.Memoir.UI;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.Restore;
using RadimHub.Shell;
using RadimHub.Shell.UI;

/// <summary>
/// MEM-02 (RH-079): pinned notes on Home over the one shared Memoir state, the Home board in the four layouts and the
/// Backup V2 round trip of Memoir. Every test uses its own temporary profile; nothing reads or writes the personal data.
/// </summary>
internal static partial class RadimNexusTests
{
    internal static void RegisterMemoirHome(Action<string, Action> run, string? screenshots)
    {
        run("MEM-02A: pin and unpin, one shared state, editor switch keeps unsaved text, move, delete, restart, tab close", MemoirPinShared);
        run("MEM-02A: write failure, restore freeze and read-only data protect Home edits too", MemoirPinProtection);
        run("ST-B: window preferences, hidden work and V2 restart", () => TrayBehavior(screenshots));
        run("ST-A: shared tray and Pathfinder activation", () => TrayNavigation(screenshots));
        run("ST-00: shared card sizes in all Home layouts", () => HomeCardSizes(screenshots));
        run("MEM-02B: Home board in all four layouts, InfoCenter, hide, edit across layouts, open the original, Settings tab", MemoirHomeLayouts);
        run("MEM-02C: Backup V2 round trip of Memoir, saved Home edits, untouched components, archive without Memoir", MemoirBackupRoundTrip);
        if (screenshots is not null) run("MEM-02B: capture the Home board in the four layouts", () => MemoirHomeShots(screenshots));
    }

    // ---- MEM-02A -----------------------------------------------------------------------------------------------------

    private sealed class NotesFixture : IDisposable
    {
        private readonly UiContext _context = new();
        public TestDirectory Temp { get; } = new();
        public Form Window { get; private set; } = null!;
        public MemoirModule Module { get; private set; } = null!;
        public MemoirHomeBoard Board { get; private set; } = null!;
        public MemoirWorkspace? Workspace => Module.Workspace;
        public string File => Path.Combine(Temp.Root, MemoirStore.FileName);
        private readonly TaskService _tasks = new();

        public NotesFixture(MemoirDocument? seed = null, bool openWorkspace = true)
        {
            if (seed is not null)
            {
                var store = new MemoirStore(Temp.Root); store.Load();
                Check(store.Save(seed, out string? error), "Seed: " + error);
            }
            Open(openWorkspace);
        }

        public void Open(bool openWorkspace = true)
        {
            Window = new Form { StartPosition = FormStartPosition.Manual, Location = new(40, 40), Size = new(1280, 820), Font = new Font("Segoe UI", 10f) };
            Module = new MemoirModule(null, (_, _) => false);
            Board = Module.CreateHomeBoard(Temp.Root, ShowWorkspace);
            Board.SetBounds(0, 0, 1000, 600);
            Window.Controls.Add(Board);
            if (openWorkspace) ShowWorkspace();
            else Board.Visible = true;
            Window.Show(); UiEvents();
        }

        /// <summary>As the Shell's Memoir tab: the workspace shows, Home hides.</summary>
        public void ShowWorkspace()
        {
            if (Module.Workspace is null)
            {
                Module.Initialize(new ModuleContext(Temp.Root, _tasks, CancellationToken.None));
                Module.Workspace!.Dock = DockStyle.Fill;
                Module.Workspace.ConfirmOverride = _ => true;
                Module.Workspace.Visible = false;
                Window.Controls.Add(Module.Workspace);
            }
            Board.Visible = false;
            Module.Workspace.Visible = true;
            UiEvents();
        }

        /// <summary>As the Shell's Home: the board shows, the workspace (if any) hides.</summary>
        public void ShowHome()
        {
            if (Module.Workspace is { } workspace) workspace.Visible = false;
            Board.Visible = true;
            UiEvents();
        }

        /// <summary>The application exit and a new start over the same data.</summary>
        public void Restart(bool openWorkspace = true)
        {
            Module.StopNotes();
            Close();
            Open(openWorkspace);
        }

        public void Close()
        {
            Window.Close(); Window.Dispose();
            Module.Dispose();
        }

        public void Dispose()
        {
            if (!Window.IsDisposed) { Module.StopNotes(); Close(); }
            _tasks.Dispose();
            Temp.Dispose();
            _context.Dispose();
        }
    }

    private static string Saved(NotesFixture f) => System.IO.File.ReadAllText(f.File);

    private static void MemoirPinShared()
    {
        MemoirDocument seed = SampleDocument(2, 2, 2);
        string plain = Encoding.UTF8.GetString(seed.ToJson());
        Check(!plain.Contains("pinned", StringComparison.Ordinal), "A file without pins must stay schema 1 as MEM-01 wrote it");
        using var f = new NotesFixture(seed);
        f.ShowHome();
        Check(f.Board.Blocks.Count == 0 && f.Board.Controls["HomeNotesEmpty"]!.Visible, "Empty board");
        f.ShowWorkspace();
        MemoirWorkspace ws = f.Workspace!;
        ws.SelectNotebook(ws.Document.Notebooks[0]); UiEvents();
        NoteBlock text = ws.Blocks.First(block => block.Note.Kind == NoteKind.Text), sticky = ws.Blocks.First(block => block.Note.Kind == NoteKind.Sticky);
        ws.TogglePin(text); ws.TogglePin(sticky); UiEvents();
        Check(f.Board.Blocks.Count == 2 && ReferenceEquals(f.Board.Blocks[0].Note, text.Note) && ReferenceEquals(f.Board.Blocks[1].Note, sticky.Note),
            "Pins are not the same notes on Home");
        Check(ws.Document.Notebooks.SelectMany(n => n.Pages).Sum(p => p.Notes.Count) == 8, "Pinning created a copy");
        Check(ws.Flush() && Saved(f).Split("\"pinned\": true").Length - 1 == 2, "Pins not saved");

        // Home edit, switch to Memoir before the delayed save: the text and its bold are there, still unsaved.
        f.ShowHome();
        NoteBlock home = f.Board.Blocks[0];
        Type(home.Editor, " z Domů");
        home.Editor.Select(home.Editor.TextLength - 6, 6); home.ToggleStyle(FontStyle.Bold); UiEvents();
        Check(f.Module.Session!.Dirty || home.ContentDirty, "Home edit not pending");
        f.ShowWorkspace();
        NoteBlock again = ws.Blocks.First(block => block.Note == text.Note);
        Check(again.Editor.Text.EndsWith(" z Domů", StringComparison.Ordinal) && f.Module.Session.Dirty, "Workspace lost the unsaved Home edit");
        again.Editor.Select(again.Editor.TextLength - 3, 3);
        Check(again.Editor.SelectionFont!.Bold, "Home formatting lost");
        Type(again.Editor, " a z Memoiru");
        f.ShowHome();
        Check(f.Board.Blocks[0].Editor.Text.EndsWith(" z Domů a z Memoiru", StringComparison.Ordinal), "Home lost the unsaved Memoir edit");
        Check(f.Module.Session.Flush() && Saved(f).Contains("z Domů a z Memoiru", StringComparison.Ordinal), "Shared edit not saved");

        // Moving the page keeps its pins (stable GUIDs); unpinning keeps the note.
        f.ShowWorkspace();
        Guid textId = text.Note.Id;
        ws.MovePage(ws.Document.Notebooks[1]); UiEvents();
        f.ShowHome();
        Check(f.Board.Blocks.Count == 2 && f.Board.Blocks[0].Note.Id == textId && ws.Document.Notebooks[1].Pages.Last().Notes.Any(n => n.Id == textId),
            "Move lost the pin");
        f.Board.Blocks[1].MenuButton.PerformClick(); UiEvents();
        f.Board.Menu.Items["HomeNotesUnpin"]!.PerformClick(); f.Board.Menu.Close(); UiEvents();
        Check(f.Board.Blocks.Count == 1 && !sticky.Note.Pinned && ws.Document.Locate(sticky.Note) is not null, "Unpin removed the note");

        // A confirmed delete of the note, its page or its notebook removes the pin with it.
        f.ShowWorkspace();
        ws.DeleteNote(ws.Blocks.First(block => block.Note.Id == textId)); UiEvents();
        Check(f.Board.Blocks.Count == 0, "Deleted note stays on Home");
        ws.TogglePin(ws.Blocks[0]); UiEvents();
        Check(f.Board.Blocks.Count == 1, "Pin");
        ws.DeletePage(); UiEvents();
        Check(f.Board.Blocks.Count == 0, "Deleted page left its pin");
        ws.TogglePin(ws.Blocks[0]); UiEvents();
        ws.DeleteNotebook(); UiEvents();
        Check(f.Board.Blocks.Count == 0 && ws.Flush() && !Saved(f).Contains("\"pinned\": true", StringComparison.Ordinal), "Deleted notebook left its pin");

        // Restart: a pinned note with its Home edit and formatting comes back on Home.
        ws.TogglePin(ws.Blocks[0]); UiEvents();
        Guid pinned = ws.Blocks[0].Note.Id;
        f.ShowHome();
        Type(f.Board.Blocks[0].Editor, " po restartu");
        f.Board.Blocks[0].Editor.Select(0, 4); f.Board.Blocks[0].ToggleStyle(FontStyle.Italic);
        f.Restart(openWorkspace: false);
        Check(f.Workspace is null && f.Board.Blocks.Count == 1 && f.Board.Blocks[0].Note.Id == pinned &&
            f.Board.Blocks[0].Editor.Text.EndsWith(" po restartu", StringComparison.Ordinal) && f.Board.Blocks[0].Note.Rtf.Contains(@"\i", StringComparison.Ordinal),
            "Pinned note after restart");

        // Closing the Memoir tab keeps Home working: edits still save through the same state.
        f.ShowWorkspace();
        Check(f.Module.PrepareCloseAsync().Result is null, "Close refused");
        f.Module.CloseAsync().GetAwaiter().GetResult();
        f.ShowHome();
        Check(f.Workspace is null && f.Board.Blocks.Count == 1, "Tab close disabled Home");
        Type(f.Board.Blocks[0].Editor, " bez záložky");
        Pump(() => !f.Module.Session!.Dirty && !f.Board.Blocks[0].ContentDirty);
        Check(Saved(f).Contains("bez záložky", StringComparison.Ordinal), "Delayed save from Home after tab close");

        // Exit from Home only (the Memoir tab never opened) saves the last Home edit.
        f.Restart(openWorkspace: false);
        Type(f.Board.Blocks[0].Editor, " jen z Domů");
        f.Module.StopNotes();
        Check(Saved(f).Contains("jen z Domů", StringComparison.Ordinal), "Exit from Home did not save");
    }

    private static void MemoirPinProtection()
    {
        MemoirDocument seed = SampleDocument(1, 1, 2);
        seed.Notebooks[0].Pages[0].Notes[0].Pinned = true;
        using (var f = new NotesFixture(seed, openWorkspace: false))
        {
            // A failed write: visible on Home and in the open Memoir tab, nothing lost, the next save succeeds.
            f.ShowWorkspace(); f.ShowHome();
            NoteBlock card = f.Board.Blocks.Single();
            Type(card.Editor, " ztracené?");
            f.Module.Session!.FailNextWrite = () => new IOException("Disk je plný.");
            Check(!f.Module.Session.Flush() && f.Module.Session.Dirty, "Failed write reported as saved");
            Label status = (Label)f.Board.Controls["HomeNotesStatus"]!, notice = (Label)f.Board.Controls["HomeNotesNotice"]!;
            Check(status.Text.Contains("chyba", StringComparison.Ordinal) && notice.Visible && notice.Text.Contains("Disk je plný", StringComparison.Ordinal),
                "Home does not show the failed write");
            Check(!Saved(f).Contains("ztracené?", StringComparison.Ordinal) && card.Note.Text.EndsWith(" ztracené?", StringComparison.Ordinal), "Edit lost");
            f.ShowWorkspace();
            Check(f.Workspace!.Blocks.First(b => b.Note == card.Note).Editor.Text.EndsWith(" ztracené?", StringComparison.Ordinal) &&
                f.Workspace.StatusText.Contains("chyba", StringComparison.Ordinal), "Workspace does not share the failure: " + f.Workspace.StatusText +
                " | " + string.Join(" / ", f.Workspace.Blocks.Select(b => b.Editor.Text)));
            Check(f.Module.Session.Flush() && Saved(f).Contains("ztracené?", StringComparison.Ordinal) && !notice.Visible, "Retry");

            // Restore freeze: every editor read-only, nothing written; a failed save refuses the freeze.
            f.ShowHome();
            Type(card.Editor, " A");
            f.Module.Session.FailNextWrite = () => new IOException("Zařízení není připraveno.");
            Check(f.Module.TryFreezeForRestore() is null && !f.Module.Session.Frozen && f.Module.Session.Dirty, "Freeze with unsaved notes");
            IDisposable freeze = f.Module.TryFreezeForRestore() ?? throw new InvalidOperationException("Freeze after a successful save refused");
            Check(card.ReadOnly && f.Workspace.Blocks.All(b => b.ReadOnly) && notice.Visible && notice.Text.Contains("obnova", StringComparison.OrdinalIgnoreCase),
                "Frozen Home stays editable");
            byte[] frozen = System.IO.File.ReadAllBytes(f.File);
            f.Module.Session.Changed(null);
            Check(!f.Module.Session.Flush() || System.IO.File.ReadAllBytes(f.File).SequenceEqual(frozen), "Frozen session wrote");
            freeze.Dispose(); UiEvents();
            Check(!card.ReadOnly && !f.Module.Session.Frozen && f.Module.SaveForBackup() is null, "Release did not unfreeze");
        }

        // Damaged data: Home shows the reason, is read-only and never writes.
        using var temp = new TestDirectory();
        string file = Path.Combine(temp.Root, MemoirStore.FileName);
        File.WriteAllText(file, "{\"schema\":1,\"notebooks\":[");
        byte[] before = File.ReadAllBytes(file);
        using var context = new UiContext();
        using var window = new Form { Size = new(900, 600) };
        var module = new MemoirModule(null, (_, _) => false);
        MemoirHomeBoard board = module.CreateHomeBoard(temp.Root, () => { });
        board.SetBounds(0, 0, 800, 400);
        window.Controls.Add(board); window.Show(); UiEvents();
        Label damaged = (Label)board.Controls["HomeNotesNotice"]!;
        Check(damaged.Visible && damaged.Text.Contains("poškozený", StringComparison.Ordinal) && module.Session!.ReadOnly, "Damaged file on Home");
        module.Session!.Changed(null);
        module.StopNotes();
        window.Close(); module.Dispose();
        Check(File.ReadAllBytes(file).SequenceEqual(before), "Damaged file written from Home");
    }

    // ---- MEM-02B -----------------------------------------------------------------------------------------------------

    private static MemoirDocument PinnedShotDocument()
    {
        MemoirDocument document = ShotDocument();
        foreach (MemoirNote note in document.Notebooks[0].Pages[0].Notes.Take(3)) note.Pinned = true;
        return document;
    }

    private sealed class HomeShell : IDisposable
    {
        private readonly UiContext _context = new();
        private readonly TaskService _tasks = new();
        private readonly List<IModule> _modules;
        private readonly ModuleHost _host;
        public TestDirectory Temp { get; } = new();
        public MemoirModule Memoir { get; }
        public MainForm Form { get; }
        public HubHome Home => Descendants(Form).OfType<HubHome>().Single();
        public string NotesDirectory => new HubPaths(Temp.Root).ModuleDirectory(BackupComponentIds.Memoir);

        public HomeShell(HomeAppearance appearance, bool dark, Size size, MemoirDocument? notes = null)
        {
            var store = new MemoirStore(NotesDirectory); store.Load();
            Check(store.Save(notes ?? PinnedShotDocument(), out string? error), "Seed: " + error);
            string shell = Path.Combine(Temp.Root, "shell");
            Directory.CreateDirectory(shell);
            File.WriteAllBytes(Path.Combine(shell, ShellSettingsStore.FileName), ShellSettingsStore.Serialize(new ShellSettings
            {
                Theme = dark ? HubTheme.Dark : HubTheme.Light, Width = size.Width, Height = size.Height, X = 40, Y = 40, Appearance = appearance
            }));
            string links = Path.Combine(Temp.Root, "links.json");
            RozcestnikIntegrationTests.CreateFile(links);
            Memoir = new MemoirModule(null, (_, _) => false);
            _modules = [new RozcestnikModule(links) { HostOwnsTray = true }, new ImageConverterModule(), new XmlFeedExplorerModule(), new KalendarModule(), Memoir, new RadimHub.Mastermind.MastermindModule(), new RadimHub.Modules.Archivist.ArchivistModule()];
            _host = new ModuleHost(_modules, new(Temp.Root), _tasks);
            Form = new MainForm(_host, _tasks, new(shell), null, null, null, new HomeNotes(Memoir, NotesDirectory));
            Form.Show(); UiEvents();
        }

        public void Dispose()
        {
            Form.Close(); Pump(() => Form.IsDisposed);
            foreach (IModule module in _modules) module.Dispose();
            Temp.Dispose();
            _context.Dispose();
        }
    }

    private static void CheckBoard(HubHome home, string state)
    {
        MemoirHomeBoard board = home.Board ?? throw new InvalidOperationException("No board: " + state);
        Rectangle b = board.Bounds;
        Check(board.Visible && board.Blocks.Count == 3 && b.Width >= 260 && b.Right <= home.ClientSize.Width + 1 && b.Left >= 0, "Board place: " + state + " " + b);
        Check(!b.IntersectsWith(home.Clock.Bounds), "Board covers the clock: " + state + $" {b} {home.Clock.Bounds}");
        if (home.Overview.Visible) Check(!b.IntersectsWith(home.Overview.Bounds), "Board covers the overview: " + state);
        // SET-03: dock tiles live in the fixed launcher bar (other coordinates); the main area scrolls under it.
        foreach (Control card in home.Cards.Cast<Control>().Concat(home.PlannedCards).Where(card => card.Visible && card.Parent == home))
            Check(!b.IntersectsWith(card.Bounds), "Board covers a card: " + state);
        foreach (NoteBlock block in board.Blocks)
            Check(block.Right <= board.Width && block.Bottom <= board.Height && block.Width >= 200, "Card outside the board: " + state);
    }

    private static readonly HomeLayoutKind[] BoardLayouts =
        [HomeLayoutKind.ClassicGrid, HomeLayoutKind.DashboardWorkspace, HomeLayoutKind.ApplicationDock, HomeLayoutKind.EditorialWorkspace];

    private static void HomeCardSizes(string? screenshots)
    {
        if (screenshots is not null) Directory.CreateDirectory(screenshots);
        foreach (bool dark in new[] { false, true })
        {
            using var shell = new HomeShell(new(Notes: true, InfoCenter: true), dark, new Size(1280, 860));
            HubHome home = shell.Home;
            foreach (HomeLayoutKind layout in BoardLayouts)
            {
                home.Mode = layout;
                foreach (HomeCardSize size in Enum.GetValues<HomeCardSize>())
                foreach (HomeCardStyle style in Enum.GetValues<HomeCardStyle>())
                {
                    home.SetCards(new(style, size));
                    Settle(home);
                    string state = $"{layout}-{style}-{size}-{(dark ? "dark" : "light")}";
                    // SET-03: in Application Dock the tiles live in the launcher bar; overlap is checked among their siblings.
                    Control[] cards = [.. home.Cards[0].Parent!.Controls.OfType<ModuleCard>(), .. home.PlannedCards];
                    Check(cards.All(c => c.Visible && c.Size == home.Cards[0].Size), "Card size mismatch " + state);
                    Check(home.PlannedCards.All(c => !c.TabStop && !c.CanSelect), "Focusable placeholder " + state);
                    CheckBoard(home, state);
                    foreach (Control card in cards)
                        Check(card.Parent!.Controls.Cast<Control>().All(other => other == card || !other.Visible ||
                            !card.Bounds.IntersectsWith(other.Bounds)), "Overlap " + card.Name + " " + state);
                    if (screenshots is null || (layout, style, size, dark) is not
                        ((HomeLayoutKind.ClassicGrid, HomeCardStyle.Classic, HomeCardSize.Standard, false) or
                         (HomeLayoutKind.DashboardWorkspace, HomeCardStyle.Watermark, HomeCardSize.Large, true) or
                         (HomeLayoutKind.ApplicationDock, HomeCardStyle.Compact, HomeCardSize.Compact, false) or
                         (HomeLayoutKind.EditorialWorkspace, HomeCardStyle.Classic, HomeCardSize.Large, true))) continue;
                    home.ScrollControlIntoView(home.PlannedCards[0]); Settle(home);
                    using Bitmap shot = Capture(shell.Form);
                    shot.Save(Path.Combine(screenshots, state + ".png"), ImageFormat.Png);
                    home.AutoScrollPosition = Point.Empty;
                }
                home.SetCards(new(HidePlanned: true)); Settle(home);
                Check(home.PlannedCards.All(c => !c.Visible) && home.Cards.All(c => c.Visible), "Hide " + layout);
            }
        }
    }

    private static void MemoirHomeLayouts()
    {
        foreach (Size size in new[] { new Size(1280, 860), new Size(900, 640) })
        foreach (bool info in new[] { false, true })
        {
            using var s = new HomeShell(new HomeAppearance(InfoCenter: info, Notes: true), dark: true, size);
            HubHome home = s.Home;
            foreach (HomeLayoutKind layout in BoardLayouts) { home.Mode = layout; Settle(home); CheckBoard(home, $"{layout} {size} info={info}"); }
        }

        using var shell = new HomeShell(new HomeAppearance(Notes: true), dark: false, new Size(1280, 860));
        HubHome h = shell.Home;
        MemoirHomeBoard board = h.Board!;
        NoteBlock[] blocks = [.. board.Blocks];
        // Typing on Home, then every layout and back: the same cards, the text kept, then saved.
        Type(blocks[1].Editor, " a sýr");
        foreach (HomeLayoutKind layout in BoardLayouts.Append(HomeLayoutKind.ClassicGrid)) { h.Mode = layout; Settle(h); }
        Check(board.Blocks.SequenceEqual(blocks) && blocks[1].Editor.Text.EndsWith(" a sýr", StringComparison.Ordinal), "A layout switch changed the board");
        Pump(() => !shell.Memoir.Session!.Dirty && !blocks[1].ContentDirty);
        Check(File.ReadAllText(Path.Combine(shell.NotesDirectory, MemoirStore.FileName)).Contains("a sýr", StringComparison.Ordinal), "Home edit not saved");

        // Hiding keeps every pin; showing again brings the same board.
        shell.Form.HomeAppearance = shell.Form.HomeAppearance with { Notes = false }; Settle(h);
        Check(!board.Visible && shell.Memoir.Session!.Document.PinnedNotes().Count() == 3, "Hiding changed the pins");
        shell.Form.HomeAppearance = shell.Form.HomeAppearance with { Notes = true }; Settle(h);
        Check(board.Visible && ReferenceEquals(h.Board, board), "Board not shown again");

        // The Settings tab stays open while Home and Memoir are used.
        shell.Form.OpenModule(HubHeader.SettingsId); UiEvents();
        shell.Form.ShowHome(); UiEvents();
        HubHeader header = Descendants(shell.Form).OfType<HubHeader>().Single();
        // Open the original note in Memoir from its card.
        blocks[0].MenuButton.PerformClick(); UiEvents();
        board.Menu.Items["HomeNotesOpen"]!.PerformClick(); board.Menu.Close(); UiEvents();
        MemoirWorkspace ws = shell.Memoir.Workspace!;
        Check(shell.Form.ActiveModuleId == "Memoir" && ws.CurrentPage!.Notes.Contains(blocks[0].Note) &&
            ws.Blocks.Single(b => b.Note == blocks[0].Note).ContainsFocus, "Open in Memoir");
        Check(header.TabOrder.Contains(HubHeader.SettingsId) && header.TabOrder.Contains("Memoir"), "Settings tab closed");
        // An edit in Memoir appears on Home after the switch, even before the save.
        Type(ws.Blocks.Single(b => b.Note == blocks[0].Note).Editor, " – z Memoiru");
        shell.Form.ShowHome(); UiEvents();
        Check(blocks[0].Editor.Text.EndsWith(" – z Memoiru", StringComparison.Ordinal), "Home does not show the Memoir edit");
    }

    private static void MemoirHomeShots(string directory)
    {
        Directory.CreateDirectory(directory);
        void Shot(HomeAppearance appearance, bool dark, Size size, IEnumerable<HomeLayoutKind> layouts)
        {
            using var s = new HomeShell(appearance, dark, size);
            foreach (HomeLayoutKind layout in layouts)
            {
                s.Home.Mode = layout; Settle(s.Home);
                string name = $"mem02-home-{HomeLayoutCatalog.Of(layout).Id}-{size.Width}x{size.Height}-{(dark ? "dark" : "light")}" +
                    (appearance.InfoCenter ? "-info" : "") + ".png";
                using (Bitmap bitmap = Capture(s.Form)) bitmap.Save(Path.Combine(directory, name), ImageFormat.Png);
                if (s.Home.Board is { } board && board.Bottom > s.Home.ClientSize.Height)
                {
                    // The board lies below the fold: a second shot scrolled to it.
                    s.Home.ScrollControlIntoView(board); Settle(s.Home);
                    using Bitmap scrolled = Capture(s.Form);
                    scrolled.Save(Path.Combine(directory, name.Replace(".png", "-board.png", StringComparison.Ordinal)), ImageFormat.Png);
                    s.Home.AutoScrollPosition = Point.Empty; Settle(s.Home);
                }
            }
        }
        Shot(new(Notes: true), true, new(1280, 860), BoardLayouts);
        Shot(new(Notes: true), false, new(1280, 860), [HomeLayoutKind.ClassicGrid, HomeLayoutKind.DashboardWorkspace]);
        Shot(new(Notes: true, InfoCenter: true), true, new(1280, 860), [HomeLayoutKind.DashboardWorkspace]);
        Shot(new(Notes: true), true, new(900, 640), [HomeLayoutKind.ClassicGrid, HomeLayoutKind.ApplicationDock]);
        Shot(new(Notes: true), false, new(900, 640), [HomeLayoutKind.EditorialWorkspace]);
    }

    // ---- MEM-02C -----------------------------------------------------------------------------------------------------

    private static T Pooled<T>(Func<Task<T>> run)
    {
        var task = Task.Run(run);
        var limit = Stopwatch.StartNew();
        while (!task.IsCompleted) { Application.DoEvents(); Thread.Sleep(5); Check(limit.Elapsed < TimeSpan.FromMinutes(2), "Timeout"); }
        return task.GetAwaiter().GetResult();
    }

    private static T OnUi<T>(Func<Task<T>> run)
    {
        var task = run();
        var limit = Stopwatch.StartNew();
        while (!task.IsCompleted) { Application.DoEvents(); Thread.Sleep(5); Check(limit.Elapsed < TimeSpan.FromMinutes(2), "Timeout"); }
        return task.GetAwaiter().GetResult();
    }

    private static void MemoirBackupRoundTrip()
    {
        using var context = new UiContext();
        using var temp = new TestDirectory();
        var paths = new HubPaths(Path.Combine(temp.Root, "hub"));
        string links = Path.Combine(temp.Root, "rozcestnik", "links.json");
        RozcestnikIntegrationTests.CreateFile(links);
        string notes = MemoirTransfer.FilePath(paths.ModuleDirectory(BackupComponentIds.Memoir));
        string settingsFile = Path.Combine(paths.ShellDirectory, ShellSettingsStore.FileName);
        var seed = new MemoirStore(paths.ModuleDirectory(BackupComponentIds.Memoir)); seed.Load();
        MemoirDocument content = PinnedShotDocument();
        MemoirDocument editor = EditorShotDocument(); // MEM-EW: a topic with subpages and a checklist
        foreach (var (_, _, note) in editor.PinnedNotes().ToArray()) note.Pinned = false;
        content.Notebooks[0].Pages.AddRange(editor.Notebooks[0].Pages);
        Check(seed.Save(content, out string? error), "Seed: " + error);
        Directory.CreateDirectory(paths.ShellDirectory);
        File.WriteAllBytes(settingsFile, ShellSettingsStore.Serialize(new ShellSettings { Appearance = new(Notes: true) }));
        ShellBackupScheduler.FirstCheck = TimeSpan.FromHours(1);

        // An archive without Memoir (Shell only) for the compatibility check below.
        string backup, shellOnly;
        byte[] saved, settings, pathfinder;
        Guid[] ids;
        var composition = ShellComposition.Start(paths, links);
        MainForm form = composition.CreateShell(new RozcestnikModule(composition.Lifecycle.EnterWriter, links));
        form.StartPosition = FormStartPosition.Manual; form.Location = new(-4000, 20);
        form.Show(); UiEvents();
        var v2 = composition.V2!;
        // As the Settings page: the V2 pages are open while a restore runs.
        var pages = v2.Pages(new SettingsWork(composition.Tasks));
        HubHome home = Descendants(form).OfType<HubHome>().Single();
        Check(home.Board is { Visible: true } && home.Board.Blocks.Count == 3, "Board in the production Shell");
        Check(v2.Engine.Registry.DefaultSelection.Contains(BackupComponentIds.Memoir) &&
            composition.Lifecycle.Planner.RegisteredTargets.Any(t => t.ComponentId == BackupComponentIds.Memoir), "Memoir not in the component catalog");

        // A Home edit not saved yet is saved before the backup (the same hook as the manual page).
        NoteBlock card = home.Board!.Blocks[0];
        Type(card.Editor, " – zálohováno");
        Check(v2.SaveNotes() is null && File.ReadAllText(notes).Contains("zálohováno", StringComparison.Ordinal), "Unsaved Home edit not saved before backup");
        saved = File.ReadAllBytes(notes);
        settings = File.ReadAllBytes(settingsFile);
        pathfinder = File.ReadAllBytes(links);
        ids = [.. MemoirDocument.FromJson(saved).Notebooks.SelectMany(n => n.Pages).SelectMany(p => p.Notes).Select(n => n.Id)];
        var review = v2.InspectSelection([BackupComponentIds.Memoir]);
        var published = Pooled(() => v2.Publish(review, false, null));
        Check(published.State == V2PublicationState.Verified, "Export " + published.State);
        backup = review.File;
        var shellReview = v2.InspectSelection([BackupComponentIds.Shell]);
        Check(Pooled(() => v2.Publish(shellReview, false, null)).State == V2PublicationState.Verified, "Shell-only export");
        shellOnly = shellReview.File;
        var archive = Pooled(() => v2.Verify(backup, CancellationToken.None));
        Check(archive.FormatVersion == 2 && !archive.IsIncomplete && archive.Components.Single().Id == BackupComponentIds.Memoir, "Archive content");

        // Changes after the backup: a Home edit, an unpin and a deleted notebook.
        Type(card.Editor, " PO ZÁLOZE");
        home.Board!.Unpin(home.Board.Blocks[2]);
        MemoirModule memoir = (MemoirModule)typeof(HomeNotes).GetProperty("Module")!.GetValue(
            typeof(MainForm).GetField("_homeNotes", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(form))!;
        memoir.Session!.Document.Notebooks.RemoveAt(2);
        memoir.Session.Changed(null, null, others: true);
        Check(memoir.Session.Flush() && !File.ReadAllBytes(notes).SequenceEqual(saved), "Change after backup");

        // Merge of an older archive keeps the local notebooks and reports the changed one as a conflict.
        var merge = Pooled(() => v2.Preview(backup, [BackupComponentIds.Memoir], RestoreMode.Merge, false, []));
        int conflicts = merge.LegacyProjection.Preview.Sum(p => p.Conflicts.Count);
        Check(conflicts == 1, "Merge conflicts: " + conflicts);
        Pooled(async () => { await merge.DisposeAsync(); return 0; });

        // Replace restores Memoir only; the other components stay byte for byte.
        var plan = Pooled(() => v2.Preview(backup, [BackupComponentIds.Memoir], RestoreMode.Replace, false, []));
        var result = OnUi(() => v2.ApplyAsync(plan, plan.ConfirmationHash, CancellationToken.None));
        Check(result.Transaction.Outcome == RestoreOutcome.Committed, "Restore " + result.Transaction.Outcome);
        Pooled(async () => { await plan.DisposeAsync(); return 0; });
        Check(File.ReadAllBytes(notes).SequenceEqual(saved), "Restored Memoir differs from the backup");
        Check(File.ReadAllBytes(settingsFile).SequenceEqual(settings) && File.ReadAllBytes(links).SequenceEqual(pathfinder), "Restore touched other components");
        Check(card.ReadOnly, "Old Home editor still writable after the commit");
        foreach (var (_, page) in pages) page.Dispose();
        Check(OnUi(() => v2.RestartAsync()), "Controlled restart");
        Pump(() => form.IsDisposed);
        Check(File.ReadAllBytes(notes).SequenceEqual(saved), "The old instance wrote over the restored notes");
        composition.Tasks.Dispose();

        // The successor shows the restored notes in Memoir and on Home: content, RTF, GUIDs, places and pins.
        var next = ShellComposition.Start(paths, links);
        MainForm successor = next.CreateShell(new RozcestnikModule(next.Lifecycle.EnterWriter, links));
        successor.StartPosition = FormStartPosition.Manual; successor.Location = new(-4000, 20);
        successor.Show(); UiEvents();
        try
        {
            HubHome restored = Descendants(successor).OfType<HubHome>().Single();
            Check(restored.Board!.Blocks.Count == 3 && restored.Board.Blocks[0].Editor.Text.EndsWith(" – zálohováno", StringComparison.Ordinal),
                "Home after restore");
            successor.OpenModule("Memoir"); UiEvents();
            MemoirDocument after = MemoirDocument.FromJson(File.ReadAllBytes(notes)), original = MemoirDocument.FromJson(saved);
            MemoirNote[] restoredNotes = [.. after.Notebooks.SelectMany(n => n.Pages).SelectMany(p => p.Notes)];
            Check(restoredNotes.Select(n => n.Id).SequenceEqual(ids) && after.Notebooks.Count == 3, "GUIDs or hierarchy");
            MemoirNote first = original.Notebooks[0].Pages[0].Notes[0], back = after.Notebooks[0].Pages[0].Notes[0];
            Check(back.Rtf == first.Rtf && back.X == first.X && back.Y == first.Y && back.Width == first.Width && back.Height == first.Height &&
                back.Pinned && back.Rtf.Contains(@"\b", StringComparison.Ordinal), "RTF, place or pin");
            MemoirPage winter = after.Notebooks[0].Pages.Single(p => p.Title == "Zazimování"), topic = after.Notebooks[0].Pages.Single(p => p.Title == "Chalupa");
            Check(winter is { Mode: PageMode.Page } && winter.ParentId == topic.Id && winter.Notes[1].Items!.Select(i => i.Done).SequenceEqual([true, true, false, false]),
                "Topic, subpage or checklist after the restore");

            // An archive without Memoir neither offers nor removes the current notes.
            Pooled(() => next.V2!.Verify(shellOnly, CancellationToken.None));
            var keep = Pooled(() => next.V2!.Preview(shellOnly, [BackupComponentIds.Shell], RestoreMode.Replace, false, []));
            Check(keep.LegacyProjection.Steps.All(step => step.Target.ComponentId != BackupComponentIds.Memoir), "Shell-only archive plans Memoir");
            Pooled(async () => { await keep.DisposeAsync(); return 0; });
            Check(Fails(() => Pooled(() => next.V2!.Preview(shellOnly, [BackupComponentIds.Memoir], RestoreMode.Replace, false, []))) is not null &&
                File.ReadAllBytes(notes).SequenceEqual(saved), "Archive without Memoir changed the notes");
        }
        finally
        {
            successor.Close(); Pump(() => successor.IsDisposed);
            next.Tasks.Dispose();
        }
    }

    private static Exception? Fails(Action run)
    {
        try { run(); return null; }
        catch (Exception error) { return error; }
    }
}
