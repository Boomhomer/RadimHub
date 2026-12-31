using System.Text.Json;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;

namespace RadimHub.Harvester;

/// <summary>Parses a page without running scripts or loading anything else.</summary>
internal static class Html
{
    internal static IHtmlDocument Parse(string html) => new HtmlParser().ParseDocument(html);

    internal static IEnumerable<JsonElement> Scripts(IHtmlDocument page, string selector)
    {
        foreach (var script in page.QuerySelectorAll(selector))
        {
            JsonElement root;
            try { using var data = JsonDocument.Parse(script.TextContent); root = data.RootElement.Clone(); }
            catch (JsonException) { continue; }
            yield return root;
        }
    }

    /// <summary>Images of the first Product in JSON-LD that has any accepted image.</summary>
    internal static IReadOnlyList<string> ProductImages(Uri page, string html, Func<Uri, string?> accept) => ProductImages(page, Parse(html), accept);

    internal static IReadOnlyList<string> ProductImages(Uri page, IHtmlDocument document, Func<Uri, string?> accept)
    {
        foreach (var root in Scripts(document, "script[type='application/ld+json' i]"))
            foreach (var product in Products(root))
            {
                var images = new List<string>();
                if (product.Get("image") is { } value)
                    foreach (var item in value.ValueKind == JsonValueKind.Array ? value.EnumerateArray().ToArray() : [value])
                    {
                        string? raw = item.Text() ?? item.Get("contentUrl")?.Text() ?? item.Get("url")?.Text();
                        if (Addresses.Resolve(page, raw) is { } uri && accept(uri) is { } address) images.AddNew(address);
                    }
                if (images.Count > 0) return images;
            }
        return [];
    }

    private static IEnumerable<JsonElement> Products(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in value.EnumerateArray()) foreach (var product in Products(item)) yield return product;
        }
        else if (value.ValueKind == JsonValueKind.Object)
        {
            if (value.Get("@type") is { } type && (type.Text() == "Product" ||
                type.ValueKind == JsonValueKind.Array && type.EnumerateArray().Any(item => item.Text() == "Product"))) yield return value;
            if (value.Get("@graph") is { } graph) foreach (var product in Products(graph)) yield return product;
        }
    }

    internal static JsonElement? Get(this JsonElement value, string name) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(name, out var found) ? found : null;
    internal static string? Text(this JsonElement value) => value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    internal static IEnumerable<JsonElement> Items(this JsonElement? value) =>
        value is { ValueKind: JsonValueKind.Array } list ? list.EnumerateArray() : [];
}
