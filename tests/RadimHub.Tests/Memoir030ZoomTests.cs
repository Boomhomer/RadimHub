using System.Drawing.Imaging;
using RadimHub.Modules.Memoir.Data;
using RadimHub.Modules.Memoir.UI;

/// <summary>Memoir 0.3.0, block C: the zoom of the board. Synthetic data in temporary directories only.</summary>
internal static partial class RadimNexusTests
{
    private static readonly int[] Zooms = [50, 75, 100, 125, 150];

    /// <summary>A click of the mouse; the buttons that leave the focus alone know no other.</summary>
    private static void Tap(Button button)
    {
        bool clicked = false;
        void Seen(object? sender, EventArgs e) => clicked = true;
        button.Click += Seen;
        Mouse(button, 0x201, new(6, 6));
        nint over = WindowFromPoint(button.PointToScreen(new(6, 6)));
        Mouse(button, 0x202, new(6, 6), 0);
        button.Click -= Seen;
        if (!clicked)
        {
            // Windows raises no click under another program's window, which a test cannot prevent. Any other reason is a fault.
            var title = new System.Text.StringBuilder(200); GetWindowText(GetAncestor(over, 2), title, 200);
            Check(over != button.Handle && button.Enabled, "The button did not react: " + button.Name);
            Console.WriteLine($"  {button.Name} covered by '{title}'");
            typeof(Control).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(button, [EventArgs.Empty]);
        }
        UiEvents();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern nint WindowFromPoint(Point point);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern nint GetAncestor(nint window, uint flags);

    /// <summary>A notch of the wheel over a point of a control, with or without Ctrl.</summary>
    private static void Wheel(Control control, Point at, int turn, bool ctrl = true)
    {
        Point screen = control.PointToScreen(at);
        SendMessage(control.Handle, 0x20A, (nint)((turn << 16) | (ctrl ? ControlKey : 0)), MakeLParam(screen.X, screen.Y)); UiEvents();
    }

    private static void ZoomSteps()
    {
        using var f = new MemoirFixture();
        Seed(f, BoardDocument([.. ThreeNotes, new(1500, 1200, 300, 200)]));
        MemoirWorkspace ws = f.Workspace;
        MemoirPage page = PageNamed(ws, "Nástěnka");
        ws.OpenPage(page); UiEvents();
        string places = PlacesOf(page.Notes);
        Button value = f.Find<Button>("MemoirZoomValue"), smaller = f.Find<Button>("MemoirZoomOut"), larger = f.Find<Button>("MemoirZoomIn");
        void Shown(int percent, string how)
        {
            float zoom = percent / 100f;
            Check(ws.ZoomPercent == percent && value.Text == percent + " %" && smaller.Enabled == percent > 50 && larger.Enabled == percent < 150, $"{how}: {ws.ZoomPercent}, {value.Text}");
            CheckShown(ws);
            foreach (NoteBlock block in ws.Blocks)
            {
                Check(block.Width == (int)Math.Round(block.Note.Width * zoom) && block.Height == (int)Math.Round(block.Note.Height * zoom), $"{how}: size {block.Size} of {block.Note.Width}x{block.Note.Height}");
                Check(Math.Abs(block.TitleBox.Font.SizeInPoints - 12 * zoom) < .01f && (block.List is null ? Math.Abs(block.Editor.ZoomFactor - zoom) < .01f : Math.Abs(block.List.Font.SizeInPoints - 10.5f * zoom) < .01f), $"{how}: fonts");
            }
            Check(PlacesOf(page.Notes) == places, how + " changed the notes");
        }
        Shown(100, "Start");
        int width = ws.ZoomBar.Width;
        foreach (int percent in new[] { 75, 50 }) { Tap(smaller); Shown(percent, "Minus"); }
        Check(ws.ZoomBar.Width == width, "The bar changed its width");
        foreach (int percent in new[] { 75, 100, 125, 150 }) { Tap(larger); Shown(percent, "Plus"); }
        ws.RunKey(Keys.Control | Keys.Add); Shown(150, "Largest");
        Tap(value); Shown(100, "Click on the number");

        // The keys work while writing too and keep the caret; Ctrl+0 stays a format.
        ws.Blocks[0].Editor.Focus(); ws.Blocks[0].Editor.Select(2, 0);
        ws.RunKey(Keys.Control | Keys.OemMinus); Shown(75, "Ctrl+minus"); ws.RunKey(Keys.Control | Keys.Subtract); Shown(50, "Ctrl+numeric minus");
        ws.RunKey(Keys.Control | Keys.Oemplus); ws.RunKey(Keys.Control | Keys.Shift | Keys.Oemplus); Shown(100, "Ctrl+plus");
        Check(ws.Blocks[0].Editor.Focused && ws.Blocks[0].Editor.SelectionStart == 2 && !ws.RunKey(Keys.Control | Keys.D0), "Caret or Ctrl+0");
        Tap(larger); Check(ws.Blocks[0].Editor.Focused, "The bar took the focus"); Tap(value);

        // The wheel keeps the board under the pointer, over the surface and over every part of a note.
        ws.Canvas.AutoScrollPosition = new(300, 250); UiEvents();
        Point at = new(420, 330);
        PointF Under() => new((at.X - ws.Canvas.AutoScrollPosition.X) * 100f / ws.ZoomPercent, (at.Y - ws.Canvas.AutoScrollPosition.Y) * 100f / ws.ZoomPercent);
        PointF fixedAt = Under();
        foreach (int percent in new[] { 125, 150 })
        {
            Wheel(ws.Canvas, at, 120); Shown(percent, "Wheel");
            PointF now = Under();
            Check(Math.Abs(now.X - fixedAt.X) <= 2 && Math.Abs(now.Y - fixedAt.Y) <= 2, $"Point under the pointer moved: {fixedAt} to {now} at {percent}");
        }
        Wheel(ws.Canvas, at, -60); Shown(150, "Half a notch"); Wheel(ws.Canvas, at, -60); Shown(125, "Two halves"); ws.SetZoom(100); ws.Canvas.AutoScrollPosition = Point.Empty; UiEvents();
        foreach (Control part in new Control[] { ws.Blocks[0], ws.Blocks[0].Editor, ws.Blocks[0].TitleBox, ws.Blocks[1].Editor, ws.Blocks[2].List! })
        {
            Wheel(part, new(5, 5), 120); Shown(125, "Wheel over " + part.Name); Wheel(part, new(5, 5), -120); Shown(100, "Wheel back over " + part.Name);
        }
        // Also over a long text that scrolls itself, and over a written item.
        ws.Blocks[1].Editor.Text = string.Join("\n", Enumerable.Range(0, 60)); UiEvents();
        Wheel(ws.Blocks[1].Editor, new(5, 60), 120); Shown(125, "Long text"); ws.Blocks[2].List!.Edit(0); Wheel(ws.Blocks[2].List!.Box, new(2, 2), -120); Shown(100, "Written item");

        // During a drag the zoom waits.
        ws.Canvas.Focus();
        DragMouse(ws.Blocks[0], new(8, 8), new(40, 8), release: false); ws.RunKey(Keys.Control | Keys.Add); Check(ws.ZoomPercent == 100, "Zoom during a drag");
        ws.RunKey(Keys.Escape); Mouse(ws.Blocks[0], 0x202, new(8, 8), 0); Shown(100, "After a drag");

        // A flowing page and Home stay, the wheel with Ctrl does nothing there.
        ws.SetZoom(150); ws.SetMode(PageMode.Page); UiEvents();
        Check(ws.ZoomPercent == 100 && !ws.ZoomBar.Visible && ws.Blocks.All(block => block.Zoom == 1 && block.TitleBox.Font.SizeInPoints == 12), "Page mode");
        Wheel(ws.Blocks[0].Editor, new(5, 5), 120); Wheel(ws.Canvas, new(5, 5), 120);
        Check(ws.Blocks.All(block => block.List is not null || block.Editor.ZoomFactor == 1) && !ws.RunKey(Keys.Control | Keys.Add), "Zoom of a flowing page");
        int[] heights = [.. ws.Blocks.Select(block => block.Height)];
        ws.SetMode(PageMode.Board); UiEvents(); Shown(150, "Back on the board");
        ws.SetZoom(100); ws.SetMode(PageMode.Page); UiEvents();
        Check(ws.Blocks.Select(block => block.Height).SequenceEqual(heights), "The page is taller after a zoom");

        using var home = new NotesFixture(HomeGroupDocument());
        NoteBlock card = OnHome(home, home.Workspace!.Document.PinnedNotes().Single().Note);
        Wheel(card.Editor, new(5, 5), 120); Wheel(card.Editor, new(5, 5), 120);
        Check(card.Zoom == 1 && card.Editor.ZoomFactor == 1, "Zoom of a card on Home: " + card.Editor.ZoomFactor);
    }

    private static void ZoomPlaces()
    {
        foreach (float dpi in new[] { 1f, 1.25f })
        {
            using ScaledSystem? scaled = dpi > 1 ? new ScaledSystem(dpi) : null;
            using var f = new MemoirFixture(size: new Size(1800, 1000));
            // Odd places and sizes: they have no exact pixel at a small zoom.
            Rectangle[] odd = [new(49, 73, 201, 121), new(291, 101, 243, 143), new(563, 251, 181, 103)];
            Seed(f, BoardDocument(odd), size: new Size(1800, 1000));
            MemoirWorkspace ws = f.Workspace; MemoirPage page = PageNamed(ws, "Nástěnka");
            ws.OpenPage(page);
            string start = PlacesOf(page.Notes);
            foreach (int percent in Zooms)
            {
                string where = $" at {percent} %, DPI {dpi}: ";
                ws.SetGrid(false); ws.SetZoom(percent); UiEvents(); CheckShown(ws);
                MemoirNote note = page.Notes[0];
                void Back(string what) { Check(ws.RunHistory(undo: true) && PlacesOf(page.Notes) == start, "Undo of " + what + where + PlacesOf(page.Notes)); CheckShown(ws); Check(!ws.RunHistory(undo: true), "More steps of " + what + where); }
                float scale = dpi * percent / 100;
                // Only across: the height of the place stays to the unit, the size as well.
                DragMouse(ws.Blocks[0], new(4, 4), new(4 + 60, 4));
                Check(note.Y == 73 && note.Width == 201 && note.Height == 121 && Math.Abs(note.X - 49 - 60 / scale) <= 1.01f, "Move" + where + PlacesOf([note])); CheckShown(ws); Back("move");
                Point corner = new(ws.Blocks[0].Width - 4, ws.Blocks[0].Height - 4);
                DragMouse(ws.Blocks[0], corner, corner + new Size(0, 48));
                Check(note.X == 49 && note.Y == 73 && note.Width == 201 && Math.Abs(note.Height - 121 - 48 / scale) <= 1.01f, "Resize" + where + PlacesOf([note])); Back("resize");
                DragMouse(ws.Blocks[0], corner, new(5, 5));
                Check(note.Width == 140 && note.Height == 90, "Smallest size" + where + PlacesOf([note])); Back("smallest");
                // A press without a move changes nothing.
                Mouse(ws.Blocks[0], 0x201, new(4, 4)); Mouse(ws.Blocks[0], 0x202, new(4, 4), 0); UiEvents();
                Check(PlacesOf(page.Notes) == start && !ws.RunHistory(undo: true), "Press" + where);

                ws.SetGrid(true);
                DragMouse(ws.Blocks[0], new(4, 4), new(4 + (int)(50 * scale), 4 + (int)(30 * scale)));
                Check(note.X == 96 && note.Y == 96 && note.Width == 201, "Grid" + where + PlacesOf([note])); Back("grid");
                DragMouse(ws.Blocks[0], corner, corner + new Size((int)(62 * scale), (int)(46 * scale)));
                Check(note.X + note.Width == 312 && note.Y + note.Height == 240, "Resize on the grid" + where + PlacesOf([note])); Back("grid resize");

                // The selection keeps the exact distances of the notes.
                ws.Canvas.Focus(); ws.RunKey(Keys.Control | Keys.A);
                DragMouse(ws.Blocks[1], new(4, 4), new(4 + (int)(46 * scale), 4 + (int)(20 * scale)));
                Check(page.Notes[1].X == 336 && page.Notes[1].Y == 120 && page.Notes[0].X == 94 && page.Notes[0].Y == 92 && page.Notes[2].X == 608 && page.Notes[2].Width == 181, "Selection" + where + PlacesOf(page.Notes)); CheckShown(ws); Back("selection");
                ws.Canvas.Focus(); ws.RunKey(Keys.Control | Keys.A); ws.RunKey(Keys.Right);
                Check(page.Notes[0].X == 73 && page.Notes[2].X == 587, "Arrow" + where + PlacesOf(page.Notes)); Back("arrow");
                ws.RunKey(Keys.Control | Keys.A); f.Click("MemoirArrangeRight");
                Check(page.Notes.All(other => other.X + other.Width == 744), "Align" + where + PlacesOf(page.Notes)); Back("align");
                Point far = ws.Canvas.PointToClient(ws.Blocks[1].PointToScreen(new(ws.Blocks[1].Width - 6, ws.Blocks[1].Height + 6)));
                DragMouse(ws.Canvas, new(3, 3), far);
                Check(Picked(ws) == "0,1", "Rectangle" + where + Picked(ws)); ws.RunKey(Keys.Escape);
            }
            // A new note appears in the visible part of a scrolled and zoomed board.
            foreach (int percent in new[] { 50, 150 })
            {
                page.Notes[2].X = page.Notes[2].Y = 4000; ws.RefreshNotes(); ws.SetMode(PageMode.Page); ws.SetMode(PageMode.Board); ws.SetZoom(percent);
                ws.Canvas.AutoScrollPosition = new(900, 700); UiEvents();
                NoteBlock added = ws.AddNote(NoteKind.Sticky)!; UiEvents();
                Check(added.Left > 0 && added.Top > 0 && added.Left < 300 * dpi && added.Top < 300 * dpi, $"New note at {percent}: {added.Bounds}"); CheckShown(ws);
                ws.RunHistory(undo: true);
            }
        }
    }

    private static void ZoomWriting()
    {
        using var f = new MemoirFixture();
        MemoirDocument document = BoardDocument(ThreeNotes);
        document.Notebooks[0].Pages[0].Notes[0].Rtf = RichNote; document.Notebooks[0].Pages[0].Notes[0].Text = "Nadpis\nobyčejný text\nodrážka\n";
        Seed(f, document);
        MemoirWorkspace ws = f.Workspace; MemoirPage page = PageNamed(ws, "Nástěnka");
        ws.OpenPage(page);
        NoteBlock block = ws.Blocks[0]; MemoirNote note = block.Note;
        string stored = note.Rtf, shown = block.Editor.Rtf!;
        // Only looking: the text, the undo history and the file stay as they were.
        byte[] file = File.ReadAllBytes(ws.Store.FilePath);
        foreach (int percent in Zooms)
        {
            ws.SetZoom(percent); ws.ApplyTheme(false); ws.ApplyTheme(true); ws.SetMode(PageMode.Page); ws.SetMode(PageMode.Board); UiEvents();
            Check(block.Editor.Rtf == shown && note.Rtf == stored && !block.Editor.CanUndo && Math.Abs(block.Editor.ZoomFactor - percent / 100f) < .01f, $"Text after showing at {percent} %, factor {block.Editor.ZoomFactor}");
        }
        ws.SetMode(PageMode.Page); ws.SetMode(PageMode.Board);
        Check(ws.Flush() && page.Notes[0].Rtf == stored, "Stored text");

        // The same writing gives the same stored text at every zoom.
        string? expected = null;
        foreach (int percent in new[] { 100, 50, 75, 125, 150 })
        {
            ws.SetZoom(percent);
            Selected(block, block.Editor.TextLength, 0); Letters(block.Editor, "nové");
            Selected(block, block.Editor.TextLength - 4, 4).Toggle(FontStyle.Bold); block.Format.SetSize(14);
            Check(block.Format.State() is { Size: 14, Bold: true }, "Size of the text at " + percent);
            Selected(block, 0, 3); Check(ws.FormatBar.Visible && f.Find<Button>("MemoirFormatSize").Text == "18", "Format bar at " + percent + ": " + f.Find<Button>("MemoirFormatSize").Text);
            ws.Session.CommitAll();
            expected ??= note.Rtf;
            Check(note.Rtf == expected, $"Writing at {percent} % is stored differently:\n{note.Rtf}\n{expected}");
            ws.SetZoom(percent == 50 ? 75 : 50);
            for (int i = 0; i < 12 && ws.RunHistory(undo: true); i++) { }
            Check(block.Editor.Text.TrimEnd() == "Nadpis\nobyčejný text\nodrážka" && Math.Abs(block.Editor.ZoomFactor - ws.ZoomPercent / 100f) < .01f, $"Undo after a change of the zoom, factor {block.Editor.ZoomFactor}: {block.Editor.Text}");
        }
        // A note loaded again by an undo after the editor is gone keeps the zoom of the board.
        ws.SetZoom(150); Selected(block, block.Editor.TextLength, 0); Letters(block.Editor, "x");
        ws.OpenPage(PageNamed(ws, "Cíl")); Check(ws.ZoomPercent == 100, "Zoom of another page"); ws.OpenPage(page);
        Check(ws.RunHistory(undo: true) && !ws.Blocks[0].Editor.Text.EndsWith('x') && Math.Abs(ws.Blocks[0].Editor.ZoomFactor - 1.5f) < .01f, "Undo in a new editor");

        // An item is written exactly where it is painted, the title and the format keep working.
        foreach (int percent in Zooms)
        {
            ws.SetZoom(percent);
            ChecklistView list = ws.Blocks[2].List!; int before = ws.Blocks[2].Note.Items!.Count;
            list.Add(before, "položka " + percent); UiEvents();
            Check(list.Box.Visible && list.Box.Font.SizeInPoints == list.Font.SizeInPoints && list.Box.Height >= list.Box.Font.Height && list.Box.Left == (int)Math.Round(28 * percent / 100f), $"Written item at {percent}: {list.Box.Bounds}");
            Press(list.Box, Keys.Escape);
            Check(ws.Blocks[2].Note.Items!.Count == before + 1, "Item at " + percent);
        }
        ws.SetZoom(100);
        Check(ws.Flush() && !File.ReadAllBytes(ws.Store.FilePath).SequenceEqual(file), "Save");
    }

    private const string RichNote = @"{\rtf1\ansi\ansicpg1250\deff0{\fonttbl{\f0 Segoe UI;}{\f1 Symbol;}}\pard\b\f0\fs36 Nadpis\b0\fs21\par oby\'e8ejn\'fd text\par" +
        @"\pard{\pntext\f1\'B7\tab}{\*\pn\pnlvlblt\pnf1\pnindent0{\pntxtb\'B7}}\fi-360\li360 odr\'e1\'9eka\par}";

    private static void ZoomFitAndStore()
    {
        using var f = new MemoirFixture();
        MemoirDocument document = BoardDocument(ThreeNotes);
        MemoirPage Board(string title, params Rectangle[] places) { MemoirPage page = BoardDocument(places).Notebooks[0].Pages[0]; page.Title = title; document.Notebooks[0].Pages.Add(page); return page; }
        Board("Dvacet", [.. Enumerable.Range(0, 20).Select(i => new Rectangle(24 + i % 5 * 260, 24 + i / 5 * 200, 240, 180))]);
        Board("Sto", [.. Enumerable.Range(0, 100).Select(i => new Rectangle(24 + i % 10 * 260, 24 + i / 10 * 200, 240, 180))]);
        Board("Daleko", new(2000, 1500, 300, 200), new(2400, 1600, 300, 200));
        Seed(f, document);
        MemoirWorkspace ws = f.Workspace;
        string layout = Path.Combine(f.Temp.Root, MemoirLayoutStore.FileName);
        byte[] notes = File.ReadAllBytes(ws.Store.FilePath);
        foreach (var (title, percent, all) in new[] { ("Nástěnka", 100, true), ("Dvacet", 75, true), ("Sto", 50, false), ("Daleko", 100, true), ("Cíl", 100, true) })
        {
            ws.OpenPage(PageNamed(ws, title)); ws.SetZoom(title == "Cíl" ? 100 : 150); ws.Canvas.AutoScrollPosition = new(9000, 9000); UiEvents();
            if (title == "Cíl") { Check(!f.Find<Button>("MemoirZoomFit").Enabled, "Show all on an empty board"); ws.FitBoard(); }
            else Tap(f.Find<Button>("MemoirZoomFit"));
            Rectangle view = ws.Canvas.ClientRectangle;
            Check(ws.ZoomPercent == percent, $"Show all of {title}: {ws.ZoomPercent}");
            Check(ws.Blocks.Count == 0 || view.Contains(ws.Blocks[0].Bounds) && (!all || ws.Blocks.All(block => view.Contains(block.Bounds) && block.Bottom <= f.Find<Control>("MemoirBoardBar").Top)), $"Shown notes of {title}: {ws.Blocks.Count(block => view.Contains(block.Bounds))} of {ws.Blocks.Count}");
            CheckShown(ws);
        }
        // From the keyboard it is in the menu of the page, only on a board.
        ws.OpenPage(PageNamed(ws, "Dvacet")); ws.SetZoom(150);
        f.Click("MemoirPageMenu"); ToolStripItem fit = ws.PageMenu.Items["MemoirFitBoard"]!; Check(fit is { Available: true, Enabled: true }, "Menu"); fit.PerformClick(); ws.PageMenu.Close(); UiEvents();
        Check(ws.ZoomPercent == 75, "Show all from the menu");

        // Every page has its own zoom, over a restart; the notes and their file do not know about it.
        ws.OpenPage(PageNamed(ws, "Nástěnka")); ws.SetZoom(125);
        Check(!ws.Dirty && File.ReadAllBytes(ws.Store.FilePath).SequenceEqual(notes), "Zoom marked the notes changed");
        f.Restart(); ws = f.Workspace;
        Check(ws.CurrentPage!.Title == "Nástěnka" && ws.ZoomPercent == 125, "Restart: " + ws.ZoomPercent); CheckShown(ws);
        ws.OpenPage(PageNamed(ws, "Sto")); Check(ws.ZoomPercent == 50, "Other page after a restart"); CheckShown(ws);
        ws.OpenPage(PageNamed(ws, "Cíl")); Check(ws.ZoomPercent == 100, "A page without a zoom");
        Check(File.ReadAllBytes(ws.Store.FilePath).SequenceEqual(notes), "Notes changed by looking at them");

        // A deleted page leaves the layout file with its zoom.
        Guid gone = PageNamed(ws, "Sto").Id; ws.OpenPage(PageNamed(ws, "Sto")); ws.DeletePage(); UiEvents();
        f.Restart(); ws = f.Workspace;
        Check(!File.ReadAllText(layout).Contains(gone.ToString(), StringComparison.Ordinal), "Deleted page in the layout");

        // Read-only: looking closer works, nothing is written.
        ws.OpenPage(PageNamed(ws, "Nástěnka")); byte[] saved = File.ReadAllBytes(layout), current = File.ReadAllBytes(ws.Store.FilePath);
        using (ws.Session.TryFreeze())
        {
            ws.SetZoom(50); UiEvents(); CheckShown(ws);
            Check(ws.ZoomPercent == 50 && f.Find<Button>("MemoirZoomIn").Enabled && File.ReadAllBytes(layout).SequenceEqual(saved) && File.ReadAllBytes(ws.Store.FilePath).SequenceEqual(current), "Read-only zoom");
        }
        // The narrowest window: the bars do not cover each other.
        foreach (Size size in new[] { new Size(1280, 820), new Size(840, 600), new Size(660, 480) })
        {
            f.Window.Size = size; UiEvents(); ws.Canvas.Focus(); ws.SelectNotes(ws.Blocks); UiEvents();
            Control[] bars = [ws.ZoomBar, f.Find<Control>("MemoirBoardBar"), ws.SelectionBar];
            Check(bars.All(bar => bar.Visible && bar.Parent!.ClientRectangle.Contains(bar.Bounds)) && !bars[0].Bounds.IntersectsWith(bars[1].Bounds) && !bars[2].Bounds.IntersectsWith(bars[0].Bounds) && !bars[2].Bounds.IntersectsWith(bars[1].Bounds),
                $"Bars at {size}: {string.Join(" ", bars.Select(bar => bar.Bounds))} in {bars[0].Parent!.ClientSize}");
        }
        // An unknown step is ignored, damaged values lose the layout only, and an older file has none.
        Guid id = PageNamed(ws, "Nástěnka").Id; int count = ws.Document.Notebooks[0].Pages.Count;
        ws.Stop(); f.Close(); current = File.ReadAllBytes(Path.Combine(f.Temp.Root, Path.GetFileName(ws.Store.FilePath)));
        foreach (var (text, percent) in new[] { ($"{{\"{id}\":125}}", 125), ($"{{\"{id}\":80}}", 100), ($"{{\"{id}\":-5}}", 100), ("\"x\"", 100), ("null", 100) })
        {
            File.WriteAllText(layout, "{\"schema\":1,\"layout\":{\"navigation\":true,\"grid\":true,\"zoom\":" + text + "}}");
            f.Open(); ws = f.Workspace; ws.OpenPage(PageNamed(ws, "Nástěnka"));
            Check(ws.ZoomPercent == percent && ws.Session.LoadError is null && ws.Document.Notebooks[0].Pages.Count == count, $"Layout {text}: {ws.ZoomPercent}"); CheckShown(ws);
            ws.Stop(); f.Close();
            Check(File.ReadAllBytes(ws.Store.FilePath).SequenceEqual(current), "Notes changed by a layout");
        }
        f.Open();
    }

    private static void ZoomShots(string directory)
    {
        Directory.CreateDirectory(directory);
        foreach (bool dark in new[] { false, true })
        foreach (float scale in new[] { 1f, 1.5f })
        foreach (Size logical in new[] { new Size(1296, 860), new Size(840, 600) })
        {
            using ScaledSystem? scaled = scale > 1 ? new ScaledSystem(scale) : null;
            string suffix = $"{(int)(scale * 100)}-{(logical.Width > 1000 ? "bezne" : "minimalni")}-{(dark ? "tma" : "svetlo")}.png";
            using var f = new MemoirFixture();
            Seed(f, SelectionShotDocument(), dark, new((int)(logical.Width * scale), (int)(logical.Height * scale)));
            MemoirWorkspace ws = f.Workspace;
            ws.OpenPage(PageNamed(ws, "Zazimování")); ws.SetGrid(true);
            foreach (MemoirNotebook other in ws.Document.Notebooks.Skip(1)) ws.Tree.Find(other)!.Collapse();
            ws.Session.SetDoneLast(ws.Blocks[1].Note, true);
            foreach (int percent in new[] { 50, 100, 150 })
            {
                ws.SetZoom(percent); if (scale > 1) foreach (NoteBlock block in ws.Blocks) block.Editor.ZoomFactor = scale * percent / 100;
                ws.Canvas.Focus(); ws.SelectNotes(ws.Blocks.Skip(2)); ws.Canvas.AutoScrollPosition = Point.Empty; ws.PerformLayout(); UiEvents();
                using Bitmap bitmap = Capture(f.Window); bitmap.Save(Path.Combine(directory, $"c-zoom{percent}-{suffix}"), ImageFormat.Png);
            }
        }
    }
}
