using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RadimHub.Archivist;

/// <summary>A typed view over one raw record. Reading never fills in a default and writing changes only the named field.</summary>
public sealed class CatalogItem(JsonObject raw)
{
    public JsonObject Raw { get; } = raw;
    public string Id => StrictJson.Text(Raw["id"])!;
    public string Title => Text("title");
    public string DocumentType => Text("documentType");
    public bool IsKnownType => LegacyContract.Types.Contains(DocumentType);
    /// <summary>HER-14-01/02: true for both legacy 1.7.0 types and Heritage 1.4.0 native multi-page types.</summary>
    public bool IsKnownNativeType => RecordSchema.Types.Contains(DocumentType);
    public bool IsWishlist => StrictJson.Kind(Raw["wishlist"]) == JsonValueKind.True;
    public JsonObject? Details => Raw["documentDetails"] as JsonObject;
    public IEnumerable<string> Tags => TagsOf(Raw["tags"]);
    /// <summary>The tags as stored, anything that is no text left out. The oldest records have one text with commas.</summary>
    internal static IEnumerable<string> TagsOf(JsonNode? tags) => tags is JsonArray list ? list.Select(StrictJson.Text).OfType<string>()
        : (StrictJson.Text(tags) ?? "").Split(',').Select(LegacyContract.Trim).Where(t => t.Length > 0);
    public IEnumerable<JsonObject> Components => (Raw["components"] as JsonArray ?? []).OfType<JsonObject>();
    public static IEnumerable<JsonObject> Pages(JsonObject component) => (component["pages"] as JsonArray ?? []).OfType<JsonObject>();
    public (double Latitude, double Longitude)? Position =>
        Raw["location"] is JsonObject place && Number(place["latitude"]) is { } latitude && Number(place["longitude"]) is { } longitude ? (latitude, longitude) : null;
    public double? ViewHeading => Number(Raw["viewHeading"]);
    public double? ViewFov => Number(Raw["viewFov"]);
    public double? ViewRange => Number(Raw["viewRange"]);

    /// <summary>A number in a text field, such as a year, is shown as written; the stored value stays a number.</summary>
    public string Text(string field) => StrictJson.Kind(Raw[field]) switch
    {
        JsonValueKind.String => StrictJson.Text(Raw[field])!,
        JsonValueKind.Number => Raw[field]!.ToJsonString(),
        _ => ""
    };

    public void Set(string field, JsonNode? value)
    {
        if (field == "id") throw new ArgumentException("The identity of a record does not change.", nameof(field));
        Raw[field] = value;
    }

    internal static double? Number(JsonNode? node) => StrictJson.Kind(node) == JsonValueKind.Number &&
        double.TryParse(node!.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && double.IsFinite(value) ? value : null;
}
