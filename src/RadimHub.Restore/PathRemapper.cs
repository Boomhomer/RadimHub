namespace RadimHub.Restore;

public sealed record WindowsAbsolutePath
{
    public string Value { get; }

    public WindowsAbsolutePath(string value)
    {
        ArgumentException.ThrowIfNullOrEmpty(value);
        value = value.Replace('/', '\\');
        bool drive = value.Length >= 3 && char.IsAsciiLetter(value[0]) && value[1] == ':' && value[2] == '\\';
        bool unc = value.StartsWith(@"\\", StringComparison.Ordinal);
        if (!drive && !unc) throw new ArgumentException("Cesta musí mít absolutní kořen Windows.", nameof(value));

        string[] parts = value[(drive ? 3 : 2)..].TrimEnd('\\').Split('\\');
        if (drive && parts is [""]) parts = [];
        if ((!drive && (parts.Length < 2 ||
            new[] { "pipe", "mailslot", "IPC$" }.Contains(parts[1], StringComparer.OrdinalIgnoreCase))) ||
            parts.Any(part => !ValidSegment(part)))
            throw new ArgumentException("Absolutní cesta obsahuje nepovolený segment.", nameof(value));
        Value = drive ? char.ToUpperInvariant(value[0]) + @":\" + string.Join('\\', parts) : @"\\" + string.Join('\\', parts);
    }

    private static bool ValidSegment(string part)
    {
        if (part.Length == 0 || part[^1] is ' ' or '.' || part.Any(c => char.IsControl(c) || "<>:\"|?*".Contains(c)))
            return false;
        var stem = part.Split('.')[0].TrimEnd().ToUpperInvariant();
        return stem is not ("CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$") &&
            !(stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) || stem.StartsWith("LPT", StringComparison.Ordinal)) &&
                "0123456789¹²³".Contains(stem[3]));
    }

    public override string ToString() => Value;
}

public sealed record PathRule(WindowsAbsolutePath From, WindowsAbsolutePath To);

public sealed class PathRemapper
{
    private readonly PathRule[] _rules;
    public IReadOnlyList<PathRule> Rules { get; }

    public PathRemapper(IEnumerable<PathRule> rules)
    {
        _rules = rules.OrderByDescending(rule => rule.From.Value.Length).ToArray();
        if (_rules.Select(rule => rule.From.Value).Distinct(StringComparer.OrdinalIgnoreCase).Count() != _rules.Length)
            throw new ArgumentException("Přemapování obsahuje duplicitní zdrojový prefix.", nameof(rules));
        Rules = Array.AsReadOnly(_rules);
    }

    public WindowsAbsolutePath Remap(WindowsAbsolutePath path)
    {
        foreach (var rule in _rules)
        {
            string prefix = rule.From.Value;
            if (path.Value.Equals(prefix, StringComparison.OrdinalIgnoreCase)) return rule.To;
            if (!prefix.EndsWith('\\')) prefix += "\\";
            if (path.Value.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return new(rule.To.Value.TrimEnd('\\') + "\\" + path.Value[prefix.Length..]);
        }
        return path;
    }
}
