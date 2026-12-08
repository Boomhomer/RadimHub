using System.Runtime.InteropServices;
using System.Drawing.Drawing2D;
using RadimHub.Controls;
using RadimHub.ImageProcessing;

namespace RadimHub.Modules.ImageConverter;

/// <summary>
/// Management of the graphic asset library of Prism (IC-D): import, preview, rename, category and removal with a usage
/// check. It is a page of the non-modal advanced settings panel; every change is saved to the library at once and is not
/// part of the working draft. Errors are shown in the panel; the library itself enforces every rule.
/// </summary>
internal sealed class PrismAssetPanel : FlowLayoutPanel
{
    private PrismAssetLibrary? _library;
    private IReadOnlyList<PrismAsset> _assets = [];
    private readonly AssetList _list = new() { Name = "AssetList", Height = 170, AccessibleName = "Grafické podklady v knihovně" };
    private readonly AssetPreview _preview = new() { Name = "AssetPreview", Height = 150, AccessibleName = "Náhled vybraného podkladu" };
    private readonly Label _details = new ConverterLabel { Name = "AssetDetails", AutoSize = true, MaximumSize = new(320, 0) };
    private readonly FluentTextBox _name = new() { Name = "AssetName", AccessibleName = "Název podkladu", PlaceholderText = "Název podkladu" };
    // Free text with suggestions: the predefined categories or a custom one (a drop-down with an editable field cannot follow the theme).
    private readonly FluentTextBox _category = new()
    {
        Name = "AssetCategory", AccessibleName = "Kategorie podkladu", PlaceholderText = "Logo, Vodoznak, Štítek, Ostatní nebo vlastní",
        AutoCompleteMode = AutoCompleteMode.SuggestAppend, AutoCompleteSource = AutoCompleteSource.CustomSource
    };
    private readonly Button _import = Action("ImportAssets", "Importovat…", "Importovat obrázky do knihovny (PNG, JPEG, WebP, AVIF, TIFF, BMP, GIF)");
    private readonly Button _save = Action("SaveAssetDetails", "Uložit název a kategorii", "Uložit název a kategorii vybraného podkladu");
    private readonly Button _usage = Action("AssetUsage", "Kde se používá", "Zobrazit, kde se vybraný podklad používá");
    private readonly Button _remove = Action("RemoveAsset", "Odstranit", "Odstranit vybraný podklad, pokud se nikde nepoužívá");
    private readonly Label _message = new ConverterLabel { Name = "AssetMessage", AutoSize = true, MaximumSize = new(320, 0), AccessibleName = "Výsledek poslední akce" };
    private readonly Label _note = new ConverterLabel
    {
        AutoSize = true, MaximumSize = new(320, 0),
        Text = "Změny knihovny se ukládají hned a tlačítko Zrušit je nevrací. Profily odkazují na podklad, ne na soubor na disku; " +
            $"původní soubory se jen čtou. Nejvýše {PrismAssetLibrary.MaxAssets} podkladů, celkem 16 MiB, jeden podklad do 4 MiB a 4096 px."
    };
    private bool _busy;

    /// <summary>Test hook replacing the confirmation of a removal.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<PrismAsset, bool>? ConfirmForTest { get; set; }

    /// <summary>Raised after the library changed (import, rename, category, removal).</summary>
    internal event EventHandler? Changed;

    internal PrismAssetPanel()
    {
        Name = "AssetLibrary"; AccessibleName = "Knihovna grafiky"; AccessibleRole = AccessibleRole.Grouping;
        FlowDirection = FlowDirection.TopDown; WrapContents = false; AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Margin = new(0); Padding = new(0);
        _category.AutoCompleteCustomSource.AddRange(PrismAssetLibrary.Categories.ToArray());
        var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = true, MaximumSize = new(320, 0), Margin = new(0, 0, 0, 8) };
        actions.Controls.AddRange([_import, _usage, _remove]);
        foreach (var control in new Control[] { actions, Caption("Podklady"), _list, _preview, _details, Caption("Název"), _name, Caption("Kategorie"), _category, _save, _message, _note })
        {
            if (control is not Label && control != actions) { control.Width = 320; control.Margin = new(0, 0, 0, 8); }
            Controls.Add(control);
        }
        _list.SelectedIndexChanged += (_, _) => ShowSelected();
        _list.KeyDown += (_, e) => { if (e.KeyCode == Keys.Delete) { Remove(); e.Handled = true; } };
        _import.Click += async (_, _) => await ImportAsync();
        _save.Click += (_, _) => SaveDetails();
        _usage.Click += (_, _) => ShowUsage();
        _remove.Click += (_, _) => Remove();
        _name.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { SaveDetails(); e.SuppressKeyPress = true; } };
        _category.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { SaveDetails(); e.SuppressKeyPress = true; } };
        UpdateButtons();
    }

    private static Label Caption(string text) => new ConverterLabel { Text = text, AutoSize = true, Margin = new(0, 6, 0, 4) };

    private static Button Action(string name, string text, string description) => new FluentButton
    {
        Name = name, Text = text, AccessibleName = description, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
        Margin = new(0, 0, 6, 6), Padding = new(6, 2, 6, 2)
    };

    internal void Attach(PrismAssetLibrary library) { _library = library; Reload(); }

    internal PrismAsset? Selected => _list.SelectedIndex >= 0 && _list.SelectedIndex < _assets.Count ? _assets[_list.SelectedIndex] : null;
    internal IReadOnlyList<PrismAsset> Assets => _assets;
    internal string MessageText => _message.Text;

    internal void ShowMessage(string text) { _message.Text = text; _message.AccessibleDescription = text; }

    /// <summary>Reads the library again and keeps the selection by ID.</summary>
    internal void Reload(Guid? select = null)
    {
        var keep = select ?? Selected?.Id;
        try { _assets = _library?.List() ?? []; }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException)
        { _assets = []; ShowMessage("Knihovnu grafiky nelze přečíst: " + error.Message); }
        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var asset in _assets) _list.Items.Add($"{asset.Name} · {asset.Category} · {asset.Width} × {asset.Height} px");
        if (_assets.Count == 0) _list.Items.Add("Knihovna je prázdná – importujte grafiku.");
        _list.EndUpdate();
        int index = keep is { } id ? _assets.ToList().FindIndex(a => a.Id == id) : -1;
        _list.SelectedIndex = _assets.Count == 0 ? -1 : Math.Max(0, index);
        ShowSelected();
    }

    private void ShowSelected()
    {
        var asset = Selected;
        CancelPreview();
        _preview.SetImage(null);
        if (asset is null)
        {
            _details.Text = _assets.Count == 0 ? "" : "Vyberte podklad.";
            _name.Text = ""; _category.Text = "";
        }
        else
        {
            _details.Text = $"{ImageFormats.Label(asset.Format)} · {asset.Width} × {asset.Height} px · {ImageConverterServices.SizeText(asset.Bytes, System.Globalization.CultureInfo.GetCultureInfo("cs-CZ"))}" +
                $" · {(asset.HasAlpha ? "s průhledností" : "bez průhlednosti")}\nImportováno z „{asset.OriginalName}“ {asset.ImportedUtc.ToLocalTime():d. M. yyyy H:mm}";
            _name.Text = asset.Name; _category.Text = asset.Category;
            ShowPreview(asset);
        }
        _details.AccessibleDescription = _details.Text;
        UpdateButtons();
    }

    // ---------------------------------------------------------------- preview (IC-D7, review P3-03)

    /// <summary>Largest preview in pixels; the engine reduces larger assets (never enlarges) before GDI+ sees them.</summary>
    internal const int PreviewWidth = 480, PreviewHeight = 300;
    private int _previewGeneration;
    private CancellationTokenSource? _previewCancel;
    private Task _previewTask = Task.CompletedTask;

    /// <summary>The running preview load; tests wait for it.</summary>
    internal Task PreviewTask => _previewTask;
    internal bool PreviewHasImage => _preview.HasImage;
    internal string PreviewText => _preview.Message;
    internal Size PreviewImageSize => _preview.ImageSize;
    internal Color PreviewPixel(int x, int y) => _preview.PixelAt(x, y);

    /// <summary>
    /// Shows the preview of an asset: its checked content is converted by the engine (every format of the library – PNG,
    /// JPEG, WebP, AVIF, TIFF, BMP, GIF – with orientation, sRGB and transparency) to a bounded PNG off the user interface
    /// thread; GDI+ only ever sees that PNG. A newer selection or closing the panel cancels and discards an older load.
    /// </summary>
    private void ShowPreview(PrismAsset asset)
    {
        CancelPreview();
        _preview.SetText("Načítám náhled…");
        // Without a window (a page not shown yet) the result could not be shown; the load starts when the window exists.
        if (!IsHandleCreated) return;
        var cancel = _previewCancel = new CancellationTokenSource();
        int generation = ++_previewGeneration;
        _previewTask = LoadPreviewAsync(_library!, asset, generation, cancel.Token);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (Selected is { } asset && !_preview.HasImage && _library is not null) ShowPreview(asset);
    }

    private void CancelPreview()
    {
        _previewGeneration++;
        var cancel = _previewCancel;
        _previewCancel = null;
        if (cancel is null) return;
        cancel.Cancel();
        // Disposed only after the load ended, so the token stays valid for the engine meanwhile.
        _previewTask.ContinueWith(_ => cancel.Dispose(), TaskScheduler.Default);
    }

    private async Task LoadPreviewAsync(PrismAssetLibrary library, PrismAsset asset, int generation, CancellationToken token)
    {
        Bitmap? bitmap = null;
        string? text = null;
        try
        {
            byte[] content = await Task.Run(() => library.ReadContent(asset), token).ConfigureAwait(false);
            bitmap = await RenderPreviewAsync(content, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { return; }
        catch (InvalidDataException error) { text = error.Message; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or ExternalException)
        { text = "Náhled nelze vytvořit: " + error.Message; }
        void Finish()
        {
            if (generation != _previewGeneration || IsDisposed) { bitmap?.Dispose(); return; }
            if (bitmap is not null) _preview.SetImage(bitmap);
            else _preview.SetText(text ?? "Náhled nelze vytvořit.");
        }
        try
        {
            // Without a window the result is dropped; a window created later loads the preview again.
            if (IsHandleCreated && !IsDisposed) BeginInvoke(Finish);
            else bitmap?.Dispose();
        }
        catch (Exception error) when (error is InvalidOperationException or ObjectDisposedException) { bitmap?.Dispose(); }
    }

    /// <summary>A bounded preview bitmap of encoded asset content made by the engine; the caller owns it.</summary>
    internal static async Task<Bitmap> RenderPreviewAsync(byte[] content, CancellationToken token)
    {
        using var input = new MemoryStream(content, writable: false);
        using var png = new MemoryStream();
        var processor = new ImageProcessor(new() { MaxOutputBytes = 8 * 1024 * 1024 });
        var result = await processor.ConvertAsync(input, png, new ImageConversionOptions
        {
            Format = ImageFileFormat.Png,
            Resize = new() { Mode = ImageResizeMode.Fit, Width = PreviewWidth, Height = PreviewHeight },
        }, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (!result.Succeeded) throw new InvalidDataException("Náhled nelze vytvořit: " + result.Error!.Message);
        png.Position = 0;
        using var decoded = new Bitmap(png);
        return new Bitmap(decoded);
    }

    private void UpdateButtons()
    {
        bool selected = Selected is not null && !_busy && _library is not null;
        _import.Enabled = !_busy && _library is not null;
        _save.Enabled = _usage.Enabled = _remove.Enabled = _name.Enabled = _category.Enabled = selected;
    }

    private async Task ImportAsync()
    {
        if (_library is null || _busy) return;
        using var dialog = new OpenFileDialog
        {
            Title = "Importovat grafiku do knihovny Prismu", Multiselect = true,
            Filter = "Obrázky|*.png;*.jpg;*.jpeg;*.webp;*.avif;*.tif;*.tiff;*.bmp;*.gif|Všechny soubory|*.*"
        };
        if (dialog.ShowDialog(FindForm()) != DialogResult.OK) return;
        await ImportFilesAsync(dialog.FileNames, Selected?.Category ?? PrismAssetLibrary.DefaultCategory);
    }

    /// <summary>Imports files and reports each outcome; also used by tests without the file dialog.</summary>
    internal async Task ImportFilesAsync(IReadOnlyList<string> paths, string category)
    {
        if (_library is null || _busy) return;
        _busy = true; UpdateButtons();
        ShowMessage("Importuji…");
        try
        {
            var results = await _library.ImportFilesAsync(paths, category);
            int added = results.Count(r => r.Succeeded && !r.Existing), existing = results.Count(r => r.Existing);
            var failed = results.Where(r => !r.Succeeded).ToArray();
            var lines = new List<string>();
            if (added > 0) lines.Add($"Přidáno: {added}.");
            if (existing > 0) lines.Add($"Už v knihovně (stejný obsah): {existing}.");
            lines.AddRange(failed.Select(r => $"{Path.GetFileName(r.Source)}: {r.Error}"));
            ShowMessage(string.Join("\n", lines));
            Reload(results.LastOrDefault(r => r.Succeeded)?.Asset?.Id);
            if (added > 0) Changed?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception error) when (error is InvalidOperationException or InvalidDataException or IOException or UnauthorizedAccessException)
        { ShowMessage("Import se nezdařil: " + error.Message); }
        finally { _busy = false; UpdateButtons(); }
    }

    internal void SaveDetails()
    {
        if (_library is null || Selected is not { } asset) return;
        try
        {
            var changed = asset;
            if (_name.Text.Trim() != asset.Name) changed = _library.Rename(asset.Id, _name.Text);
            if (_category.Text.Trim() != asset.Category) changed = _library.SetCategory(asset.Id, _category.Text);
            ShowMessage(changed == asset ? "Beze změny." : $"Uloženo: „{changed.Name}“ · {changed.Category}.");
            Reload(asset.Id);
            if (changed != asset) Changed?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception error) when (error is InvalidOperationException or InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException)
        { ShowMessage("Nelze uložit: " + error.Message); }
    }

    private void ShowUsage()
    {
        if (_library is null || Selected is not { } asset) return;
        var usage = _library.Usage(asset.Id);
        ShowMessage(usage.Count == 0 ? $"„{asset.Name}“ se nikde nepoužívá." : $"„{asset.Name}“ používá: " + string.Join("; ", usage) + ".");
    }

    internal void Remove()
    {
        if (_library is null || Selected is not { } asset) return;
        var usage = _library.Usage(asset.Id);
        if (usage.Count > 0) { ShowMessage($"„{asset.Name}“ nelze odstranit, používá ho: " + string.Join("; ", usage) + "."); return; }
        if (ConfirmForTest is { } confirm ? !confirm(asset) : FindForm() is { } form && form.Visible &&
            MessageBox.Show(form, $"Odstranit podklad „{asset.Name}“ z knihovny?", "Knihovna grafiky", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            return;
        try
        {
            _library.Remove(asset.Id);
            ShowMessage($"Podklad „{asset.Name}“ byl odstraněn.");
            Reload();
            Changed?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception error) when (error is InvalidOperationException or InvalidDataException or IOException or UnauthorizedAccessException)
        { ShowMessage("Nelze odstranit: " + error.Message); }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { CancelPreview(); _preview.SetImage(null); }
        base.Dispose(disposing);
    }

    /// <summary>The asset rows, drawn like the step list: theme colours and the module accent for the selection.</summary>
    private sealed class AssetList : ListBox, IAccentControl
    {
        internal AssetList() { DrawMode = DrawMode.OwnerDrawFixed; IntegralHeight = false; BorderStyle = BorderStyle.FixedSingle; }
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public Color Accent { get; set; } = SystemColors.Highlight;
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); ItemHeight = LogicalToDeviceUnits(28); }
        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            var g = e.Graphics;
            using (var back = new SolidBrush(BackColor)) g.FillRectangle(back, e.Bounds);
            if (e.Index < 0 || e.Index >= Items.Count) return;
            bool selected = (e.State & DrawItemState.Selected) != 0, contrast = SystemInformation.HighContrast;
            if (selected)
            {
                using var fill = new SolidBrush(Color.FromArgb(contrast ? 255 : 48, contrast ? SystemColors.Highlight : Accent));
                g.FillRectangle(fill, e.Bounds);
                using var bar = new SolidBrush(contrast ? SystemColors.HighlightText : Accent);
                g.FillRectangle(bar, e.Bounds.Left, e.Bounds.Top + 4, LogicalToDeviceUnits(3), e.Bounds.Height - 8);
            }
            var ink = contrast && selected ? SystemColors.HighlightText : ForeColor;
            var text = Rectangle.FromLTRB(e.Bounds.Left + LogicalToDeviceUnits(10), e.Bounds.Top, e.Bounds.Right - LogicalToDeviceUnits(6), e.Bounds.Bottom);
            TextRenderer.DrawText(g, Items[e.Index]?.ToString() ?? "", Font, text, ink,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            if ((e.State & DrawItemState.Focus) != 0 && Focused) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(e.Bounds, -1, -1), ink, BackColor);
        }
    }

    /// <summary>Preview on a checkerboard, so transparency is visible in both themes.</summary>
    private sealed class AssetPreview : Control
    {
        private Bitmap? _image;
        private string _text = "";
        internal AssetPreview() { DoubleBuffered = true; TabStop = false; AccessibleRole = AccessibleRole.Graphic; }
        internal void SetImage(Bitmap? image) { var old = _image; _image = image; _text = ""; old?.Dispose(); Invalidate(); }
        internal void SetText(string text) { SetImage(null); _text = text; Invalidate(); }
        internal bool HasImage => _image is not null;
        internal string Message => _text;
        internal Size ImageSize => _image?.Size ?? Size.Empty;
        internal Color PixelAt(int x, int y) => _image?.GetPixel(x, y) ?? Color.Empty;
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            int cell = Math.Max(6, (int)(8 * DeviceDpi / 96f));
            using (var light = new SolidBrush(Color.FromArgb(235, 235, 235))) g.FillRectangle(light, ClientRectangle);
            using (var dark = new SolidBrush(Color.FromArgb(204, 204, 204)))
                for (int y = 0; y < Height; y += cell)
                for (int x = (y / cell % 2) * cell; x < Width; x += cell * 2)
                    g.FillRectangle(dark, x, y, cell, cell);
            if (_image is { } image)
            {
                float scale = Math.Min(1f, Math.Min((Width - 8f) / image.Width, (Height - 8f) / image.Height));
                var size = new SizeF(image.Width * scale, image.Height * scale);
                g.InterpolationMode = scale < 1 ? InterpolationMode.HighQualityBicubic : InterpolationMode.NearestNeighbor;
                g.DrawImage(image, new RectangleF((Width - size.Width) / 2, (Height - size.Height) / 2, size.Width, size.Height));
            }
            else if (_text.Length > 0)
                TextRenderer.DrawText(g, _text, Font, Rectangle.Inflate(ClientRectangle, -8, -8), Color.FromArgb(40, 40, 40),
                    TextFormatFlags.WordBreak | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            using var border = new Pen(ForeColor.A == 0 ? Color.Gray : Color.FromArgb(90, ForeColor));
            g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
        }
    }
}
