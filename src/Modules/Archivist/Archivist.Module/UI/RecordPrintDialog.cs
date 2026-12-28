using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// The print of one record: its A4 page with the front and the back, what is wrong with the pictures and the way to a
/// printer. The pictures are decoded from the originals for the resolution of a print and are gone with the dialog.
/// </summary>
internal sealed class RecordPrintDialog : ArchivistDialog
{
    /// <summary>The longer side of the frame at 600 dpi, more than that a printer cannot use.</summary>
    internal static readonly int MostPoints = (int)Math.Ceiling(PrintUnits.Pixels(RecordPrintSource.FrameWidth, 600));

    private readonly PrintCanvas _canvas = new("ArchivistRecordCanvas");
    private readonly Label _front, _back, _state;
    private readonly FluentButton _print = new() { Name = "ArchivistRecordPrint", Text = "Tisk…", Primary = true, Enabled = false, Width = 96 }, _close = new() { Name = "ArchivistRecordPrintClose", Text = "Zavřít", DialogResult = DialogResult.Cancel };
    private readonly CatalogItem _item;
    private readonly ArchivistImageService _images;
    private readonly string? _media;
    private readonly ModuleWork _work;
    private readonly PrintSteps _steps;
    private readonly Func<Form, DialogResult>? _show;
    private readonly CancellationTokenSource _closing = new();
    private readonly List<Bitmap> _pictures = [];
    private RecordPrintSource? _source;
    private bool _leaving;

    /// <param name="show">Shows a dialog over this one; null in the application.</param>
    public RecordPrintDialog(DialogTheme look, CatalogItem item, ArchivistImageService images, string? media, ModuleWork work, PrintSteps steps, Func<Form, DialogResult>? show) : base("ArchivistRecordPrintDialog", "Tisk záznamu", look, new(640, 780), sizable: true)
    {
        (_item, _images, _media, _work, _steps, _show) = (item, images, media, work, steps, show);
        MinimumSize = new(460, 480);
        Label Line(string name) { var line = Note("", muted: true); line.Name = name; return line; }
        _front = Line("ArchivistRecordPrintFront"); _back = Line("ArchivistRecordPrintBack"); _state = Line("ArchivistRecordPrintState");
        var heading = Note($"{CatalogText.OneLine(item.Id, 60)}   {CatalogText.Title(item)}", muted: false);
        heading.AutoSize = false; heading.AutoEllipsis = true; heading.Height = 24; heading.Dock = DockStyle.Fill;
        _canvas.ApplyTheme(look);
        _canvas.Margin = new(0, 0, 0, 8);
        Row(heading);
        Row(_canvas, fill: true);
        Row(_front); Row(_back); Row(_state);
        Buttons(_print, _close);
        CancelButton = _close;
        _state.Visible = false;
        _canvas.Say("Načítám obrázky…");
        _print.Click += (_, _) => _ = PrintAsync();
        SizeChanged += (_, _) => Measure();
        Measure();
        Shown += (_, _) => _close.Focus();
        Loading = LoadAsync();
        Ready();
    }

    /// <summary>Ends when the preview is shown, or the reason why there is none.</summary>
    internal Task Loading { get; }
    internal PrintCanvas Canvas => _canvas;
    internal RecordPrintSource? Source => _source;
    internal string FrontText => _front.Text;
    internal string BackText => _back.Text;
    internal string StateText => _state.Text;

    private void Measure()
    {
        // On a small screen the window must not be higher than the place for it.
        int wide = Math.Max(200, ClientSize.Width - LogicalToDeviceUnits(32));
        foreach (var line in (Label[])[_front, _back, _state]) line.MaximumSize = new(wide, 0);
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        var area = Screen.FromControl(Owner ?? (Control)this).WorkingArea;
        if (Height > area.Height || Width > area.Width) Size = new(Math.Min(Width, area.Width), Math.Min(Height, area.Height));
        if (Bottom > area.Bottom || Top < area.Top) Top = Math.Max(area.Top, area.Bottom - Height);
    }

    private async Task LoadAsync()
    {
        var slots = RecordImageStrip.ExtractSlots(_item);
        var sides = new List<RecordSide>();
        bool shown = false;
        foreach (var (role, name, label) in new[] { ("front", "Líc", _front), ("back", "Rub", _back) })
        {
            var slot = slots.FirstOrDefault(s => s.Role == role);
            label.Text = $"{name}: {(slot == null ? "záznam ho nemá uložený" : "načítám…")}";
            Bitmap? picture = null;
            if (slot != null)
            {
                var (decoded, bitmap) = await Task.Run(async () =>
                {
                    var result = await _images.DecodeForPrintAsync(_media, slot.RelativePath, slot.EmbeddedDataUrl, MostPoints, _closing.Token).ConfigureAwait(false);
                    return (result with { Bytes = null }, Picture(result));
                });
                if (IsDisposed || _closing.IsCancellationRequested) { bitmap?.Dispose(); return; }
                if (bitmap != null)
                {
                    _pictures.Add(picture = bitmap);
                    shown = true;
                    var place = RecordPrintSource.Fit(decoded.SourceWidth, decoded.SourceHeight, new(0, 0, RecordPrintSource.FrameWidth, RecordPrintSource.FrameHeight));
                    label.Text = $"{name}: originál {decoded.SourceWidth:N0} × {decoded.SourceHeight:N0} bodů, v tisku {LabelSettings.Mm(Math.Round(place.Width, 1))} × {LabelSettings.Mm(Math.Round(place.Height, 1))} mm, {Math.Round(decoded.SourceWidth / (place.Width / PrintUnits.MmPerInch)):N0} DPI";
                }
                else
                {
                    label.Text = $"{name}: {decoded.ErrorMessage ?? RecordImageStrip.StatusText(decoded.Status)} V tisku zůstane prázdný rámeček.";
                    label.ForeColor = Look.Tokens.Error;
                }
            }
            sides.Add(new(name, picture));
        }
        if (!shown)
        {
            _canvas.Say("Záznam nemá žádný obrázek, který by šel vytisknout.", bad: true);
            return;
        }
        _source = new(_item.Id, LinesOf(_item), sides);
        _canvas.Show(_source.Page(0), LabelSettings.PageWidth, LabelSettings.PageHeight, actual: false, "Náhled strany A4 s lícem a rubem");
        _print.Enabled = true;
    }

    private static Bitmap? Picture(DecodedImage decoded)
    {
        if (!decoded.Succeeded) return null;
        // The bitmap would keep the stream, a copy does not.
        using var stream = new MemoryStream(decoded.Bytes!, writable: false);
        using var read = new Bitmap(stream);
        var own = new Bitmap(read.Width, read.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
        using var g = Graphics.FromImage(own);
        g.DrawImage(read, new Rectangle(0, 0, own.Width, own.Height), 0, 0, read.Width, read.Height, GraphicsUnit.Pixel);
        return own;
    }

    /// <summary>The description above the pictures, line by line as in 1.7.0; an empty one is left out.</summary>
    internal static IReadOnlyList<string> LinesOf(CatalogItem item)
    {
        var location = item.Raw["location"] as System.Text.Json.Nodes.JsonObject;
        string Of(string name) => (StrictJson.Text(location?[name]) ?? "").Trim();
        string city = Of("city"), country = Of("countryCode");
        string place = new[] { Of("label"), Of("germanLabel"), city.Length > 0 && country.Length > 0 ? $"{city}, {country}" : "", city, Of("region"), country }.FirstOrDefault(t => t.Length > 0) ?? "";
        string year = item.Text("year").Trim();
        return [.. new[] { "ID: " + item.Id, item.Title.Trim(), place, year.Length > 0 ? "Rok: " + year : "" }.Where(t => t.Length > 0).Select(t => CatalogText.OneLine(t, 300))];
    }

    internal async Task PrintAsync()
    {
        if (_source is not { } source || _work.Busy || _leaving) return;
        Say("");
        try
        {
            if (PrintFlow.Choose(this, source, _steps, Look, _show ?? (dialog => dialog.ShowDialog(this))) is not { } choice) { Say("Tisk byl zrušen, nic se neodeslalo."); return; }
            _print.Enabled = false;
            Say("Odesílám na tiskárnu…");
            var outcome = await _work.Run("Tisk záznamu", (token, progress) => _steps.Send(source, choice.Printer, token, progress));
            Say(outcome.Sent ? $"Odesláno do fronty tiskárny „{CatalogText.OneLine(choice.Printer.PrinterName, 60)}“.{choice.Note}" : "Tisk byl zrušen.");
        }
        catch (OperationCanceledException) { Say("Tisk byl zrušen."); }
        catch (Exception error) { Say(ModuleWork.Describe(error), bad: true); }
        finally
        {
            if (!IsDisposed) _print.Enabled = true;
            if (_leaving && !IsDisposed) Close();
        }

        void Say(string text, bool bad = false)
        {
            if (IsDisposed) return;
            _state.Text = text;
            _state.ForeColor = bad ? Look.Tokens.Error : Look.Tokens.Text;
            _state.Visible = text.Length > 0;
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // The print still reads the pictures; the window goes after it ends.
        if (_work.Busy) { e.Cancel = _leaving = true; _work.Cancel(); }
        else _closing.Cancel();
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _closing.Cancel();
        base.Dispose(disposing);
        if (disposing) { foreach (var picture in _pictures) picture.Dispose(); _pictures.Clear(); }
    }
}
