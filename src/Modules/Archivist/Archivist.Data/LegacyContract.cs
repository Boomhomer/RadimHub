using System.Text.Json;
using System.Text.Json.Nodes;

namespace RadimHub.Archivist;

/// <summary>What PostcardCollector 1.7.0 (fd444d55) writes. Used to describe a source, never to change it.</summary>
internal static class LegacyContract
{
    internal const string Application = "PostcardCollector";
    internal static readonly string[] Types = ["postcard", "correspondenceCard", "photograph", "invoice", "letter"];
    internal static readonly string[] Components = ["mainDocument", "envelope", "postalReceipt", "attachment", "insert", "detailScan"];

    // Kinds: s text, b logical, n number, o object, a list; "?" also null.
    internal static readonly Dictionary<string, string> Record = Table(
        "id:s title:s city:s germanName:s country:s year:s category:s documentType:s documentDetails:o components:a tags:a label:o? " +
        "imageFront:s imageFrontKey:s imageFrontFileName:s imageFrontOriginalName:s? imageFrontRelativePath:s imageFrontThumbKey:s " +
        "imageBack:s imageBackKey:s imageBackFileName:s imageBackOriginalName:s? imageBackRelativePath:s imageBackThumbKey:s " +
        "needsFileLink:b wishlist:b wishlistNote:s wishlistSourceUrl:s location:o viewHeading:n? viewFov:n? viewRange:n? hasStamp:b isFilled:b " +
        "isPostmarked:b notes:s isPosted:b? sentDate:s? createdAt:s updatedAt:s hasFrontImage:b hasBackImage:b");
    internal static readonly Dictionary<string, string> Location = Table("label:s? countryCode:s? region:s? city:s? latitude:n? longitude:n? accuracy:n?");
    internal static readonly Dictionary<string, string> Component = Table("id:s componentType:s label:s order:n pages:a");
    internal static readonly Dictionary<string, string> Page = Table("id:s pageLabel:s pageOrder:n imageSlot:s image:s imageKey:s imageThumbKey:s fileName:s");
    internal static readonly Dictionary<string, string> Collection = Table("id:s code:s name:s description:s createdAt:n updatedAt:n coverPostcardId:s? postcardIds:a");
    internal static readonly Dictionary<string, string> Place = Table("id:s cz:s de:s aliases:a");
    internal static readonly Dictionary<string, string> Root = Table("postcards:a collections:a? tagStyles:o? meta:o? projectSettings:o? printSettings:o? placeDictionary:o?");

    internal static bool Matches(string kinds, JsonNode? value) => StrictJson.Kind(value) switch
    {
        JsonValueKind.Null => kinds.EndsWith('?'),
        JsonValueKind.String => kinds[0] == 's',
        JsonValueKind.Number => kinds[0] == 'n',
        JsonValueKind.Object => kinds[0] == 'o',
        JsonValueKind.Array => kinds[0] == 'a',
        _ => kinds[0] == 'b'
    };

    private static Dictionary<string, string> Table(string text) =>
        text.Split(' ').Select(f => f.Split(':')).ToDictionary(f => f[0], f => f[1], StringComparer.Ordinal);

    /// <summary>String.prototype.trim: unlike .NET it removes U+FEFF and keeps U+0085.</summary>
    internal static string Trim(string text)
    {
        int start = 0, end = text.Length;
        while (start < end && IsSpace(text[start])) start++;
        while (end > start && IsSpace(text[end - 1])) end--;
        return text[start..end];
    }

    internal static bool IsSpace(char c) => c == '\uFEFF' || (c != '\u0085' && char.IsWhiteSpace(c));
}
