using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using RadimHub.Archivist;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>One thing on a page, with its place in mm from the top left corner of the paper.</summary>
/// <param name="Bounds">What the printer has to reach.</param>
/// <param name="Guide">A help for cutting. The print is complete without it.</param>
internal abstract record PrintMark(RectMm Bounds, bool Guide);
internal sealed record FillMark(RectMm Bounds, Color Color, bool Guide = false) : PrintMark(Bounds, Guide);
/// <summary>A dotted outline inside the bounds.</summary>
internal sealed record DottedMark(RectMm Bounds, double Thickness, Color Color) : PrintMark(Bounds, true);
/// <summary>A solid outline inside the bounds.</summary>
internal sealed record FrameMark(RectMm Bounds, double Thickness, Color Color) : PrintMark(Bounds, false);
internal sealed record TextMark(RectMm Bounds, string Text, double X, double Baseline, double Size, int Weight, double Spacing, Color Color) : PrintMark(Bounds, false);
/// <summary>The picture fills the bounds, which already have its proportions. Its owner disposes it.</summary>
internal sealed record PictureMark(RectMm Bounds, Bitmap Picture) : PrintMark(Bounds, false);

/// <summary>Everything on one A4 page. The preview and the print draw the same list.</summary>
internal sealed record PrintPage(IReadOnlyList<PrintMark> Marks);

/// <summary>Pages made one by one when they are asked for; nobody holds all of them.</summary>
internal interface IPrintSource
{
    /// <summary>The name of the job in the queue of the printer.</summary>
    string Name { get; }
    int PageCount { get; }
    PrintPage Page(int index);
}

/// <summary>
/// The type of the prints. Widths are measured at a large size without hinting and the letters are drawn as outlines, so the
/// text has the same width and the same breaks on the screen, on a printer of any resolution and in a file.
/// </summary>
internal sealed class PrintType
{
    public static readonly PrintType Shared = new();

    private const float Em = 1000;
    private const int MostGlyphs = 4000;
    private readonly object _lock = new();
    private readonly Dictionary<int, (FontFamily Family, FontStyle Style, double Ascent, double Descent)> _fonts = [];
    private readonly Dictionary<(int Weight, string Text), (GraphicsPath? Shape, double Advance, RectangleF Ink)> _glyphs = [];
    private readonly Bitmap _surface = new(1, 1);
    private readonly Graphics _measure;

    private PrintType()
    {
        _measure = Graphics.FromImage(_surface);
        _measure.TextRenderingHint = TextRenderingHint.AntiAlias;
    }

    /// <summary>The baseline of a line whose box starts at the top, as CSS places it.</summary>
    public double Baseline(double top, double size, double lineHeight, int weight)
    {
        lock (_lock) { var font = Font(weight); return top + (size * lineHeight - (font.Ascent + font.Descent) * size) / 2 + font.Ascent * size; }
    }

    public double Width(string text, double size, int weight, double spacing = 0)
    {
        double width = 0;
        lock (_lock) foreach (string letter in Letters(text)) width += Glyph(weight, letter).Advance * size + spacing;
        return width;
    }

    /// <summary>The text in lines of at most the width. What does not fit into the number of lines ends with an ellipsis.</summary>
    public List<string> Wrap(string text, double width, double size, int weight, int lines, out bool shortened, double spacing = 0)
    {
        shortened = false;
        var result = new List<string>();
        string rest = text.Trim();
        while (rest.Length > 0)
        {
            if (Width(rest, size, weight, spacing) <= width) { result.Add(rest); return result; }
            if (result.Count == lines - 1) { shortened = true; result.Add(Shorten(rest, width, size, weight, spacing)); return result; }
            int end = 0, space = -1;
            foreach (string letter in Letters(rest))
            {
                if (letter == " ") { if (Width(rest[..end], size, weight, spacing) > width) break; space = end; }
                end += letter.Length;
            }
            if (space <= 0)
            {
                // One word longer than the line.
                end = 0;
                foreach (string letter in Letters(rest)) { if (end > 0 && Width(rest[..(end + letter.Length)], size, weight, spacing) > width) break; end += letter.Length; }
                space = end;
            }
            result.Add(rest[..space].TrimEnd());
            rest = rest[space..].TrimStart();
        }
        return result;
    }

    private string Shorten(string text, double width, double size, int weight, double spacing)
    {
        string[] letters = [.. Letters(text)];
        for (int count = letters.Length - 1; count > 0; count--)
        {
            string shorter = string.Concat(letters.Take(count)).TrimEnd() + "…";
            if (Width(shorter, size, weight, spacing) <= width) return shorter;
        }
        return "…";
    }

    /// <summary>What the letters really cover. A guess would report a loss on printers that print the whole text.</summary>
    public RectMm Ink(string text, double x, double baseline, double size, int weight, double spacing = 0)
    {
        double left = double.MaxValue, top = double.MaxValue, right = double.MinValue, bottom = double.MinValue, scale = size / Em;
        lock (_lock)
        {
            double line = baseline - Font(weight).Ascent * size;
            foreach (string letter in Letters(text))
            {
                var (shape, advance, ink) = Glyph(weight, letter);
                if (shape != null)
                {
                    (left, right) = (Math.Min(left, x + ink.Left * scale), Math.Max(right, x + ink.Right * scale));
                    (top, bottom) = (Math.Min(top, line + ink.Top * scale), Math.Max(bottom, line + ink.Bottom * scale));
                }
                x += advance * size + spacing;
            }
        }
        return left > right ? new(x, baseline, 0, 0) : new(left, top, right - left, bottom - top);
    }

    /// <summary>Draws on a surface whose unit is 1 mm.</summary>
    public void Draw(Graphics g, TextMark mark)
    {
        using var brush = new SolidBrush(mark.Color);
        lock (_lock)
        {
            float scale = (float)(mark.Size / Em);
            double x = mark.X, top = mark.Baseline - Font(mark.Weight).Ascent * mark.Size;
            foreach (string letter in Letters(mark.Text))
            {
                var (shape, advance, _) = Glyph(mark.Weight, letter);
                if (shape != null)
                {
                    var before = g.Save();
                    g.TranslateTransform((float)x, (float)top);
                    g.ScaleTransform(scale, scale);
                    g.FillPath(brush, shape);
                    g.Restore(before);
                }
                x += advance * mark.Size + mark.Spacing;
            }
        }
    }

    private static IEnumerable<string> Letters(string text)
    {
        string whole;
        try { whole = text.Normalize(); } catch (ArgumentException) { whole = text; } // half a character
        for (var letters = StringInfo.GetTextElementEnumerator(whole); letters.MoveNext();) yield return letters.GetTextElement();
    }

    private (GraphicsPath? Shape, double Advance, RectangleF Ink) Glyph(int weight, string letter)
    {
        if (_glyphs.TryGetValue((weight, letter), out var known)) return known;
        if (_glyphs.Count >= MostGlyphs) { foreach (var old in _glyphs.Values) old.Shape?.Dispose(); _glyphs.Clear(); }
        var (family, style, _, _) = Font(weight);
        using var format = new StringFormat(StringFormat.GenericTypographic);
        format.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
        using var font = new Font(family, Em, style, GraphicsUnit.Pixel);
        double advance = _measure.MeasureString(letter, font, PointF.Empty, format).Width / Em;
        GraphicsPath? shape = null;
        if (!string.IsNullOrWhiteSpace(letter))
        {
            shape = new(FillMode.Winding);
            shape.AddString(letter, family, (int)style, Em, PointF.Empty, format);
        }
        return _glyphs[(weight, letter)] = (shape, advance, shape?.GetBounds() ?? RectangleF.Empty);
    }

    private (FontFamily Family, FontStyle Style, double Ascent, double Descent) Font(int weight)
    {
        if (_fonts.TryGetValue(weight, out var known)) return known;
        FontFamily family;
        var style = weight >= 700 ? FontStyle.Bold : FontStyle.Regular;
        try { family = new(weight == 600 ? "Segoe UI Semibold" : "Segoe UI"); }
        catch (ArgumentException) { family = new(GenericFontFamilies.SansSerif); if (weight >= 600) style = FontStyle.Bold; }
        double em = family.GetEmHeight(style);
        return _fonts[weight] = (family, style, family.GetCellAscent(style) / em, family.GetCellDescent(style) / em);
    }
}

/// <summary>Draws a page on any surface. There is no other way to the paper or to the preview.</summary>
internal static class PrintPainter
{
    /// <param name="unitsPerMm">Pixels of the preview per mm; 1 for a printer, whose unit is set to mm.</param>
    /// <param name="left">Position on the paper of the left edge of the surface, in mm.</param>
    public static void Draw(Graphics g, PrintPage page, double unitsPerMm, double left = 0, double top = 0)
    {
        var before = g.Save();
        try
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.ScaleTransform((float)unitsPerMm, (float)unitsPerMm);
            g.TranslateTransform((float)-left, (float)-top);
            foreach (var mark in page.Marks)
                switch (mark)
                {
                    case FillMark fill: using (var brush = new SolidBrush(fill.Color)) g.FillRectangle(brush, Rect(fill.Bounds)); break;
                    case DottedMark dotted:
                        using (var pen = new Pen(dotted.Color, (float)dotted.Thickness) { DashPattern = [1, 1] }) g.DrawRectangle(pen, Inside(dotted.Bounds, dotted.Thickness));
                        break;
                    case FrameMark frame: using (var pen = new Pen(frame.Color, (float)frame.Thickness)) g.DrawRectangle(pen, Inside(frame.Bounds, frame.Thickness)); break;
                    case TextMark text: PrintType.Shared.Draw(g, text); break;
                    case PictureMark picture:
                        // The same picture may be wanted by the preview and by a print at once, GDI+ allows one of them.
                        lock (picture.Picture)
                        {
                            using var whole = new System.Drawing.Imaging.ImageAttributes();
                            whole.SetWrapMode(WrapMode.TileFlipXY); // no light edge from outside of the picture
                            var at = Rect(picture.Bounds);
                            g.DrawImage(picture.Picture, [at.Location, new(at.Right, at.Top), new(at.Left, at.Bottom)], new RectangleF(0, 0, picture.Picture.Width, picture.Picture.Height), GraphicsUnit.Pixel, whole);
                        }
                        break;
                }
        }
        finally { g.Restore(before); }
    }

    private static RectangleF Rect(RectMm r) => new((float)r.X, (float)r.Y, (float)r.Width, (float)r.Height);
    private static RectangleF Inside(RectMm r, double thickness) => new((float)(r.X + thickness / 2), (float)(r.Y + thickness / 2), (float)Math.Max(0, r.Width - thickness), (float)Math.Max(0, r.Height - thickness));
}

/// <summary>
/// Pages of labels. The content of a label and all distances are those of 1.7.0; a text that would run out of its label is
/// wrapped and at last shortened, so it never reaches the label next to it.
/// </summary>
internal sealed class LabelPrintSource(LabelSheet sheet, IReadOnlyList<LabelRecord> records, bool test = false) : IPrintSource
{
    private const double IdOffset = -0.2, IdSpacing = -0.2 * 25.4 / 96, YearGap = 1, RuleTop = 0.4, RuleThickness = 0.2, RuleBottom = 0.6, RuleWidth = .65, GermanGap = 0.4;
    private static readonly Color Grey = Color.FromArgb(0xB5, 0xB5, 0xB5), YearInk = Color.FromArgb(0x33, 0x33, 0x33), GermanInk = Color.FromArgb(0x66, 0x66, 0x66);

    public LabelSheet Sheet => sheet;
    public IReadOnlyList<LabelRecord> Records => records;
    public string Name => test ? "Archivist – zkušební stránka" : "Archivist – štítky";
    public int PageCount => sheet.PageCount(records.Count);

    /// <summary>A full page of numbered labels with a line of exactly 100 mm.</summary>
    public static LabelPrintSource Test(LabelSheet sheet) => new(sheet, [.. Enumerable.Range(1, sheet.PerPage).Select(LabelRecord.Sample)], test: true);

    public IEnumerable<LabelRecord> OnPage(int page) => records.Skip(page * sheet.PerPage).Take(sheet.PerPage);

    public PrintPage Page(int index)
    {
        var marks = new List<PrintMark>();
        int at = 0;
        foreach (var record in OnPage(index)) Label(marks, record, sheet.Cell(at++));
        marks.AddRange(sheet.Marks.Select(m => new FillMark(m, Color.Black, Guide: true)));
        if (test) Scale(marks);
        return new(marks);
    }

    /// <summary>One label at the corner of an otherwise empty surface.</summary>
    public PrintPage Single(int index)
    {
        var marks = new List<PrintMark>();
        Label(marks, records[index], new(0, 0, sheet.Settings.Width, sheet.Settings.Height));
        return new(marks);
    }

    /// <summary>Labels with a text that did not fit and ends with an ellipsis.</summary>
    public int Shortened(CancellationToken token = default)
    {
        int count = 0;
        foreach (var record in records)
        {
            token.ThrowIfCancellationRequested();
            if (Label([], record, new(0, 0, sheet.Settings.Width, sheet.Settings.Height))) count++;
        }
        return count;
    }

    private bool Label(List<PrintMark> marks, LabelRecord record, RectMm cell)
    {
        var s = sheet.Settings;
        var type = PrintType.Shared;
        if (s.DottedGuide) marks.Add(new DottedMark(cell, LabelSettings.GuideThickness, Grey));
        double left = cell.X + s.Inset, right = cell.Right - s.Inset, width = right - left, y = cell.Y + s.Inset, bottom = cell.Bottom - s.Inset;
        bool shortened = false;

        // The ID and the year share one baseline. The ID is what the label is for, so the year gives way first.
        double size = s.Id.SizePt * LabelSettings.MmPerPoint, yearSize = Math.Round(Math.Max(8, s.Id.SizePt - 4) * 2, MidpointRounding.AwayFromZero) / 2 * LabelSettings.MmPerPoint;
        double yearWidth = record.Year.Length == 0 ? 0 : type.Width(record.Year, yearSize, 400), idWidth = type.Width(record.Id, size, s.Id.Weight, IdSpacing);
        bool year = yearWidth > 0 && idWidth + YearGap + yearWidth <= width;
        shortened |= yearWidth > 0 && !year;
        string id = type.Wrap(record.Id, width, size, s.Id.Weight, 1, out bool cut, IdSpacing)[0];
        shortened |= cut;
        double baseline = type.Baseline(y + IdOffset, size, s.Id.LineHeight, s.Id.Weight);
        Text(id, left, baseline, size, s.Id.Weight, Color.Black, IdSpacing);
        if (year) Text(record.Year, right - yearWidth, baseline, yearSize, 400, YearInk);
        y += IdOffset + s.Id.LineMm + RuleTop;
        if (y + RuleThickness <= bottom) marks.Add(new FillMark(new(left, y, width * RuleWidth, RuleThickness), Grey));
        y += RuleThickness + RuleBottom;

        // The place may take more lines, but always leaves one for the German name.
        double cityLine = s.City.LineMm, germanLine = s.German.LineMm;
        int room = Lines(bottom - y, cityLine);
        if (record.Place.Length > 0 && room == 0) return true;
        if (record.Place.Length > 0)
        {
            bool german = record.German.Length > 0;
            int forPlace = german && bottom - y - GermanGap - germanLine >= cityLine - .005 ? Lines(bottom - y - GermanGap - germanLine, cityLine) : room;
            foreach (string line in type.Wrap(record.Place, width, s.City.SizePt * LabelSettings.MmPerPoint, s.City.Weight, forPlace, out cut))
            {
                Text(line, left, type.Baseline(y, s.City.SizePt * LabelSettings.MmPerPoint, s.City.LineHeight, s.City.Weight), s.City.SizePt * LabelSettings.MmPerPoint, s.City.Weight, Color.Black);
                y += cityLine;
            }
            shortened |= cut;
            if (german)
            {
                y += GermanGap;
                int lines = Lines(bottom - y, germanLine);
                if (lines == 0) return true;
                foreach (string line in type.Wrap(record.German, width, s.German.SizePt * LabelSettings.MmPerPoint, s.German.Weight, lines, out cut))
                {
                    Text(line, left, type.Baseline(y, s.German.SizePt * LabelSettings.MmPerPoint, s.German.LineHeight, s.German.Weight), s.German.SizePt * LabelSettings.MmPerPoint, s.German.Weight, GermanInk);
                    y += germanLine;
                }
                shortened |= cut;
            }
        }
        return shortened;

        static int Lines(double height, double line) => Math.Max(0, (int)Math.Floor((height + .005) / line));
        void Text(string text, double x, double at, double height, int weight, Color color, double spacing = 0) => marks.Add(PrintText.Mark(text, x, at, height, weight, color, spacing));
    }

    private static void Scale(List<PrintMark> marks)
    {
        const double left = 8, length = 100, middle = LabelSettings.PageHeight - 10;
        marks.Add(new FillMark(new(left - 1, middle - 3, length + 22, 6), Color.White));
        marks.Add(new FillMark(new(left, middle - .2, length, .4), Color.Black));
        marks.Add(new FillMark(new(left, middle - 2, .2, 4), Color.Black));
        marks.Add(new FillMark(new(left + length - .2, middle - 2, .2, 4), Color.Black));
        marks.Add(PrintText.Mark("100 mm", left + length + 2, middle + 1, 3, 400, Color.Black));
    }
}

internal static class PrintText
{
    public static TextMark Mark(string text, double x, double baseline, double size, int weight, Color color, double spacing = 0) =>
        new(PrintType.Shared.Ink(text, x, baseline, size, weight, spacing), text, x, baseline, size, weight, spacing, color);
}

/// <summary>One side of a record for its print: the picture, or the reason why there is none.</summary>
internal sealed record RecordSide(string Name, Bitmap? Picture);

/// <summary>The front and the back of one record under its description, each in a frame of 148 × 105 mm as in 1.7.0.</summary>
internal sealed class RecordPrintSource(string id, IReadOnlyList<string> lines, IReadOnlyList<RecordSide> sides) : IPrintSource
{
    public const double FrameWidth = 148, FrameHeight = 105, Border = .2;
    private const double Margin = 10, Gap = 6, TextSize = 3.2, LineHeight = 1.2, LineGap = 1, NoteSize = 3;

    public string Name => "Archivist – " + id;
    public int PageCount => 1;

    public PrintPage Page(int index)
    {
        var type = PrintType.Shared;
        var marks = new List<PrintMark>();
        double y = Margin, width = LabelSettings.PageWidth - 2 * Margin, left = (LabelSettings.PageWidth - FrameWidth) / 2;
        // Long texts may break, but the two frames always stay on the page.
        int room = (int)Math.Floor((LabelSettings.PageHeight - 2 * Margin - 2 * FrameHeight - 2 * Gap) / (TextSize * LineHeight + LineGap));
        for (int i = 0; i < lines.Count; i++)
        {
            foreach (string line in type.Wrap(lines[i], width, TextSize, 400, Math.Max(1, Math.Min(2, room - (lines.Count - i - 1))), out _))
            {
                marks.Add(PrintText.Mark(line, (LabelSettings.PageWidth - type.Width(line, TextSize, 400)) / 2, type.Baseline(y, TextSize, LineHeight, 400), TextSize, 400, Color.Black));
                y += TextSize * LineHeight;
                room--;
            }
            y += LineGap;
        }
        if (lines.Count > 0) y += Gap;
        foreach (var side in sides)
        {
            var frame = new RectMm(left, y, FrameWidth, FrameHeight);
            if (side.Picture is { } picture) marks.Add(new PictureMark(Fit(picture.Width, picture.Height, frame), picture));
            else
            {
                const string none = "Obrázek není k dispozici.";
                marks.Add(PrintText.Mark(none, (LabelSettings.PageWidth - type.Width(none, NoteSize, 400)) / 2, type.Baseline(y + (FrameHeight - NoteSize * LineHeight) / 2, NoteSize, LineHeight, 400), NoteSize, 400, Color.FromArgb(0x33, 0x33, 0x33)));
            }
            marks.Add(new FrameMark(frame, Border, Color.Black));
            y += FrameHeight + Gap;
        }
        return new(marks);
    }

    /// <summary>The largest place inside the frame that keeps the proportions.</summary>
    public static RectMm Fit(int width, int height, RectMm frame)
    {
        double innerWidth = frame.Width - 2 * Border, innerHeight = frame.Height - 2 * Border, scale = Math.Min(innerWidth / width, innerHeight / height);
        return new(frame.X + (frame.Width - width * scale) / 2, frame.Y + (frame.Height - height * scale) / 2, width * scale, height * scale);
    }
}
