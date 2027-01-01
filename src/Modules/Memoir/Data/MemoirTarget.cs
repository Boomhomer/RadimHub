namespace RadimHub.Modules.Memoir.Data;

/// <summary>
/// The target of a link: an http or https address, a full path on a drive or in a network folder, or an internal Memoir
/// reference (schema 4: memoir://page/&lt;guid&gt; or memoir://note/&lt;guid&gt;). Nothing else can be stored, so opening a link
/// never starts another protocol, a device or a hidden stream of a file.
/// </summary>
internal static class MemoirTarget
{
    public const int MaxLength = 2000;
    public const string PagePrefix = "memoir://page/";
    public const string NotePrefix = "memoir://note/";

    public static string ForPage(Guid pageId) => PagePrefix + pageId.ToString("D");
    public static string ForNote(Guid noteId) => NotePrefix + noteId.ToString("D");

    public static bool IsInternal(string? target) => TryParseInternal(target, out _, out _);

    public static bool TryParseInternal(string? target, out bool isNote, out Guid id)
    {
        isNote = false;
        id = Guid.Empty;
        if (string.IsNullOrEmpty(target)) return false;
        ReadOnlySpan<char> rest;
        if (target.StartsWith(PagePrefix, StringComparison.Ordinal))
        {
            rest = target.AsSpan(PagePrefix.Length);
        }
        else if (target.StartsWith(NotePrefix, StringComparison.Ordinal))
        {
            isNote = true;
            rest = target.AsSpan(NotePrefix.Length);
        }
        else return false;
        return rest.Length == 36 && Guid.TryParseExact(rest, "D", out id) && id != Guid.Empty;
    }

    /// <summary>What the user wrote as a storable target, or null. An address may come without its scheme, a path in quotes.</summary>
    public static string? From(string? text)
    {
        text = text?.Trim().Trim('"').Trim();
        if (string.IsNullOrEmpty(text) || text.Length > MaxLength) return null;
        if (TryParseInternal(text, out bool isNote, out Guid id)) return isNote ? ForNote(id) : ForPage(id);
        if (Uri.TryCreate(text, UriKind.Absolute, out Uri? file) && file.IsFile && text.StartsWith("file:", StringComparison.OrdinalIgnoreCase)) text = file.LocalPath;
        text = text.Length > 2 && text[1] == ':' || text.StartsWith("//", StringComparison.Ordinal) ? text.Replace('/', '\\') : text;
        if (IsValid(text)) return text;
        string address = "https://" + text;
        return !text.Contains("//", StringComparison.Ordinal) && !text.Contains('\\') && !text.Contains('@') && !text.Any(char.IsWhiteSpace) && Web(address) is { } web && web.Host.Contains('.') && IsValid(address) ? address : null;
    }

    public static bool IsValid(string? target) => target is { Length: > 0 and <= MaxLength } && !target.Any(char.IsControl) && target.Trim() == target
        && (Web(target) is not null || IsPath(target) || IsInternal(target));

    /// <summary>The address of a link to the web, null for a path or internal link.</summary>
    public static Uri? Web(string target) => Uri.TryCreate(target, UriKind.Absolute, out Uri? uri) && uri.Scheme is "http" or "https" && uri.Host.Length > 0 ? uri : null;

    private static bool IsPath(string target)
    {
        bool drive = target.Length >= 3 && char.IsAsciiLetter(target[0]) && target[1] == ':' && target[2] == '\\';
        bool share = target.Length >= 5 && target.StartsWith(@"\\", StringComparison.Ordinal) && target[2] is not ('?' or '.' or '\\') && target.IndexOf('\\', 3) > 0;
        return (drive || share) && target.AsSpan(drive ? 2 : 0).IndexOfAny("<>:\"|?*/") < 0;
    }

    /// <summary>The name of a link without a heading of its own.</summary>
    public static string NameOf(string target) => IsInternal(target) ? "Interní odkaz"
        : Web(target) is { } web ? web.Host : target.TrimEnd('\\').Split('\\')[^1] is { Length: > 0 } name ? name : target;

    /// <summary>The target as it is shown: an address without its scheme.</summary>
    public static string Shown(string target) => IsInternal(target) ? "Interní odkaz Memoiru"
        : Web(target) is null ? target : target[(target.IndexOf("//", StringComparison.Ordinal) + 2)..].TrimEnd('/');
}
