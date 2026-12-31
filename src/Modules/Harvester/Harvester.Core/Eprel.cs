using System.Text.RegularExpressions;

namespace RadimHub.Harvester;

/// <summary>Public EPREL addresses of the energy label and the Czech information sheet.</summary>
public static class Eprel
{
    /// <summary>Product number without spaces and ".0" added by Excel, an empty text for an empty cell, null for a wrong value.</summary>
    public static string? Number(string? value)
    {
        string text = value?.Trim() ?? "";
        if (text.Length == 0) return "";
        var match = Regex.Match(text, @"^0*([1-9][0-9]{0,17})(?:[.,]0+)?$");
        return match.Success ? match.Groups[1].Value : null;
    }

    public static string LabelAddress(string number) => $"https://eprel.ec.europa.eu/api/product/{number}/labels?format=PNG";
    public static string SheetAddress(string number) => $"https://eprel.ec.europa.eu/api/product/{number}/fiches?language=CS";
    public static bool IsPdf(ReadOnlySpan<byte> content) => content.StartsWith("%PDF-"u8);
}
