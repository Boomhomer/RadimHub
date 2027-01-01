using System.Drawing.Imaging;
using RadimHub.ImageProcessing;
using RadimHub.Modules.Memoir.Data;
using RadimHub.Modules.Memoir.UI;

/// <summary>MEM-040: images in Memoir. Every image is drawn by the test.</summary>
internal static partial class RadimNexusTests
{
    internal static void RegisterMemoir040(Action<string, Action> run, string? screenshots)
    {
        run("MEM-040-A data: an image in schema 3, the rules of its fields, search in the caption and the file name", PictureRules);
        run("MEM-040-A store: a content once, kept 30 days when unused, a failed write, a pause and a newer file", MediaStoreRules);
        run("MEM-040-A import: small files unchanged, larger and other formats converted, transparency, phone photo, damaged file", PictureFormats);
        run("MEM-040-A page: insert, sizes, caption, undo, copy and move, restart, missing content", PicturesOnPage);
        run("MEM-040-A page: a text takes only the height it needs right after its page is opened", TextHeightOnOpening);
        run("MEM-040-A board: beside each other, drag, resize with proportions, selection, zoom, one undo", PicturesOnBoard);
        run("MEM-040-A paste, drop, slash and menu; a refused file is named and the others stay", PictureSources);
        run("MEM-040-A slash: the image takes the place of the empty note, an undo brings it back", PictureBySlash);
        run("MEM-040-A enlarged view, copies outside, read-only data and an import cancelled by a restore", PictureCommands);
        run("MEM-040-A Home: a pinned image is whole, keeps its size and opens in Memoir", PictureOnHome);
        RegisterMemoir040Files(run, screenshots);
        RegisterMemoir040Tables(run, screenshots);
        if (screenshots is not null) run("MEM-040-A: capture images", () => PictureShots(screenshots));
    }

    private static byte[] TestImage(int width, int height, ImageFormat format, bool transparent = false, int orientation = 0, int seed = 0)
    {
        using var bitmap = new Bitmap(width, height, transparent ? PixelFormat.Format32bppArgb : PixelFormat.Format24bppRgb);
        using (Graphics g = Graphics.FromImage(bitmap))
        {
            g.Clear(transparent ? Color.Transparent : Color.FromArgb(222, 233, 229));
            using var wall = new SolidBrush(Color.FromArgb(200, 214 - seed * 20 % 90, 210));
            for (int y = 0; y < 6; y++) for (int x = 0; x < 9; x++) if ((x + y + seed) % 3 != 0) g.FillRectangle(wall, x * width / 9 + 2, y * height / 6 + 2, width / 9 - 4, height / 6 - 4);
            using var floor = new SolidBrush(Color.FromArgb(140, 120, 100 + seed * 30 % 120));
            g.FillRectangle(floor, 0, height * 5 / 6, width, height / 6);
            using var top = new SolidBrush(Color.FromArgb(196, 60, 48));
            g.FillEllipse(top, width / 12, height / 12, width / 5, height / 5); // top left, so a turned photo is recognised
        }
        using var stream = new MemoryStream();
        bitmap.Save(stream, format);
        if (orientation == 0) return stream.ToArray();
        // The EXIF of a phone: one entry with the orientation right after the start of the JPEG.
        byte[] exif = [0xFF, 0xE1, 0, 34, .. "Exif\0\0"u8, .. "II"u8, 42, 0, 8, 0, 0, 0, 1, 0, 0x12, 1, 3, 0, 1, 0, 0, 0, (byte)orientation, 0, 0, 0, 0, 0, 0, 0], jpeg = stream.ToArray();
        return [.. jpeg[..2], .. exif, .. jpeg[2..]];
    }

    private static string ImageFile(MemoirFixture f, string name, byte[] data)
    {
        string folder = Path.Combine(f.Temp.Root, "zdroje");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, name);
        File.WriteAllBytes(path, data);
        return path;
    }

    private static void Imported(MemoirWorkspace ws)
    {
        var limit = System.Diagnostics.Stopwatch.StartNew();
        while (!ws.Imports.IsCompleted && limit.Elapsed < TimeSpan.FromSeconds(30)) { UiEvents(); Thread.Sleep(5); }
        Check(ws.Imports.IsCompletedSuccessfully, "Import: " + ws.Imports.Status + " " + ws.Imports.Exception);
        UiEvents();
    }

    private static void Pick(MemoirWorkspace ws, params string[] files)
    {
        ws.PickOverride = () => files;
        ws.PickPictures(null, null);
        Imported(ws);
    }

    /// <summary>A command of a bar that leaves the focus where it is, pressed by the mouse.</summary>
    private static void PressTool(MemoirFixture f, string name)
    {
        Button button = f.Find<Button>(name);
        Check(button.Visible && button.Enabled, "Not available: " + name);
        nint at = MakeLParam(5, 5);
        // Windows drops the click when a window of another program covers the button; the command itself is tested then.
        bool clicked = false;
        void Note(object? sender, EventArgs e) => clicked = true;
        button.Click += Note;
        SendMessage(button.Handle, 0x201, 1, at); SendMessage(button.Handle, 0x202, 0, at);
        button.Click -= Note;
        if (!clicked) typeof(Control).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(button, [EventArgs.Empty]);
        UiEvents();
    }

    private static MemoirFixture PictureFixture(PageMode mode)
    {
        var f = new MemoirFixture(dark: false);
        f.Answers.Enqueue("Domácnost"); f.Click("MemoirAddNotebook");
        if (f.Workspace.CurrentPage is null) { f.Answers.Enqueue("Koupelna"); f.Click("MemoirEmptyAction"); }
        f.Workspace.TellOverride = text => Check(false, "Unexpected message: " + text);
        f.Workspace.SetMode(mode); UiEvents();
        return f;
    }

    private static readonly string AnySha = new('a', 64);

    private static void PictureRules()
    {
        MemoirNote Image(MemoirMedia? media) => new() { Kind = NoteKind.Image, Title = "Vzorek z prodejny", Width = 300, Height = 200, Media = media };
        MemoirDocument With(MemoirNote note)
        {
            var document = new MemoirDocument();
            document.Notebooks.Add(new MemoirNotebook { Name = "Blok", Pages = { new MemoirPage { Title = "Stránka", Notes = { note } } } });
            MemoirDocument.DeriveTexts(document);
            return document;
        }
        var media = new MemoirMedia(AnySha, "obklad šedozelený.jpg", "jpg", 1000, 800, 600, MediaSize.Full);
        MemoirDocument document = With(Image(media));
        byte[] json = document.ToJson();
        MemoirDocument loaded = MemoirDocument.FromJson(json);
        Check(loaded.ToJson().SequenceEqual(json) && loaded.Notebooks[0].Pages[0].Notes[0].Media == media, "Schema 3 round trip");
        Check(MemoirTransfer.ToDocument(MemoirTransfer.ToPortable(document)).ToJson().SequenceEqual(json), "Portable round trip");
        Check(document.Search("SEDOZELENY").Count == 1 && document.Search("prodejny").Count == 1, "Search in the name and the caption");
        Check(document.UsedContents().SetEquals([AnySha]), "Used contents");
        string text = System.Text.Encoding.UTF8.GetString(json);
        Check(Fails(() => MemoirDocument.FromJson(System.Text.Encoding.UTF8.GetBytes(text.Replace($"\"schema\": {MemoirDocument.Schema}", "\"schema\": 2").Replace($"\"schema\":{MemoirDocument.Schema}", "\"schema\":2")))) is InvalidDataException, "Image in schema 2");
        foreach (var (name, note) in new (string, MemoirNote)[]
        {
            ("without content", Image(null)), ("bad hash", Image(media with { Sha256 = "x" })), ("other type", Image(media with { Type = "exe" })), ("no size", Image(media with { Width = 0 })),
            ("too large", Image(media with { Height = 5000 })), ("no name", Image(media with { Name = "" })), ("unknown width", Image(media with { Size = (MediaSize)9 })),
            ("content in a text", new MemoirNote { Width = 300, Height = 200, Media = media })
        }) Check(Refused(With(note)), "Accepted: " + name);
    }

    private static void MediaStoreRules()
    {
        using var temp = new TestDirectory();
        var store = new MemoirMediaStore(temp.Root);
        MediaContent one = new("png", [1, 2, 3], [9]), two = new("jpg", [4, 5, 6]);
        DateTimeOffset now = DateTimeOffset.UtcNow;
        Check(store.Read(one.Sha256) is null && store.Clean(new HashSet<string>(), now) == 0 && !Directory.Exists(Path.Combine(temp.Root, "managed")), "Reading created the store");
        Check(store.Put(one, out _) && store.Put(one, out _) && store.Put(two, out _) && MemoirMediaStore.Contents(store.FilePath).Count == 2, "Each content once");
        Check(store.Read(one.Sha256)!.SequenceEqual(one.Data) && store.Read(one.Sha256, preview: true)!.SequenceEqual(one.Preview!) && store.Read(two.Sha256, preview: true)!.SequenceEqual(two.Data), "Reading");
        HashSet<string> used = [two.Sha256];
        Check(store.Clean(used, now) == 0 && store.Clean(used, now.AddDays(29)) == 0 && store.Read(one.Sha256) is not null, "Removed too early");
        Check(store.Put(one, out _) && store.Clean(used, now.AddDays(40)) == 0 && store.Clean(used, now.AddDays(69)) == 0, "Inserting again starts over");
        Check(store.Clean(new HashSet<string> { one.Sha256, two.Sha256 }, now.AddDays(75)) == 0 && store.Clean(used, now.AddDays(80)) == 0, "Used again after an undo");
        Check(store.Clean(used, now.AddDays(111)) == 1 && store.Read(one.Sha256) is null && store.Read(two.Sha256) is not null, "Not removed after 30 days");
        store.FailNextWrite = () => new IOException("plný disk");
        Check(!store.Put(one, out string? error) && error!.Contains("plný disk", StringComparison.Ordinal) && store.Read(one.Sha256) is null, "Failed write: " + error);
        store.Paused = true;
        Check(!store.Put(one, out _) && store.Read(two.Sha256) is null, "Paused");
        store.Paused = false;
        Check(store.Put(one, out _) && Directory.GetFiles(Path.GetDirectoryName(store.FilePath)!).Length == 1, "After the pause");
        var busy = new MemoirMediaStore(temp.Root, () => throw new IOException("obnova"));
        Check(!busy.Put(new("png", [7]), out error) && error!.Contains("obnovou", StringComparison.Ordinal) && busy.Read(one.Sha256) is not null, "Busy gate");
        using (var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={store.FilePath};Pooling=False"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA user_version = 2";
            command.ExecuteNonQuery();
        }
        Check(!store.Put(new("png", [8]), out error) && store.Read(one.Sha256) is null && store.Clean(new HashSet<string>(), now.AddYears(1)) == 0, "Newer file: " + error);
    }

    private static (Picture? Picture, string? Error) Import(byte[] data, string name) => Task.Run(() => PictureImport.ReadAsync(new MemoryStream(data), name, CancellationToken.None)).GetAwaiter().GetResult();

    private static void PictureFormats()
    {
        byte[] png = TestImage(800, 500, ImageFormat.Png, transparent: true), jpeg = TestImage(1600, 1200, ImageFormat.Jpeg), phone = TestImage(1200, 800, ImageFormat.Jpeg, orientation: 6);
        Picture small = Import(png, "vana.png").Picture!;
        Check(small.Content!.Data.SequenceEqual(png) && small.Content!.Preview is null && small.Media is { Type: "png", Name: "vana.png", Width: 800, Height: 500, Size: MediaSize.Medium }, "PNG changed: " + small.Media);
        Picture photo = Import(jpeg, "foto.JPEG").Picture!;
        Check(photo.Content!.Data.SequenceEqual(jpeg) && photo.Media!.Name == "foto.JPEG" && PictureCache.Decode(photo.Content!.Preview!) is { Width: 1024, Height: 768 }, "JPEG changed: " + photo.Media);
        Picture large = Import(TestImage(4000, 1000, ImageFormat.Png), "plakát.png").Picture!;
        Check(large.Media is { Type: "png", Width: 2560, Height: 640, Name: "plakát.png" }, "Large PNG: " + large.Media);
        byte[] As(ImageFileFormat format, bool transparent = false)
        {
            using var output = new MemoryStream();
            ImageProcessingError? error = Task.Run(() => new ImageProcessor().ConvertAsync(new MemoryStream(TestImage(300, 200, ImageFormat.Png, transparent)), output, new ImageConversionOptions { Format = format })).GetAwaiter().GetResult().Error;
            Check(error is null, format + ": " + error?.Message);
            return output.ToArray();
        }
        foreach (var (source, name, type) in new[]
        {
            (As(ImageFileFormat.Bmp), "a.bmp", "png"), (As(ImageFileFormat.Gif), "b.gif", "png"), (As(ImageFileFormat.Tiff), "c.tif", "jpg"),
            (As(ImageFileFormat.WebP), "d.webp", "jpg"), (As(ImageFileFormat.WebP, transparent: true), "e.webp", "png"), (As(ImageFileFormat.Avif), "f.avif", "jpg")
        })
        {
            var (picture, error) = Import(source, name);
            Check(picture is { Media: { Width: 300, Height: 200 } media } && media.Type == type && media.Name == Path.ChangeExtension(name, type), name + ": " + picture?.Media + " " + error);
        }
        Check(Import(png[..(png.Length / 2)], "půl.png") is { Picture: null, Error.Length: > 0 } && Import([1, 2, 3], "text.png") is { Picture: null, Error.Length: > 0 }, "Damaged image accepted");
        var odd = new MemoirMedia(AnySha, "a/b:c*.webp", "jpg", 1, 1, 1);
        Check(MediaCopies.SafeName(odd) == "a_b_c_.jpg" || MediaCopies.SafeName(odd) == "b_c_.jpg", "Name: " + MediaCopies.SafeName(odd));
        Check(MediaCopies.SafeName(odd with { Name = "CON.png" }) == "_CON.jpg" && MediaCopies.SafeName(odd with { Name = " . .png" }) == "Obrázek.jpg", "Reserved names");
        Picture turned = Import(phone, "telefon.jpg").Picture!;
        using (Bitmap whole = PictureCache.Decode(turned.Content!.Data)!, preview = PictureCache.Decode(turned.Content!.Preview!)!)
            Check(turned.Media is { Width: 800, Height: 1200 } && whole.Size == new Size(800, 1200) && preview.Size == new Size(683, 1024) &&
                whole.GetPixel(800 - 140, 220).R > 150 && whole.GetPixel(800 - 140, 220).G < 100 && preview.GetPixel(683 - 120, 190).G < 100, "Phone photo: " + turned.Media + " " + whole.Size + preview.Size);
    }

    private static void PicturesOnPage()
    {
        using MemoirFixture f = PictureFixture(PageMode.Page);
        MemoirWorkspace ws = f.Workspace;
        MemoirPage page = ws.CurrentPage!;
        string file = ImageFile(f, "vana.png", TestImage(900, 450, ImageFormat.Png));
        Pick(ws, file);
        NoteBlock block = ws.Blocks.Single();
        Check(block.Picture is { Focused: true } && block.Note is { Kind: NoteKind.Image, Text: "vana.png", Media.Width: 900 } && File.Exists(file), "Inserted");
        int Wide() => block.Picture!.Area().Width;
        Check(Wide() == 440 && block.Picture!.Area().Height == 220 && ws.PictureBar.Visible, "Medium: " + block.Picture!.Area());
        PressTool(f, "MemoirPictureSmall"); Check(Wide() == 220, "Small: " + Wide());
        PressTool(f, "MemoirPictureFull"); Check(Wide() is > 600 and <= MemoirWorkspace.Column, "Full: " + Wide());
        ws.RunHistory(undo: true); ws.RunHistory(undo: true); UiEvents();
        Check(Wide() == 440 && block.Note.Media!.Size == MediaSize.Medium, "Undo of the sizes: " + Wide());
        ws.RunHistory(undo: false); UiEvents(); Check(Wide() == 220, "Redo: " + Wide());

        int before = block.Height;
        PressTool(f, "MemoirPictureCaption");
        Check(block.TitleBox is { Focused: true, Visible: true } && block.TitleBox.Top >= block.Picture!.Bottom && block.Height > before, "Caption box");
        block.TitleBox.Text = "Vzorek z prodejny"; UiEvents();
        Check(ws.Flush() && page.Notes[0].Title == "Vzorek z prodejny" && ws.Document.Search("vzorek").Count == 1, "Caption saved");

        // A copy shares the content under a new ID; both survive a restart.
        ws.SendNote(block, page, copy: true); UiEvents();
        Check(page.Notes.Count == 2 && page.Notes[1].Id != page.Notes[0].Id && page.Notes[1].Media == page.Notes[0].Media && page.Notes[1].Title == "Vzorek z prodejny", "Copy");
        Check(MemoirMediaStore.Contents(ws.Session.Media.FilePath).Count == 1, "The content is stored twice");
        ws.DeleteNote(ws.Blocks[0]); ws.RunHistory(undo: true); UiEvents();
        Check(ws.Blocks.Count == 2 && ws.Blocks[0].Picture is not null, "Undo of a delete");
        f.Restart(dark: false);
        ws = f.Workspace;
        Check(ws.Blocks.Count == 2 && ws.Session.Pictures.Get(ws.Blocks[0].Note.Media!.Sha256, preview: true) is { Width: 900 }, "After a restart");

        // Without its content the note stays as it is, also after a save.
        f.Workspace.Stop(); f.Close();
        Directory.Delete(Path.Combine(f.Temp.Root, "managed"), recursive: true);
        f.Open(dark: false);
        ws = f.Workspace;
        Check(ws.Blocks.Count == 2 && ws.Session.Pictures.Get(ws.Blocks[0].Note.Media!.Sha256, preview: true) is null, "Missing content");
        string? told = null; ws.TellOverride = text => told = text;
        ws.OpenOutside(ws.Blocks[0]);
        Check(told?.Contains("Memoir – obrázky a soubory", StringComparison.Ordinal) == true, "Message: " + told);
        ws.SetPictureSize(ws.Blocks[0], MediaSize.Full);
        Check(ws.Flush() && new MemoirStore(f.Temp.Root).Load().Document.Notebooks[0].Pages[0].Notes[0].Media is { Name: "vana.png", Size: MediaSize.Full }, "The reference was lost");
    }

    private static void TextHeightOnOpening()
    {
        using MemoirFixture f = PictureFixture(PageMode.Page);
        MemoirWorkspace ws = f.Workspace;
        MemoirNotebook notebook = ws.Document.Notebooks[0];
        f.Window.Size = new Size(1400, 1000); UiEvents();
        // One short text: a wrong height that fits the window brings no scroll bar and with it no second measuring.
        foreach (string text in new[] { "Kominík, elektrikář, soused", "Klíče má soused.\nVoda se zavírá ve sklepě.", "Zkontrolovat kotel, odečíst elektroměr." })
            foreach (bool pinned in new[] { false, true })
            {
                var page = new MemoirPage { Title = "Stránka", Mode = PageMode.Page, Modified = DateTimeOffset.Now };
                string rtf = @"{\rtf1\ansi\ansicpg1250\deff0{\fonttbl{\f0 Segoe UI;}}\f0\fs21 " + string.Concat(text.Select(c => c == '\n' ? @"\par " : c < 128 ? c.ToString() : $@"\u{(int)c}?")) + "}";
                page.Notes.Add(new() { Text = text, Rtf = rtf, X = 24, Y = 24, Width = 300, Height = 180, Pinned = pinned });
                notebook.Pages.Add(page);
            }
        MemoirDocument.DeriveTexts(ws.Document);
        for (int round = 0; round < 3; round++)
            foreach (MemoirPage page in notebook.Pages.Where(page => page.Notes.Count == 1).ToArray())
            {
                ws.OpenPage(page); UiEvents();
                int lines = page.Notes[0].Text.Split('\n').Length, line = ws.Blocks[0].Editor.LineHeight;
                Check(ws.Blocks[0].Height < (lines + 1) * line, $"'{page.Notes[0].Text}', round {round}: {ws.Blocks[0].Bounds}, line {line}");
            }
    }

    private static void PicturesOnBoard()
    {
        using MemoirFixture f = PictureFixture(PageMode.Board);
        MemoirWorkspace ws = f.Workspace;
        MemoirPage page = ws.CurrentPage!;
        string[] files = [.. Enumerable.Range(0, 4).Select(i => ImageFile(f, $"foto {i}.jpg", TestImage(1000, 500, ImageFormat.Jpeg, seed: i)))];
        Pick(ws, files);
        Check(page.Notes.Count == 4 && page.Notes.All(note => note is { Width: 360, Height: 180 }) && page.Notes[0].Y == page.Notes[2].Y && page.Notes[1].X == page.Notes[0].X + 384 &&
            page.Notes[3].X == page.Notes[0].X && page.Notes[3].Y == page.Notes[0].Y + 204, "Beside each other: " + string.Join(" ", page.Notes.Select(note => $"{note.X},{note.Y},{note.Width}x{note.Height}")));
        ws.RunHistory(undo: true); Check(page.Notes.Count == 0, "One undo for all");
        ws.RunHistory(undo: false); UiEvents(); Check(page.Notes.Count == 4 && ws.Blocks.Count == 4, "Redo");

        ws.ClearSelection();
        NoteBlock block = ws.Blocks[0];
        nint At(int x, int y) => MakeLParam(x, y);
        void Drag(Control control, int x, int y, int dx, int dy)
        {
            SendMessage(control.Handle, 0x201, 1, At(x, y)); UiEvents();
            Point start = control.PointToScreen(new Point(x, y));
            for (int step = 1; step <= 4; step++)
            {
                Point to = control.PointToClient(new Point(start.X + dx * step / 4, start.Y + dy * step / 4));
                SendMessage(control.Handle, 0x200, 1, At(to.X, to.Y)); UiEvents();
            }
            Point end = control.PointToClient(new Point(start.X + dx, start.Y + dy));
            SendMessage(control.Handle, 0x202, 0, At(end.X, end.Y)); UiEvents();
        }
        (int x, int y) = (block.Note.X, block.Note.Y);
        Drag(block.Picture!, 100, 90, 60, 40);
        Check((block.Note.X, block.Note.Y) == (x + 60, y + 40) && !ws.Viewer.Visible, $"Drag by the image: {block.Note.X},{block.Note.Y} from {x},{y}");
        ws.RunHistory(undo: true); Check((block.Note.X, block.Note.Y) == (x, y), "Undo of the drag");
        Drag(block, block.Width - 6, block.Height - 6, 120, 10);
        Check(block.Note.Width == 480 && Math.Abs(block.Note.Height - 240) <= 2, $"Resize: {block.Note.Width}x{block.Note.Height}");
        Rectangle area = block.Picture!.Area();
        Check(area == block.Picture.ClientRectangle && Math.Abs(area.Width / 2.0 - area.Height) <= 2, "The image does not fill the card: " + area + block.Picture.ClientRectangle);
        ws.RunHistory(undo: true); Check(block.Note is { Width: 360, Height: 180 }, "Undo of the size");

        // The selection moves by an image as well, and it is one step.
        ws.SelectNotes(ws.Blocks.Take(2)); UiEvents();
        int second = page.Notes[1].X;
        Drag(ws.Blocks[0].Picture!, 100, 90, 48, 0);
        Check(page.Notes[0].X == x + 48 && page.Notes[1].X == second + 48 && ws.Selection.Count() == 2, "Group by an image");
        ws.RunHistory(undo: true); Check(page.Notes[0].X == x && page.Notes[1].X == second, "Group undo");
        ws.ClearSelection();
        block = ws.Blocks[1]; block.Picture!.Focus(); UiEvents();
        Check(ws.PictureBar.Visible && !f.Find<Control>("MemoirPictureSmall").Visible && f.Find<Control>("MemoirPictureOpen").Visible, "Bar on the board");
        foreach (int percent in new[] { 150, 50, 100 })
        {
            // The bar follows the image to where the zoom has moved it: below it, or above it.
            ws.SetZoom(percent); UiEvents();
            Check(ws.PictureBar.Visible && (ws.PictureBar.Top == block.Bottom + 8 || ws.PictureBar.Bottom == block.Top + block.Picture.Top - 8), $"Bar at {percent} %: {ws.PictureBar.Bounds}, note {block.Bounds}");
        }
        Check(ws.RunKey(Keys.Delete) && page.Notes.Count == 3, "Delete"); ws.RunHistory(undo: true);
        block = ws.Blocks[1];
        block.EditTitle(); block.TitleBox.Text = "Popisek"; UiEvents();
        Check(block.TitleBox.Top >= block.Picture!.Bottom && block.TitleBox.Bottom <= block.Height, "Caption in the card");
        Check(block.Note.Height > 200 && block.Picture.Area() == block.Picture.ClientRectangle, "The caption took the place of the image: " + block.Picture.Area());
        ws.RunHistory(undo: true); UiEvents();
        Check(block.TitleBox.TextLength == 0 && block.Picture.Area() == block.Picture.ClientRectangle, "Undo of the caption");
        foreach (float zoom in new[] { .5f, 1.5f })
        {
            foreach (NoteBlock other in ws.Blocks) other.Zoom = zoom;
            Check(block.Picture.Area().Width > 0, "Zoom " + zoom);
        }
    }

    private static void PictureSources()
    {
        using MemoirFixture f = PictureFixture(PageMode.Page);
        MemoirWorkspace ws = f.Workspace;
        MemoirPage page = ws.CurrentPage!;
        var told = new List<string>();
        ws.TellOverride = told.Add;
        string good = ImageFile(f, "dobrý.png", TestImage(300, 200, ImageFormat.Png)), bad = ImageFile(f, "špatný.png", [1, 2, 3, 4]);

        // A screenshot in the clipboard: below the note being written, one step of the history.
        ws.AddNote(NoteKind.Text); ws.AddNote(NoteKind.Text);
        ws.Blocks[0].Editor.Focus(); UiEvents();
        using (var stream = new MemoryStream(TestImage(500, 300, ImageFormat.Bmp))) using (var image = new Bitmap(stream)) Clipboard.SetImage(image);
        Check(ws.RunKey(Keys.Control | Keys.V), "Paste refused"); Imported(ws);
        Check(page.Notes.Count == 3 && page.Notes[1] is { Kind: NoteKind.Image, Media: { Width: 500, Height: 300 } } && page.Notes[1].Text.StartsWith("Snímek ", StringComparison.Ordinal), "Pasted image");
        ws.RunHistory(undo: true); Check(page.Notes.Count == 2, "Undo of the paste");
        // With a text in the clipboard the text wins in a note.
        var both = new DataObject(); both.SetText("text");
        using (var stream = new MemoryStream(TestImage(50, 30, ImageFormat.Bmp))) both.SetImage(new Bitmap(stream));
        Clipboard.SetDataObject(both, true);
        ws.Blocks[0].Editor.Focus(); UiEvents();
        Check(!ws.RunKey(Keys.Control | Keys.V) && ws.Imports.IsCompleted && page.Notes.Count == 2, "The image won over the text");
        Clipboard.SetFileDropList([good]);
        Check(ws.RunKey(Keys.Control | Keys.V), "Paste of files"); Imported(ws);
        Check(page.Notes.Count == 3 && page.Notes[1].Text == "dobrý.png", "Pasted file");
        Clipboard.Clear();

        // Files dropped between two notes; what is not an image is named, the rest stays.
        DataObject data = new(DataFormats.FileDrop, new[] { bad, good });
        Point between = new(ws.Blocks[1].Left + 80, ws.Blocks[1].Bottom + 2);
        ws.ShowDropPlace(2, between); UiEvents();
        Check(ws.DropFrame is { Visible: true, AccessibleName: "Pustit sem 2 soubory. uloží se jejich kopie" }, "Drop place " + ws.DropFrame.AccessibleName);
        Point screen = ws.Canvas.PointToScreen(between);
        var drop = new DragEventArgs(data, 0, screen.X, screen.Y, DragDropEffects.Copy, DragDropEffects.Copy);
        typeof(Control).GetMethod("OnDragDrop", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(ws.Canvas, [drop]);
        Imported(ws);
        Check(!ws.DropFrame.Visible && page.Notes.Count == 4 && page.Notes[2].Text == "dobrý.png" && told.Count == 1 && told[0].Contains("špatný.png", StringComparison.Ordinal), "Drop: " + string.Join("|", told));

        ws.PickOverride = () => null; int count = page.Notes.Count;
        ws.PickPictures(null, null); Imported(ws); Check(page.Notes.Count == count, "Cancelled dialog");
    }

    private static void PictureBySlash()
    {
        using MemoirFixture f = PictureFixture(PageMode.Page);
        MemoirWorkspace ws = f.Workspace;
        MemoirPage page = ws.CurrentPage!;
        string good = ImageFile(f, "dobrý.png", TestImage(300, 200, ImageFormat.Png));
        NoteBlock last = ws.AddNote(NoteKind.Text)!;
        ws.PickOverride = () => [good];
        last.Editor.Focus(); SendMessage(last.Editor.Handle, 0x102, '/', 0); UiEvents();
        ws.InsertMenu.Items["MemoirInsertImage"]!.PerformClick(); ws.InsertMenu.Close(); Imported(ws);
        Check(page.Notes.Count == 1 && page.Notes[0].Kind == NoteKind.Image && !page.Notes.Contains(last.Note), "Slash");
        ws.RunHistory(undo: true); Check(page.Notes.Count == 1 && page.Notes[0] == last.Note, "Undo of the slash");
    }

    private static void PictureCommands()
    {
        using MemoirFixture f = PictureFixture(PageMode.Page);
        MemoirWorkspace ws = f.Workspace;
        byte[] data = TestImage(700, 400, ImageFormat.Png);
        Pick(ws, ImageFile(f, "plán.png", data));
        NoteBlock block = ws.Blocks[0];
        nint at = MakeLParam(100, 100);
        SendMessage(block.Picture!.Handle, 0x201, 1, at); SendMessage(block.Picture.Handle, 0x202, 0, at);
        SendMessage(block.Picture.Handle, 0x203, 1, at); SendMessage(block.Picture.Handle, 0x202, 0, at); UiEvents();
        Check(ws.Viewer.Visible && ws.Viewer.Focused && !ws.PictureBar.Visible, "Double click");
        // The image opens with the second press, so its release already belongs to the viewer; only a click of its own closes it.
        SendMessage(ws.Viewer.Handle, 0x202, 0, at); UiEvents();
        Check(ws.Viewer.Visible, "The end of the double click closed the image");
        SendMessage(ws.Viewer.Handle, 0x201, 1, at); SendMessage(ws.Viewer.Handle, 0x202, 0, at); UiEvents();
        Check(!ws.Viewer.Visible && block.Picture.Focused, "Click in the enlarged image");
        ws.Enlarge(block); UiEvents();
        Check(ws.RunKey(Keys.Control | Keys.Z) && ws.CurrentPage!.Notes.Count == 1, "A key reached the page under the image");
        Check(ws.RunKey(Keys.Escape) && !ws.Viewer.Visible && block.Picture.Focused, "Escape");

        string? opened = null;
        MediaCopies.OpenOverride = path => opened = path;
        try { PressTool(f, "MemoirPictureOpen"); } finally { MediaCopies.OpenOverride = null; }
        Check(Path.GetFileName(opened) == "plán.png" && File.ReadAllBytes(opened!).SequenceEqual(data) && File.GetAttributes(opened!).HasFlag(FileAttributes.ReadOnly), "Copy for Windows " + opened);
        MediaCopies.Clean(); Check(!File.Exists(opened), "The copy was not cleaned");
        string saved = Path.Combine(f.Temp.Root, "kopie.png");
        ws.SaveOverride = name => { Check(name == "plán.png", "Offered name " + name); return saved; };
        PressTool(f, "MemoirPictureSave"); Check(File.ReadAllBytes(saved).SequenceEqual(data), "Saved copy");

        // A restore stops a running import and nothing of it stays; images can still be seen afterwards.
        var reading = new TaskCompletionSource();
        ws.InsertPictures([new("pomalý.png", async token => { reading.SetResult(); await Task.Delay(Timeout.Infinite, token); return (null, null); })], null, null);
        UiEvents(); Check(reading.Task.IsCompleted && ws.ImportFrame.Visible && ws.ImportFrame.Top > block.Top, "Progress");
        using (IDisposable freeze = ws.Session.TryFreeze()!)
        {
            Imported(ws);
            Check(!ws.ImportFrame.Visible && ws.CurrentPage!.Notes.Count == 1, "The import went on");
            Pick(ws, saved); Check(ws.CurrentPage!.Notes.Count == 1, "Insert during a restore");
        }
        Check(ws.Session.Pictures.Get(block.Note.Media!.Sha256, preview: false) is not null, "Image after the freeze");
        ws.InsertPictures([new("pomalý.png", async token => { await Task.Delay(Timeout.Infinite, token); return (null, null); })], null, null);
        UiEvents(); Check(ws.RunKey(Keys.Escape), "Escape during an import"); Imported(ws);
        ws.Session.Media.FailNextWrite = () => new IOException("plný disk");
        string? told = null; ws.TellOverride = text => told = text;
        Pick(ws, ImageFile(f, "další.png", TestImage(40, 40, ImageFormat.Png)));
        Check(ws.CurrentPage!.Notes.Count == 1 && told?.Contains("plný disk", StringComparison.Ordinal) == true, "Full disk: " + told);
    }

    private static void PictureOnHome()
    {
        using MemoirFixture f = PictureFixture(PageMode.Page);
        MemoirWorkspace ws = f.Workspace;
        Pick(ws, ImageFile(f, "vana.png", TestImage(900, 450, ImageFormat.Png)));
        ws.TogglePin(ws.Blocks[0]);
        MemoirNote? opened = null;
        using var window = new Form { Size = new(900, 500) };
        using var board = new MemoirHomeBoard(ws.Session, note => opened = note, () => { }) { Dock = DockStyle.Fill };
        window.Controls.Add(board); window.Show(); UiEvents();
        NoteBlock card = board.Blocks.Single();
        Rectangle area = card.Picture!.Area();
        Check(area.Width > 0 && Math.Abs(area.Width - 2 * area.Height) <= 2 && !card.Picture.CanDrag, "Whole image on Home: " + area);
        nint at = MakeLParam(20, 20);
        SendMessage(card.Picture.Handle, 0x203, 1, at); SendMessage(card.Picture.Handle, 0x202, 0, at); UiEvents();
        Check(opened == card.Note, "Opened from Home");
        window.Close();
    }

    private static void PictureShots(string folder)
    {
        Directory.CreateDirectory(folder);
        foreach (bool dark in new[] { false, true })
        {
            using MemoirFixture f = PictureFixture(dark ? PageMode.Board : PageMode.Page);
            MemoirWorkspace ws = f.Workspace;
            ws.ApplyTheme(dark);
            string wide = ImageFile(f, "vana.png", TestImage(1200, 540, ImageFormat.Png)), tall = ImageFile(f, "mobil.jpg", TestImage(1200, 800, ImageFormat.Jpeg, orientation: 6, seed: 2)),
                clear = ImageFile(f, "logo.png", TestImage(500, 300, ImageFormat.Png, transparent: true, seed: 1));
            if (dark) Pick(ws, wide, tall, clear); else Pick(ws, wide);
            ws.Blocks[0].EditTitle(); ws.Blocks[0].TitleBox.Text = "Vzorek z prodejny, matná šedozelená";
            ws.Blocks[0].Picture!.Focus(); UiEvents();
            void Shot(string name)
            {
                UiEvents(); Thread.Sleep(150); UiEvents();
                using var bitmap = new Bitmap(f.Window.Width, f.Window.Height);
                using (Graphics g = Graphics.FromImage(bitmap)) g.CopyFromScreen(f.Window.Location, Point.Empty, bitmap.Size);
                bitmap.Save(Path.Combine(folder, $"mem040-{name}-{(dark ? "tma" : "svetlo")}.png"), ImageFormat.Png);
            }
            f.Window.Activate();
            Shot(dark ? "nastenka" : "stranka");
            if (dark) { ws.ShowDropPlace(3, new(420, 560)); Shot("pretazeni"); typeof(MemoirWorkspace).GetMethod("HideDrop", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(ws, null); }
            else { ws.InsertMenu.Show(ws.Canvas, new Point(300, 100)); Shot("nabidka"); ws.InsertMenu.Close(); }
            ws.Enlarge(ws.Blocks[0]); Shot("zvetseny"); ws.Viewer.Close();
        }
    }
}
