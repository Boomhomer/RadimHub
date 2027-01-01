using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using RadimHub.ImageProcessing;
using RadimHub.Modules.Memoir.Data;

namespace RadimHub.Modules.Memoir.UI;

/// <summary>
/// Images, files and links on a page (MEM-RC): inserting from the clipboard, a drop or a file, the bar of the focused image, the enlarged view
/// and copies for other programs. An import runs outside the window; its result is one step of the history. Leaving Memoir,
/// a restore or the end of the application cancels it without a trace.
/// </summary>
internal sealed partial class MemoirWorkspace
{
    private const int FrameHeight = 64, FrameWidth = 380;
    private static readonly (MediaSize Size, string Name)[] PictureSizes = [(MediaSize.Small, "Malý"), (MediaSize.Medium, "Střední"), (MediaSize.Full, "Celá šířka")];
    private readonly QuietButton _addImage = new() { Name = "MemoirAddImage", Text = "Obrázek", Icon = MemoirIcon.Image, AccessibleName = "Vložit obrázek" };
    private readonly MediaFrame _importFrame = new() { Name = "MemoirImport", Visible = false }, _dropFrame = new() { Name = "MemoirDropPlace", Visible = false, Enabled = false };
    private readonly PictureViewer _viewer = new();
    private FloatingBar _pictureBar = null!;
    private QuietButton[] _sizeButtons = [];
    private CancellationTokenSource? _import;
    private Task _imports = Task.CompletedTask;
    private NoteBlock? _pictured, _viewed;
    private NoteBlock? _importAfter;
    private Point? _importAt;

    /// <summary>The stored contents over which every complete backup gets large; the user is told once, when it is crossed.</summary>
    internal const long MuchContent = 1024L * 1024 * 1024;
    /// <summary>Test seam: the size of the stored contents.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<long>? TotalOverride { get; set; }

    /// <summary>Something to insert: its name and the reading of its content outside the window.</summary>
    internal sealed record PictureSource(string Name, Func<CancellationToken, Task<(Picture? Picture, string? Error)>> Read);

    /// <summary>Test seams: chosen files, the target of a copy and the messages instead of dialogs.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<string[]?>? PickOverride { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<string, string?>? SaveOverride { get; set; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Action<string>? TellOverride { get; set; }
    internal Task Imports => _imports;
    internal PictureViewer Viewer => _viewer;
    internal FloatingBar PictureBar => _pictureBar;
    internal MediaFrame ImportFrame => _importFrame;
    internal MediaFrame DropFrame => _dropFrame;

    private void BuildMedia()
    {
        _sizeButtons = [.. PictureSizes.Select(entry =>
        {
            var button = new QuietButton { Name = "MemoirPicture" + entry.Size, Text = entry.Name, AccessibleName = "Velikost: " + entry.Name, Tag = entry.Size, KeepsFocus = true };
            button.Click += (_, _) => { if (_pictured is { } block) SetPictureSize(block, entry.Size); };
            return button;
        })];
        QuietButton Command(string name, string text, string label, MemoirIcon icon, Action<NoteBlock> run)
        {
            var button = new QuietButton { Name = name, Text = text, AccessibleName = label, Icon = icon, KeepsFocus = true };
            button.Click += (_, _) => { if (_pictured is { IsDisposed: false } block) run(block); };
            _tips.SetToolTip(button, label);
            return button;
        }
        QuietButton more = null!;
        more = Command("MemoirPictureMore", "", "Další možnosti obrázku", MemoirIcon.Dots, block => ShowNoteMenu(block, more, new Point(0, more.Height + Px(4))));
        _pictureBar = new FloatingBar(_sizeButtons, [Command("MemoirPictureCaption", "Popisek", "Popisek pod obrázkem", MemoirIcon.None, block => block.EditTitle())],
            [Command("MemoirPictureOpen", "Otevřít", "Otevřít kopii v programu Windows", MemoirIcon.OpenOut, OpenOutside), Command("MemoirPictureSave", "Uložit kopii", "Uložit kopii obrázku", MemoirIcon.Save, SaveCopy)],
            [more]) { Name = "MemoirPictureBar", AccessibleName = "Obrázek", Visible = false };
        _addImage.Click += (_, _) => PickPictures(null, null);
        _importFrame.Cancel.Click += (_, _) => CancelImport();
        _viewer.Closed += () => { if (_viewed is { IsDisposed: false } block) block.FocusContent(); else _canvas.Focus(); _viewed = null; };
        _viewer.VisibleChanged += (_, _) => { UpdatePictureBar(); UpdateTableBar(); };
        AcceptDrops(_canvas);
    }

    private void ThemeMedia()
    {
        _pictureBar.ApplyPalette(_palette);
        _importFrame.ApplyPalette(_palette);
        _dropFrame.ApplyPalette(_palette);
        _viewer.ApplyPalette(_palette);
    }

    // ---- The bar of the image --------------------------------------------------------------------------------------

    /// <summary>Shows the bar below the focused image and its caption; on the board without the sizes of a page.</summary>
    private void UpdatePictureBar()
    {
        if (IsDisposed || _pictureBar is null || _placing) return;
        NoteBlock? block = _blocks.Find(candidate => candidate.Picture is { Focused: true });
        if (block is null || _viewer.Visible || block.Moving || Selection.Any())
        {
            _pictureBar.Visible = false;
            if (block is null && !_noteMenu.Visible) _pictured = null;
            return;
        }
        _pictured = block;
        foreach (QuietButton button in _sizeButtons)
        {
            button.LeftOut = !Flowing;
            button.Active = Equals(button.Tag, block.Note.Media!.Size);
            button.AccessibleDescription = button.Active ? "Vybráno" : null;
        }
        foreach (QuietButton button in _pictureBar.Buttons) button.Enabled = !ReadOnlyNow || button.Name is "MemoirPictureOpen" or "MemoirPictureSave";
        Size bar = _pictureBar.Arrange(_canvas.ClientSize.Width - 2 * Px(4));
        var picture = new Rectangle(block.Left + block.Picture!.Left, block.Top + block.Picture.Top, block.Picture.Width, block.Picture.Height);
        int floor = _stage.Height - Px(8) - (_boardBar.Visible ? _stage.Height - _boardBar.Top : 0), y = block.Bottom + Px(8);
        if (y + bar.Height > floor) y = picture.Top - bar.Height - Px(8);
        if (y < Px(8)) y = Math.Max(Px(8), Math.Min(picture.Bottom, floor) - bar.Height - Px(8)); // over a tall image
        _pictureBar.SetBounds(Math.Clamp(picture.Left + (picture.Width - bar.Width) / 2, Px(4), Math.Max(Px(4), _canvas.ClientSize.Width - bar.Width - Px(4))), y, bar.Width, bar.Height);
        _pictureBar.Visible = picture.Bottom > 0 && picture.Top < _stage.Height;
        if (_pictureBar.Visible) _pictureBar.BringToFront();
    }

    internal void SetPictureSize(NoteBlock block, MediaSize size)
    {
        if (_page is not { } page || ReadOnlyNow || block.Note.Media is not { } before || before.Size == size) return;
        MemoirNote note = block.Note;
        MemoirMedia after = before with { Size = size };
        bool Put(MemoirMedia media) { note.Media = media; return page.Notes.Contains(note); }
        Put(after);
        Record(note, () => Put(before), () => Put(after));
        PlaceBlocks();
        UpdatePictureBar();
        MarkDirty(page);
    }

    // ---- The enlarged view and copies ------------------------------------------------------------------------------

    internal void Enlarge(NoteBlock block)
    {
        if (block.Note.Media is not { } media) return;
        _viewed = block;
        _viewer.Open(_session.Media.Read(media.Sha256) is { } bytes ? PictureCache.Decode(bytes) : null, block.TitleBox.TextLength > 0 ? block.TitleBox.Text : media.Name);
        _pictureBar.Visible = false;
    }

    /// <summary>The content or the target of the link in its usual program (or inside Memoir for internal links).</summary>
    internal void OpenOutside(NoteBlock block)
    {
        if (block.Note.Kind == NoteKind.Link && MemoirTarget.IsInternal(block.Note.Target))
        {
            OpenInternalLink(block);
            return;
        }
        _ = NoteOpener.OpenAsync(_session, block.Note, Tell);
    }

    internal void SaveCopy(NoteBlock block)
    {
        if (block.Note.Media is not { } media || NoteOpener.Content(_session, media, Tell) is not { } data) return;
        string name = MediaCopies.SafeName(media);
        string? path;
        if (SaveOverride is { } save) path = save(name);
        else
        {
            using var dialog = new SaveFileDialog { Title = "Uložit kopii", FileName = name, DefaultExt = media.Type, OverwritePrompt = true };
            dialog.Filter = (media.Type.Length == 0 ? "" : media.Type.ToUpperInvariant() + "|*." + media.Type + "|") + "Všechny soubory|*.*";
            path = dialog.ShowDialog(FindForm()) == DialogResult.OK ? dialog.FileName : null;
        }
        if (path is null) return;
        try { File.WriteAllBytes(path, data); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { Tell("Kopii se nepodařilo uložit.\n\n" + error.Message); }
    }

    private void Tell(string text)
    {
        if (TellOverride is { } tell) tell(text);
        else if (!IsDisposed) MessageBox.Show(FindForm(), text, "Memoir", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    // ---- What can be inserted --------------------------------------------------------------------------------------

    internal void PickPictures(NoteBlock? after, NoteBlock? replace, bool asFiles = false)
    {
        if (_page is null || ReadOnlyNow) return;
        string[]? files;
        if (PickOverride is { } pick) files = pick();
        else
        {
            using var dialog = new OpenFileDialog { Title = asFiles ? "Vložit soubor" : "Vložit obrázek", Multiselect = true, Filter = asFiles ? "Všechny soubory|*.*" : ImageFormats.FileFilter };
            files = dialog.ShowDialog(FindForm()) == DialogResult.OK ? dialog.FileNames : null;
        }
        if (files is { Length: > 0 }) InsertPictures(FromFiles(files, asFiles), after, null, replace);
    }

    /// <summary>An image is shown as an image, anything else is stored as a file; chosen as a file, an image keeps its original form too.</summary>
    private static PictureSource[] FromFiles(IEnumerable<string> paths, bool asFiles = false) => [.. paths.Select(path => new PictureSource(
        Path.GetFileName(path.TrimEnd('\\')) is { Length: > 0 } name ? name : path,
        token => Task.Run(() => asFiles || !ImageFormats.IsImagePath(path) || Directory.Exists(path) ? FileImport.ReadAsync(path, token) : PictureImport.ReadFileAsync(path, token), token)))];

    /// <summary>
    /// Ctrl+V for the whole page: files come first, then a text, which belongs to the note being written, and an image last.
    /// False leaves the key to the focused note.
    /// </summary>
    private bool PastePictures()
    {
        if (_page is null || ReadOnlyNow || SearchBox.Focused || !_canvas.ContainsFocus) return false;
        NoteBlock? at = _blocks.Find(block => block.ContainsFocus);
        bool writing = at is not null && (at.Editor.Focused || at.TitleBox.Focused || at.List?.Box.Focused == true || at.Table?.Box.Focused == true);
        try
        {
            if (Clipboard.ContainsFileDropList()) { InsertPictures(FromFiles(Clipboard.GetFileDropList().Cast<string>().ToArray()), at, null); return true; }
            if (writing && Clipboard.ContainsText()) return false;
            if (CopiedTable() is { } cells) { PasteTable(cells, at); return true; }
            string name = "Snímek " + DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss", CultureInfo.InvariantCulture) + ".png";
            // Browsers and the snipping tool offer PNG as well; only that keeps the transparency.
            if (Clipboard.GetDataObject()?.GetData("PNG") is MemoryStream png)
            {
                byte[] data = png.ToArray();
                InsertPictures([new(name, token => PictureImport.ReadAsync(new MemoryStream(data), name, token))], at, null);
                return true;
            }
            if (!Clipboard.ContainsImage() || Clipboard.GetImage() is not { } image) return false;
            InsertPictures([new(name, token => Task.Run(async () =>
            {
                using var stream = new MemoryStream();
                using (image) image.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
                stream.Position = 0;
                return await PictureImport.ReadAsync(stream, name, token).ConfigureAwait(false);
            }, token))], at, null);
            return true;
        }
        catch (ExternalException) { return false; } // another program holds the clipboard
    }

    /// <summary>Files dropped on the page; a text editor takes the drag itself, so it passes it on as well.</summary>
    private void AcceptDrops(Control target)
    {
        target.AllowDrop = true;
        target.DragEnter += (_, e) => ShowDrop(e);
        target.DragOver += (_, e) => ShowDrop(e);
        target.DragLeave += (_, _) => HideDrop();
        target.DragDrop += (_, e) =>
        {
            HideDrop();
            if (DroppedFiles(e) is not { } files) return;
            Point at = _canvas.PointToClient(new Point(e.X, e.Y));
            FindForm()?.Activate();
            DropPictures(FromFiles(files), at);
        };
    }

    private string[]? DroppedFiles(DragEventArgs e) => _page is null || ReadOnlyNow || _viewer.Visible ? null
        : e.Data?.GetDataPresent(DataFormats.FileDrop) == true && e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } files ? files : null;

    private void ShowDrop(DragEventArgs e)
    {
        e.Effect = DragDropEffects.None;
        if (DroppedFiles(e) is not { } files) { HideDrop(); return; }
        e.Effect = DragDropEffects.Copy;
        ShowDropPlace(files.Length, _canvas.PointToClient(new Point(e.X, e.Y)));
    }

    internal void ShowDropPlace(int count, Point at)
    {
        string heading = count switch { 1 => "Pustit sem 1 soubor", < 5 => $"Pustit sem {count} soubory", _ => $"Pustit sem {count} souborů" };
        _dropFrame.Show(heading, count == 1 ? "uloží se jeho kopie" : "uloží se jejich kopie", cancel: false);
        if (Flowing)
        {
            int index = DropIndex(at.Y), side = Px(NoteBlock.Gutter);
            int line = _blocks.Count == 0 ? _append.Top : index < _blocks.Count ? _blocks[index].Top - Px(NoteGap) / 2 : _blocks[^1].Bottom + Px(NoteGap) / 2;
            _dropFrame.SetBounds(_append.Left + Px(8), line - Px(FrameHeight) / 2, Math.Max(Px(200), _blocks.Count == 0 ? Px(FrameWidth) : _blocks[0].Width - side), Px(FrameHeight));
        }
        else _dropFrame.SetBounds(at.X, at.Y, Px(FrameWidth), Px(FrameHeight));
        _dropFrame.Visible = true;
        _dropFrame.BringToFront();
    }

    private void HideDrop() => _dropFrame.Visible = false;
    private int DropIndex(int y) => _blocks.Count(block => (block.Top + block.Bottom) / 2 < y);

    internal void DropPictures(PictureSource[] sources, Point at)
    {
        if (Flowing)
        {
            int index = DropIndex(at.Y);
            InsertPictures(sources, index == 0 ? null : _blocks[index - 1], null, first: index == 0);
            return;
        }
        Point scroll = _canvas.AutoScrollPosition;
        int x = OnBoard(at.X - scroll.X), y = OnBoard(at.Y - scroll.Y);
        InsertPictures(sources, null, _grid ? new(OnGrid(x), OnGrid(y)) : new(x, y));
    }

    // ---- Import ----------------------------------------------------------------------------------------------------

    /// <summary>
    /// Reads and stores the images and files one by one and adds a note for each: on a page below <paramref name="after"/> or at its
    /// beginning, on the board beside each other from <paramref name="at"/>. What cannot be used is named at the end.
    /// </summary>
    internal void InsertPictures(IReadOnlyList<PictureSource> sources, NoteBlock? after, Point? at, NoteBlock? replace = null, bool first = false)
    {
        if (_page is not { } page || ReadOnlyNow || sources.Count == 0) return;
        _imports = Run(_imports);

        async Task Run(Task before)
        {
            await before.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext); // one after another, in the order they came
            if (IsDisposed || ReadOnlyNow) return;
            using var cancel = _import = new CancellationTokenSource();
            var pictures = new List<Picture>();
            var refused = new List<string>();
            long added = 0;
            try
            {
                _importAfter = after ?? (first ? null : _blocks.LastOrDefault());
                _importAt = at;
                for (int i = 0; i < sources.Count; i++)
                {
                    if (page == _page) ShowImport(sources[i].Name, i, sources.Count);
                    (Picture? picture, string? error) = await sources[i].Read(cancel.Token);
                    cancel.Token.ThrowIfCancellationRequested();
                    if (picture is { Content: null }) { pictures.Add(picture); continue; }
                    if (picture is not null)
                    {
                        MemoirMediaStore store = _session.Media;
                        bool stored = false;
                        await Task.Run(() => stored = store.Put(picture.Content!, out error), CancellationToken.None);
                        cancel.Token.ThrowIfCancellationRequested();
                        if (stored)
                        {
                            _session.Pictures.Forget(picture.Media!.Sha256);
                            pictures.Add(picture with { Content = null }); // many files must not wait in the memory
                            added += picture.Media.Bytes;
                            continue;
                        }
                    }
                    refused.Add(sources[i].Name + ": " + error);
                }
            }
            catch (OperationCanceledException) { return; } // a content stored already is cleaned up later
            finally
            {
                if (_import == cancel) _import = null;
                if (!IsDisposed) HideImport();
            }
            if (IsDisposed || ReadOnlyNow || NotebookOf(page) is null) return;
            string[] large = [.. pictures.Where(picture => picture.Ask).Select(picture => MemoirTarget.NameOf(picture.Target!))];
            if (large.Length > 0 && !Confirm((large.Length == 1 ? "Tento soubor má víc než 50 MB, takže se do Memoiru neuloží:" : "Tyto soubory mají víc než 50 MB, takže se do Memoiru neuloží:") +
                "\n\n" + string.Join("\n", large) + "\n\nVložit místo toho odkaz? Odkaz není v záloze.")) pictures.RemoveAll(picture => picture.Ask);
            if (IsDisposed || ReadOnlyNow || NotebookOf(page) is null) return; // a dialog was open
            if (pictures.Count > 0) AddPictures(page, pictures, after?.Note, at, replace?.Note, first);
            if (refused.Count > 0) Tell((refused.Count == 1 ? "Tento soubor se nepodařilo vložit:\n\n" : "Tyto soubory se nepodařilo vložit:\n\n") + string.Join("\n", refused));
            if (added > 0 && (TotalOverride?.Invoke() ?? _session.Media.TotalBytes()) is var total && total > MuchContent && total - added <= MuchContent)
                Tell("Obrázky a soubory v Memoiru už zabírají víc než 1 GB. Každá úplná záloha je ponese všechny, bude proto větší a potrvá déle.");
        }
    }

    private void AddPictures(MemoirPage page, List<Picture> pictures, MemoirNote? after, Point? at, MemoirNote? replaced, bool first)
    {
        const int side = 360, tallest = 480, gap = 24, across = 3;
        CommitBlocks();
        Point scroll = _canvas.AutoScrollPosition;
        // The empty note with the slash gives its place to the image, unless something was written there meanwhile.
        if (replaced is not { Pinned: false, Text.Length: 0, Title: null } || !page.Notes.Contains(replaced)) replaced = null;
        bool board = page.Mode == PageMode.Board && page == _page;
        Point from = at ?? (replaced is not null ? new(replaced.X, replaced.Y)
            : board ? new(OnBoard(-scroll.X) + gap + 28 * (page.Notes.Count % 6), OnBoard(-scroll.Y) + gap + 28 * (page.Notes.Count % 6))
            : new(gap, page.Notes.Select(other => other.Y + other.Height).DefaultIfEmpty().Max() + gap));
        int x = from.X, y = from.Y, row = 0, index = replaced is not null ? page.Notes.IndexOf(replaced)
            : first ? 0 : after is not null && page.Notes.Contains(after) ? page.Notes.IndexOf(after) + 1 : page.Notes.Count;
        var notes = new List<MemoirNote>();
        foreach (Picture picture in pictures)
        {
            if (notes.Count > 0 && notes.Count % across == 0) { x = from.X; y += row + gap; row = 0; }
            MemoirMedia? image = picture.Media is { IsFile: false } media ? media : null;
            double scale = image is null ? 1 : Math.Min(1, Math.Min((double)side / image.Width, (double)tallest / image.Height));
            var note = new MemoirNote
            {
                Kind = image is not null ? NoteKind.Image : picture.Media is not null ? NoteKind.File : NoteKind.Link, Media = picture.Media, Target = picture.Target, Title = picture.Title,
                Text = picture.Media?.Name ?? picture.Target!, X = Math.Clamp(x, 0, MemoirDocument.MaxPosition), Y = Math.Clamp(y, 0, MemoirDocument.MaxPosition),
                Width = image is null ? 360 : Math.Max(MemoirDocument.MinWidth, (int)Math.Round(image.Width * scale)),
                Height = image is null ? MemoirDocument.RowHeight : Math.Max(MemoirDocument.MinHeight, (int)Math.Round(image.Height * scale))
            };
            notes.Add(note);
            x += note.Width + gap;
            row = Math.Max(row, note.Height);
        }
        bool Add()
        {
            if (replaced is not null) page.Notes.Remove(replaced);
            page.Notes.InsertRange(Math.Min(index, page.Notes.Count), notes);
            return true;
        }
        Add();
        foreach (NoteBlock block in _blocks) block.Format.EndTyping();
        _session.History(page).Record(notes, () =>
        {
            if (notes.Count(page.Notes.Remove) == 0) return false;
            if (replaced is not null) page.Notes.Insert(Math.Min(index, page.Notes.Count), replaced);
            return true;
        }, Add);
        if (page == _page)
        {
            SyncBlocks();
            UpdateCommands();
            NoteBlock last = _blocks.First(block => block.Note == notes[^1]);
            BringIntoView(_blocks.First(block => block.Note == notes[0]));
            if (!SearchBox.Focused) last.FocusContent();
            UpdatePictureBar();
        }
        MarkDirty(page);
    }

    // ---- Links, names and callouts ---------------------------------------------------------------------------------

    /// <summary>Test seam: answers the dialog of a link (its name and target, null cancels).</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<string, string, (string Name, string Target)?>? LinkOverride { get; set; }

    private (string? Name, string Target)? AskLink(string title, string name, string target)
    {
        if (LinkOverride is { } answer)
            return answer(name, target) is { } given && MemoirTarget.From(given.Target) is { } valid ? (given.Name.Trim() is { Length: > 0 } text ? text : null, valid) : null;
        using var dialog = new LinkDialog(title, name, target, _tokens, RadimHub.VisualIdentity.ModuleIdentity.For(ModuleId).AccentFor(_dark));
        return dialog.ShowDialog(FindForm()) == DialogResult.OK ? dialog.Result : null;
    }

    internal void AddLink(NoteBlock? after, NoteBlock? replace)
    {
        if (_page is null || ReadOnlyNow || AskLink("Nový odkaz", "", "") is not { } link) return;
        InsertPictures([new(link.Name ?? link.Target, _ => Task.FromResult<(Picture?, string?)>((new(null, null, link.Target, link.Name), null)))], after, null, replace);
    }

    internal void EditLink(NoteBlock block)
    {
        MemoirNote note = block.Note;
        if (ReadOnlyNow || note.Target is not { } target || AskLink("Upravit odkaz", note.Title ?? "", target) is not { } link) return;
        Alter(block, (note.Title, note.Target), (link.Name, link.Target), value => (note.Title, note.Target, note.Text) = (value.Item1, value.Item2, value.Item2));
    }

    /// <summary>Gives a stored file another name to show; the file itself keeps its own.</summary>
    internal void RenameFile(NoteBlock block)
    {
        MemoirNote note = block.Note;
        if (ReadOnlyNow || note.Media is not { } media || Ask("Přejmenovat", "Název v poznámce", note.Title ?? media.Name) is not { } name) return;
        Alter(block, note.Title, name == media.Name ? null : name, value => note.Title = value);
    }

    /// <summary>Another kind of a callout; its heading follows unless the user has written their own.</summary>
    internal void SetCallout(NoteBlock block, CalloutKind kind)
    {
        if (ReadOnlyNow || block.Note.Callout is not { } before) return;
        block.Commit();
        MemoirNote note = block.Note;
        string? title = note.Title is null || note.Title == NoteBlock.CalloutName(before) ? NoteBlock.CalloutName(kind) : note.Title;
        Alter(block, (before, note.Title), (kind, title), value => (note.Callout, note.Title) = (value.Item1, value.Item2));
    }

    /// <summary>One step that changes something of a note besides its text.</summary>
    private void Alter<T>(NoteBlock block, T before, T after, Action<T> set)
    {
        if (_page is not { } page || EqualityComparer<T>.Default.Equals(before, after)) return;
        MemoirNote note = block.Note;
        bool Put(T value) { set(value); return page.Notes.Contains(note); }
        Put(after);
        Record(note, () => Put(before), () => Put(after));
        block.Reload();
        block.ApplyTheme(_dark);
        PlaceBlocks();
        MarkDirty(page, others: note.Pinned);
    }

    private void ShowImport(string name, int index, int count)
    {
        _importFrame.Show(count == 1 ? "Vkládám" : $"Vkládám {index + 1} z {count}", name, cancel: true);
        if (_importFrame.Visible) return;
        _importFrame.Visible = true;
        PlaceBlocks();
        _importFrame.BringToFront();
        if (Flowing) ScrollTo(_importFrame.Top, _importFrame.Bottom);
    }

    private void HideImport()
    {
        _importAfter = null;
        _importAt = null;
        if (!_importFrame.Visible) return;
        _importFrame.Visible = false;
        PlaceBlocks();
    }

    /// <summary>The frame on the board; on a page <see cref="FlowBlocks"/> keeps a place for it.</summary>
    private void PlaceImport()
    {
        Point scroll = _canvas.AutoScrollPosition, at = _importAt ?? new(OnBoard(-scroll.X) + 24, OnBoard(-scroll.Y) + 24);
        _importFrame.SetBounds(At(at.X) + scroll.X, At(at.Y) + scroll.Y, Px(FrameWidth), Px(FrameHeight));
    }

    /// <summary>An unfinished import leaves nothing behind.</summary>
    internal void CancelImport() => _import?.Cancel();
}
