using System.Globalization;
using RadimHub.Restore;
using SkiaSharp;

namespace RadimHub.Modules.Memoir.Data;

/// <summary>
/// Vector PDF exporter for a Memoir page (MEM-KM-04) using the solution-pinned SkiaSharp engine.
/// Renders true searchable text, callouts, checklists, tables, links and embedded images with A4 pagination for Page mode
/// and clean fit-to-page layout for Board mode. Never modifies the source document or dirty state.
/// </summary>
public static class MemoirPdfExport
{
    private const float A4Width = 595f, A4Height = 842f;
    private const float MarginX = 44f, MarginTop = 44f, MarginBottom = 48f;
    private const float ContentWidth = A4Width - 2f * MarginX;

    private static readonly SKTypeface RegularFace = SKTypeface.FromFamilyName("Segoe UI", SKFontStyleWeight.Normal, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright);
    private static readonly SKTypeface BoldFace = SKTypeface.FromFamilyName("Segoe UI", SKFontStyleWeight.Bold, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright);
    private static readonly SKTypeface ItalicFace = SKTypeface.FromFamilyName("Segoe UI", SKFontStyleWeight.Normal, SKFontStyleWidth.Normal, SKFontStyleSlant.Italic);

    public static byte[] RenderPageBytes(MemoirDocument doc, MemoirPage page, MemoirMediaStore? mediaStore = null)
    {
        using var ms = new MemoryStream();
        using var pdf = SKDocument.CreatePdf(ms, new SKDocumentPdfMetadata
        {
            Title = page.Title,
            Creator = "RadimNexus Memoir"
        });

        if (page.Mode == PageMode.Board && page.Notes.Count > 0)
            RenderBoardPdf(pdf, doc, page, mediaStore);
        else
            RenderFlowPdf(pdf, doc, page, mediaStore);

        pdf.Close();
        return ms.ToArray();
    }

    public static void WritePdfFile(string path, MemoirDocument doc, MemoirPage page, MemoirMediaStore? mediaStore = null)
    {
        LocalStoragePath.Require(path);
        byte[] bytes = RenderPageBytes(doc, page, mediaStore);
        string dir = Path.GetDirectoryName(path) ?? throw new InvalidDataException("Neplatná cesta cílového souboru.");
        Directory.CreateDirectory(dir);
        string temp = Path.Combine(dir, $".memoir-pdf-{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllBytes(temp, bytes);
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    // ---- Flow (Page mode): multi-page A4 pagination ----------------------------------------------------------------

    private static void RenderFlowPdf(SKDocument pdf, MemoirDocument doc, MemoirPage page, MemoirMediaStore? mediaStore)
    {
        using var titleFont = new SKFont(BoldFace, 20f);
        using var metaFont = new SKFont(RegularFace, 9.5f);
        using var headFont = new SKFont(BoldFace, 12.5f);
        using var bodyFont = new SKFont(RegularFace, 10.5f);
        using var smallFont = new SKFont(RegularFace, 9f);
        using var paint = new SKPaint { IsAntialias = true };

        int pageNumber = 0;
        SKCanvas? canvas = null;
        float cursorY = MarginTop;

        void BeginPage()
        {
            if (canvas is not null)
            {
                DrawFooter(canvas, pageNumber, A4Width, A4Height, smallFont, paint);
                pdf.EndPage();
            }
            pageNumber++;
            canvas = pdf.BeginPage(A4Width, A4Height);
            canvas.Clear(SKColors.White);
            cursorY = MarginTop;
        }

        void EnsureSpace(float needed)
        {
            if (canvas is null) BeginPage();
            else if (cursorY + needed > A4Height - MarginBottom && cursorY > MarginTop + 10f)
                BeginPage();
        }

        BeginPage();

        // Page title & metadata header
        paint.Color = new SKColor(0x0f, 0x17, 0x2a);
        foreach (string line in WrapText(page.Title, titleFont, ContentWidth))
        {
            cursorY += titleFont.Spacing;
            canvas!.DrawText(line, MarginX, cursorY - titleFont.Metrics.Descent, SKTextAlign.Left, titleFont, paint);
        }

        var nb = doc.Notebooks.FirstOrDefault(n => n.Pages.Contains(page));
        string loc = nb is not null ? MemoirKnowledge.FormatLocation(nb, page) : page.Title;
        string meta = $"{loc}  ·  {page.Modified.LocalDateTime.ToString("d. M. yyyy H:mm", CultureInfo.GetCultureInfo("cs-CZ"))}";
        var tags = MemoirKnowledge.TagsOf(doc, page);
        if (tags.Count > 0) meta += "  ·  " + string.Join(" ", tags.Select(t => "#" + t.Name));

        cursorY += 6f;
        paint.Color = new SKColor(0x64, 0x74, 0x8b);
        foreach (string line in WrapText(meta, metaFont, ContentWidth))
        {
            cursorY += metaFont.Spacing;
            canvas!.DrawText(line, MarginX, cursorY - metaFont.Metrics.Descent, SKTextAlign.Left, metaFont, paint);
        }

        cursorY += 10f;
        paint.Style = SKPaintStyle.Stroke;
        paint.StrokeWidth = 1f;
        paint.Color = new SKColor(0xcb, 0xd5, 0xe1);
        canvas!.DrawLine(MarginX, cursorY, A4Width - MarginX, cursorY, paint);
        paint.Style = SKPaintStyle.Fill;
        cursorY += 16f;

        if (page.Notes.Count == 0)
        {
            paint.Color = new SKColor(0x64, 0x74, 0x8b);
            canvas.DrawText("Prázdná stránka.", MarginX, cursorY + bodyFont.Spacing, SKTextAlign.Left, bodyFont, paint);
        }

        foreach (MemoirNote note in page.Notes)
        {
            float estHeight = EstimateFlowNoteHeight(doc, note, ContentWidth, headFont, bodyFont, smallFont, mediaStore);
            EnsureSpace(MathF.Min(estHeight, A4Height - MarginTop - MarginBottom));
            cursorY = DrawFlowNote(canvas!, doc, note, MarginX, cursorY, ContentWidth, headFont, bodyFont, smallFont, paint, mediaStore,
                () => { BeginPage(); return canvas!; }, ref cursorY);
            cursorY += 14f;
        }

        DrawFooter(canvas!, pageNumber, A4Width, A4Height, smallFont, paint);
        pdf.EndPage();
    }

    private static float EstimateFlowNoteHeight(MemoirDocument doc, MemoirNote note, float width,
        SKFont headFont, SKFont bodyFont, SKFont smallFont, MemoirMediaStore? mediaStore)
    {
        float h = string.IsNullOrWhiteSpace(note.Title) ? 0f : headFont.Spacing + 6f;
        switch (note.Kind)
        {
            case NoteKind.Text:
            case NoteKind.Sticky:
            case NoteKind.Callout:
                float pad = note.Kind == NoteKind.Text ? 0f : 24f;
                int lines = WrapText(note.Text, bodyFont, width - pad).Count;
                return MathF.Max(36f, h + lines * bodyFont.Spacing + pad);
            case NoteKind.Checklist:
                return MathF.Max(44f, h + (note.Items?.Count ?? 0) * (bodyFont.Spacing + 4f) + 12f);
            case NoteKind.Table:
                return MathF.Max(56f, h + (note.Table?.Rows.Length ?? 0) * 24f + 12f);
            case NoteKind.Link:
            case NoteKind.File:
                return 48f;
            case NoteKind.Image:
                if (note.Media is { } m && m.Width > 0 && m.Height > 0)
                {
                    float maxW = m.Size switch { MediaSize.Small => width * 0.42f, MediaSize.Full => width, _ => width * 0.72f };
                    float drawH = MathF.Min(360f, maxW * m.Height / m.Width);
                    return drawH + (string.IsNullOrWhiteSpace(note.Title) ? 12f : 32f);
                }
                return 60f;
            default:
                return 48f;
        }
    }

    private static float DrawFlowNote(
        SKCanvas canvas,
        MemoirDocument doc,
        MemoirNote note,
        float x,
        float y,
        float width,
        SKFont headFont,
        SKFont bodyFont,
        SKFont smallFont,
        SKPaint paint,
        MemoirMediaStore? mediaStore,
        Func<SKCanvas> nextPage,
        ref float currentY)
    {
        switch (note.Kind)
        {
            case NoteKind.Text:
            {
                if (!string.IsNullOrWhiteSpace(note.Title))
                {
                    paint.Color = new SKColor(0x0f, 0x17, 0x2a);
                    foreach (string line in WrapText(note.Title!, headFont, width))
                    {
                        if (y + headFont.Spacing > A4Height - MarginBottom) { canvas = nextPage(); y = MarginTop; }
                        y += headFont.Spacing;
                        canvas.DrawText(line, x, y - headFont.Metrics.Descent, SKTextAlign.Left, headFont, paint);
                    }
                    y += 4f;
                }
                paint.Color = new SKColor(0x1e, 0x29, 0x3b);
                foreach (string line in WrapText(note.Text, bodyFont, width))
                {
                    if (y + bodyFont.Spacing > A4Height - MarginBottom) { canvas = nextPage(); y = MarginTop; }
                    y += bodyFont.Spacing;
                    canvas.DrawText(line, x, y - bodyFont.Metrics.Descent, SKTextAlign.Left, bodyFont, paint);
                }
                currentY = y;
                return y;
            }

            case NoteKind.Sticky:
            case NoteKind.Callout:
            {
                float pad = 12f;
                float innerW = width - 2f * pad - (note.Kind == NoteKind.Callout ? 6f : 0f);
                var titleLines = !string.IsNullOrWhiteSpace(note.Title) ? WrapText(note.Title!, headFont, innerW) : [];
                var bodyLines = WrapText(note.Text, bodyFont, innerW);
                float boxH = pad * 2f + titleLines.Count * headFont.Spacing + (titleLines.Count > 0 ? 4f : 0f) + Math.Max(1, bodyLines.Count) * bodyFont.Spacing;

                (SKColor bg, SKColor border, SKColor accent) = note.Kind == NoteKind.Callout
                    ? CalloutColors(note.Callout ?? CalloutKind.Info)
                    : StickyPdfColors(note.Color);

                var rect = SKRect.Create(x, y, width, boxH);
                paint.Style = SKPaintStyle.Fill;
                paint.Color = bg;
                canvas.DrawRoundRect(rect, 6f, 6f, paint);

                paint.Style = SKPaintStyle.Stroke;
                paint.StrokeWidth = 1f;
                paint.Color = border;
                canvas.DrawRoundRect(rect, 6f, 6f, paint);

                if (note.Kind == NoteKind.Callout)
                {
                    paint.Style = SKPaintStyle.Fill;
                    paint.Color = accent;
                    canvas.DrawRoundRect(SKRect.Create(x, y, 4f, boxH), 2f, 2f, paint);
                }

                paint.Style = SKPaintStyle.Fill;
                float ty = y + pad;
                float tx = x + pad + (note.Kind == NoteKind.Callout ? 6f : 0f);
                if (titleLines.Count > 0)
                {
                    paint.Color = note.Kind == NoteKind.Callout ? accent : new SKColor(0x0f, 0x17, 0x2a);
                    foreach (string line in titleLines)
                    {
                        ty += headFont.Spacing;
                        canvas.DrawText(line, tx, ty - headFont.Metrics.Descent, SKTextAlign.Left, headFont, paint);
                    }
                    ty += 4f;
                }
                paint.Color = new SKColor(0x1e, 0x29, 0x3b);
                foreach (string line in bodyLines)
                {
                    ty += bodyFont.Spacing;
                    canvas.DrawText(line, tx, ty - bodyFont.Metrics.Descent, SKTextAlign.Left, bodyFont, paint);
                }
                currentY = y + boxH;
                return currentY;
            }

            case NoteKind.Checklist:
            {
                if (!string.IsNullOrWhiteSpace(note.Title))
                {
                    paint.Color = new SKColor(0x0f, 0x17, 0x2a);
                    y += headFont.Spacing;
                    canvas.DrawText(note.Title!, x, y - headFont.Metrics.Descent, SKTextAlign.Left, headFont, paint);
                    y += 6f;
                }
                foreach (MemoirItem item in note.Items ?? [])
                {
                    var wrapped = WrapText(item.Text, bodyFont, width - 22f);
                    float itemH = Math.Max(1, wrapped.Count) * bodyFont.Spacing + 4f;
                    if (y + itemH > A4Height - MarginBottom) { canvas = nextPage(); y = MarginTop; }

                    var boxRect = SKRect.Create(x + 2f, y + 3f, 11f, 11f);
                    paint.Style = item.Done ? SKPaintStyle.Fill : SKPaintStyle.Stroke;
                    paint.StrokeWidth = 1.2f;
                    paint.Color = item.Done ? new SKColor(0x16, 0xa3, 0x4a) : new SKColor(0x64, 0x74, 0x8b);
                    canvas.DrawRoundRect(boxRect, 2f, 2f, paint);
                    if (item.Done)
                    {
                        paint.Style = SKPaintStyle.Stroke;
                        paint.Color = SKColors.White;
                        paint.StrokeWidth = 1.5f;
                        canvas.DrawLine(boxRect.Left + 2.5f, boxRect.MidY, boxRect.MidX - 0.5f, boxRect.Bottom - 2.5f, paint);
                        canvas.DrawLine(boxRect.MidX - 0.5f, boxRect.Bottom - 2.5f, boxRect.Right - 2.2f, boxRect.Top + 2.8f, paint);
                    }
                    paint.Style = SKPaintStyle.Fill;
                    paint.Color = item.Done ? new SKColor(0x64, 0x74, 0x8b) : new SKColor(0x1e, 0x29, 0x3b);
                    float ly = y;
                    foreach (string line in wrapped)
                    {
                        ly += bodyFont.Spacing;
                        canvas.DrawText(line, x + 20f, ly - bodyFont.Metrics.Descent, SKTextAlign.Left, bodyFont, paint);
                    }
                    y += itemH;
                }
                currentY = y;
                return y;
            }

            case NoteKind.Table:
            {
                if (!string.IsNullOrWhiteSpace(note.Title))
                {
                    paint.Color = new SKColor(0x0f, 0x17, 0x2a);
                    y += headFont.Spacing;
                    canvas.DrawText(note.Title!, x, y - headFont.Metrics.Descent, SKTextAlign.Left, headFont, paint);
                    y += 6f;
                }
                if (note.Table is { Columns.Length: > 0, Rows.Length: > 0 } tbl)
                {
                    int cols = tbl.Columns.Length;
                    float totalColW = tbl.Columns.Sum(c => Math.Max(40, c.Width));
                    float[] colW = tbl.Columns.Select(c => width * (Math.Max(40, c.Width) / totalColW)).ToArray();

                    for (int r = 0; r < tbl.Rows.Length; r++)
                    {
                        bool isHeader = r == 0 && tbl.Header;
                        SKFont cellFont = isHeader ? new SKFont(BoldFace, 9.5f) : smallFont;
                        try
                        {
                            var cellLines = new List<string>[cols];
                            int maxLines = 1;
                            for (int c = 0; c < cols; c++)
                            {
                                string txt = c < tbl.Rows[r].Length ? tbl.Rows[r][c] : "";
                                cellLines[c] = WrapText(txt, cellFont, MathF.Max(16f, colW[c] - 10f));
                                maxLines = Math.Max(maxLines, cellLines[c].Count);
                            }
                            float rowH = maxLines * cellFont.Spacing + 10f;
                            if (y + rowH > A4Height - MarginBottom) { canvas = nextPage(); y = MarginTop; }

                            float cx = x;
                            for (int c = 0; c < cols; c++)
                            {
                                var cr = SKRect.Create(cx, y, colW[c], rowH);
                                if (isHeader)
                                {
                                    paint.Style = SKPaintStyle.Fill;
                                    paint.Color = new SKColor(0xf1, 0xf5, 0xf9);
                                    canvas.DrawRect(cr, paint);
                                }
                                paint.Style = SKPaintStyle.Stroke;
                                paint.StrokeWidth = 0.75f;
                                paint.Color = new SKColor(0xcb, 0xd5, 0xe1);
                                canvas.DrawRect(cr, paint);

                                paint.Style = SKPaintStyle.Fill;
                                paint.Color = new SKColor(0x0f, 0x17, 0x2a);
                                SKTextAlign align = tbl.Columns[c].Align switch
                                {
                                    CellAlign.Center => SKTextAlign.Center,
                                    CellAlign.Right => SKTextAlign.Right,
                                    _ => SKTextAlign.Left
                                };
                                float tx = align switch
                                {
                                    SKTextAlign.Center => cr.MidX,
                                    SKTextAlign.Right => cr.Right - 5f,
                                    _ => cr.Left + 5f
                                };
                                float ty = y + 5f;
                                foreach (string line in cellLines[c])
                                {
                                    ty += cellFont.Spacing;
                                    canvas.DrawText(line, tx, ty - cellFont.Metrics.Descent, align, cellFont, paint);
                                }
                                cx += colW[c];
                            }
                            y += rowH;
                        }
                        finally
                        {
                            if (isHeader) cellFont.Dispose();
                        }
                    }
                }
                currentY = y;
                return y;
            }

            case NoteKind.Link:
            case NoteKind.File:
            {
                float boxH = 44f;
                var rect = SKRect.Create(x, y, width, boxH);
                paint.Style = SKPaintStyle.Fill;
                paint.Color = note.Kind == NoteKind.Link ? new SKColor(0xef, 0xf6, 0xff) : new SKColor(0xf8, 0xfa, 0xfc);
                canvas.DrawRoundRect(rect, 6f, 6f, paint);
                paint.Style = SKPaintStyle.Stroke;
                paint.StrokeWidth = 1f;
                paint.Color = note.Kind == NoteKind.Link ? new SKColor(0x93, 0xc5, 0xfd) : new SKColor(0xcb, 0xd5, 0xe1);
                canvas.DrawRoundRect(rect, 6f, 6f, paint);

                paint.Style = SKPaintStyle.Fill;
                string primary, secondary;
                if (note.Kind == NoteKind.Link && note.Target is { } target)
                {
                    if (MemoirTarget.IsInternal(target))
                    {
                        ResolvedLink res = MemoirKnowledge.ResolveInternalLink(doc, target);
                        primary = !string.IsNullOrWhiteSpace(note.Title) ? note.Title! : res.DisplayTitle;
                        secondary = res.Found ? "Interní odkaz: " + res.Location : "Interní odkaz (chybějící cíl)";
                    }
                    else
                    {
                        primary = !string.IsNullOrWhiteSpace(note.Title) ? note.Title! : MemoirTarget.NameOf(target);
                        secondary = MemoirTarget.Shown(target);
                    }
                }
                else
                {
                    primary = note.Media?.Name ?? note.Title ?? "Soubor";
                    secondary = note.Media is { } m ? $"Příloha · {(m.Type.Length > 0 ? m.Type.ToUpperInvariant() + " · " : "")}{FormatBytes(m.Bytes)}" : "Příloha";
                }
                paint.Color = note.Kind == NoteKind.Link ? new SKColor(0x1d, 0x4e, 0xd8) : new SKColor(0x0f, 0x17, 0x2a);
                canvas.DrawText(Truncate(primary, headFont, width - 24f), x + 12f, y + 18f, SKTextAlign.Left, headFont, paint);
                paint.Color = new SKColor(0x64, 0x74, 0x8b);
                canvas.DrawText(Truncate(secondary, smallFont, width - 24f), x + 12f, y + 34f, SKTextAlign.Left, smallFont, paint);
                currentY = y + boxH;
                return currentY;
            }

            case NoteKind.Image:
            {
                byte[]? imgBytes = note.Media is { } m ? mediaStore?.Read(m.Sha256, preview: false) : null;
                using SKImage? skImg = imgBytes is not null ? SKImage.FromEncodedData(imgBytes) : null;
                if (skImg is not null && note.Media is { } media)
                {
                    float maxW = media.Size switch
                    {
                        MediaSize.Small => width * 0.42f,
                        MediaSize.Full => width,
                        _ => width * 0.72f
                    };
                    float scale = MathF.Min(maxW / skImg.Width, 360f / skImg.Height);
                    float drawW = skImg.Width * scale, drawH = skImg.Height * scale;
                    if (y + drawH + 24f > A4Height - MarginBottom) { canvas = nextPage(); y = MarginTop; }
                    canvas.DrawImage(skImg, SKRect.Create(x, y, drawW, drawH));
                    y += drawH + 4f;
                    if (!string.IsNullOrWhiteSpace(note.Title))
                    {
                        paint.Color = new SKColor(0x47, 0x55, 0x69);
                        y += smallFont.Spacing;
                        canvas.DrawText(Truncate(note.Title!, smallFont, width), x, y - smallFont.Metrics.Descent, SKTextAlign.Left, smallFont, paint);
                    }
                    currentY = y;
                    return y;
                }
                // Missing image placeholder
                var ph = SKRect.Create(x, y, width, 40f);
                paint.Style = SKPaintStyle.Stroke;
                paint.Color = new SKColor(0xcb, 0xd5, 0xe1);
                canvas.DrawRoundRect(ph, 6f, 6f, paint);
                paint.Style = SKPaintStyle.Fill;
                paint.Color = new SKColor(0x64, 0x74, 0x8b);
                canvas.DrawText($"[Obrázek: {note.Title ?? note.Media?.Name ?? "nedostupný"}]", x + 12f, y + 24f, SKTextAlign.Left, smallFont, paint);
                currentY = y + 40f;
                return currentY;
            }
        }
        return y;
    }

    // ---- Board mode: fit-to-page landscape/portrait A4 -------------------------------------------------------------

    private static void RenderBoardPdf(SKDocument pdf, MemoirDocument doc, MemoirPage page, MemoirMediaStore? mediaStore)
    {
        float minX = page.Notes.Min(n => n.X);
        float minY = page.Notes.Min(n => n.Y);
        float maxX = page.Notes.Max(n => n.X + n.Width);
        float maxY = page.Notes.Max(n => n.Y + n.Height);
        float boardW = MathF.Max(200f, maxX - minX);
        float boardH = MathF.Max(200f, maxY - minY);

        bool landscape = boardW > boardH;
        float pageW = landscape ? A4Height : A4Width;
        float pageH = landscape ? A4Width : A4Height;

        SKCanvas canvas = pdf.BeginPage(pageW, pageH);
        canvas.Clear(SKColors.White);

        using var titleFont = new SKFont(BoldFace, 16f);
        using var headFont = new SKFont(BoldFace, 11f);
        using var bodyFont = new SKFont(RegularFace, 9.5f);
        using var smallFont = new SKFont(RegularFace, 8.5f);
        using var paint = new SKPaint { IsAntialias = true };

        paint.Color = new SKColor(0x0f, 0x17, 0x2a);
        canvas.DrawText(page.Title, MarginX, MarginTop + 14f, SKTextAlign.Left, titleFont, paint);

        float availTop = MarginTop + 28f;
        float availW = pageW - 2f * MarginX;
        float availH = pageH - availTop - MarginBottom;
        float scale = MathF.Min(1f, MathF.Min(availW / boardW, availH / boardH));

        canvas.Save();
        canvas.Translate(MarginX + (availW - boardW * scale) * 0.5f, availTop + (availH - boardH * scale) * 0.5f);
        canvas.Scale(scale);
        canvas.Translate(-minX, -minY);

        foreach (MemoirNote note in page.Notes)
        {
            var r = SKRect.Create(note.X, note.Y, note.Width, note.Height);
            (SKColor bg, SKColor border, _) = note.Kind == NoteKind.Callout
                ? CalloutColors(note.Callout ?? CalloutKind.Info)
                : note.Kind == NoteKind.Sticky ? StickyPdfColors(note.Color)
                : (new SKColor(0xf8, 0xfa, 0xfc), new SKColor(0xcb, 0xd5, 0xe1), new SKColor(0x25, 0x63, 0xeb));

            paint.Style = SKPaintStyle.Fill;
            paint.Color = bg;
            canvas.DrawRoundRect(r, 8f, 8f, paint);
            paint.Style = SKPaintStyle.Stroke;
            paint.StrokeWidth = 1f / MathF.Max(0.25f, scale);
            paint.Color = border;
            canvas.DrawRoundRect(r, 8f, 8f, paint);

            canvas.Save();
            canvas.ClipRect(SKRect.Inflate(r, -8f, -6f));
            float cy = r.Top + 8f;
            DrawFlowNote(canvas, doc, note, r.Left + 8f, cy, MathF.Max(40f, r.Width - 16f), headFont, bodyFont, smallFont, paint, mediaStore,
                () => canvas, ref cy);
            canvas.Restore();
        }

        canvas.Restore();
        DrawFooter(canvas, 1, pageW, pageH, smallFont, paint);
        pdf.EndPage();
    }

    // ---- Helpers ---------------------------------------------------------------------------------------------------

    private static void DrawFooter(SKCanvas canvas, int pageNumber, float pageW, float pageH, SKFont font, SKPaint paint)
    {
        paint.Style = SKPaintStyle.Fill;
        paint.Color = new SKColor(0x94, 0xa3, 0xb8);
        canvas.DrawText($"Memoir · Strana {pageNumber}", pageW - MarginX, pageH - 22f, SKTextAlign.Right, font, paint);
    }

    private static List<string> WrapText(string? text, SKFont font, float maxWidth)
    {
        var result = new List<string>();
        if (string.IsNullOrEmpty(text)) return result;
        foreach (string para in text.ReplaceLineEndings("\n").Split('\n'))
        {
            if (para.Length == 0) { result.Add(""); continue; }
            string[] words = para.Split(' ');
            string current = "";
            foreach (string word in words)
            {
                string trial = current.Length == 0 ? word : current + " " + word;
                if (current.Length > 0 && font.MeasureText(trial) > maxWidth)
                {
                    result.Add(current);
                    current = word;
                }
                else current = trial;
            }
            if (current.Length > 0) result.Add(current);
        }
        return result;
    }

    private static string Truncate(string text, SKFont font, float maxWidth)
    {
        if (font.MeasureText(text) <= maxWidth) return text;
        string s = text;
        while (s.Length > 1 && font.MeasureText(s + "…") > maxWidth) s = s[..^1];
        return s + "…";
    }

    private static string FormatBytes(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024.0:0.#} KiB",
        _ => $"{bytes / (1024.0 * 1024.0):0.#} MiB"
    };

    private static (SKColor Bg, SKColor Border, SKColor Accent) CalloutColors(CalloutKind kind) => kind switch
    {
        CalloutKind.Tip => (new(0xf0, 0xfd, 0xf4), new(0x86, 0xef, 0xac), new(0x15, 0x80, 0x3d)),
        CalloutKind.Warning => (new(0xff, 0xfb, 0xeb), new(0xfc, 0xd3, 0x4d), new(0xb4, 0x53, 0x09)),
        CalloutKind.Quote => (new(0xf8, 0xfa, 0xfc), new(0xcb, 0xd5, 0xe1), new(0x47, 0x55, 0x69)),
        CalloutKind.Decision => (new(0xf5, 0xf3, 0xff), new(0xc4, 0xb5, 0xfd), new(0x6d, 0x28, 0xd9)),
        _ => (new(0xef, 0xf6, 0xff), new(0x93, 0xc5, 0xfd), new(0x1d, 0x4e, 0xd8))
    };

    private static (SKColor Bg, SKColor Border, SKColor Accent) StickyPdfColors(string? key) => key switch
    {
        "green" => (new(0xec, 0xfd, 0xf5), new(0xa7, 0xf3, 0xd0), new(0x05, 0x96, 0x69)),
        "blue" => (new(0xef, 0xf6, 0xff), new(0xbf, 0xdb, 0xfe), new(0x25, 0x63, 0xeb)),
        "pink" => (new(0xfd, 0xf2, 0xf8), new(0xfb, 0xcf, 0xe8), new(0xdb, 0x27, 0x77)),
        "purple" => (new(0xf5, 0xf3, 0xff), new(0xdd, 0xd6, 0xfe), new(0x7c, 0x3a, 0xed)),
        "orange" => (new(0xff, 0xf7, 0xed), new(0xfe, 0xd7, 0xaa), new(0xea, 0x58, 0x0c)),
        _ => (new(0xfe, 0xfc, 0xe8), new(0xfd, 0xe0, 0x47), new(0xca, 0x8a, 0x04))
    };
}
