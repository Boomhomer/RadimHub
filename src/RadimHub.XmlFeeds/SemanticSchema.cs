using RadimHub.XmlProcessing;
using System.Text.Json.Serialization;

namespace RadimHub.XmlFeeds;

public sealed record SemanticGroup(Guid Id, string Name, int Order);
public sealed record SemanticField(Guid Id, Guid Group, string Key, string Name, string Description, string Category,
    Interpretation Type, string Unit, bool Required, bool Multiple, string[] Aliases, int Order,
    bool Archived = false, Guid? Previous = null,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] UnitTarget? PhysicalTarget = null)
{
    [JsonIgnore]
    public UnitTarget? EffectiveTarget => PhysicalTarget ?? LegacyTarget(Type,Unit);

    internal static UnitTarget? LegacyTarget(Interpretation type,string symbol)
    {
        if(type!=Interpretation.Number || PhysicalUnits.Resolve(symbol) is not { } unit || unit.Symbol!=symbol) return null;
        return new(unit.Quantity,unit.Id);
    }

    public bool SameMeaning(SemanticField other) => Type == other.Type && Unit == other.Unit &&
        EffectiveTarget == other.EffectiveTarget && Category == other.Category && Multiple == other.Multiple && Required == other.Required;

    public bool Accepts(MappingField binding) => binding.Type == Type && binding.Category == Category &&
        (!Required || binding.Required) && (Multiple || binding.Policy != Multiplicity.All || binding.Maximum == 1) &&
        (binding.Policy != Multiplicity.Join || Type == Interpretation.Text) &&
        (binding.Normalization==null || binding.Normalization.Target==EffectiveTarget) &&
        !(binding.Transforms ?? []).Any(t => t.Kind == TransformKind.Unit &&
            (Type == Interpretation.Number ? t.Replacement.Length > 0 : t.Replacement != Unit));
}

public sealed record SemanticSchema(int Version, SemanticGroup[] Groups, SemanticField[] Fields, bool ProductOffered = true);
public sealed record SemanticUse(Guid Feed, string FeedName, Guid Profile, int Revisions, Guid? ActiveGeneration);

public sealed partial class FeedCatalog
{
    private static void MigrateSemanticSchema(Session s) => s.Exec("""
        CREATE TABLE SemanticSchemaGroups(id TEXT PRIMARY KEY, definition TEXT NOT NULL);
        CREATE TABLE SemanticSchemaFields(id TEXT PRIMARY KEY, grp TEXT NOT NULL REFERENCES SemanticSchemaGroups,
            key TEXT NOT NULL COLLATE NOCASE, archived INTEGER NOT NULL, definition TEXT NOT NULL);
        CREATE UNIQUE INDEX SemanticActiveKey ON SemanticSchemaFields(key) WHERE archived=0;
        CREATE TABLE SemanticSchemaOptions(id INTEGER PRIMARY KEY CHECK(id=1), offered INTEGER NOT NULL);
        INSERT INTO SemanticSchemaOptions VALUES(1,0);
        CREATE TABLE MappingRecordKeys(revision TEXT PRIMARY KEY REFERENCES MappingRevisions ON DELETE CASCADE, fields TEXT NOT NULL);
        PRAGMA user_version=7;
        """);

    public SemanticSchema ReadSemanticSchema() => Use(ReadSemanticSchema, false);

    public SemanticSchema PrepareSemanticSchema()
    {
        var schema = ReadSemanticSchema();
        if (schema.ProductOffered) return schema;
        return Use(s =>
        {
            if (Equals(s.One("SELECT offered FROM SemanticSchemaOptions"), 0L))
            {
                if (s.One("SELECT 1 FROM SemanticSchemaGroups LIMIT 1") == null)
                    SeedProduct(s);
                s.Exec("UPDATE SemanticSchemaOptions SET offered=1");
            }
            return ReadSemanticSchema(s);
        });
    }

    private static SemanticSchema ReadSemanticSchema(Session s) => new(1,
        s.Strings("SELECT definition FROM SemanticSchemaGroups").Select(Decode<SemanticGroup>)
            .OrderBy(g => g.Order).ThenBy(g => g.Name).ToArray(),
        s.Strings("SELECT definition FROM SemanticSchemaFields").Select(Decode<SemanticField>)
            .OrderBy(f => f.Order).ThenBy(f => f.Name).ToArray(),
        Equals(s.One("SELECT offered FROM SemanticSchemaOptions"), 1L));

    public void SaveSemanticGroup(SemanticGroup group) => Use(s => { StoreGroup(s, group); return true; });

    private static void StoreGroup(Session s, SemanticGroup group)
    {
        Policy.Check(group.Id != Guid.Empty && group.Name.Trim().Length is > 0 and <= 128 && group.Order >= 0);
        s.Exec("""
            INSERT INTO SemanticSchemaGroups VALUES($p0,$p1)
            ON CONFLICT(id) DO UPDATE SET definition=excluded.definition
            """, group.Id.ToString(), Pack(group));
    }

    private static bool MachineKey(string key) => key.Length is > 0 and <= 64 &&
        key.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '_' or '-');

    private static SemanticField? FindField(Session s, Guid id) =>
        s.One("SELECT definition FROM SemanticSchemaFields WHERE id=$p0", id.ToString()) is string json
            ? Decode<SemanticField>(json) : null;

    private static void StoreField(Session s, SemanticField field)
    {
        if (FindField(s, field.Id) is { Archived: true } archived &&
            (!archived.SameMeaning(field) || archived.Previous != field.Previous || !field.Archived))
            throw new InvalidDataException("SemanticArchived");

        Policy.Check(field.Id != Guid.Empty && field.Name.Trim().Length is > 0 and <= 256 &&
            MachineKey(field.Key) && MachineKey(field.Category) && field.Description.Length <= 2048 && field.Unit.Length <= 32 &&
            field.Order >= 0 && Enum.IsDefined(field.Type) && field.Aliases.Length <= 32 &&
            field.Aliases.All(a => a.Trim().Length is > 0 and <= 128) && field.Previous != field.Id);
        if ((field.Category is "gtin" or "mpn" or "sku" or "taric") && field.Type != Interpretation.Text)
            throw new InvalidDataException("SemanticTextIdentifier");
        if(field.PhysicalTarget is { } target && (field.Type!=Interpretation.Number || !PhysicalUnits.IsValid(target) ||
            field.Unit!=PhysicalUnits.Find(target.UnitId)!.Symbol))
            throw new InvalidDataException("SemanticUnitTarget");
        if (s.One("SELECT 1 FROM SemanticCategories WHERE key=$p0", field.Category) == null)
            Category(s, new(field.Category, field.Category, []));
        WriteFieldDefinition(s, field);
    }

    private static void WriteFieldDefinition(Session s, SemanticField field)
    {
        s.Exec("""
            INSERT INTO SemanticSchemaFields VALUES($p0,$p1,$p2,$p3,$p4) ON CONFLICT(id) DO UPDATE SET
                grp=excluded.grp,key=excluded.key,archived=excluded.archived,definition=excluded.definition
            """, field.Id.ToString(), field.Group.ToString(), field.Key, field.Archived, Pack(field));
    }

    private static SemanticUse[] SemanticUses(Session s, Guid id)
    {
        using var query = s.Command("""
            SELECT f.id,f.name,r.profile,count(*),max(g.id)
            FROM MappingRevisions r JOIN MappingProfiles p ON p.id=r.profile JOIN Feeds f ON f.id=p.feed
            LEFT JOIN FeedGenerations g ON g.revision=r.id AND g.state='Active'
                AND (json_type(g.definition,'$.Fields') IS NULL OR json_type(g.definition,'$.Fields')='null'
                    OR EXISTS(SELECT 1 FROM json_each(g.definition,'$.Fields') WHERE value=$p0))
            WHERE EXISTS(SELECT 1 FROM json_each(r.definition,'$.Plan.Fields') WHERE json_extract(value,'$.FieldId')=$p0)
            GROUP BY f.id,r.profile ORDER BY f.name
            """, id.ToString());
        using var rows = query.ExecuteReader();
        var uses = new List<SemanticUse>();
        while (rows.Read()) uses.Add(new(rows.GetGuid(0), rows.GetString(1), rows.GetGuid(2), rows.GetInt32(3),
            rows.IsDBNull(4) ? null : rows.GetGuid(4)));
        return uses.ToArray();
    }

    public SemanticUse[] ReadSemanticUses(Guid id) => Use(s => SemanticUses(s, id), false);

    public SemanticField SaveSemanticField(SemanticField field, bool createRevision = false) => Use(s =>
    {
        var previous = FindField(s, field.Id);
        if (previous == null)
        {
            // An old C/C1 binding with this GUID is already defined, even before a shared schema exists.
            if (SemanticUses(s, field.Id).Length != 0) throw new InvalidDataException("SemanticConflict");
            Policy.Check(field.Previous == null && !field.Archived);
        }
        else
        {
            Policy.Check(field.Previous == previous.Previous && field.Archived == previous.Archived);
            if (!previous.SameMeaning(field) && SemanticUses(s, field.Id).Length != 0)
            {
                if (!createRevision || previous.Archived) throw new InvalidDataException("SemanticInUse");
                StoreField(s, previous with { Archived = true });
                field = field with { Id = Guid.NewGuid(), Previous = previous.Id };
            }
        }
        StoreField(s, field);
        return field;
    });

    public void ArchiveOrRemoveSemanticField(Guid id, bool archive) => Use(s =>
    {
        var field = FindField(s, id) ?? throw new KeyNotFoundException("SemanticField");
        if (archive) StoreField(s, field with { Archived = true });
        else
        {
            if (SemanticUses(s, id).Length != 0 ||
                s.One("SELECT 1 FROM SemanticSchemaFields WHERE json_extract(definition,'$.Previous')=$p0", id.ToString()) != null)
                throw new InvalidDataException("SemanticInUse");
            s.Exec("DELETE FROM SemanticSchemaFields WHERE id=$p0", id.ToString());
        }
        return true;
    });

    public void MoveSemanticItem(Guid id, bool group, int delta) => Use(s =>
    {
        Policy.Check(delta is -1 or 1);
        var schema = ReadSemanticSchema(s);
        if (group)
        {
            var items = schema.Groups;
            int from = Array.FindIndex(items, item => item.Id == id), to = from + delta;
            if (from >= 0 && to >= 0 && to < items.Length)
            {
                (items[from], items[to]) = (items[to], items[from]);
                for (int i = 0; i < items.Length; i++) StoreGroup(s, items[i] with { Order = i });
            }
        }
        else
        {
            var field = FindField(s, id) ?? throw new KeyNotFoundException("SemanticField");
            var items = schema.Fields.Where(item => item.Group == field.Group).ToArray();
            int from = Array.FindIndex(items, item => item.Id == id), to = from + delta;
            if (to >= 0 && to < items.Length)
            {
                (items[from], items[to]) = (items[to], items[from]);
                for (int i = 0; i < items.Length; i++) StoreField(s, items[i] with { Order = i });
            }
        }
        return true;
    });

    public void SetProductSchema(bool seed) => Use(s =>
    {
        if (!Equals(s.One("SELECT offered FROM SemanticSchemaOptions"), 0L)) return false;
        if (seed)
        {
            Policy.Check(s.One("SELECT 1 FROM SemanticSchemaGroups LIMIT 1") == null);
            SeedProduct(s);
        }
        s.Exec("UPDATE SemanticSchemaOptions SET offered=1");
        return true;
    });

    private static void SeedProduct(Session s)
    {
        int groupOrder = 0;
        void Group(string name, params string[] definitions)
        {
            var group = new SemanticGroup(Guid.NewGuid(), name, groupOrder++);
            StoreGroup(s, group);
            for (int i = 0; i < definitions.Length; i++)
            {
                var p = definitions[i].Split('|');
                var type = p[2] is "#" or "m" or "kg" ? Interpretation.Number : Interpretation.Text;
                StoreField(s, new(Guid.NewGuid(), group.Id, p[0], p[1], "", p[3], type,
                    p[2] is "m" or "kg" ? p[2] : "", false, p[2] == "*", p[4..], i, PhysicalTarget:SemanticField.LegacyTarget(type,p[2])));
            }
        }
        Group("Identifikace", "gtin|EAN / GTIN||gtin|ean|barcode", "mpn|Kód výrobce (PN / MPN)||mpn|pn|product_code|partnumber",
            "sku|SKU||sku|itemno", "internal_id|Interní identifikátor||id|id|codeitem|code");
        Group("Základní informace", "name|Název||name|productname|title|nazev", "brand|Značka||brand|manufacturer|vyrobce",
            "model|Model||model", "product_type|Druh zboží||category|type", "category|Kategorie||category|categorytext",
            "color|Barva||color|colour");
        Group("Popisy", "short_description|Krátký popis||description|shortdescription",
            "description|Dlouhý popis||description|description|longdescription|popis");
        Group("Ceny", "purchase_price|Nákupní cena|#|price|purchaseprice", "sale_price|Prodejní cena|#|price|price",
            "retail_price|DMOC|#|price|dmoc", "currency|Měna||currency", "vat|DPH|#|vat");
        Group("Dostupnost", "stock|Skladové množství|#|quantity|quantity|stock", "availability|Dostupnost||availability",
            "lead_time|Dodací lhůta||availability|delivery_date");
        Group("Logistika NETTO", "net_height|Výška netto|m|height|height", "net_width|Šířka netto|m|width|width",
            "net_depth|Hloubka netto|m|depth|depth", "net_weight|Hmotnost netto|kg|weight|weight");
        Group("Logistika BRUTTO", "gross_height|Výška brutto|m|height|packageheight", "gross_width|Šířka brutto|m|width|packagewidth",
            "gross_depth|Hloubka brutto|m|depth|packagedepth", "gross_weight|Hmotnost brutto|kg|weight|packageweight");
        Group("Legislativa", "taric|TARIC||taric", "origin|Země původu||country|country_of_origin",
            "eprel|EPREL||eprel", "energy_class|Energetická třída||energy_class");
        Group("Média", "image|Hlavní obrázek||image|imgurl|picture", "gallery|Galerie obrázků|*|image|imgurl_alternative|image|picture|obrazek",
            "product_url|Produktová stránka||url|url|link", "documentation|Dokumentace|*|document|document|manual",
            "energy_label|Energetický štítek||document|energylabel", "product_sheet|Informační list produktu||document|productsheet");
        Group("Další", "parameters|Produktové parametry|*|parameter|param|parameter");
        AddWarrantyField(s);
    }

    private static void AddWarrantyField(Session s)
    {
        var fieldId=new Guid("5a227b8d-69d3-48d3-b9ef-ba19f4025358");
        const string key="warranty", name="Obchodní údaje";
        if (s.One("SELECT 1 FROM SemanticSchemaFields WHERE id=$p0 OR key=$p1 COLLATE NOCASE LIMIT 1",fieldId.ToString(),key)!=null)
            return;
        var schema=ReadSemanticSchema(s);
        var group=schema.Groups.FirstOrDefault(g=>g.Name.Equals(name,StringComparison.OrdinalIgnoreCase));
        if (group==null)
        {
            group=new(new("d07a0395-c893-42bb-9468-58dd2bbc398c"),name,NextOrder(schema.Groups.Select(g=>g.Order)));
            if (schema.Groups.Any(g=>g.Id==group.Id)) return;
            StoreGroup(s,group);
        }
        int order=NextOrder(schema.Fields.Where(f=>f.Group==group.Id).Select(f=>f.Order));
        StoreField(s,new(fieldId,group.Id,key,"Záruka","",key,Interpretation.Number,"měsíce",false,false,
            ["zar","záruka","warranty"],order,PhysicalTarget:new(PhysicalQuantity.Duration,"month")));

        static int NextOrder(IEnumerable<int> orders)=>(int)Math.Min(int.MaxValue,(long)orders.DefaultIfEmpty(-1).Max()+1);
    }

    public string ExportSemanticSchema()
    {
        var schema = ReadSemanticSchema();
        if (schema.Groups.Any(g => ContainsEndpoint(g.Name)) || schema.Fields.Any(f => ContainsEndpoint(f.Name) ||
            ContainsEndpoint(f.Description) || ContainsEndpoint(f.Unit) || f.Aliases.Any(ContainsEndpoint)))
            throw new InvalidDataException("MappingPrivateConfiguration");
        return Pack(schema with { ProductOffered = true, Version=schema.Fields.Any(f=>f.PhysicalTarget!=null)?2:1 });
    }

    public void ImportSemanticSchema(string json, bool replacePresentation = false) => Use(s =>
    {
        var incoming = Decode<SemanticSchema>(json);
        Policy.Check(incoming.Version is 1 or 2 && (incoming.Version==2 || incoming.Fields.All(f=>f.PhysicalTarget==null)) &&
            incoming.Groups.Length <= 256 && incoming.Fields.Length <= 2048 &&
            incoming.Groups.Select(g => g.Id).Distinct().Count() == incoming.Groups.Length &&
            incoming.Fields.Select(f => f.Id).Distinct().Count() == incoming.Fields.Length);
        foreach (var group in incoming.Groups)
        {
            if (!replacePresentation && s.One("SELECT definition FROM SemanticSchemaGroups WHERE id=$p0", group.Id.ToString())
                is string old && old != Pack(group)) throw new InvalidDataException("SemanticPresentationConflict");
            StoreGroup(s, group);
        }
        var imported = incoming.Fields.ToDictionary(f => f.Id);
        foreach (var field in incoming.Fields)
        {
            var visited = new HashSet<Guid> { field.Id };
            for (var parent = field.Previous; parent is Guid id;)
            {
                if (!visited.Add(id)) throw new InvalidDataException("SemanticConflict");
                var prior = imported.GetValueOrDefault(id) ?? FindField(s, id);
                if (prior == null || !prior.Archived) throw new InvalidDataException("SemanticConflict");
                parent = prior.Previous;
            }
            var local = FindField(s, field.Id);
            if (local != null && (!local.SameMeaning(field) || local.Previous != field.Previous || local.Archived != field.Archived) ||
                local == null && SemanticUses(s, field.Id).Length != 0 ||
                !field.Archived && s.One("SELECT id FROM SemanticSchemaFields WHERE key=$p0 AND archived=0 AND id<>$p1",
                    field.Key, field.Id.ToString()) != null)
                throw new InvalidDataException("SemanticConflict");
            if (!replacePresentation && local != null && Pack(local) != Pack(field))
                throw new InvalidDataException("SemanticPresentationConflict");
            StoreField(s, field);
        }
        s.Exec("UPDATE SemanticSchemaOptions SET offered=1");
        return true;
    });
}
