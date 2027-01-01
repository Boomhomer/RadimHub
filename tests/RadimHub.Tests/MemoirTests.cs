using System.Drawing.Imaging;
using System.Text;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Modules.ImageConverter;
using RadimHub.Modules.Kalendar;
using RadimHub.Modules.Memoir;
using RadimHub.Modules.Memoir.Data;
using RadimHub.Modules.Memoir.UI;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.Shell;
using RadimHub.Shell.UI;

/// <summary>
/// MEM-01C–E (RH-079): Memoir store, editor, sticky notes, formatting, search and saving. Every test works in its own
/// temporary directory; no test reads or writes the personal profile.
/// </summary>
internal static partial class RadimNexusTests
{
    internal static void RegisterMemoir(Action<string, Action> run, string? screenshots)
    {
        run("MEM-01C: store – round trip, damaged, newer and invalid files block writing and stay unchanged", MemoirStoreFiles);
        run("MEM-01C: store – external change blocks, a failed write keeps the last valid file and the next write succeeds", MemoirStoreFailures);
        run("MEM-01E: search – names, titles and plain text, case and accents ignored, never RTF control words", MemoirSearchText);
        run("MEM-01C/D: notebooks and pages – create, rename, move a page, delete with confirmation", MemoirStructure);
        run("MEM-01D/E: notes – text and sticky, typing, formatting, colour, move and resize survive a restart", MemoirNotesRestart);
        run("MEM-01E: autosave after the delay, save on page change, failed save keeps edits and reports", MemoirSaving);
        run("MEM-01C: damaged file opens read-only with a notice and is never written", MemoirReadOnly);
        run("MEM-01C: Shell – Memoir card in Organizace a plánování, tab keeps its page, close saves, version from csproj", MemoirShell);
        if (screenshots is not null) run("MEM-01D: capture Memoir and Home in both themes and two window sizes", () => MemoirShots(screenshots));
        RegisterMemoirHome(run, screenshots);
        RegisterMemoirEditor(run, screenshots);
        RegisterMemoirFixes(run, screenshots);
        RegisterMemoir030(run, screenshots);
        RegisterMemoir040(run, screenshots);
        BackupLab.RegisterMemoirMedia(run);
    }

    // ---- Data ------------------------------------------------------------------------------------------------------

    private static MemoirDocument SampleDocument(int notebooks = 2, int pages = 2, int notes = 2)
    {
        var document = new MemoirDocument();
        for (int n = 0; n < notebooks; n++)
        {
            var notebook = new MemoirNotebook { Name = $"Blok {n + 1}" };
            for (int p = 0; p < pages; p++)
            {
                var page = new MemoirPage { Title = $"Stránka {n + 1}.{p + 1}", Modified = DateTimeOffset.Now };
                for (int i = 0; i < notes; i++)
                {
                    bool sticky = i % 2 == 1;
                    string text = $"Poznámka {n + 1}.{p + 1}.{i + 1} – příliš žluťoučký kůň";
                    page.Notes.Add(new MemoirNote
                    {
                        Kind = sticky ? NoteKind.Sticky : NoteKind.Text, Color = sticky ? MemoirDocument.StickyColors[(n + p + i) % 6] : null,
                        Title = i == 0 ? "Nadpis " + (p + 1) : null, Text = text,
                        Rtf = @"{\rtf1\ansi\deff0{\fonttbl{\f0 Segoe UI;}}\f0\fs21 " + text.Replace("–", "-") + @"\par}",
                        X = 24 + 300 * i, Y = 24 + 40 * i, Width = sticky ? 240 : 320, Height = 200
                    });
                }
                notebook.Pages.Add(page);
            }
            document.Notebooks.Add(notebook);
        }
        return document;
    }

    private static void MemoirStoreFiles()
    {
        using var temp = new TestDirectory();
        var store = new MemoirStore(temp.Root);
        MemoirLoad empty = store.Load();
        Check(empty.CanSave && empty.Document.Notebooks.Count == 0 && !File.Exists(store.FilePath), "Missing file should load empty without writing");
        MemoirDocument document = SampleDocument(5, 4, 3);
        Check(store.Save(document, out string? error), "Save failed: " + error);
        MemoirDocument loaded = new MemoirStore(temp.Root).Load().Document;
        Check(Encoding.UTF8.GetString(loaded.ToJson()) == Encoding.UTF8.GetString(document.ToJson()), "Round trip changed the data");
        Check(loaded.Notebooks.Sum(n => n.Pages.Count) == 20 && loaded.Notebooks.SelectMany(n => n.Pages).Sum(p => p.Notes.Count) == 60,
            "Representative volume not kept");

        foreach (var (content, expected) in new (string, string)[]
        {
            ("{ broken", "poškozený"),
            ($"{{\"schema\":{MemoirDocument.Schema + 1},\"notebooks\":[]}}", "novější formát"),
            ("{\"schema\":1,\"notebooks\":[{\"id\":\"00000000-0000-0000-0000-000000000000\",\"name\":\"A\",\"pages\":[]}]}", "poškozený"),
            ("{\"schema\":1,\"notebooks\":[{\"id\":\"" + Guid.NewGuid() + "\",\"name\":\"A\",\"pages\":[{\"id\":\"" + Guid.NewGuid() +
                "\",\"title\":\"P\",\"modified\":\"2026-12-14T10:00:00+01:00\",\"notes\":[{\"id\":\"" + Guid.NewGuid() +
                "\",\"kind\":\"sticky\",\"rtf\":\"\",\"text\":\"\",\"color\":\"black\",\"x\":0,\"y\":0,\"width\":200,\"height\":120}]}]}]}", "poškozený")
        })
        {
            File.WriteAllText(store.FilePath, content);
            byte[] before = File.ReadAllBytes(store.FilePath);
            var blocked = new MemoirStore(temp.Root);
            MemoirLoad load = blocked.Load();
            Check(!load.CanSave && load.Error!.Contains(expected, StringComparison.Ordinal), "Unexpected load result: " + load.Error);
            Check(!blocked.Save(SampleDocument(), out string? refused) && refused is not null, "A blocked store saved");
            Check(File.ReadAllBytes(store.FilePath).SequenceEqual(before), "A blocked file was changed");
        }
    }

    private static void MemoirStoreFailures()
    {
        using var temp = new TestDirectory();
        var store = new MemoirStore(temp.Root);
        store.Load();
        Check(store.Save(SampleDocument(), out _), "Seed");
        byte[] valid = File.ReadAllBytes(store.FilePath);
        store.FailNextWrite = () => new IOException("Disk je plný.");
        MemoirDocument changed = SampleDocument(3);
        Check(!store.Save(changed, out string? error) && error!.Contains("Disk je plný", StringComparison.Ordinal), "Write failure not reported");
        Check(File.ReadAllBytes(store.FilePath).SequenceEqual(valid) && store.CanSave, "Failed write changed the file or blocked the store");
        Check(store.Save(changed, out _) && new MemoirStore(temp.Root).Load().Document.Notebooks.Count == 3, "Retry did not save");

        // Another program changes the file: the next write is refused and the foreign content stays.
        File.WriteAllText(store.FilePath, Encoding.UTF8.GetString(SampleDocument(1).ToJson()));
        byte[] foreign = File.ReadAllBytes(store.FilePath);
        Check(!store.Save(SampleDocument(4), out string? refused) && refused!.Contains("jiný program", StringComparison.Ordinal) && !store.CanSave,
            "External change not detected");
        Check(File.ReadAllBytes(store.FilePath).SequenceEqual(foreign), "External change overwritten");

        // The shared restore gate refuses the current write only.
        var gated = new MemoirStore(Path.Combine(temp.Root, "gated"), () => throw new InvalidOperationException("Obnova"));
        gated.Load();
        Check(!gated.Save(SampleDocument(), out string? gate) && gate!.Contains("obnovou", StringComparison.Ordinal) && gated.CanSave, "Gate refusal");
    }

    private static void MemoirSearchText()
    {
        MemoirDocument document = SampleDocument(2, 2, 2);
        Check(document.Search("PRILIS ZLUTOUCKY").Count == 8, "Accent and case insensitive text search");
        Check(document.Search("fonttbl").Count == 0 && document.Search("rtf1").Count == 0, "Search matched RTF control words");
        Check(document.Search("blok 2").Single().Note is null, "Notebook name search");
        Check(document.Search("Stránka 1.2").Single().Page!.Title == "Stránka 1.2", "Page title search");
        Check(document.Search("Nadpis 2").All(hit => hit.Note?.Title == "Nadpis 2") && document.Search("Nadpis 2").Count == 2, "Note title search");
        Check(document.Search("   ").Count == 0, "Blank query");
    }

    // ---- UI --------------------------------------------------------------------------------------------------------

    private sealed class MemoirFixture : IDisposable
    {
        private readonly UiContext _context = new();
        public TestDirectory Temp { get; } = new();
        public Form Window { get; private set; } = null!;
        public MemoirWorkspace Workspace { get; private set; } = null!;
        public Queue<string?> Answers { get; } = new();
        public bool ConfirmAnswer { get; set; } = true;
        public List<string> Confirmations { get; } = [];

        public MemoirFixture(bool dark = true, Size? size = null) => Open(dark, size);

        public void Open(bool dark = true, Size? size = null)
        {
            Window = new Form { StartPosition = FormStartPosition.Manual, Location = new(40, 40), Size = size ?? new Size(1280, 820), Font = new Font("Segoe UI", 10f) };
            Workspace = new MemoirWorkspace(Temp.Root) { Dock = DockStyle.Fill };
            Workspace.PromptOverride = (_, value) => Answers.Count > 0 ? Answers.Dequeue() : value;
            Workspace.ConfirmOverride = text => { Confirmations.Add(text); return ConfirmAnswer; };
            Workspace.ApplyTheme(dark);
            Window.Controls.Add(Workspace);
            Window.Show(); UiEvents();
        }

        /// <summary>Simulates closing and reopening the module: stop (saves), dispose, and a new workspace over the same data.</summary>
        public void Restart(bool dark = true)
        {
            Workspace.Stop();
            Close();
            Open(dark);
        }

        public void Close()
        {
            Window.Close(); Window.Dispose();
        }

        public T Find<T>(string name) where T : Control => (T)Window.Controls.Find(name, true).Single();
        public void Click(string name) { Find<Button>(name).PerformClick(); UiEvents(); }

        public void Dispose()
        {
            if (!Window.IsDisposed) { Workspace.Stop(); Close(); }
            Temp.Dispose();
            _context.Dispose();
        }
    }

    private static void Type(RichTextBox editor, string text)
    {
        editor.Focus();
        editor.SelectionStart = editor.TextLength;
        editor.SelectedText = text;
        UiEvents();
    }

    private static void MemoirStructure()
    {
        using var f = new MemoirFixture();
        Check(f.Workspace.CurrentNotebook is null && !f.Find<Button>("MemoirAddText").Enabled && f.Find<Control>("MemoirEmpty").Visible, "Empty state");
        f.Answers.Enqueue("Práce"); f.Click("MemoirAddNotebook");
        f.Answers.Enqueue("Domácnost"); f.Click("MemoirAddNotebook");
        MemoirDocument document = f.Workspace.Document;
        Check(document.Notebooks.Select(n => n.Name).SequenceEqual(["Práce", "Domácnost"]) && f.Workspace.CurrentNotebook!.Name == "Domácnost" &&
            f.Workspace.CurrentPage!.Title == "Nová stránka", "Notebooks with a first page not created");
        f.Answers.Enqueue("Nákupy"); ClickPlus(f.Workspace.Tree, f.Workspace.CurrentNotebook!);
        Check(f.Workspace.CurrentNotebook!.Pages.Count == 2 && f.Workspace.CurrentPage!.Title == "Nákupy", "Page not created");
        f.Answers.Enqueue(null); ClickPlus(f.Workspace.Tree, f.Workspace.CurrentNotebook!);
        Check(f.Workspace.CurrentNotebook!.Pages.Count == 2, "Cancelled prompt created a page");
        NoteBlock note = f.Workspace.AddNote(NoteKind.Text)!;
        Type(note.Editor, "Mléko, chléb");

        // Rename by F2, move the page to the other notebook, it keeps its notes and IDs.
        Guid pageId = f.Workspace.CurrentPage!.Id, noteId = note.Note.Id;
        f.Workspace.Tree.Focus();
        f.Answers.Enqueue("Nákupy na víkend");
        SendMessage(f.Workspace.Tree.Handle, 0x100, (nint)Keys.F2, 0); UiEvents();
        Check(f.Workspace.CurrentPage.Title == "Nákupy na víkend", "F2 rename");
        f.Workspace.MovePage(document.Notebooks[0]);
        Check(f.Workspace.CurrentNotebook == document.Notebooks[0] && f.Workspace.CurrentPage.Id == pageId &&
            document.Notebooks[0].Pages.Any(p => p.Id == pageId) && document.Notebooks[1].Pages.All(p => p.Id != pageId) &&
            f.Workspace.CurrentPage.Notes.Single().Id == noteId && f.Workspace.Blocks.Single().Editor.Text == "Mléko, chléb", "Page move lost content");

        // Deleting asks; a refusal keeps everything.
        f.ConfirmAnswer = false;
        f.Workspace.Tree.Focus();
        SendMessage(f.Workspace.Tree.Handle, 0x100, (nint)Keys.Delete, 0); UiEvents();
        Check(f.Confirmations.Count == 1 && document.Notebooks[0].Pages.Any(p => p.Id == pageId), "Refused page delete removed it");
        f.ConfirmAnswer = true;
        SendMessage(f.Workspace.Tree.Handle, 0x100, (nint)Keys.Delete, 0); UiEvents();
        Check(document.Notebooks[0].Pages.All(p => p.Id != pageId) && f.Workspace.CurrentPage?.Title == "Nová stránka", "Page delete");
        f.Workspace.SelectNotebook(document.Notebooks[1]);
        var menu = (ContextMenuStrip)typeof(MemoirWorkspace).GetField("_notebookMenu", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(f.Workspace)!;
        menu.Items["MemoirDeleteNotebook"]!.PerformClick(); UiEvents();
        Check(document.Notebooks.Select(n => n.Name).SequenceEqual(["Práce"]) && f.Workspace.CurrentNotebook == document.Notebooks[0], "Notebook delete");
        f.Answers.Enqueue("Práce a projekty");
        menu.Items["MemoirRenameNotebook"]!.PerformClick(); UiEvents();
        Check(document.Notebooks[0].Name == "Práce a projekty" &&
            f.Workspace.Tree.Nodes.Cast<TreeNode>().Single().Text == "Práce a projekty", "Notebook rename");

        f.Restart();
        MemoirDocument reloaded = f.Workspace.Document;
        Check(reloaded.Notebooks.Single().Name == "Práce a projekty" && reloaded.Notebooks[0].Pages.Single().Title == "Nová stránka", "Structure not saved");
    }

    private static void MemoirNotesRestart()
    {
        using var f = new MemoirFixture();
        f.Answers.Enqueue("Deník"); f.Click("MemoirAddNotebook");
        f.Click("MemoirModeBoard");
        NoteBlock text = f.Workspace.AddNote(NoteKind.Text)!;
        Type(text.Editor, "Důležité: zavolat");
        text.TitleBox.Text = "Úkoly"; UiEvents();
        text.Editor.Select(0, 9);
        text.ToggleStyle(FontStyle.Bold);
        text.Editor.Select(10, 7);
        SendMessage(text.Editor.Handle, 0x100, (nint)Keys.ControlKey, 0);
        text.ToggleStyle(FontStyle.Italic);
        text.Editor.Select(text.Editor.TextLength, 0);
        Type(text.Editor, "\nmléko\nchléb");
        text.Editor.Select(text.Editor.Text.IndexOf("mléko", StringComparison.Ordinal), 11);
        text.ToggleBullet();
        NoteBlock sticky = f.Workspace.AddNote(NoteKind.Sticky)!;
        Type(sticky.Editor, "Lístek na lednici");
        f.Workspace.SetColor(sticky, "blue");

        // Move by the grip and resize by the corner, as a mouse would.
        Point grip = new(8, 10);
        int scale = sticky.DeviceDpi / 96;
        SendMessage(sticky.Handle, 0x201, 1, MakeLParam(grip.X, grip.Y));
        SendMessage(sticky.Handle, 0x200, 1, MakeLParam(grip.X + 150, grip.Y + 90));
        SendMessage(sticky.Handle, 0x202, 0, MakeLParam(grip.X + 150, grip.Y + 90)); UiEvents();
        Point corner = new(sticky.Width - 4, sticky.Height - 4);
        SendMessage(sticky.Handle, 0x201, 1, MakeLParam(corner.X, corner.Y));
        SendMessage(sticky.Handle, 0x200, 1, MakeLParam(corner.X + 60, corner.Y + 40));
        SendMessage(sticky.Handle, 0x202, 0, MakeLParam(corner.X + 60, corner.Y + 40)); UiEvents();
        MemoirNote placed = sticky.Note;
        Check(placed.X == 24 + 28 + 150 / scale && placed.Y == 24 + 28 + 90 / scale && placed.Width == 300 && placed.Height == 240,
            $"Move or resize not stored: {placed.X},{placed.Y} {placed.Width}×{placed.Height}");
        // Typing never moves a block.
        Point before = text.Location;
        Type(text.Editor, "\nDalší řádek");
        Check(text.Location == before, "Typing moved the block");

        Guid textId = text.Note.Id, stickyId = sticky.Note.Id;
        f.Restart(dark: false);
        MemoirNote[] notes = [.. f.Workspace.CurrentPage!.Notes];
        NoteBlock again = f.Workspace.Blocks.Single(b => b.Note.Id == textId);
        Check(again.Note.Kind == NoteKind.Text && again.Note.Title == "Úkoly" && again.Editor.Text.StartsWith("Důležité: zavolat", StringComparison.Ordinal) &&
            again.Note.Rtf.Contains(@"\b", StringComparison.Ordinal) && again.Note.Rtf.Contains(@"\i", StringComparison.Ordinal) &&
            again.Note.Rtf.Contains(@"\pn", StringComparison.Ordinal), "Text, title or formatting lost: " + again.Note.Rtf);
        again.Editor.Select(0, 3);
        Check(again.Editor.SelectionFont!.Bold && !again.Editor.SelectionFont.Italic, "Bold not restored");
        again.Editor.Select(again.Editor.Text.IndexOf("mléko", StringComparison.Ordinal), 2);
        Check(again.Editor.SelectionBullet, "Bullet not restored");
        NoteBlock stickyAgain = f.Workspace.Blocks.Single(b => b.Note.Id == stickyId);
        Check(stickyAgain.Note.Kind == NoteKind.Sticky && stickyAgain.Note.Color == "blue" && stickyAgain.Editor.Text == "Lístek na lednici" &&
            stickyAgain.Note.X == placed.X && stickyAgain.Note.Y == placed.Y && stickyAgain.Note.Width == 300 && stickyAgain.Note.Height == 240 &&
            stickyAgain.Bounds.Size == new Size(300 * scale, 240 * scale), "Sticky colour, position or size lost");
        // Theme switch recolours text without marking the notes changed.
        Check(!f.Workspace.Dirty && again.Editor.SelectionColor.ToArgb() == RadimHub.Controls.ControlTokens.Light.Text.ToArgb(), "Theme text colour");
        f.Workspace.ApplyTheme(true); UiEvents();
        Check(!f.Workspace.Dirty, "Theme change marked notes changed");

        // Deleting a note does not ask, it can be taken back.
        f.Workspace.DeleteNote(stickyAgain);
        Check(f.Confirmations.Count == 0 && f.Workspace.Blocks.Count == 1 && f.Workspace.CurrentPage.Notes.Count == 1, "Note delete");
        // Paste inserts text only.
        Clipboard.SetText("vložený text");
        again.Editor.Select(again.Editor.TextLength, 0);
        SendMessage(again.Editor.Handle, 0x100, (nint)Keys.ControlKey, 0);
        typeof(NoteBlock).GetMethod("EditorKeyDown", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(again, [again.Editor, new KeyEventArgs(Keys.Control | Keys.V)]);
        Check(again.Editor.Text.EndsWith("vložený text", StringComparison.Ordinal), "Plain paste");
        Check(f.Workspace.Flush() && notes.Length == 2, "Final save");
    }

    private static void MemoirSaving()
    {
        using var f = new MemoirFixture();
        f.Answers.Enqueue("Blok"); f.Click("MemoirAddNotebook");
        Check(f.Workspace.Flush(), "Seed save");
        string file = f.Workspace.Store.FilePath;
        NoteBlock note = f.Workspace.AddNote(NoteKind.Text)!;
        Type(note.Editor, "Automaticky");
        Check(f.Workspace.Dirty && f.Workspace.StatusText == "Neuloženo", "Pending state not shown");
        Check(!File.ReadAllText(file).Contains("Automaticky", StringComparison.Ordinal), "Saved on every key press");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Pump(() => !f.Workspace.Dirty);
        Check(watch.ElapsedMilliseconds >= MemoirWorkspace.SaveDelay - 100 && File.ReadAllText(file).Contains("Automaticky", StringComparison.Ordinal) &&
            f.Workspace.StatusText.StartsWith("Uloženo", StringComparison.Ordinal), "Autosave");

        // A page change saves at once.
        f.Answers.Enqueue("Druhá"); ClickPlus(f.Workspace.Tree, f.Workspace.CurrentNotebook!);
        MemoirPage second = f.Workspace.CurrentPage!;
        NoteBlock other = f.Workspace.AddNote(NoteKind.Sticky)!;
        Type(other.Editor, "Před přepnutím");
        f.Workspace.OpenPage(f.Workspace.CurrentNotebook!.Pages[0]); UiEvents();
        Check(!f.Workspace.Dirty && File.ReadAllText(file).Contains("Před přepnutím", StringComparison.Ordinal), "Page change did not save");

        // A failing disk: nothing is claimed saved, the edit stays, the next attempt succeeds.
        byte[] valid = File.ReadAllBytes(file);
        f.Workspace.Store.FailNextWrite = () => new IOException("Zařízení není připraveno.");
        NoteBlock first = f.Workspace.Blocks.Single();
        Type(first.Editor, " – po chybě");
        Check(!f.Workspace.Flush() && f.Workspace.Dirty && f.Workspace.StatusText.Contains("chyba", StringComparison.Ordinal) &&
            f.Find<Label>("MemoirNotice").Visible && f.Find<Label>("MemoirNotice").Text.Contains("Zařízení není připraveno", StringComparison.Ordinal),
            "Failure not reported");
        Check(File.ReadAllBytes(file).SequenceEqual(valid) && first.Editor.Text.EndsWith("po chybě", StringComparison.Ordinal), "Failure lost data or wrote");
        f.Workspace.Store.FailNextWrite = () => new IOException("Zařízení není připraveno.");
        Check(f.Workspace.PrepareClose() is { } reason && reason.Contains("zůstává otevřená", StringComparison.Ordinal), "Close after failure not refused");
        Check(f.Workspace.Flush() && !f.Find<Label>("MemoirNotice").Visible && File.ReadAllText(file).Contains("po chybě", StringComparison.Ordinal), "Retry");
        Check(f.Workspace.PrepareClose() is null, "Clean close refused");

        // Shutdown with a failing save offers the changed text.
        string? offered = null;
        using var temp = new TestDirectory();
        var module = new MemoirModule(null, (text, _) => { offered = text; return false; });
        module.Initialize(new ModuleContext(temp.Root, new TaskService(), CancellationToken.None));
        module.ApplyTheme(HubTheme.Dark);
        MemoirWorkspace screen = module.Workspace!;
        screen.PromptOverride = (_, value) => "Nouze";
        ((Button)screen.Controls.Find("MemoirAddNotebook", true).Single()).PerformClick();
        screen.Flush();
        Type(screen.AddNote(NoteKind.Text)!.Editor, "Neztratit");
        screen.Store.FailNextWrite = () => new IOException("Selhání");
        module.ShutdownAsync(CancellationToken.None).GetAwaiter().GetResult();
        Check(offered is not null && offered.Contains("Neztratit", StringComparison.Ordinal), "Unsaved text not offered at shutdown");
        module.Dispose();
        _ = second;
    }

    private static void MemoirReadOnly()
    {
        using var temp = new TestDirectory();
        string file = Path.Combine(temp.Root, MemoirStore.FileName);
        File.WriteAllText(file, "{\"schema\":1,\"notebooks\":[");
        byte[] before = File.ReadAllBytes(file);
        using var context = new UiContext();
        using var window = new Form { Size = new(1100, 700) };
        var workspace = new MemoirWorkspace(temp.Root) { Dock = DockStyle.Fill };
        window.Controls.Add(workspace); window.Show(); UiEvents();
        Label notice = (Label)window.Controls.Find("MemoirNotice", true).Single();
        Check(notice.Visible && notice.Text.Contains("poškozený", StringComparison.Ordinal) && notice.Text.Contains(file, StringComparison.Ordinal), "Notice");
        Check(!((Button)window.Controls.Find("MemoirAddNotebook", true).Single()).Enabled, "Damaged file allows editing");
        workspace.Stop(); window.Close();
        Check(File.ReadAllBytes(file).SequenceEqual(before), "Damaged file written");
    }

    private static void MemoirShell()
    {
        using var context = new UiContext();
        using var temp = new TestDirectory();
        string links = Path.Combine(temp.Root, "links.json");
        RozcestnikIntegrationTests.CreateFile(links);
        using var tasks = new TaskService();
        using var rozcestnik = new RozcestnikModule(links); using var image = new ImageConverterModule(); using var calendar = new KalendarModule();
        using var xml = new XmlFeedExplorerModule(); using var memoir = new MemoirModule();
        using var host = new ModuleHost([rozcestnik, image, xml, calendar, memoir], new(temp.Root), tasks);
        using var form = new MainForm(host, tasks, new(Path.Combine(temp.Root, "shell")));
        try
        {
            form.Size = new Size(1280, 860); form.Show(); UiEvents();
            HubHome home = Descendants(form).OfType<HubHome>().Single();
            ModuleCard card = home.Cards.Single(c => c.Module.Id == "Memoir");
            Label heading = home.Controls.OfType<Label>().Single(label => label.Text == "Organizace a plánování");
            Check(card.Visible && card.Top > heading.Top && card.Module.Version == ComponentVersion.Of(typeof(MemoirModule)) && card.Module.Name == "Memoir", "Memoir card");
            Check(home.PlannedCards.All(planned => planned.Module.Id != "Memoir"), "Memoir also shown as a placeholder");
            card.PerformClick(); UiEvents();
            Check(form.ActiveModuleId == "Memoir", "Card did not open Memoir");
            MemoirWorkspace workspace = memoir.Workspace!;
            workspace.PromptOverride = (_, value) => "Shell";
            ((Button)workspace.Controls.Find("MemoirAddNotebook", true).Single()).PerformClick(); UiEvents();
            Type(workspace.AddNote(NoteKind.Sticky)!.Editor, "Zachovat");
            form.ShowHome(); UiEvents();
            form.OpenModule("Memoir"); UiEvents();
            Check(ReferenceEquals(memoir.Workspace, workspace) && workspace.Blocks.Single().Editor.Text == "Zachovat", "Tab switch lost the page");
            Task<bool> closing = form.CloseModulesAsync(["Memoir"]);
            Pump(() => closing.IsCompleted);
            Check(closing.Result && memoir.Workspace is null, "Tab did not close");
            string saved = File.ReadAllText(Path.Combine(temp.Root, "Modules", "Memoir", MemoirStore.FileName));
            Check(saved.Contains("Zachovat", StringComparison.Ordinal), "Tab close did not save");
            form.OpenModule("Memoir"); UiEvents();
            Check(memoir.Workspace!.Blocks.Single().Editor.Text == "Zachovat", "Reopen did not load the saved page");
        }
        finally { form.Close(); Pump(() => form.IsDisposed); }
    }

    // ---- Screenshots -----------------------------------------------------------------------------------------------

    private static void MemoirShots(string directory)
    {
        Directory.CreateDirectory(directory);
        foreach (bool dark in new[] { true, false })
        foreach (Size size in new[] { new Size(1280, 820), new Size(840, 560) })
        {
            using var f = new MemoirFixture(dark, size);
            var seed = new MemoirStore(f.Temp.Root); seed.Load();
            Check(seed.Save(ShotDocument(), out string? seedError), "Screenshot data: " + seedError);
            f.Close(); f.Open(dark, size);
            NoteBlock text = f.Workspace.Blocks.First(b => b.Note.Kind == NoteKind.Text);
            text.Editor.Select(0, 0); text.Editor.Focus(); UiEvents();
            string name = $"mem01-memoir-{size.Width}x{size.Height}-{(dark ? "dark" : "light")}.png";
            using (Bitmap bitmap = Capture(f.Window)) bitmap.Save(Path.Combine(directory, name), ImageFormat.Png);
            if (size.Width == 1280)
            {
                f.Workspace.SearchBox.Text = "lednice";
                f.Workspace.RunSearch(); UiEvents();
                using (Bitmap bitmap = Capture(f.Window)) bitmap.Save(Path.Combine(directory, $"mem01-memoir-search-{(dark ? "dark" : "light")}.png"), ImageFormat.Png);
                f.Workspace.Results.Close();
            }
        }
    }

    private static MemoirDocument ShotDocument()
    {
        var document = new MemoirDocument();
        string Rtf(string body) => @"{\rtf1\ansi\ansicpg1250\deff0{\fonttbl{\f0 Segoe UI;}}\f0\fs21 " + body + @"\par}";
        var home = new MemoirNotebook { Name = "Domácnost" };
        var page = new MemoirPage { Title = "Týdenní plán", Modified = DateTimeOffset.Now };
        page.Notes.Add(new MemoirNote { Kind = NoteKind.Text, Title = "Úkoly", X = 24, Y = 24, Width = 380, Height = 230,
            Text = "Zavolat instalatérovi\nObjednat dřevo\nNákup na víkend",
            Rtf = Rtf(@"{\b Zavolat instalat\'e9rovi}\par{\pntext\'b7\tab}{\*\pn\pnlvlblt\pnf1\pnindent0{\pntxtb\'b7}}\fi-200\li200 Objednat d\'f8evo\par{\pntext\'b7\tab}N\'e1kup na v\'edkend") });
        page.Notes.Add(new MemoirNote { Kind = NoteKind.Sticky, Color = "yellow", Title = "Lednice", X = 430, Y = 24, Width = 240, Height = 200,
            Text = "Mléko, máslo, vejce", Rtf = Rtf(@"Ml\'e9ko, m\'e1slo, vejce") });
        page.Notes.Add(new MemoirNote { Kind = NoteKind.Sticky, Color = "blue", X = 430, Y = 250, Width = 240, Height = 170,
            Text = "Servis auta ve čtvrtek", Rtf = Rtf(@"Servis auta ve {\i \'e8tvrtek}") });
        page.Notes.Add(new MemoirNote { Kind = NoteKind.Text, Title = "Poznámky", X = 24, Y = 280, Width = 380, Height = 160,
            Text = "Lepší je psát krátce a jasně.", Rtf = Rtf(@"Lep\'9a\'ed je ps\'e1t {\ul kr\'e1tce} a jasn\'ec.") });
        home.Pages.Add(page);
        home.Pages.Add(new MemoirPage { Title = "Recepty", Modified = DateTimeOffset.Now.AddDays(-3) });
        home.Pages.Add(new MemoirPage { Title = "Zahrada", Modified = DateTimeOffset.Now.AddDays(-9) });
        document.Notebooks.Add(home);
        document.Notebooks.Add(new MemoirNotebook { Name = "Práce", Pages = [new MemoirPage { Title = "Porady", Modified = DateTimeOffset.Now }] });
        document.Notebooks.Add(new MemoirNotebook { Name = "Cestování", Pages = [new MemoirPage { Title = "Itálie 2027", Modified = DateTimeOffset.Now }] });
        return document;
    }
}
