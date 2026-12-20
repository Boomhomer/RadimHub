namespace RadimHub.Archivist;

/// <summary>
/// Textual gate for a path from an untrusted catalogue. It only decides whether the text may be joined with a media root;
/// the joined target is verified again on open handles by <see cref="MediaRoot"/>.
/// </summary>
public static class RelativePath
{
    public const int MaxLength = 1024, MaxSegment = 255;

    /// <summary>Null when accepted, otherwise a stable reason. The text itself is never changed or repaired.</summary>
    public static string? Refusal(string text, out string[] segments)
    {
        segments = [];
        if (text.Length == 0) return "empty";
        if (text.Length > MaxLength) return "tooLong";
        string path = text.Replace('\\', '/');
        if (path.StartsWith("//", StringComparison.Ordinal)) return path.Length > 3 && path[2] is '?' or '.' && path[3] == '/' ? "device" : "network";
        if (path[0] == '/') return "rooted";
        if (path.Length > 1 && path[1] == ':' && char.IsAsciiLetter(path[0])) return path.Length > 2 && path[2] == '/' ? "absolute" : "driveRelative";
        if (path.Any(char.IsControl)) return "controlCharacter";
        if (path.IndexOfAny([':', '*', '?', '"', '<', '>', '|']) >= 0) return "illegalCharacter";
        for (int i = 0; i < path.Length; i++)
            if (char.IsSurrogate(path[i]) && !(i + 1 < path.Length && char.IsSurrogatePair(path[i], path[++i]))) return "unpairedSurrogate";
        // "a//b" and "./a" name the same file as "a/b" and "a"; 1.7.0 produced them and resolved them the same way.
        var parts = path.Split('/').Where(p => p is not ("" or ".")).ToArray();
        if (parts.Length == 0) return "empty";
        if (parts.Contains("..")) return "parent";
        if (parts.Any(p => p.Length > MaxSegment)) return "tooLong";
        if (parts.Any(p => p[^1] is '.' or ' ')) return "trailingDotOrSpace";
        if (parts.Any(Reserved)) return "reservedName";
        segments = parts;
        return null;
    }

    internal static bool Reserved(string name)
    {
        string stem = name.Split('.', 2)[0].TrimEnd(' ').ToUpperInvariant();
        return stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" || (stem.Length == 4 && stem[..3] is "COM" or "LPT" && "0123456789¹²³".Contains(stem[3]));
    }
}
