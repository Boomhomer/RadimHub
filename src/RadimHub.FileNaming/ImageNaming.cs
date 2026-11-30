using System.Globalization;
using System.Text;

namespace RadimHub.FileNaming;

public enum ImageRole { Unspecified, Main, Gallery }
public enum ImageDirectoryLayout { Flat, Product, Supplier, SupplierProduct }

public sealed record ImageIdentifiers(string? ProductId = null, string? Ean = null, string? Pn = null,
    string? Sku = null, string? InternalId = null, IReadOnlyDictionary<string, string>? Custom = null);

public sealed record GalleryNumbering(string Separator = "_", int Start = 1, int Width = 0,
    bool NumberMain = false, bool NumberGallery = true);

public sealed record ImageNamingOptions(string Template = "{EAN}", string? Fallback = null,
    GalleryNumbering? Numbering = null, ImageDirectoryLayout Layout = ImageDirectoryLayout.Flat,
    string? ProductDirectoryTemplate = null);

public sealed record PlannedImageName(string OriginalStem, string Stem, IReadOnlyList<string> Directories)
{
    public string RelativePath(string extension)
    {
        if (extension.Length is < 2 or > 6 || extension[0] != '.' || !extension.Skip(1).All(char.IsAsciiLetterOrDigit))
            throw new ArgumentException("Extension", nameof(extension));
        return Path.Combine([.. Directories, Stem + extension.ToLowerInvariant()]);
    }
}

public sealed class ImageNamePlanner
{
    private readonly Part[] _template;
    private readonly Part[] _directory;
    private readonly string? _fallback;
    private readonly GalleryNumbering _numbering;
    private readonly ImageDirectoryLayout _layout;
    private sealed record Part(string? Literal, string? Token);

    public ImageNamePlanner(ImageNamingOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        _template = Parse(options.Template);
        _directory = options.ProductDirectoryTemplate is { } template ? Parse(template) : _template;
        _fallback = options.Fallback;
        if (_fallback != null) ValidateToken(_fallback);
        _numbering = options.Numbering ?? new();
        _layout = options.Layout;
        if (!Enum.IsDefined(_layout) || _numbering.Width is < 0 or > 8 || _numbering.Start is < 0 or > 100_000 ||
            _numbering.Separator.Length > 8 || _numbering.Separator.Any(c => c is not ('_' or '-' or ' ' or '.')))
            throw new ArgumentException("InvalidNamingOptions", nameof(options));
    }

    public PlannedImageName Plan(ImageIdentifiers identifiers, string? supplier, ImageRole role, int ordinal, bool hasMain)
    {
        ArgumentNullException.ThrowIfNull(identifiers);
        if (!Enum.IsDefined(role) || ordinal is < 1 or > 100_000) throw new ArgumentException("InvalidImageOrder");
        string original = Expand(_template, identifiers);
        string suffix = "";
        if (role == ImageRole.Main ? _numbering.NumberMain : _numbering.NumberGallery)
        {
            int number = _numbering.Start + (role == ImageRole.Main ? 0 : ordinal - 1 + (_numbering.NumberMain && hasMain ? 1 : 0));
            suffix = _numbering.Separator + number.ToString("D" + _numbering.Width, CultureInfo.InvariantCulture);
        }
        var directories = new List<string>(2);
        if (_layout is ImageDirectoryLayout.Supplier or ImageDirectoryLayout.SupplierProduct)
            directories.Add(Component(supplier ?? throw new ArgumentException("MissingSupplier")));
        if (_layout is ImageDirectoryLayout.Product or ImageDirectoryLayout.SupplierProduct)
            directories.Add(Component(Expand(_directory, identifiers)));
        return new(original, Component(original, 120 - suffix.Length) + suffix, directories.AsReadOnly());
    }

    private string Expand(Part[] parts, ImageIdentifiers ids)
    {
        var result = new StringBuilder();
        foreach (var part in parts)
        {
            if (part.Literal != null) { result.Append(part.Literal); continue; }
            string? value = Resolve(part.Token!, ids);
            if (string.IsNullOrWhiteSpace(value))
            {
                string? alternate = _fallback == null ? null : Resolve(_fallback, ids);
                if (string.IsNullOrWhiteSpace(alternate)) throw new ArgumentException("MissingIdentifier:" + part.Token);
                CheckValue(alternate);
                return alternate;
            }
            CheckValue(value);
            result.Append(value);
        }
        return result.ToString();
    }

    private static void CheckValue(string value)
    {
        if (value.Length > 512) throw new ArgumentException("IdentifierBudget");
    }

    private static string? Resolve(string name, ImageIdentifiers ids) => name switch
    {
        "EAN" or "GTIN" => ids.Ean,
        "PN" or "MPN" => ids.Pn,
        "SKU" => ids.Sku,
        "InternalId" => ids.InternalId,
        "ProductId" => ids.ProductId,
        _ => ids.Custom?.GetValueOrDefault(name[7..])
    };

    private static Part[] Parse(string template)
    {
        if (template.Length is < 1 or > 256) throw new ArgumentException("TemplateBudget");
        var parts = new List<Part>();
        int offset = 0;
        while (offset < template.Length)
        {
            if (template[offset] == '{')
            {
                int end = template.IndexOf('}', offset + 1);
                if (end < 0) throw new ArgumentException("InvalidTemplate");
                string token = template[(offset + 1)..end];
                ValidateToken(token);
                parts.Add(new(null, token));
                offset = end + 1;
            }
            else
            {
                int start = offset;
                while (offset < template.Length && template[offset] != '{')
                {
                    if (template[offset] == '}' || Invalid(template[offset])) throw new ArgumentException("InvalidTemplateLiteral");
                    offset++;
                }
                parts.Add(new(template[start..offset], null));
            }
        }
        if (parts.Count > 24 || parts.All(p => p.Token == null)) throw new ArgumentException("TemplateNeedsIdentifier");
        return parts.ToArray();
    }

    private static void ValidateToken(string token)
    {
        if (token is "EAN" or "GTIN" or "PN" or "MPN" or "SKU" or "InternalId" or "ProductId") return;
        if (token.Length is < 8 or > 71 || !token.StartsWith("Custom:", StringComparison.Ordinal) ||
            !token.AsSpan(7).ToArray().All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-'))
            throw new ArgumentException("InvalidNamingToken");
    }

    private static bool Invalid(char c) => char.IsControl(c) || char.GetUnicodeCategory(c) == UnicodeCategory.Format ||
        c is '<' or '>' or ':' or '"' or '/' or '\\' or '|' or '?' or '*';

    internal static string Component(string raw, int limit = 120)
    {
        if (raw.Length > 8192) throw new ArgumentException("NameBudget");
        string cleaned = new string(raw.Normalize(NormalizationForm.FormC).Select(c => Invalid(c) ? '_' : c).ToArray()).Trim(' ', '.');
        if (cleaned.Length == 0) throw new ArgumentException("EmptyName");
        string stem = cleaned.Split('.', 2)[0].TrimEnd(' ').ToUpperInvariant();
        if (stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$" ||
            stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) || stem.StartsWith("LPT", StringComparison.Ordinal)) &&
            stem[3] is >= '1' and <= '9' or '¹' or '²' or '³') cleaned = "_" + cleaned;
        if (cleaned.Length > limit) cleaned = cleaned[..(char.IsHighSurrogate(cleaned[limit - 1]) ? limit - 1 : limit)].TrimEnd(' ', '.');
        return cleaned;
    }
}
