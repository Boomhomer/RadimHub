using System.Globalization;
using SkiaSharp;

namespace RadimHub.Mastermind;

internal enum NodeBadgeKind
{
    DoneTrue,
    DoneFalse,
    SymbolStar,
    SymbolFlag,
    SymbolIdea,
    SymbolHeart,
    SymbolQuestion,
    SymbolWarning,
    Priority,
    Note,
    Link,
    InternalLink,
    Attachments,
    CompactMore,
    Fields
}

internal readonly record struct NodeBadge(NodeBadgeKind Kind, string Text = "");

internal sealed record TagPill(string Text, int? ColorRgb, float Width, int Row, float X);

internal sealed record NodeCardMetrics(
    ViewMode Mode,
    bool ShowPicture,
    bool ShowGraphicIcon,
    string BadgesText,
    NodeBadge[] Badges,
    string[] SubtitleLines,
    float SubtitleFontSize,
    float SubtitleLineHeight,
    TagPill[] TagPills,
    int TagRowCount,
    bool ShowStatusRow,
    string StatusText,
    int? ProgressValue,
    (string Key, string Value)[] FieldRows,
    string? FieldsOverflowText,
    string[] FooterLines,
    float RequiredContentWidth,
    float TopExtraHeight,
    float BottomExtraHeight,
    string LifeDatesText = "",
    string PieShareText = "")
{
    public static float TagPillHeight => 19f;
    public static float TagRowGap => 4f;
    public static float StatusRowHeight => 22f;
    public static float FieldRowHeight => 18f;
    public static float FooterRowHeight => 17f;
    public static float LifeDatesHeight => 17f;
    public static float PieShareHeight => 20f;
}

internal static class NodeCardLayout
{
    private static readonly string[] Symbols = ["", "★", "⚑", "☀", "♥", "?", "!"];

    public static string BuildBadges(Node node, ViewMode mode)
    {
        var parts = new List<string>(8);
        if (node.Done is bool done) parts.Add(done ? "☑" : "☐");
        string sym = Symbols[(int)node.Icon];
        if (sym.Length > 0) parts.Add(sym);
        if (node.Priority > 0) parts.Add($"P{node.Priority}");
        if (node.Note.Length > 0) parts.Add("✎");
        if (node.Link.Length > 0) parts.Add("↗");
        if (node.InternalLink != null) parts.Add("↳");
        if (node.Attachments.Length > 0) parts.Add($"📎{node.Attachments.Length}");
        if (mode == ViewMode.Compact)
        {
            if (node.Subtitle.Length > 0 || node.Tags.Length > 0 || node.Status.Length > 0
                || node.Progress.HasValue || node.Fields.Length > 0 || node.Picture != null)
                parts.Add("⋯");
        }
        else if (mode == ViewMode.Standard && node.Fields.Length > 0)
        {
            parts.Add($"≡{node.Fields.Length}");
        }
        return string.Join("  ", parts);
    }

    public static NodeBadge[] BuildStructuredBadges(Node node, ViewMode mode)
    {
        var list = new List<NodeBadge>(8);
        if (node.Done is bool done) list.Add(new(done ? NodeBadgeKind.DoneTrue : NodeBadgeKind.DoneFalse));
        switch (node.Icon)
        {
            case Symbol.Star: list.Add(new(NodeBadgeKind.SymbolStar)); break;
            case Symbol.Flag: list.Add(new(NodeBadgeKind.SymbolFlag)); break;
            case Symbol.Idea: list.Add(new(NodeBadgeKind.SymbolIdea)); break;
            case Symbol.Heart: list.Add(new(NodeBadgeKind.SymbolHeart)); break;
            case Symbol.Question: list.Add(new(NodeBadgeKind.SymbolQuestion)); break;
            case Symbol.Warning: list.Add(new(NodeBadgeKind.SymbolWarning)); break;
        }
        if (node.Priority > 0) list.Add(new(NodeBadgeKind.Priority, $"P{node.Priority}"));
        if (node.Note.Length > 0) list.Add(new(NodeBadgeKind.Note));
        if (node.Link.Length > 0) list.Add(new(NodeBadgeKind.Link));
        if (node.InternalLink != null) list.Add(new(NodeBadgeKind.InternalLink));
        if (node.Attachments.Length > 0) list.Add(new(NodeBadgeKind.Attachments, node.Attachments.Length.ToString(CultureInfo.InvariantCulture)));
        if (mode == ViewMode.Compact)
        {
            if (node.Subtitle.Length > 0 || node.Tags.Length > 0 || node.Status.Length > 0
                || node.Progress.HasValue || node.Fields.Length > 0 || node.Picture != null)
                list.Add(new(NodeBadgeKind.CompactMore));
        }
        else if (mode == ViewMode.Standard && node.Fields.Length > 0)
        {
            list.Add(new(NodeBadgeKind.Fields, node.Fields.Length.ToString(CultureInfo.InvariantCulture)));
        }
        return list.ToArray();
    }

    public static string FormatLifeDates(Node n)
    {
        bool hasBirth = !string.IsNullOrWhiteSpace(n.BirthDate);
        bool hasDeath = !string.IsNullOrWhiteSpace(n.DeathDate);
        if (!hasBirth && !hasDeath) return "";
        if (hasBirth && hasDeath) return $"* {n.BirthDate.Trim()}  † {n.DeathDate.Trim()}";
        return hasBirth ? $"* {n.BirthDate.Trim()}" : $"† {n.DeathDate.Trim()}";
    }

    public static NodeCardMetrics Measure(Node n, ViewMode mode, float titleWidth, Style? resolvedStyle = null, string? pieShareText = null)
    {
        var s = resolvedStyle ?? n.Style;
        bool showPic = mode != ViewMode.Compact && n.Picture != null;
        bool showGraphicIcon = n.GraphicIcon != null;
        string badges = BuildBadges(n, mode);
        var structured = BuildStructuredBadges(n, mode);
        bool hasTopBadgeRow = showGraphicIcon || structured.Length > 0;
        float topExtra = (showPic ? 108f : 0f) + (hasTopBadgeRow ? 26f : 0f);
        string lifeDates = mode != ViewMode.Compact ? FormatLifeDates(n) : "";
        string shareText = pieShareText ?? "";

        float reqWidth = Math.Max(32f, titleWidth);
        if (showPic) reqWidth = Math.Max(reqWidth, 168f);
        if (structured.Length > 0) reqWidth = Math.Max(reqWidth, 166f);
        else if (showGraphicIcon) reqWidth = Math.Max(reqWidth, 40f);

        if (mode == ViewMode.Compact)
        {
            float compactBottom = 0f;
            if (shareText.Length > 0)
            {
                using var shFont = new SKFont(Box.TypefaceFor(s.Family, true, false), 11.5f) { Subpixel = true, LinearMetrics = true };
                reqWidth = Math.Max(reqWidth, shFont.MeasureText(shareText) + 16f);
                compactBottom += 4f + NodeCardMetrics.PieShareHeight;
            }
            return new NodeCardMetrics(mode, false, showGraphicIcon, badges, structured, [], 0, 0, [], 0, false, "", null, [], null, [], reqWidth, topExtra, compactBottom, "", shareText);
        }

        // Fast path for legacy / plain nodes in Standard mode -> exact 0.4.0 dimensions
        bool hasRichContent = n.Subtitle.Length > 0 || n.Tags.Length > 0 || n.Status.Length > 0
            || lifeDates.Length > 0 || shareText.Length > 0
            || n.Progress.HasValue || (mode == ViewMode.Expanded && (n.Fields.Length > 0 || n.Attachments.Length > 0 || n.InternalLink != null));
        if (!hasRichContent)
        {
            return new NodeCardMetrics(mode, showPic, showGraphicIcon, badges, structured, [], 0, 0, [], 0, false, "", null, [], null, [], reqWidth, topExtra, 0f);
        }

        float maxCardWidth = mode == ViewMode.Expanded ? Math.Max(280f, Math.Max(reqWidth, s.Size * 15f)) : Math.Max(230f, Math.Max(reqWidth, s.Size * 12f));
        float bottomExtra = 0f;

        // 0a. Life dates (FamilyTree: * narození  † úmrtí)
        if (lifeDates.Length > 0)
        {
            using var dateFont = new SKFont(Box.TypefaceFor(s.Family, false, false), 11.5f) { Subpixel = true, LinearMetrics = true };
            lifeDates = Truncate(lifeDates, dateFont, maxCardWidth);
            reqWidth = Math.Max(reqWidth, dateFont.MeasureText(lifeDates));
            bottomExtra += 3f + NodeCardMetrics.LifeDatesHeight;
        }

        // 0b. Pie chart share badge (e.g. "45 %")
        if (shareText.Length > 0)
        {
            using var shFont = new SKFont(Box.TypefaceFor(s.Family, true, false), 11.5f) { Subpixel = true, LinearMetrics = true };
            reqWidth = Math.Max(reqWidth, shFont.MeasureText(shareText) + 16f);
            bottomExtra += 4f + NodeCardMetrics.PieShareHeight;
        }

        // 1. Subtitle
        string[] subLines = [];
        float subFontSize = Math.Clamp(s.Size * 0.78f, 10.5f, 14f);
        float subLineHeight = 0f;
        if (n.Subtitle.Length > 0)
        {
            using var subFont = new SKFont(Box.TypefaceFor(s.Family, false, false), subFontSize) { Subpixel = true, LinearMetrics = true };
            subLineHeight = subFont.Spacing;
            int maxLines = mode == ViewMode.Expanded ? 3 : 2;
            subLines = WrapEllipsis(n.Subtitle, subFont, maxCardWidth, maxLines);
            foreach (var l in subLines) reqWidth = Math.Max(reqWidth, subFont.MeasureText(l));
            bottomExtra += 4f + subLines.Length * subLineHeight;
        }

        // 2. Tags (pills)
        var pills = new List<TagPill>();
        int tagRows = 0;
        if (n.Tags.Length > 0)
        {
            using var tagFont = new SKFont(Box.TypefaceFor(s.Family, false, false), 11f) { Subpixel = true, LinearMetrics = true };
            int maxTags = mode == ViewMode.Expanded ? 6 : 3;
            int visibleCount = Math.Min(n.Tags.Length, maxTags);
            int overflow = n.Tags.Length - visibleCount;

            var rawPills = new List<(string Text, int? Color, float W)>();
            for (int i = 0; i < visibleCount; i++)
            {
                string label = Truncate(n.Tags[i].Name, tagFont, 110f);
                rawPills.Add((label, n.Tags[i].Color, tagFont.MeasureText(label) + 14f));
            }
            if (overflow > 0)
            {
                string ov = $"+{overflow}";
                rawPills.Add((ov, null, tagFont.MeasureText(ov) + 12f));
            }

            float curX = 0f;
            int row = 0;
            float maxRowW = 0f;
            foreach (var (text, col, pw) in rawPills)
            {
                if (curX > 0 && curX + pw > maxCardWidth)
                {
                    row++;
                    curX = 0f;
                }
                pills.Add(new TagPill(text, col, pw, row, curX));
                curX += pw + 4f;
                maxRowW = Math.Max(maxRowW, curX - 4f);
            }
            tagRows = row + 1;
            reqWidth = Math.Max(reqWidth, maxRowW);
            bottomExtra += 6f + tagRows * NodeCardMetrics.TagPillHeight + (tagRows - 1) * NodeCardMetrics.TagRowGap;
        }

        // 3. Status & Progress row
        bool showStatusRow = n.Status.Length > 0 || n.Progress.HasValue;
        string statusText = "";
        if (showStatusRow)
        {
            using var stFont = new SKFont(Box.TypefaceFor(s.Family, true, false), 11f) { Subpixel = true, LinearMetrics = true };
            float rowW = 0f;
            if (n.Status.Length > 0)
            {
                statusText = Truncate(n.Status, stFont, 120f);
                rowW += stFont.MeasureText(statusText) + 14f;
            }
            if (n.Progress.HasValue)
            {
                if (rowW > 0) rowW += 8f;
                float barW = mode == ViewMode.Expanded ? 92f : 68f;
                rowW += barW + 6f + stFont.MeasureText("100 %");
            }
            reqWidth = Math.Max(reqWidth, rowW);
            bottomExtra += 6f + NodeCardMetrics.StatusRowHeight;
        }

        // 4. Expanded-only: Custom Fields & Attachments/InternalLink summary
        var fieldRows = new List<(string Key, string Value)>();
        string? fieldsOverflow = null;
        var footerLines = new List<string>();
        if (mode == ViewMode.Expanded)
        {
            using var fldFont = new SKFont(Box.TypefaceFor(s.Family, false, false), 11.5f) { Subpixel = true, LinearMetrics = true };
            if (n.Fields.Length > 0)
            {
                int maxFields = 6;
                int count = Math.Min(n.Fields.Length, maxFields);
                for (int i = 0; i < count; i++)
                {
                    var f = n.Fields[i];
                    string k = Truncate(f.Name + ":", fldFont, maxCardWidth * 0.44f);
                    string v = Truncate(f.FormatDisplay(), fldFont, maxCardWidth * 0.54f);
                    fieldRows.Add((k, v));
                    reqWidth = Math.Max(reqWidth, fldFont.MeasureText(k) + 8f + fldFont.MeasureText(v));
                }
                if (n.Fields.Length > maxFields)
                {
                    fieldsOverflow = $"+{n.Fields.Length - maxFields} dalších polí";
                    reqWidth = Math.Max(reqWidth, fldFont.MeasureText(fieldsOverflow));
                }
                bottomExtra += 8f + fieldRows.Count * NodeCardMetrics.FieldRowHeight
                    + (fieldsOverflow != null ? NodeCardMetrics.FieldRowHeight : 0f);
            }

            if (n.Attachments.Length > 0)
            {
                string attLine = n.Attachments.Length == 1
                    ? $"Příloha: {n.Attachments[0].Name} ({AttachmentRules.FormatSize(n.Attachments[0].Size)})"
                    : $"Přílohy ({n.Attachments.Length}): {n.Attachments[0].Name} (+{n.Attachments.Length - 1})";
                attLine = Truncate(attLine, fldFont, maxCardWidth);
                footerLines.Add(attLine);
                reqWidth = Math.Max(reqWidth, fldFont.MeasureText(attLine));
            }
            if (n.InternalLink != null)
            {
                string lbl = n.InternalLink.Label.Length > 0 ? n.InternalLink.Label : n.InternalLink.Kind.ToString();
                string ilLine = Truncate($"Odkaz: {lbl}", fldFont, maxCardWidth);
                footerLines.Add(ilLine);
                reqWidth = Math.Max(reqWidth, fldFont.MeasureText(ilLine));
            }
            if (footerLines.Count > 0)
                bottomExtra += 6f + footerLines.Count * NodeCardMetrics.FooterRowHeight;
        }

        return new NodeCardMetrics(
            mode, showPic, showGraphicIcon, badges, structured, subLines, subFontSize, subLineHeight,
            pills.ToArray(), tagRows, showStatusRow, statusText, n.Progress,
            fieldRows.ToArray(), fieldsOverflow, footerLines.ToArray(),
            reqWidth, topExtra, bottomExtra, lifeDates, shareText);
    }

    private static string Truncate(string text, SKFont font, float maxWidth)
    {
        if (font.MeasureText(text) <= maxWidth) return text;
        string ellipsis = "…";
        float ellW = font.MeasureText(ellipsis);
        var elements = StringInfo.GetTextElementEnumerator(text);
        var sb = new System.Text.StringBuilder();
        while (elements.MoveNext())
        {
            string next = elements.GetTextElement();
            if (font.MeasureText(sb.ToString() + next) + ellW > maxWidth) break;
            sb.Append(next);
        }
        return sb.Length > 0 ? sb.ToString().TrimEnd() + ellipsis : ellipsis;
    }

    private static string[] WrapEllipsis(string text, SKFont font, float maxWidth, int maxLines)
    {
        var lines = new List<string>();
        string line = "";
        var elements = StringInfo.GetTextElementEnumerator(text);
        while (elements.MoveNext())
        {
            string next = elements.GetTextElement();
            if (line.Length > 0 && font.MeasureText(line + next) > maxWidth)
            {
                if (lines.Count + 1 >= maxLines)
                {
                    lines.Add(Truncate(line + next + "…", font, maxWidth));
                    return lines.ToArray();
                }
                int cut = line.LastIndexOf(' ') + 1;
                if (cut == 0) cut = line.Length;
                lines.Add(line[..cut].TrimEnd());
                line = line[cut..];
            }
            line += next;
        }
        if (line.Length > 0 || lines.Count == 0) lines.Add(line.TrimEnd());
        return lines.ToArray();
    }
}
