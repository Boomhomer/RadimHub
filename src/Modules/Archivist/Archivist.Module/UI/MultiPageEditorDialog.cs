using System.Drawing.Drawing2D;
using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// HER-14-03: dedicated multi-page &amp; accordion-fold page/panel editor dialog.
/// Uses virtualized <see cref="PageFilmstripView"/>, stable <see cref="PageRef"/> addressing, natural bulk import ordering,
/// accordion A/B/alternating bulk assignment, physical completeness/condition editing, and safe non-destructive unlinking.
/// </summary>
internal sealed class MultiPageEditorDialog : ArchivistDialog
{
    private readonly CatalogStore _store;
    private readonly Func<OpenCatalog?> _current;
    private readonly string _recordId;
    private readonly string? _mediaFolder;
    private readonly ThumbnailManager? _thumbs;
    private readonly ArchivistImageService? _imageService;
    private readonly Func<string, Action<NativeCatalog>, Task<bool>> _commitAsync;

    private readonly PageFilmstripView _filmstrip = new() { Dock = DockStyle.Bottom, Height = 148, AllowReorder = true };
    private readonly PictureBox _preview = new() { Name = "MultiPagePreview", Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom };
    private readonly Label _previewStatus = new() { Name = "MultiPagePreviewStatus", Dock = DockStyle.Bottom, Height = 26, TextAlign = ContentAlignment.MiddleCenter, UseMnemonic = false };
    private readonly FluentTextBox _labelBox, _noteBox;
    private readonly FluentComboBox _roleBox = new() { Name = "MultiPageRole", DropDownStyle = ComboBoxStyle.DropDownList, Width = 170 };
    private readonly FluentComboBox _existenceBox = new() { Name = "MultiPageExistence", DropDownStyle = ComboBoxStyle.DropDownList, Width = 170 };
    private readonly FluentComboBox _conditionBox = new() { Name = "MultiPageCondition", DropDownStyle = ComboBoxStyle.DropDownList, Width = 170 };

    private readonly FluentButton _addPage = new() { Name = "MultiPageAdd", Text = "Přidat stranu", Size = new(118, 32) };
    private readonly FluentButton _addPanel = new() { Name = "MultiPageAddPanel", Text = "Přidat panel A+B", Size = new(134, 32) };
    private readonly FluentButton _bulkImport = new() { Name = "MultiPageBulkImport", Text = "Přidat snímky…", Size = new(126, 32) };
    private readonly FluentButton _attachImg = new() { Name = "MultiPageAttach", Text = "Připojit snímek…", Size = new(134, 32) };
    private readonly FluentButton _unlinkImg = new() { Name = "MultiPageUnlink", Text = "Odebrat snímek", Size = new(124, 32) };
    private readonly FluentButton _movePrev = new() { Name = "MultiPageMovePrev", Text = "← Posunout", Size = new(102, 32) };
    private readonly FluentButton _moveNext = new() { Name = "MultiPageMoveNext", Text = "Posunout →", Size = new(102, 32) };
    private readonly FluentButton _setCover = new() { Name = "MultiPageSetCover", Text = "Nastavit titulní", Size = new(126, 32) };
    private readonly FluentButton _saveMeta = new() { Name = "MultiPageSaveMeta", Text = "Uložit stranu", Size = new(118, 32), Primary = true };
    private readonly FluentButton _removePage = new() { Name = "MultiPageRemove", Text = "Odebrat stranu", Size = new(126, 32) };
    private readonly FluentButton _close = new() { Name = "MultiPageClose", Text = "Zavřít", Size = new(88, 32), DialogResult = DialogResult.OK };

    private DocumentOverview? _overview;
    private CancellationTokenSource? _previewCts;
    private Bitmap? _previewBitmap;
    private bool _loadingFields;

    private static readonly (string Code, string Label)[] Roles =
        [("page", "Strana"), ("cover", "Obálka"), ("panel", "Panel"), ("board", "Desky"), ("overview", "Celkový scan"), ("detail", "Detail"), ("attachment", "Příloha")];
    private static readonly (PageExistence Val, string Label)[] Existences =
        [(PageExistence.Present, "Přítomný"), (PageExistence.Missing, "Chybí fyzicky"), (PageExistence.Unknown, "Neznámý")];
    private static readonly (PageCondition Val, string Label)[] Conditions =
        [(PageCondition.Unspecified, "Neurčeno"), (PageCondition.Intact, "Bez zaznamenané vady"), (PageCondition.Damaged, "Poškozený")];

    public MultiPageEditorDialog(
        DialogTheme look,
        CatalogStore store,
        Func<OpenCatalog?> current,
        string recordId,
        string? mediaFolder,
        ThumbnailManager? thumbs,
        ArchivistImageService? imageService,
        Func<string, Action<NativeCatalog>, Task<bool>> commitAsync)
        : base("ArchivistMultiPageEditor", "Strany a panely dokumentu", look, new(1040, 680), sizable: true)
    {
        (_store, _current, _recordId, _mediaFolder, _thumbs, _imageService, _commitAsync) = (store, current, recordId, mediaFolder, thumbs, imageService, commitAsync);
        MinimumSize = new(820, 560);
        _filmstrip.Attach(thumbs);
        _filmstrip.ApplyTheme(look);

        _labelBox = Box("MultiPageLabel", "Popisek strany", "");
        _noteBox = Box("MultiPageNote", "Poznámka ke straně", "");
        _roleBox.Items.AddRange([.. Roles.Select(r => r.Label)]);
        _existenceBox.Items.AddRange([.. Existences.Select(x => x.Label)]);
        _conditionBox.Items.AddRange([.. Conditions.Select(x => x.Label)]);

        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Margin = Padding.Empty, Padding = new(0, 0, 0, 6) };
        toolbar.Controls.AddRange([_addPage, _addPanel, _bulkImport, _attachImg, _unlinkImg, _movePrev, _moveNext, _setCover, _removePage]);

        var meta = new TableLayoutPanel { Dock = DockStyle.Right, Width = LogicalToDeviceUnits(270), ColumnCount = 1, Padding = new(10, 2, 0, 2), AutoScroll = true };
        meta.ColumnStyles.Add(new(SizeType.Percent, 100));
        void AddField(string cap, Control c)
        {
            meta.Controls.Add(Note(cap, muted: false));
            c.Dock = DockStyle.Top;
            c.Margin = new(0, 1, 0, 4);
            meta.Controls.Add(c);
        }
        AddField("Popisek", _labelBox);
        AddField("Role", _roleBox);
        AddField("Fyzická existence", _existenceBox);
        AddField("Fyzický stav", _conditionBox);
        AddField("Poznámka ke straně", _noteBox);
        meta.Controls.Add(_saveMeta);

        var center = new Panel { Dock = DockStyle.Fill, Padding = new(0, 0, 8, 0) };
        center.Controls.Add(_preview);
        center.Controls.Add(_previewStatus);

        var mid = new Panel { Dock = DockStyle.Fill };
        mid.Controls.Add(center);
        mid.Controls.Add(meta);

        Row(toolbar);
        Row(mid, fill: true);
        Row(_filmstrip);
        Buttons(_close);
        CancelButton = _close;

        var t = look.Tokens;
        toolbar.BackColor = meta.BackColor = center.BackColor = mid.BackColor = t.Canvas;
        _preview.BackColor = DetailLook.Stage(look);
        _previewStatus.ForeColor = t.Muted;
        foreach (var cb in (FluentComboBox[])[_roleBox, _existenceBox, _conditionBox]) { cb.BackColor = t.Raised; cb.ForeColor = t.Text; cb.Accent = look.Accent; }
        foreach (var b in (FluentButton[])[_addPage, _addPanel, _bulkImport, _attachImg, _unlinkImg, _movePrev, _moveNext, _setCover, _saveMeta, _removePage, _close])
            look.Apply(b, t.Canvas);

        _filmstrip.CurrentChanged += _ => ShowSelectedPage();
        _filmstrip.PageReordered += async (from, to) => await MovePageToAsync(from, to);
        _filmstrip.ExternalFilesDropped += async files => await BulkImportFilesAsync(files);

        _addPage.Click += async (_, _) => await AddPageAsync();
        _addPanel.Click += async (_, _) => await AddPanelAsync();
        _bulkImport.Click += async (_, _) => await PickBulkImportAsync();
        _attachImg.Click += async (_, _) => await AttachImageAsync();
        _unlinkImg.Click += async (_, _) => await UnlinkImageAsync();
        _movePrev.Click += async (_, _) => await ShiftSelectedAsync(-1);
        _moveNext.Click += async (_, _) => await ShiftSelectedAsync(+1);
        _setCover.Click += async (_, _) => await SetCoverAsync();
        _saveMeta.Click += async (_, _) => await SavePageMetaAsync();
        _removePage.Click += async (_, _) => await RemoveSelectedPageAsync();

        Reload();
        Ready();
    }

    internal DocumentOverview? Overview => _overview;
    internal PageFilmstripView Filmstrip => _filmstrip;

    private CatalogItem? FindItem() => _current()?.Catalog.Items.FirstOrDefault(i => i.Id == _recordId);

    internal void Reload(PageRef? keep = null)
    {
        var open = _current();
        var item = FindItem();
        if (open == null || item == null) return;
        _overview = DocumentStructure.Read(item);
        _addPanel.Visible = _overview.IsAccordion;
        _filmstrip.SetPages(_overview.Pages, open.Name, _mediaFolder, keep);
        ShowSelectedPage();
    }

    private void ShowSelectedPage()
    {
        var page = _filmstrip.CurrentPage;
        _loadingFields = true;
        try
        {
            bool has = page != null;
            _labelBox.Enabled = _noteBox.Enabled = _roleBox.Enabled = _existenceBox.Enabled = _conditionBox.Enabled = _saveMeta.Enabled = has;
            _attachImg.Enabled = has && !string.IsNullOrWhiteSpace(_mediaFolder);
            _unlinkImg.Enabled = has && page!.HasScan;
            _movePrev.Enabled = has && _filmstrip.CurrentIndex > 0;
            _moveNext.Enabled = has && _filmstrip.CurrentIndex < _filmstrip.Pages.Count - 1;
            _setCover.Enabled = has && !page!.IsCover;
            _removePage.Enabled = has;
            if (page == null)
            {
                _labelBox.Text = _noteBox.Text = "";
                SetPreview(null, "Vyberte stranu v pásu níže.");
                return;
            }
            _labelBox.Text = page.Label;
            _noteBox.Text = page.Note;
            _roleBox.SelectedIndex = Math.Max(0, Array.FindIndex(Roles, r => r.Code == page.Role));
            _existenceBox.SelectedIndex = Math.Max(0, Array.FindIndex(Existences, x => x.Val == page.Existence));
            _conditionBox.SelectedIndex = Math.Max(0, Array.FindIndex(Conditions, x => x.Val == page.Condition));
            _ = LoadPreviewAsync(page);
        }
        finally { _loadingFields = false; }
    }

    private async Task LoadPreviewAsync(DocumentPageView page)
    {
        _previewCts?.Cancel();
        _previewCts?.Dispose();
        _previewCts = new CancellationTokenSource();
        var token = _previewCts.Token;

        if (!page.HasScan)
        {
            SetPreview(null, page.Existence == PageExistence.Missing
                ? $"{page.Label} · fyzicky chybí v exempláři"
                : $"{page.Label} · bez skenu");
            return;
        }
        if (_imageService == null || string.IsNullOrWhiteSpace(_mediaFolder))
        {
            SetPreview(null, $"{page.Label} · {page.FileName}");
            return;
        }
        SetPreview(null, $"Načítám {page.Label}…");
        try
        {
            var decoded = await _imageService.DecodeFileAsync(_mediaFolder, page.RelativePath, LogicalToDeviceUnits(960), false, token);
            if (token.IsCancellationRequested || IsDisposed) return;
            if (decoded.Succeeded)
            {
                using var ms = new MemoryStream(decoded.Bytes!);
                using var img = Image.FromStream(ms);
                SetPreview(new Bitmap(img), $"{page.Label} · {page.FileName} ({decoded.SourceWidth}×{decoded.SourceHeight})");
            }
            else
            {
                SetPreview(null, $"{page.Label} · {RecordImageStrip.StatusText(decoded.Status)}");
            }
        }
        catch (OperationCanceledException) { }
    }

    private void SetPreview(Bitmap? bmp, string status)
    {
        _preview.Image = null;
        _previewBitmap?.Dispose();
        _previewBitmap = bmp;
        _preview.Image = bmp;
        _previewStatus.Text = status;
    }

    private async Task AddPageAsync()
    {
        PageRef? added = null;
        int? after = _filmstrip.CurrentIndex >= 0 ? _filmstrip.CurrentIndex + 1 : null;
        string? compId = _filmstrip.CurrentPage?.Ref.ComponentId;
        if (await _commitAsync("Přidání strany", c => added = c.AddDocumentPage(_recordId, compId, "", "page", "", null, after, DateTimeOffset.UtcNow)))
            Reload(added);
    }

    private async Task AddPanelAsync()
    {
        PageRef? addedA = null;
        if (await _commitAsync("Přidání panelu", c => addedA = c.AddAccordionPanel(_recordId, doubleSided: true, insertAtPanel: null, DateTimeOffset.UtcNow).SideA))
            Reload(addedA);
    }

    private async Task ShiftSelectedAsync(int delta)
    {
        int cur = _filmstrip.CurrentIndex;
        if (cur < 0) return;
        await MovePageToAsync(cur, cur + delta);
    }

    private async Task MovePageToAsync(int from, int to)
    {
        if (_overview == null || from < 0 || to < 0 || from >= _overview.Pages.Count || to >= _overview.Pages.Count || from == to) return;
        var page = _overview.Pages[from];
        if (await _commitAsync("Přesun strany", c => c.MoveDocumentPage(_recordId, page.Ref, to, DateTimeOffset.UtcNow)))
            Reload(page.Ref);
    }

    private async Task SetCoverAsync()
    {
        if (_filmstrip.CurrentPage is not { } page) return;
        if (await _commitAsync("Nastavení titulního snímku", c => c.SetCoverPage(_recordId, page.Ref, DateTimeOffset.UtcNow)))
            Reload(page.Ref);
    }

    private async Task SavePageMetaAsync()
    {
        if (_loadingFields || _filmstrip.CurrentPage is not { } page) return;
        string role = Roles[Math.Clamp(_roleBox.SelectedIndex, 0, Roles.Length - 1)].Code;
        var ex = Existences[Math.Clamp(_existenceBox.SelectedIndex, 0, Existences.Length - 1)].Val;
        var cond = Conditions[Math.Clamp(_conditionBox.SelectedIndex, 0, Conditions.Length - 1)].Val;
        if (await _commitAsync("Uložení vlastností strany", c => c.UpdateDocumentPage(_recordId, page.Ref, _labelBox.Text, role, ex, cond, _noteBox.Text, DateTimeOffset.UtcNow)))
            Reload(page.Ref);
    }

    private async Task RemoveSelectedPageAsync()
    {
        if (_filmstrip.CurrentPage is not { } page) return;
        if (await _commitAsync("Odebrání strany", c => c.RemoveDocumentPage(_recordId, page.Ref, DateTimeOffset.UtcNow)))
            Reload();
    }

    private async Task AttachImageAsync()
    {
        if (_filmstrip.CurrentPage is not { } page || string.IsNullOrWhiteSpace(_mediaFolder)) return;
        using var ofd = new OpenFileDialog { Title = $"Obrázek pro {page.Label}", Filter = "Obrázky|*.jpg;*.jpeg;*.png;*.webp;*.tif;*.tiff;*.bmp;*.gif|Všechny soubory|*.*", CheckFileExists = true };
        if (ofd.ShowDialog(this) != DialogResult.OK) return;
        string ext = Path.GetExtension(ofd.FileName).ToLowerInvariant();
        string desired = $"{_recordId}_{page.Ref.ComponentId}_{page.Ref.PageId}{(ext.Length > 0 ? ext : ".jpg")}";
        var attached = MediaFileAttachment.ResolveOrCopy(_mediaFolder, ofd.FileName, desired);
        if (await _commitAsync("Připojení snímku", c => c.SetPageImageById(_recordId, page.Ref, attached.RelativePath, attached.FileName, attached.OriginalName, DateTimeOffset.UtcNow)))
        {
            _thumbs?.ClearMemory();
            Reload(page.Ref);
        }
    }

    private async Task UnlinkImageAsync()
    {
        if (_filmstrip.CurrentPage is not { } page || !page.HasScan) return;
        if (await _commitAsync("Odebrání obrazové vazby", c => c.ClearPageImageById(_recordId, page.Ref, DateTimeOffset.UtcNow)))
        {
            _thumbs?.ClearMemory();
            Reload(page.Ref);
        }
    }

    private async Task PickBulkImportAsync()
    {
        if (string.IsNullOrWhiteSpace(_mediaFolder)) return;
        using var ofd = new OpenFileDialog { Title = "Vyberte obrázky k hromadnému přidání", Filter = "Obrázky|*.jpg;*.jpeg;*.png;*.webp;*.tif;*.tiff;*.bmp;*.gif|Všechny soubory|*.*", Multiselect = true, CheckFileExists = true };
        if (ofd.ShowDialog(this) == DialogResult.OK && ofd.FileNames.Length > 0)
            await BulkImportFilesAsync(ofd.FileNames);
    }

    /// <summary>HER-14-03: natural-sorted bulk import into one multi-page record (supports accordion A/B/alternating).</summary>
    internal async Task BulkImportFilesAsync(string[] files, string accordionMode = "alternating")
    {
        if (string.IsNullOrWhiteSpace(_mediaFolder) || files.Length == 0 || _overview == null) return;
        var sorted = files.Where(File.Exists).OrderBy(f => Path.GetFileName(f) ?? "", DocumentStructure.NaturalOrder).ToArray();
        if (sorted.Length == 0) return;

        var now = DateTimeOffset.UtcNow;
        var copied = new List<(PageRef Ref, MediaFileAttachment.AttachedFile File)>();
        bool isAccordion = _overview.IsAccordion;

        if (await _commitAsync("Hromadné přidání snímků", c =>
        {
            if (isAccordion && accordionMode == "alternating")
            {
                for (int i = 0; i < sorted.Length; i += 2)
                {
                    bool hasB = i + 1 < sorted.Length;
                    var (refA, refB) = c.AddAccordionPanel(_recordId, doubleSided: hasB, insertAtPanel: null, now);
                    var a = AttachOne(sorted[i], refA);
                    c.SetPageImageById(_recordId, refA, a.RelativePath, a.FileName, a.OriginalName, now);
                    copied.Add((refA, a));
                    if (hasB && refB is { } rb)
                    {
                        var b = AttachOne(sorted[i + 1], rb);
                        c.SetPageImageById(_recordId, rb, b.RelativePath, b.FileName, b.OriginalName, now);
                        copied.Add((rb, b));
                    }
                }
            }
            else
            {
                foreach (string file in sorted)
                {
                    var pref = isAccordion
                        ? c.AddAccordionPanel(_recordId, doubleSided: false, insertAtPanel: null, now).SideA
                        : c.AddDocumentPage(_recordId, null, "", "page", "", null, null, now);
                    var a = AttachOne(file, pref);
                    c.SetPageImageById(_recordId, pref, a.RelativePath, a.FileName, a.OriginalName, now);
                    copied.Add((pref, a));
                }
            }
        }))
        {
            _thumbs?.ClearMemory();
            Reload(copied.FirstOrDefault().Ref);
        }

        MediaFileAttachment.AttachedFile AttachOne(string sourceFile, PageRef targetRef)
        {
            string ext = Path.GetExtension(sourceFile).ToLowerInvariant();
            string desired = $"{_recordId}_{targetRef.ComponentId}_{targetRef.PageId}{(ext.Length > 0 ? ext : ".jpg")}";
            return MediaFileAttachment.ResolveOrCopy(_mediaFolder!, sourceFile, desired);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (_previewCts != null) { _previewCts.Cancel(); _previewCts.Dispose(); _previewCts = null; }
            _previewBitmap?.Dispose();
            _previewBitmap = null;
        }
        base.Dispose(disposing);
    }
}
