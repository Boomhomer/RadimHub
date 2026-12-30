namespace RadimHub.PdfProcessing;

/// <summary>Selected pages, written as "1-3, 7" or "5-" (to the end). Page numbers start at 1.</summary>
public sealed class PageRange
{
    private readonly (int From, int To)[] _parts;
    private readonly string _text;

    private PageRange((int, int)[] parts)
    {
        _parts = parts;
        _text = string.Join(", ", _parts.Select(p => p.From == p.To ? $"{p.From}" : p.To == int.MaxValue ? $"{p.From}-" : $"{p.From}-{p.To}"));
    }

    public static bool TryParse(string? text, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out PageRange? range)
    {
        range = null;
        if (string.IsNullOrWhiteSpace(text) || text.Length > 200) return false;
        var parts = new List<(int, int)>();
        foreach (string part in text.Replace('–', '-').Split([',', ';']))
        {
            string[] ends = part.Split('-');
            if (ends.Length > 2 || !Number(ends[0], out int from)) return false;
            int to = from;
            if (ends.Length == 2 && ends[1].Trim().Length == 0) to = int.MaxValue;
            else if (ends.Length == 2 && !Number(ends[1], out to)) return false;
            if (to < from) return false;
            parts.Add((from, to));
        }
        range = new([.. parts]);
        return true;
        static bool Number(string text, out int value) =>
            int.TryParse(text.Trim(), System.Globalization.NumberStyles.None, null, out value) && value is >= 1 and <= PdfLimits.MaxPages;
    }

    /// <summary>The selected pages that exist, in ascending order without repeats.</summary>
    public int[] Select(int pageCount) => [.. Enumerable.Range(1, pageCount).Where(page => _parts.Any(p => page >= p.From && page <= p.To))];

    /// <summary>The normalized text; it can be parsed again.</summary>
    public override string ToString() => _text;
}
