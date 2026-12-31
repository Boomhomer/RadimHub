using System.Drawing.Imaging;
using System.Text;
using RadimHub.Modules.Memoir.Data;
using RadimHub.Modules.Memoir.UI;

/// <summary>MEM-040, block B: files, links and callouts.</summary>
internal static partial class RadimNexusTests
{
    private static void RegisterMemoir040Files(Action<string, Action> run, string? screenshots)
    {
        run("MEM-040-B data: file, link and callout in schema 3 and in the backup, refused fields, search", RichRules);
        run("MEM-040-B targets: addresses, drives and shares are links, anything else is refused", LinkTargets);
        run("MEM-040-B files: stored once, opened, saved with the same content after the original is gone, undo, missing content", FilesOnPage);
        run("MEM-040-B files: programs are not started, a large file or a folder becomes a link, a full gigabyte is told once", FileLimits);
        run("MEM-040-B links: opened by one click, never after a drag, edited, a missing target, a program opens its folder", LinksOpen);
        run("MEM-040-B board and Home: rows keep their height, move, resize and open", RowsOnBoardAndHome);
        run("MEM-040-B callouts: kind, heading, undo, page and board, restart", Callouts);
        run("MEM-040-B slash: a file, a link and a callout take the place of the empty note", RichBySlash);
        if (screenshots is not null) run("MEM-040-B: capture images", () => RichShots(screenshots));
    }

    private static readonly byte[] Pdf = [.. "%PDF-1.4 "u8, .. Enumerable.Range(0, 5000).Select(i => (byte)(i * 7))];

    private static void RichRules()
    {
        var file = new MemoirMedia(AnySha, "Nabídka obklady.pdf", "pdf", 1_887_437, 0, 0);
        MemoirNote File(MemoirMedia? media) => new() { Kind = NoteKind.File, Width = 336, Height = 54, Media = media };
        MemoirNote Link(string? target) => new() { Kind = NoteKind.Link, Title = "Vana", Width = 336, Height = 54, Target = target };
        MemoirNote Box(CalloutKind? kind) => new() { Kind = NoteKind.Callout, Title = "Pozor", Text = "Přeměřit výklenek", Width = 336, Height = 110, Callout = kind };
        MemoirDocument With(params MemoirNote[] notes)
        {
            var document = new MemoirDocument();
            document.Notebooks.Add(new MemoirNotebook { Name = "Blok", Pages = { new MemoirPage { Title = "Stránka", Notes = [.. notes] } } });
            MemoirDocument.DeriveTexts(document);
            return document;
        }
        MemoirDocument all = With([File(file), File(file with { Name = "BEZTYPU", Type = "" }), Link("https://obchod.example/vany/rohova-160"), Link(@"D:\Foto\Koupelna"), .. Enum.GetValues<CalloutKind>().Select(kind => Box(kind))]);
        byte[] json = all.ToJson();
        Check(MemoirDocument.FromJson(json).ToJson().SequenceEqual(json), "Schema 3 round trip");
        Check(MemoirTransfer.ToDocument(MemoirTransfer.ToPortable(all)).ToJson().SequenceEqual(json), "Portable round trip");
        Check(all.Search("obklady").Count == 1 && all.Search("ROHOVA").Count == 1 && all.Search("foto").Count == 1 && all.Search("vyklenek").Count == 5, "Search");
        foreach (var (name, note) in new (string, MemoirNote)[]
        {
            ("file without content", File(null)), ("file with pixels", File(file with { Width = 5, Height = 5 })), ("type with a path", File(file with { Type = @"p\d" })),
            ("link without a target", Link(null)), ("script", Link("javascript:alert(1)")), ("callout without a kind", Box(null)), ("unknown callout", Box((CalloutKind)9)),
            ("target in a text", new MemoirNote { Width = 300, Height = 200, Target = "https://a.cz" }), ("low text", new MemoirNote { Width = 300, Height = 54 }),
            ("kind in a text", new MemoirNote { Width = 300, Height = 200, Callout = CalloutKind.Tip }), ("content in a link", new MemoirNote { Kind = NoteKind.Link, Width = 300, Height = 54, Target = "https://a.cz", Media = file })
        }) Check(Refused(With(note)), "Accepted: " + name);
    }

    private static void LinkTargets()
    {
        foreach (var (typed, stored) in new (string, string?)[]
        {
            ("https://a.cz/x?y=1", "https://a.cz/x?y=1"), (" www.a.cz ", "https://www.a.cz"), ("obchod.example/vany", "https://obchod.example/vany"), (@"""C:\Moje věci\a.pdf""", @"C:\Moje věci\a.pdf"),
            ("D:/Foto", @"D:\Foto"), ("file:///C:/a%20b.txt", @"C:\a b.txt"), (@"\\server\sdílení\x", @"\\server\sdílení\x"),
            ("", null), ("vana", null), ("javascript:alert(1)", null), ("ms-settings:about", null), ("ftp://a.cz", null), (@"relativni\cesta", null), (@"\\?\C:\a", null), (@"\\.\PhysicalDrive0", null),
            (@"C:\a.txt:b.exe", null), ("shell:startup", null), ("jan@a.cz", null), ("C:", null)
        }) Check(MemoirTarget.From(typed) == stored, $"{typed} -> {MemoirTarget.From(typed) ?? "null"}");
        Check(MemoirTarget.NameOf(@"D:\Foto\Koupelna\") == "Koupelna" && MemoirTarget.NameOf("https://obchod.example/vany") == "obchod.example" && MemoirTarget.Shown("https://obchod.example/vany/") == "obchod.example/vany", "Names");
        foreach (string program in new[] { "a.exe", "a.EXE ", "a.bat.", "x.pdf.lnk", "b.ps1", "c.url", "d.msi", "e.js" }) Check(NoteOpener.IsProgram(program), "Would run: " + program);
        foreach (string document in new[] { "a.pdf", "exe", "a.docx", "a.exe.txt", "a" }) Check(!NoteOpener.IsProgram(document), "Refused: " + document);
    }

    private static void Settle(Func<bool> done)
    {
        var limit = System.Diagnostics.Stopwatch.StartNew();
        while (!done() && limit.Elapsed < TimeSpan.FromSeconds(10)) { UiEvents(); Thread.Sleep(5); }
        UiEvents();
    }

    /// <summary>A left click without a move; the row takes it like the mouse would.</summary>
    private static void ClickRow(NoteRow row, Point at)
    {
        SendMessage(row.Handle, 0x201, 1, MakeLParam(at.X, at.Y)); SendMessage(row.Handle, 0x202, 0, MakeLParam(at.X, at.Y)); UiEvents();
    }

    private static void FilesOnPage()
    {
        using MemoirFixture f = PictureFixture(PageMode.Page);
        MemoirWorkspace ws = f.Workspace;
        MemoirPage page = ws.CurrentPage!;
        string source = ImageFile(f, "Nabídka obklady.PDF", Pdf), photo = ImageFile(f, "originál.png", TestImage(3000, 1200, ImageFormat.Png));
        Pick(ws, source, source);
        NoteBlock block = ws.Blocks[0];
        Check(page.Notes.Count == 2 && block.Note is { Kind: NoteKind.File, Media: { Type: "pdf", Width: 0, Bytes: 5009 } } && ws.Session.Media.TotalBytes() == Pdf.Length, "The same content once: " + ws.Session.Media.TotalBytes());
        Check(block.Row!.Heading == "Nabídka obklady.PDF" && block.Row.Detail == "PDF · 5 kB · kopie v Memoiru", block.Row.Detail);
        Check(block.Height == 54 && ws.Blocks[1].Top - block.Bottom == 8, $"Rows: {block.Bounds}, {ws.Blocks[1].Bounds}");
        ws.RunHistory(undo: true); Check(page.Notes.Count == 0, "One undo"); ws.RunHistory(undo: false);
        ws.PickOverride = () => [photo]; ws.PickPictures(null, null, asFiles: true); Imported(ws);
        Check(page.Notes[2] is { Kind: NoteKind.File, Media.Type: "png" } && ws.Session.Media.Read(page.Notes[2].Media!.Sha256)!.SequenceEqual(File.ReadAllBytes(photo)), "An image as a file keeps its original");
        f.Restart(dark: false); ws = f.Workspace; ws.TellOverride = text => Check(false, "Unexpected message: " + text);
        File.Delete(source);
        block = ws.Blocks[0]; block.Row!.Focus(); UiEvents();
        Check(!ws.PictureBar.Visible, "The bar of an image at a file");
        string? opened = null;
        MediaCopies.OpenOverride = path => opened = path;
        try
        {
            ClickRow(block.Row, new(150, 25)); Check(opened is null, "One click opened a file");
            SendMessage(block.Row.Handle, 0x203, 1, MakeLParam(150, 25)); SendMessage(block.Row.Handle, 0x202, 0, MakeLParam(150, 25));
            Settle(() => opened is not null);
        }
        finally { MediaCopies.OpenOverride = null; }
        Check(Path.GetFileName(opened) == "Nabídka obklady.pdf" && File.ReadAllBytes(opened!).SequenceEqual(Pdf) && File.GetAttributes(opened!).HasFlag(FileAttributes.ReadOnly), "Opened copy: " + opened);
        MediaCopies.Clean();
        string saved = Path.Combine(f.Temp.Root, "zpět.pdf");
        ws.SaveOverride = name => saved; ws.SaveCopy(block); Check(File.ReadAllBytes(saved).SequenceEqual(Pdf), "Saved copy");
        f.Answers.Enqueue("Obklady do koupelny"); ws.RenameFile(block); UiEvents();
        Check(block.Row.Heading == "Obklady do koupelny" && block.Row.Detail.StartsWith("Nabídka obklady.PDF · ", StringComparison.Ordinal), "Renamed: " + block.Row.Detail);
        ws.RunHistory(undo: true); Check(ws.Blocks[0].Note.Title is null, "Undo of the name");
        // Without its content the note stays, says so and keeps the reference.
        File.Delete(ws.Session.Media.FilePath); block = ws.Blocks[0]; block.Row!.Reload();
        string? told = null; ws.TellOverride = text => told = text;
        ws.OpenOutside(block); Settle(() => told is not null);
        Check(block.Row.Detail == NoteRow.MissingText && told!.Contains("Obnovte ze zálohy", StringComparison.Ordinal) && block.Note.Media is not null, "Missing content: " + told);
    }

    private static void FileLimits()
    {
        using MemoirFixture f = PictureFixture(PageMode.Page);
        MemoirWorkspace ws = f.Workspace;
        MemoirPage page = ws.CurrentPage!;
        var told = new List<string>(); ws.TellOverride = told.Add;
        Pick(ws, ImageFile(f, "nástroj.exe", [77, 90, 1, 2]), ImageFile(f, "prázdný.txt", []));
        Check(page.Notes.Count == 1 && told.Count == 1 && told[0].Contains("prázdný.txt", StringComparison.Ordinal), "Empty file: " + string.Join("|", told));
        string? opened = null; MediaCopies.OpenOverride = path => opened = path;
        try { ws.OpenOutside(ws.Blocks[0]); Settle(() => told.Count == 2); } finally { MediaCopies.OpenOverride = null; }
        Check(opened is null && told[1].Contains("nespouštějí", StringComparison.Ordinal), "A program was started");
        string saved = Path.Combine(f.Temp.Root, "zpět.exe"); ws.SaveOverride = _ => saved; ws.SaveCopy(ws.Blocks[0]); Check(File.Exists(saved), "A program can be saved");

        string large = ImageFile(f, "video.mp4", []);
        using (var stream = File.OpenWrite(large)) stream.SetLength(MemoirMedia.MaxFile + 1);
        f.ConfirmAnswer = false; Pick(ws, large); Check(page.Notes.Count == 1 && f.Confirmations[^1].Contains("video.mp4", StringComparison.Ordinal), "Refused link");
        f.ConfirmAnswer = true; Pick(ws, large, Path.GetDirectoryName(large)!);
        Check(page.Notes.Count == 3 && page.Notes[1] is { Kind: NoteKind.Link, Media: null } link && link.Target == large && page.Notes[2].Target == Path.GetDirectoryName(large), "Links instead of contents");
        Check(ws.Blocks[1].Row!.Detail.EndsWith(NoteRow.Outside, StringComparison.Ordinal), "The row does not say that it is not in a backup");
        Check(told.Count == 2, "Unexpected: " + told[^1]);
        long total = MemoirWorkspace.MuchContent + 1; ws.TotalOverride = () => total;
        Pick(ws, ImageFile(f, "a.txt", [1, 2, 3])); Check(told.Count == 3 && told[2].Contains("1 GB", StringComparison.Ordinal), "The gigabyte was not told");
        total += 100; Pick(ws, ImageFile(f, "b.txt", [4, 5, 6])); Check(told.Count == 3, "Told again");
    }

    private static void LinksOpen()
    {
        using MemoirFixture f = PictureFixture(PageMode.Board);
        MemoirWorkspace ws = f.Workspace;
        MemoirPage page = ws.CurrentPage!;
        ws.LinkOverride = (_, _) => ("Vana, kterou chceme", "obchod.example/vany/rohova-160");
        ws.AddLink(null, null); Imported(ws);
        NoteBlock block = ws.Blocks.Single();
        Check(block.Note is { Kind: NoteKind.Link, Target: "https://obchod.example/vany/rohova-160", Height: 54 } && block.Row!.Detail == "obchod.example/vany/rohova-160", "Link " + block.Note.Target);
        var opened = new List<string>();
        MemoirWorkspace.OpenLinkOverride = uri => opened.Add(uri.AbsoluteUri); MediaCopies.OpenOverride = opened.Add;
        try
        {
            ClickRow(block.Row!, new(150, 25)); ClickRow(block.Row!, new(150, 25));
            Check(opened.SequenceEqual(["https://obchod.example/vany/rohova-160"]), "Opened: " + string.Join("|", opened));
            Thread.Sleep(SystemInformation.DoubleClickTime + 50);
            ClickRow(block.Row!, new(block.Row!.Dots.Left + 5, block.Row.Dots.Top + 5)); Check(ws.NoteMenu.Visible && opened.Count == 1, "Menu mark"); ws.NoteMenu.Close(); UiEvents();

            string folder = Path.Combine(f.Temp.Root, "Foto"), program = Path.Combine(folder, "nástroj.exe"); Directory.CreateDirectory(folder); File.WriteAllBytes(program, [1]);
            foreach (var (target, expected) in new[] { (folder, folder), (program, folder) })
            {
                ws.LinkOverride = (_, _) => ("", target); ws.EditLink(ws.Blocks[0]); UiEvents();
                Check(page.Notes[0] is { Title: null } && page.Notes[0].Target == target && page.Notes[0].Text == target, "Edited link");
                int count = opened.Count; ws.OpenOutside(ws.Blocks[0]); Settle(() => opened.Count > count); Check(opened[^1] == expected, "Target " + opened[^1]);
            }
            string? told = null; ws.TellOverride = text => told = text;
            Directory.Delete(folder, true); ws.OpenOutside(ws.Blocks[0]); Settle(() => told is not null);
            Check(told!.Contains(program, StringComparison.Ordinal) && opened.Count == 3 && page.Notes.Count == 1, "Missing target: " + told);
            ws.RunHistory(undo: true); ws.RunHistory(undo: true); Check(page.Notes[0] is { Title: "Vana, kterou chceme", Target: "https://obchod.example/vany/rohova-160" }, "Undo of the edits");
            ws.LinkOverride = (_, _) => ("x", "javascript:alert(1)"); ws.EditLink(ws.Blocks[0]); Check(page.Notes[0].Title == "Vana, kterou chceme", "Invalid target");
        }
        finally { MemoirWorkspace.OpenLinkOverride = null; MediaCopies.OpenOverride = null; }
    }

    private static void RowsOnBoardAndHome()
    {
        using MemoirFixture f = PictureFixture(PageMode.Board);
        MemoirWorkspace ws = f.Workspace;
        ws.SetGrid(false);
        ws.LinkOverride = (_, _) => ("Fotky", "https://a.cz"); ws.AddLink(null, null); Imported(ws);
        NoteBlock block = ws.Blocks.Single(); MemoirNote note = block.Note;
        var opened = new List<string>(); MemoirWorkspace.OpenLinkOverride = uri => opened.Add(uri.Host);
        try
        {
            // A drag by the row moves the note and opens nothing.
            int x = note.X, y = note.Y; Point at = new(120, 25);
            SendMessage(block.Row!.Handle, 0x201, 1, MakeLParam(at.X, at.Y));
            SendMessage(block.Row.Handle, 0x200, 1, MakeLParam(at.X + 60, at.Y + 40)); SendMessage(block.Row.Handle, 0x202, 0, MakeLParam(at.X, at.Y)); UiEvents();
            Check(note.X == x + 60 && note.Y == y + 40 && opened.Count == 0, $"Drag: {note.X - x}, {note.Y - y}, opened {opened.Count}");
            // The corner changes only the width.
            Point corner = new(block.Width - 6, block.Height - 6);
            SendMessage(block.Handle, 0x201, 1, MakeLParam(corner.X, corner.Y)); SendMessage(block.Handle, 0x200, 1, MakeLParam(corner.X + 50, corner.Y + 50)); SendMessage(block.Handle, 0x202, 0, MakeLParam(corner.X + 50, corner.Y + 50)); UiEvents();
            Check(note.Width == 410 && note.Height == 54 && block.Height == 54, $"Resize: {note.Width} x {note.Height}");
            ws.SetZoom(150); UiEvents(); Check(block.Height == 81 && block.Row.Bottom <= block.Height, "Zoom: " + block.Bounds); ws.SetZoom(100);
            ws.TogglePin(block);
            using var window = new Form { Size = new(900, 500) };
            using var board = new MemoirHomeBoard(ws.Session, _ => Check(false, "Opened in Memoir"), () => { }) { Dock = DockStyle.Fill };
            window.Controls.Add(board); window.Show(); UiEvents();
            NoteBlock card = board.Blocks.Single();
            Check(card.Height == 54 && !card.Row!.CanDrag, "Card on Home: " + card.Bounds);
            ClickRow(card.Row!, new(120, 25)); Check(opened.SequenceEqual(["a.cz"]), "Opened from Home");
            window.Close();
        }
        finally { MemoirWorkspace.OpenLinkOverride = null; }
    }

    private static void Callouts()
    {
        using MemoirFixture f = PictureFixture(PageMode.Page);
        MemoirWorkspace ws = f.Workspace;
        MemoirPage page = ws.CurrentPage!;
        NoteBlock block = ws.AddNote(NoteKind.Callout)!;
        Check(block.Note is { Callout: CalloutKind.Info, Title: "Informace" } && block.Editor.Focused && block.TitleBox.Visible, "New callout");
        Type(block.Editor, "Přeměřit výklenek");
        ws.SetCallout(block, CalloutKind.Warning); UiEvents();
        Check(block.Note is { Callout: CalloutKind.Warning, Title: "Pozor" } && block.TitleBox.Text == "Pozor" && block.Editor.Text == "Přeměřit výklenek" && block.AccessibleName!.StartsWith("Rámeček Pozor", StringComparison.Ordinal), "Kind: " + block.AccessibleName);
        Check(block.Editor.BackColor == MemoirPalette.For(false).CalloutPaper(CalloutKind.Warning), "Colour");
        // A heading of the user stays with another kind; an empty one shows the usual name.
        block.TitleBox.Text = "Než objednáme"; UiEvents(); ws.SetCallout(block, CalloutKind.Decision); UiEvents();
        Check(block.Note is { Callout: CalloutKind.Decision, Title: "Než objednáme" }, "Own heading");
        ws.RunHistory(undo: true); ws.RunHistory(undo: true); ws.RunHistory(undo: true); UiEvents();
        Check(page.Notes[0] is { Callout: CalloutKind.Info, Title: "Informace", Text: "Přeměřit výklenek" }, $"Undo: {page.Notes[0].Callout} {page.Notes[0].Title} {page.Notes[0].Text}");
        block = ws.Blocks[0]; block.TitleBox.Text = ""; UiEvents(); Check(block.TitleBox.Visible && block.TitleBox.PlaceholderText == "Informace", "Empty heading");
        ws.SetCallout(block, CalloutKind.Quote);
        ws.SetMode(PageMode.Board); UiEvents(); Check(block.Editor.Bottom <= block.Height && block.Editor.Left >= 40, "On the board: " + block.Editor.Bounds);
        ws.SendNote(block, page, copy: true); Check(page.Notes.Count == 2 && page.Notes[1] is { Kind: NoteKind.Callout, Callout: CalloutKind.Quote } && page.Notes[1].Id != page.Notes[0].Id, "Copy");
        f.Restart(dark: true); Check(f.Workspace.Document.Notebooks[0].Pages[0].Notes[1] is { Callout: CalloutKind.Quote, Text: "Přeměřit výklenek" }, "Restart");
    }

    private static void RichBySlash()
    {
        using MemoirFixture f = PictureFixture(PageMode.Page);
        MemoirWorkspace ws = f.Workspace;
        MemoirPage page = ws.CurrentPage!;
        ws.PickOverride = () => [ImageFile(f, "a.pdf", Pdf)]; ws.LinkOverride = (_, _) => ("", "a.cz");
        foreach (var (item, kind) in new[] { ("MemoirInsertCallout", NoteKind.Callout), ("MemoirInsertFile", NoteKind.File), ("MemoirInsertLink", NoteKind.Link) })
        {
            NoteBlock last = ws.AddNote(NoteKind.Text)!; int count = page.Notes.Count;
            last.Editor.Focus(); SendMessage(last.Editor.Handle, 0x102, '/', 0); UiEvents();
            ws.InsertMenu.Items[item]!.PerformClick(); ws.InsertMenu.Close(); Imported(ws);
            Check(page.Notes.Count == count && page.Notes[^1].Kind == kind, item + ": " + page.Notes[^1].Kind);
        }
    }

    private static void RichShots(string folder)
    {
        Directory.CreateDirectory(folder);
        foreach (bool dark in new[] { false, true })
        {
            using MemoirFixture f = PictureFixture(dark ? PageMode.Board : PageMode.Page);
            MemoirWorkspace ws = f.Workspace;
            ws.ApplyTheme(dark);
            NoteBlock first = ws.AddNote(NoteKind.Text)!; Type(first.Editor, "Obklady vybíráme v lednu, řemeslník má čas od půlky února.");
            Pick(ws, ImageFile(f, "Nabídka obklady.pdf", [.. Enumerable.Repeat((byte)1, 1_887_437)]), ImageFile(f, "Rozpočet.ods", [1, 2, 3]));
            foreach (var (name, target) in new[] { ("Vana, kterou chceme", "https://obchod.example/vany/rohova-160"), ("Fotky z rekonstrukce", @"D:\Foto\Koupelna") })
            {
                ws.LinkOverride = (_, _) => (name, target); ws.AddLink(null, null); Imported(ws);
            }
            foreach (var (kind, text) in new[] { (CalloutKind.Info, "Ceny jsou z 28. prosince."), (CalloutKind.Tip, "Zbytek obkladu schovat."), (CalloutKind.Warning, "Před objednáním znovu přeměřit výklenek u okna."), (CalloutKind.Quote, "Voda najde cestu."), (CalloutKind.Decision, "Vana zůstane rohová.") })
            {
                NoteBlock block = ws.AddNote(NoteKind.Callout)!; Type(block.Editor, text); ws.SetCallout(block, kind);
            }
            if (dark)
            {
                MemoirNote[] notes = [.. ws.CurrentPage!.Notes];
                for (int i = 0; i < notes.Length; i++) (notes[i].X, notes[i].Y) = i == 0 ? (40, 400) : i < 5 ? (40, 40 + (i - 1) * 62) : (430, 40 + (i - 5) * 122);
                typeof(MemoirWorkspace).GetMethod("PlaceBlocks", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(ws, null);
            }
            else f.Window.Height = 960;
            f.Window.Activate(); ws.Blocks[3].Row!.Focus(); UiEvents();
            void Shot(string name)
            {
                UiEvents(); Thread.Sleep(150); UiEvents();
                using var bitmap = new Bitmap(f.Window.Width, f.Window.Height);
                using (Graphics g = Graphics.FromImage(bitmap)) g.CopyFromScreen(f.Window.Location, Point.Empty, bitmap.Size);
                bitmap.Save(Path.Combine(folder, $"mem040b-{name}-{(dark ? "tma" : "svetlo")}.png"), ImageFormat.Png);
            }
            ws.Canvas.AutoScrollPosition = Point.Empty; Shot(dark ? "nastenka" : "stranka");
            if (dark) f.Click("MemoirAddMore"); else ws.InsertMenu.Show(ws.Canvas, new Point(300, 100));
            Shot("nabidka"); ws.InsertMenu.Close();
            using var dialog = new LinkDialog("Upravit odkaz", "Fotky z rekonstrukce", @"D:\Foto\Koupelna", RadimHub.Controls.ControlTokens.For(dark), MemoirPalette.For(dark).Accent) { StartPosition = FormStartPosition.Manual, Location = new(300, 300) };
            dialog.Show(f.Window); Shot("odkaz"); dialog.Close();
        }
    }
}
