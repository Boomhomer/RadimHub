using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RadimHub.Archivist;

/// <summary>How the tags of a record are stored: a list (or nothing), one old text with commas, or something that nobody knows.</summary>
public enum TagsShape { List, OldText, Unusual }

public enum FieldKind { Text, LongText, Date, Number, Flag, TriState, Choice }

/// <param name="Path">A field of the record, or one level deeper such as documentDetails.sender.</param>
/// <param name="Group">basic, document, post, place or wishlist.</param>
public sealed record FieldSpec(string Path, FieldKind Kind, string Group, params string[] Choices);

/// <summary>The fields that 1.7.0 edits (document-type-schema.js, modal.js). A field of another type stays in the record unseen.</summary>
public static class RecordSchema
{
    public const string Details = "documentDetails.", Place = "location.";

    public static readonly IReadOnlyList<FieldSpec> Basic =
    [
        new("title", FieldKind.Text, "basic"), new("city", FieldKind.Text, "basic"), new("germanName", FieldKind.Text, "basic"), new("country", FieldKind.Text, "basic"),
        new("year", FieldKind.Text, "basic"), new("category", FieldKind.Choice, "basic", ["", .. CatalogSearch.Periods]), new("notes", FieldKind.LongText, "basic")
    ];
    private static readonly FieldSpec Sender = Detail("sender"), Recipient = Detail("recipient"), From = Detail("sentFrom"), Sent = Detail("sentDate", FieldKind.Date), Message = Detail("messageText", FieldKind.LongText), Back = Detail("backNote", FieldKind.LongText);
    private static readonly FieldSpec Author = Detail("author"), Publisher = Detail("publisher"), PubPlace = Detail("publicationPlace"),
        Language = Detail("language"), Edition = Detail("edition"), PrintRun = Detail("printRun"),
        ClosedDim = Detail("closedDimensions"), UnfoldedDim = Detail("unfoldedDimensions"),
        ExpectedPages = Detail("expectedPageCount", FieldKind.Number), ExpectedPanels = Detail("expectedPanelCount", FieldKind.Number),
        Binding = Detail("bindingOrFormat"), Folding = Detail("foldingStyle", FieldKind.Choice, "unknown", "accordion", "other"),
        BackOrder = Detail("accordionBackOrder", FieldKind.Choice, "reverse", "forward", "custom"),
        SpecimenCond = Detail("specimenCondition", FieldKind.Choice, "unknown", "intact", "damaged");

    private static readonly Dictionary<string, FieldSpec[]> Document = new(StringComparer.Ordinal)
    {
        ["postcard"] = [SpecimenCond],
        ["correspondenceCard"] = [Sender, Recipient, From, Sent, Message, SpecimenCond],
        ["letter"] = [Sender, Recipient, From, Sent, Message, Detail("pageCount", FieldKind.Number), Detail("envelopeIncluded", FieldKind.Flag), Back, SpecimenCond],
        ["photograph"] = [Detail("photographerOrStudio"), Detail("photoPlace"), Detail("technique"), Detail("originality", FieldKind.Choice, "unknown", "original", "reproduction"),
            Detail("sceneDescription", FieldKind.LongText), Detail("depictedPeople", FieldKind.LongText), Back, SpecimenCond],
        ["invoice"] = [Detail("issuerCompany"), Recipient, Detail("invoiceNumber"), Detail("issueDate", FieldKind.Date), Detail("dueDate", FieldKind.Date), Detail("currency"), Detail("amountText"), Detail("subject"),
            Detail("paymentStatus", FieldKind.Choice, "unknown", "paid", "unpaid"), Detail("companyStamp", FieldKind.Flag), Detail("companySignature", FieldKind.Flag), SpecimenCond],
        ["booklet"] = [Author, Publisher, PubPlace, Language, Edition, PrintRun, ClosedDim, ExpectedPages, Binding, SpecimenCond],
        ["accordionFold"] = [Author, Publisher, PubPlace, Language, Edition, PrintRun, ClosedDim, UnfoldedDim, ExpectedPanels, Folding, BackOrder, SpecimenCond],
        ["book"] = [Author, Publisher, PubPlace, Language, Edition, PrintRun, ClosedDim, ExpectedPages, Binding, SpecimenCond],
        ["multipageDocument"] = [Author, Publisher, PubPlace, Language, Edition, PrintRun, ClosedDim, ExpectedPages, SpecimenCond]
    };
    private static readonly FieldSpec[] Post =
        [new("isPosted", FieldKind.TriState, "post"), new("sentDate", FieldKind.Date, "post"), new("hasStamp", FieldKind.Flag, "post"), new("isPostmarked", FieldKind.Flag, "post"), new("isFilled", FieldKind.Flag, "post")];
    /// <summary>The Wishlist of 1.7.0. The note and the source stay when the record is marked as acquired.</summary>
    private static readonly FieldSpec[] Wishlist = [new("wishlist", FieldKind.Flag, "wishlist"), new("wishlistNote", FieldKind.LongText, "wishlist"), new("wishlistSourceUrl", FieldKind.Text, "wishlist")];
    /// <summary>The place in the town, such as a building or a square: its name (HER 1.6.0 also the German one) and a text about it. 1.7.0 knows only the label.</summary>
    private static readonly FieldSpec[] Location =
        [new(Place + "label", FieldKind.Text, "place"), new(Place + "germanLabel", FieldKind.Text, "place"), new(Place + "description", FieldKind.LongText, "place")];

    /// <summary>HER-14-01/02: native Heritage 1.4.0 document types (extends LegacyContract.Types additively).</summary>
    public static readonly IReadOnlyList<string> NativeTypes =
        ["postcard", "photograph", "correspondenceCard", "letter", "invoice", "booklet", "accordionFold", "book", "multipageDocument"];

    public static IReadOnlyList<string> Types => NativeTypes;

    /// <summary>1.7.0: the kinds of a multi-page document; their pages are always edited as pages, never as a front and a back.</summary>
    public static readonly IReadOnlyList<string> MultiPageKinds = ["booklet", "accordionFold", "book", "multipageDocument"];

    /// <summary>True for document types that support ordered multi-page/panel structure.</summary>
    public static bool IsMultiPageType(string type) => type is "letter" or "invoice" or "booklet" or "accordionFold" or "book" or "multipageDocument";

    /// <summary>The fields of one type. An unknown type has the common ones only, nothing is guessed about it.</summary>
    public static IReadOnlyList<FieldSpec> For(string type) =>
        [.. Basic, .. Document.GetValueOrDefault(type, []), .. type is "postcard" or "correspondenceCard" or "letter" ? Post : [], .. type is "postcard" or "photograph" ? Location : [], .. Wishlist];

    /// <summary>Every field of every type, each once.</summary>
    public static IReadOnlyList<FieldSpec> All => [.. Types.SelectMany(For).DistinctBy(f => f.Path)];

    /// <summary>The parts that can be added to a type.</summary>
    public static IReadOnlyList<string> ExtraComponents(string type) => type switch
    {
        "postcard" or "photograph" => ["envelope", "insert", "detailScan"],
        "correspondenceCard" => ["envelope", "postalReceipt", "attachment"],
        "letter" => ["envelope", "postalReceipt", "attachment", "insert"],
        "invoice" => ["attachment", "envelope", "postalReceipt"],
        "booklet" => ["cover", "insert", "attachment", "detailScan"],
        "accordionFold" => ["cover", "overviewScan", "attachment", "detailScan"],
        "book" => ["cover", "endpapers", "insert", "attachment", "detailScan"],
        "multipageDocument" => ["envelope", "cover", "attachment", "insert", "detailScan"],
        _ => []
    };

    /// <summary>The main document has numbered pages, so one more can be added.</summary>
    public static bool HasNumberedPages(string type) => type is "letter" or "invoice" or "booklet" or "book" or "multipageDocument";

    public static string ComponentName(string component) => component switch
    {
        "mainDocument" => "Hlavní dokument", "envelope" => "Obálka", "postalReceipt" => "Podací lístek", "attachment" => "Příloha",
        "insert" => "Vložený dokument", "detailScan" => "Doplňkový scan",
        "cover" => "Obálka / přebal", "overviewScan" => "Celkový scan", "endpapers" => "Předsádky",
        _ => component
    };

    internal static JsonObject ExtraComponent(string component, string id, string label, int order) => new()
    {
        ["id"] = id, ["componentType"] = component, ["label"] = label, ["order"] = order,
        ["pages"] = component switch
        {
            "envelope" => new JsonArray(ExtraPage("front", "Přední strana obálky", 0), ExtraPage("back", "Zadní strana obálky", 1)),
            "cover" => new JsonArray(ExtraPage("cover-front", "Přední obálka", 0, role: "cover", side: "front"), ExtraPage("cover-back", "Zadní obálka", 1, role: "cover", side: "back")),
            "overviewScan" => new JsonArray(ExtraPage("overview-a", "Celkový scan – strana A", 0, role: "overview", side: "A"), ExtraPage("overview-b", "Celkový scan – strana B", 1, role: "overview", side: "B")),
            "endpapers" => new JsonArray(ExtraPage("endpaper-front", "Přední předsádka", 0, role: "page"), ExtraPage("endpaper-back", "Zadní předsádka", 1, role: "page")),
            "detailScan" => new JsonArray(ExtraPage("detail", "Detail scan", 0, role: "detail")),
            _ => new JsonArray(ExtraPage("page-1", "Strana 1", 0))
        }
    };

    internal static JsonObject ExtraPage(string id, string label, int order, string slot = "", string? role = null, string? side = null, string? panelId = null)
    {
        var page = new JsonObject { ["id"] = id, ["pageLabel"] = label, ["pageOrder"] = order, ["imageSlot"] = slot };
        if (!string.IsNullOrEmpty(role)) page["pageRole"] = role;
        if (!string.IsNullOrEmpty(side)) page["side"] = side;
        if (!string.IsNullOrEmpty(panelId)) page["panelId"] = panelId;
        return page;
    }

    private static FieldSpec Detail(string name, FieldKind kind = FieldKind.Text, params string[] choices) => new(Details + name, kind, "document", choices);

    /// <summary>Default components for a new record of any supported type (1.7.0 legacy + 1.4.0 multi-page).</summary>
    internal static JsonArray DefaultComponents(string type)
    {
        if (type == "booklet")
        {
            return [new JsonObject
            {
                ["id"] = "main-document", ["componentType"] = "mainDocument", ["label"] = "Brožura", ["order"] = 0,
                ["pages"] = new JsonArray(
                    ExtraPage("cover-front", "Přední obálka", 0, role: "cover", side: "front"),
                    ExtraPage("page-1", "Strana 1", 1, role: "page"),
                    ExtraPage("page-2", "Strana 2", 2, role: "page"),
                    ExtraPage("cover-back", "Zadní obálka", 3, role: "cover", side: "back"))
            }];
        }
        if (type == "accordionFold")
        {
            return [new JsonObject
            {
                ["id"] = "main-document", ["componentType"] = "mainDocument", ["label"] = "Leporelo", ["order"] = 0,
                ["pages"] = new JsonArray(
                    ExtraPage("panel-1-a", "Panel 1 – A", 0, role: "panel", side: "A", panelId: "panel-1"),
                    ExtraPage("panel-1-b", "Panel 1 – B", 1, role: "panel", side: "B", panelId: "panel-1"),
                    ExtraPage("panel-2-a", "Panel 2 – A", 2, role: "panel", side: "A", panelId: "panel-2"),
                    ExtraPage("panel-2-b", "Panel 2 – B", 3, role: "panel", side: "B", panelId: "panel-2"))
            }];
        }
        if (type == "book")
        {
            return [new JsonObject
            {
                ["id"] = "main-document", ["componentType"] = "mainDocument", ["label"] = "Kniha", ["order"] = 0,
                ["pages"] = new JsonArray(
                    ExtraPage("cover-front", "Přední desky", 0, role: "board", side: "front"),
                    ExtraPage("page-1", "Strana 1", 1, role: "page"),
                    ExtraPage("cover-back", "Zadní desky", 2, role: "board", side: "back"))
            }];
        }
        if (type == "multipageDocument")
        {
            return [new JsonObject
            {
                ["id"] = "main-document", ["componentType"] = "mainDocument", ["label"] = "Vícestránkový dokument", ["order"] = 0,
                ["pages"] = new JsonArray(
                    ExtraPage("page-1", "Strana 1", 0, role: "page"),
                    ExtraPage("page-2", "Strana 2", 1, role: "page"))
            }];
        }
        var (label, first, second, numbered) = type switch
        {
            "correspondenceCard" => ("Korespondenční lístek", "Přední strana", "Zadní strana", false),
            "letter" => ("Dopis", "Strana 1", "Strana 2", true),
            "photograph" => ("Fotografie", "Líc", "Rub", false),
            "invoice" => ("Faktura", "Strana 1", "Strana 2", true),
            _ => ("Pohlednice", "Obrazová strana", "Adresní strana", false)
        };
        return [new JsonObject { ["id"] = "main-document", ["componentType"] = "mainDocument", ["label"] = label, ["order"] = 0, ["pages"] = new JsonArray(Page(0, first), Page(1, second)) }];

        JsonObject Page(int index, string text) => new()
        {
            ["id"] = numbered ? $"page-{index + 1}" : index == 0 ? "image-front" : "image-back", ["pageLabel"] = text, ["pageOrder"] = index,
            ["imageSlot"] = index == 0 ? "imageFront" : "imageBack", ["image"] = "", ["imageKey"] = "", ["imageThumbKey"] = "", ["fileName"] = ""
        };
    }
}

/// <param name="Path">The edited field, see <see cref="FieldSpec.Path"/>.</param>
public sealed record DraftProblem(string Path, string Message);

/// <summary>
/// The work in progress on one record. It remembers only what the user changed, the record itself is never touched. A value
/// put back to what it was is no change, so an absent field, null, an empty text and a number stay what they are. What is
/// hidden, unknown or unusual is simply not in the draft and therefore survives the save.
/// </summary>
public sealed class RecordDraft
{
    private const int MaxText = 100_000;
    private readonly JsonObject _original;
    private readonly Dictionary<string, JsonNode?> _changes = new(StringComparer.Ordinal);

    private RecordDraft(string? id, JsonObject original) => (Id, _original) = (id, original);

    public static RecordDraft Edit(CatalogItem item) => new(item.Id, item.Raw.DeepClone().AsObject());

    /// <summary>For a batch: the draft reads the record without a copy of its own, so the record must not change meanwhile.</summary>
    internal static RecordDraft Over(CatalogItem item) => new(item.Id, item.Raw);

    /// <summary>A new record with the fields and defaults of 1.7.0. It gets its ID and times only when it is added.</summary>
    public static RecordDraft New()
    {
        var record = new JsonObject { ["id"] = "", ["title"] = "", ["city"] = "", ["germanName"] = "", ["country"] = "", ["year"] = "", ["category"] = "", ["documentType"] = "postcard", ["documentDetails"] = new JsonObject(), ["components"] = new JsonArray(), ["tags"] = new JsonArray() };
        foreach (string side in (string[])["imageFront", "imageBack"])
            foreach (string part in (string[])["", "Key", "FileName", "OriginalName", "RelativePath", "ThumbKey"]) record[side + part] = part == "OriginalName" ? null : "";
        record["needsFileLink"] = false; record["wishlist"] = false; record["wishlistNote"] = ""; record["wishlistSourceUrl"] = "";
        record["location"] = new JsonObject { ["label"] = null, ["countryCode"] = null, ["region"] = null, ["city"] = null, ["latitude"] = null, ["longitude"] = null, ["accuracy"] = null };
        foreach (string field in (string[])["viewHeading", "viewFov", "viewRange"]) record[field] = null;
        foreach (string field in (string[])["hasStamp", "isFilled", "isPostmarked"]) record[field] = false;
        record["notes"] = ""; record["isPosted"] = null; record["sentDate"] = null; record["createdAt"] = ""; record["updatedAt"] = "";
        return new(null, record);
    }

    /// <summary>Null for a record that does not exist yet.</summary>
    public string? Id { get; }
    public bool IsNew => Id == null;
    public bool IsDirty => _changes.Count > 0;
    /// <summary>Grows with every change of the content, so the same number means the same content.</summary>
    public int Revision { get; private set; }
    public IReadOnlyCollection<string> Changed => _changes.Keys;
    /// <summary>The type as stored or chosen, also an unknown one.</summary>
    public string Type => StrictJson.Kind(Value("documentType")) == JsonValueKind.Null ? "" : Text("documentType");

    public JsonNode? Value(string path) => _changes.TryGetValue(path, out var changed) ? changed : Find(_original, path, out var value) ? value : null;

    /// <summary>The value as the form shows it.</summary>
    public string Text(string path) => Value(path) is { } value ? StrictJson.Text(value) ?? value.ToJsonString() : "";

    /// <summary>False when something else than a text, number or logical value is stored there; such a value is shown and kept.</summary>
    public bool CanEdit(string path)
    {
        if (path.Split('.') is [var parent, _] && StrictJson.Kind(_original[parent]) is not (JsonValueKind.Null or JsonValueKind.Object)) return false;
        return StrictJson.Kind(Find(_original, path, out var value) ? value : null) is not (JsonValueKind.Object or JsonValueKind.Array);
    }

    /// <summary>Sets the text of a field. An emptied field becomes an empty text, or null where the contract of 1.7.0 says so.</summary>
    public void SetText(string path, string text)
    {
        string before = Find(_original, path, out var original) && original != null ? StrictJson.Text(original) ?? original.ToJsonString() : "";
        // The form shows every line break as the system one; a text that differs in nothing else is not a change.
        text = text.Replace("\r\n", "\n", StringComparison.Ordinal);
        if (text == before.Replace("\r\n", "\n", StringComparison.Ordinal)) Restore(path);
        else Change(path, text.Length == 0 && (path == "sentDate" || path.StartsWith(RecordSchema.Place, StringComparison.Ordinal)) ? null : JsonValue.Create(text));
    }

    /// <summary>Null means unknown. Where the stored value already meant that, it stays as it is.</summary>
    public void SetFlag(string path, bool? value)
    {
        var original = Find(_original, path, out var found) ? found : null;
        if (Flag(original) == value && (value != null || StrictJson.Kind(original) is JsonValueKind.Null)) Restore(path);
        else Change(path, value is { } yes ? JsonValue.Create(yes) : null);
    }

    public bool? Flag(string path) => Flag(Value(path));
    private static bool? Flag(JsonNode? value) => StrictJson.Kind(value) switch { JsonValueKind.True => true, JsonValueKind.False => false, _ => null };

    public void SetType(string type) => SetText("documentType", type);

    // ---- Location & view heading (AR-06B: P-35, P-36) -----------------------------------------------------------------

    public double? Latitude => CatalogItem.Number(Value("location.latitude"));
    public double? Longitude => CatalogItem.Number(Value("location.longitude"));
    public double? ViewHeading => CatalogItem.Number(Value("viewHeading"));
    public double? ViewFov => CatalogItem.Number(Value("viewFov"));
    public double? ViewRange => CatalogItem.Number(Value("viewRange"));
    public bool CanEditLocation => CanEdit("location.latitude") && CanEdit("location.longitude");
    public bool CanEditHeading => CanEdit("viewHeading") && CanEdit("viewFov") && CanEdit("viewRange");

    /// <summary>Applies only the explicitly changed fields of <see cref="GeoEdit"/> without rounding or touching unchanged fields.</summary>
    public void ApplyGeo(GeoEdit edit)
    {
        if (!edit.AnyChanged) return;
        if (edit.LocationChanged && CanEditLocation)
            SetLocation(edit.Latitude, edit.Longitude);
        if (CanEditHeading)
        {
            if (edit.HeadingChanged)
            {
                if (edit.ViewHeading is { } h)
                {
                    if (!double.IsFinite(h)) throw new ArgumentOutOfRangeException(nameof(edit));
                    SetNumber("viewHeading", GeoMath.NormalizeHeading(h));
                }
                else
                {
                    SetNumber("viewHeading", null);
                    if (edit.FovChanged || edit.ViewFov == null) SetNumber("viewFov", null);
                    if (edit.RangeChanged || edit.ViewRange == null) SetNumber("viewRange", null);
                }
            }
            if (edit.FovChanged && (!edit.HeadingChanged || edit.ViewHeading != null))
            {
                if (edit.ViewFov is { } f && (!double.IsFinite(f) || f < GeoMath.MinFovDegrees || f > GeoMath.MaxFovDegrees))
                    throw new ArgumentOutOfRangeException(nameof(edit));
                SetNumber("viewFov", edit.ViewFov);
            }
            if (edit.RangeChanged && (!edit.HeadingChanged || edit.ViewHeading != null))
            {
                if (edit.ViewRange is { } r && (!double.IsFinite(r) || r < GeoMath.MinRangeMeters || r > GeoMath.MaxRangeMeters))
                    throw new ArgumentOutOfRangeException(nameof(edit));
                SetNumber("viewRange", edit.ViewRange);
            }
        }
    }

    /// <summary>Sets or clears GPS coordinates in the draft without touching other location fields or rounding precision.</summary>
    public void SetLocation(double? latitude, double? longitude)
    {
        if (latitude.HasValue != longitude.HasValue)
            throw new ArgumentException("Both latitude and longitude must be provided or both null.");
        if (latitude is { } lat && (!double.IsFinite(lat) || lat < -90.0 || lat > 90.0))
            throw new ArgumentOutOfRangeException(nameof(latitude));
        if (longitude is { } lon && (!double.IsFinite(lon) || lon < -180.0 || lon > 180.0))
            throw new ArgumentOutOfRangeException(nameof(longitude));

        SetNumber("location.latitude", latitude);
        SetNumber("location.longitude", longitude);
    }

    /// <summary>Sets or clears directional view cone parameters in the draft without inventing missing optional values.</summary>
    public void SetViewHeading(double? heading, double? fov, double? range)
    {
        if (heading is { } h)
        {
            if (!double.IsFinite(h)) throw new ArgumentOutOfRangeException(nameof(heading));
            SetNumber("viewHeading", GeoMath.NormalizeHeading(h));
            if (fov is { } f)
            {
                if (!double.IsFinite(f) || f < GeoMath.MinFovDegrees || f > GeoMath.MaxFovDegrees) throw new ArgumentOutOfRangeException(nameof(fov));
                SetNumber("viewFov", f);
            }
            else SetNumber("viewFov", null);
            if (range is { } r)
            {
                if (!double.IsFinite(r) || r < GeoMath.MinRangeMeters || r > GeoMath.MaxRangeMeters) throw new ArgumentOutOfRangeException(nameof(range));
                SetNumber("viewRange", r);
            }
            else SetNumber("viewRange", null);
        }
        else
        {
            SetNumber("viewHeading", null);
            SetNumber("viewFov", null);
            SetNumber("viewRange", null);
        }
    }

    private void SetNumber(string path, double? value)
    {
        var original = Find(_original, path, out var found) ? found : null;
        double? origNum = CatalogItem.Number(original);
        if (origNum == value && (value != null || StrictJson.Kind(original) == JsonValueKind.Null))
            Restore(path);
        else
            Change(path, value is { } v ? JsonValue.Create(v) : null);
    }

    // ---- Tags ---------------------------------------------------------------------------------------------------------

    /// <summary>The tags as stored, with anything that is no text left out.</summary>
    public IReadOnlyList<string> Tags => [.. CatalogItem.TagsOf(Value("tags"))];

    /// <summary>Only a list can be edited. An old text first has to be converted, an unusual value stays what it is.</summary>
    public TagsShape TagsStored => Value("tags") switch
    {
        null or JsonArray => TagsShape.List,
        var other => StrictJson.Text(other) is { } text ? text.Length == 0 ? TagsShape.List : TagsShape.OldText : TagsShape.Unusual
    };

    /// <summary>True when the list has members that are no text. They are not shown as tags and keep their places.</summary>
    public bool TagsMixed => Value("tags") is JsonArray list && list.Any(t => StrictJson.Text(t) == null);

    /// <summary>The decision of the user to turn the old text into the list of the same tags. Nothing is merged or sorted.</summary>
    public void ConvertTags() { if (TagsStored == TagsShape.OldText) Change("tags", new JsonArray([.. Tags.Select(t => (JsonNode)t)])); }

    /// <summary>Adds what is new. The same tag in another case is already there; nothing that exists is rewritten.</summary>
    public void AddTags(string text)
    {
        var tags = Editable();
        foreach (string tag in SplitTags(text))
            if (!tags.Select(StrictJson.Text).OfType<string>().Any(t => SameTag(t, tag))) tags.Add((JsonNode)tag);
        ChangeTags(tags);
    }

    /// <param name="index">The position in <see cref="Tags"/>.</param>
    public void RemoveTag(int index)
    {
        var tags = Editable();
        var texts = Enumerable.Range(0, tags.Count).Where(i => StrictJson.Text(tags[i]) != null).ToArray();
        tags.RemoveAt(texts[index]);
        ChangeTags(tags);
    }

    /// <summary>False when a stored tag would not survive being written as a text with commas.</summary>
    public bool TagsFitText => TagsStored == TagsShape.List && ((Value("tags") as JsonArray)?.All(t => StrictJson.Text(t) is { } text && SplitTags(text) is [var only] && only == text) ?? true);

    /// <summary>Replaces the tags by the text. Stored repetitions that are still written stay, new ones are not added.</summary>
    public void SetTagsText(string text)
    {
        Editable();
        var before = Tags.ToList();
        var result = new JsonArray();
        foreach (string tag in SplitTags(text))
            if (before.Remove(tag) || !result.Select(StrictJson.Text).Any(t => SameTag(t!, tag))) result.Add((JsonNode)tag);
        ChangeTags(result);
    }

    public static IReadOnlyList<string> SplitTags(string text) =>
        [.. text.Split([',', ';', '\n', '\r', '\t']).Select(t => string.Join(' ', t.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))).Where(t => t.Length > 0)];

    /// <summary>Existing tags that begin like the typed text, without those that the record already has.</summary>
    public IReadOnlyList<string> SuggestTags(string typed, IEnumerable<string> known, int limit = 10)
    {
        string start = CatalogSearch.Fold(typed).Trim();
        return start.Length == 0 ? [] : [.. known.Where(t => CatalogSearch.Fold(t).StartsWith(start, StringComparison.Ordinal) && !Tags.Any(own => SameTag(own, t))).Take(limit)];
    }

    private static bool SameTag(string a, string b) => string.Compare(a.Trim(), b.Trim(), CultureInfo.GetCultureInfo("cs-CZ"), CompareOptions.IgnoreCase) == 0;
    private JsonArray Editable() => TagsStored != TagsShape.List ? throw new InvalidOperationException("Štítky nejsou uložené jako seznam, takže se tu nedají upravit.") : Value("tags") is JsonArray list ? list.DeepClone().AsArray() : [];
    private void ChangeTags(JsonArray tags)
    {
        var original = _original["tags"];
        if (StrictJson.Identical(original, tags) || tags.Count == 0 && original is not JsonArray) Restore("tags"); else Change("tags", tags);
    }

    // ---- Parts --------------------------------------------------------------------------------------------------------

    /// <summary>The stored parts together with the ones added here.</summary>
    public IReadOnlyList<JsonObject> Components => [.. (Value("components") as JsonArray ?? []).OfType<JsonObject>()];

    /// <summary>Something else than a list is stored, so it is only kept.</summary>
    public bool ComponentsUnusual => Value("components") is not (null or JsonArray);

    /// <summary>A new record gets the parts of its type by the first save. An unusual list is only kept.</summary>
    public bool CanAddComponents => !IsNew && _original["components"] is null or JsonArray && Components.Count == ((Value("components") as JsonArray)?.Count ?? 0) && RecordSchema.ExtraComponents(Type).Count > 0;
    public bool CanAddPage => CanAddComponents && RecordSchema.HasNumberedPages(Type) && (Components.Count == 0 || MainDocument(Components)?["pages"] is JsonArray);
    private static JsonObject? MainDocument(IEnumerable<JsonObject> parts) => parts.FirstOrDefault(p => StrictJson.Text(p["componentType"]) == "mainDocument");

    /// <summary>Adds a part with empty pages behind the others. What is there already does not change.</summary>
    public void AddComponent(string component)
    {
        if (!CanAddComponents || !RecordSchema.ExtraComponents(Type).Contains(component)) throw new InvalidOperationException("Tuto součást nejde k záznamu přidat.");
        var parts = EditableComponents();
        int same = parts.Count(p => StrictJson.Text(p!["componentType"]) == component) + 1, number = same;
        while (parts.Any(p => StrictJson.Text(p!["id"]) == $"{component}-{number}")) number++;
        int order = (int)Math.Clamp(Math.Floor(parts.Max(p => CatalogItem.Number(p!["order"]) ?? 0)), 0, 1_000_000) + 1;
        parts.Add((JsonNode)RecordSchema.ExtraComponent(component, $"{component}-{number}", RecordSchema.ComponentName(component) + (same > 1 ? " " + same.ToString(CultureInfo.InvariantCulture) : ""), order));
        ChangeComponents(parts);
    }

    /// <summary>Adds one more numbered page to the main document.</summary>
    public void AddPage()
    {
        if (!CanAddPage) throw new InvalidOperationException("Stranu nejde k záznamu přidat.");
        var parts = EditableComponents();
        var pages = MainDocument(parts.OfType<JsonObject>())!["pages"]!.AsArray();
        int index = pages.Count, number = index + 1;
        while (pages.OfType<JsonObject>().Any(p => StrictJson.Text(p["id"]) == $"page-{number}")) number++;
        pages.Add((JsonNode)RecordSchema.ExtraPage($"page-{number}", $"Strana {index + 1}", index, index switch { 0 => "imageFront", 1 => "imageBack", _ => "" }));
        ChangeComponents(parts);
    }

    /// <summary>1.7.0: takes the front, the back and the parts made of the pages of a document.</summary>
    public void SetSides(IReadOnlyDictionary<string, JsonNode?> values)
    {
        foreach (var (name, value) in values)
            if (_original.TryGetPropertyValue(name, out var before) && JsonNode.DeepEquals(before, value) || before == null && value == null) _changes.Remove(name);
            else _changes[name] = value?.DeepClone();
        Revision++;
    }

    /// <summary>The front, the back and the parts as they are stored.</summary>
    public void UndoSides() { foreach (string field in PageDraft.Fields) Restore(field); }
    /// <summary>Takes back everything that was added here and not saved yet.</summary>
    public void UndoComponents() => Restore("components");

    // A record of the first versions has no parts. 1.7.0 gives it those of its type when it opens it, so here they come first too.
    private JsonArray EditableComponents() => Value("components") is JsonArray { Count: > 0 } parts ? parts.DeepClone().AsArray() : RecordSchema.DefaultComponents(Type);
    private void ChangeComponents(JsonArray parts) { _changes["components"] = parts; Revision++; }

    // ---- Result -------------------------------------------------------------------------------------------------------

    /// <summary>Problems of the edited values only. Old unusual values are nobody's mistake and do not stop a save.</summary>
    public IReadOnlyList<DraftProblem> Problems()
    {
        var problems = new List<DraftProblem>();
        foreach (var (path, value) in _changes)
            foreach (string text in value is JsonArray list ? list.Select(StrictJson.Text).OfType<string>() : StrictJson.Text(value) is { } one ? [one] : [])
                if (!IsWhole(text)) problems.Add(new(path, "Text obsahuje neúplný znak. Napište ho znovu."));
                else if (text.Length > MaxText) problems.Add(new(path, $"Text může mít nejvýš {MaxText.ToString("N0", CultureInfo.GetCultureInfo("cs-CZ"))} znaků."));
                else if (path == RecordSchema.Details + "pageCount" && text.Length > 0 && !(int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int pages) && pages > 0)) problems.Add(new(path, "Počet stran musí být celé číslo od 1."));
        return problems;
    }

    // JSON cannot carry half of a surrogate pair; the catalogue would refuse to load it.
    internal static bool IsWhole(string text)
    {
        for (int i = 0; i < text.Length; i++)
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1])) i++;
            else if (char.IsSurrogate(text[i])) return false;
        return true;
    }

    /// <summary>The finished new record.</summary>
    internal JsonObject Build(string id, DateTimeOffset now)
    {
        var record = _original.DeepClone().AsObject();
        record["id"] = id;
        record["createdAt"] = Time(now);
        Apply(record, now);
        if (!_changes.ContainsKey("components")) record["components"] = RecordSchema.DefaultComponents(Type);
        return record;
    }

    /// <summary>Writes exactly the changed fields into the record and the time of the change.</summary>
    internal void Apply(JsonObject record, DateTimeOffset now)
    {
        foreach (var (path, value) in _changes)
        {
            JsonObject owner = record;
            string name = path;
            if (path.Split('.') is [var parent, var child])
            {
                if (record[parent] is not JsonObject inner) record[parent] = inner = [];
                (owner, name) = (inner, child);
            }
            // 1.7.0 copies the city and the country into the place. Where they were such copies, they follow the change.
            if (path is "city" or "country" && record["location"] is JsonObject place)
            {
                string copy = path == "city" ? "city" : "countryCode", before = StrictJson.Text(record[path]) ?? "";
                if ((StrictJson.Text(place[copy]) ?? "") == before && place.ContainsKey(copy) && StrictJson.Kind(place[copy]) is JsonValueKind.String or JsonValueKind.Null)
                    place[copy] = StrictJson.Text(value) is { Length: > 0 } text ? text : null;
            }
            owner[name] = value?.DeepClone();
        }
        record["updatedAt"] = Time(now);
    }

    internal static string Time(DateTimeOffset now) => now.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    private void Change(string path, JsonNode? value)
    {
        if (!CanEdit(path) && path != "tags") throw new InvalidOperationException("Toto pole má neobvyklou hodnotu a nedá se zde upravit.");
        _changes[path] = value;
        Revision++;
    }

    private void Restore(string path) { if (_changes.Remove(path)) Revision++; }

    private static bool Find(JsonObject record, string path, out JsonNode? value)
    {
        value = null;
        return path.Split('.') is [var parent, var child] ? record[parent] is JsonObject inner && inner.TryGetPropertyValue(child, out value) : record.TryGetPropertyValue(path, out value);
    }
}
