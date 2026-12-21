using System.Collections;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json.Nodes;
using RadimHub.Archivist;

internal static partial class ArchivistTests
{
    /// <summary>
    /// RV-07B: a catalogue written by 1.2.0 with country codes is opened, edited and saved by the real data library of the
    /// released 1.1.0 (artifacts/her12/heritage-1.1.0, copied from the production build of 15aaba0), then read again by 1.2.0.
    /// Nothing of 1.2.0 is used on the old side: it runs in its own load context and is driven by reflection.
    /// </summary>
    private static void Heritage12OldVersionRoundTrip()
    {
        string root = Path.GetFullPath(Path.Combine(_fixtures, "..", "..", ".."));
        string old = Environment.GetEnvironmentVariable("HERITAGE_110_DLLS") ?? Path.Combine(root, "artifacts", "her12", "heritage-1.1.0");
        Check(File.Exists(Path.Combine(old, "RadimHub.Archivist.Data.dll")), "RV-07B: the 1.1.0 data library is missing in " + old);

        using var env = new Env();
        Directory.CreateDirectory(env.Module);
        var store = new CatalogStore(env.Module);
        var open = store.CreateEmpty("Sbírka");
        open = store.Commit(open, c =>
        {
            c.AddPlace("Frýdlant", "Friedland", ["Frýdlant v Čechách"], DateTimeOffset.UtcNow, "CZ");
            c.AddPlace("Frýdlant", "Friedland", ["Friedland (Mecklenburg)"], DateTimeOffset.UtcNow, "DE");
            c.AddPlace("Aš", "Asch", [], DateTimeOffset.UtcNow, "CZ");
            c.AddPlace("Neznámé", "Unbekannt", [], DateTimeOffset.UtcNow, null);
        });
        var before = Items(store.Open("Sbírka").Catalog);

        var context = new OldLoadContext(old);
        try
        {
            var data = context.LoadFromAssemblyPath(Path.Combine(old, "RadimHub.Archivist.Data.dll"));
            Check(data.GetName().Version != typeof(CatalogStore).Assembly.GetName().Version || data.Location != typeof(CatalogStore).Assembly.Location, "RV-07B: the old library must not be the current one");
            Type storeType = data.GetType("RadimHub.Archivist.CatalogStore", throwOnError: true)!;
            object oldStore = Activator.CreateInstance(storeType, env.Module, null)!;
            object oldOpen = storeType.GetMethod("Open", [typeof(string)])!.Invoke(oldStore, ["Sbírka"])!;
            object catalog = oldOpen.GetType().GetProperty("Catalog")!.GetValue(oldOpen)!;
            var places = ((IEnumerable)catalog.GetType().GetProperty("Places")!.GetValue(catalog)!).Cast<object>().ToArray();
            Check(places.Length == 4, $"RV-07B: 1.1.0 sees {places.Length} places");
            object asch = places.Single(p => (string)p.GetType().GetProperty("Czech")!.GetValue(p)! == "Aš");
            catalog.GetType().GetMethod("EditPlace")!.Invoke(catalog, [asch, "Aš", "Asch in Böhmen", new[] { "Asch" }]);
            catalog.GetType().GetMethod("AddPlace")!.Invoke(catalog, ["Liberec", "Reichenberg", Array.Empty<string>(), DateTimeOffset.UtcNow]);
            storeType.GetMethod("Save")!.Invoke(oldStore, [oldOpen, CancellationToken.None]);
        }
        finally { context.Unload(); }

        var after = store.Open("Sbírka").Catalog;
        var places120 = after.Places;
        Check(places120.Count == 5, $"RV-07B: 1.2.0 reads {places120.Count} places after 1.1.0");
        Check(places120.Count(p => p.Czech == "Frýdlant" && p.CountryCode == "CZ") == 1 && places120.Count(p => p.Czech == "Frýdlant" && p.CountryCode == "DE") == 1,
            "RV-07B: homonymous places keep their countries after a 1.1.0 save");
        Check(places120.Single(p => p.Czech == "Aš") is { German: "Asch in Böhmen", CountryCode: "CZ" }, "RV-07B: a place edited by 1.1.0 keeps its country");
        Check(places120.Single(p => p.Czech == "Neznámé").CountryCode == null && places120.Single(p => p.Czech == "Liberec").CountryCode == null, "RV-07B: no country is invented");
        // Everything that 1.1.0 did not edit is byte for byte the same JSON.
        var now = Items(after);
        foreach (var (id, item) in before.Where(b => StrictJson.Text(b.Value["cz"]) != "Aš"))
            Check(now.TryGetValue(id, out var same) && JsonNode.DeepEquals(same, item), "RV-07B: an untouched place changed in 1.1.0: " + id);

        // The exported dictionary carries the country and an import into another catalogue keeps it.
        var copy = NativeCatalog.CreateEmpty();
        copy.ImportPlaces(copy.PreviewPlaces(after.ExportPlaces()), DateTimeOffset.UtcNow);
        Check(copy.Places.Count == 5 && copy.Places.Count(p => p.CountryCode == "CZ") == 2 && copy.Places.Count(p => p.CountryCode == "DE") == 1, "RV-07B: export and import of the dictionary keep countries");
    }

    private static Dictionary<string, JsonObject> Items(NativeCatalog catalog) =>
        catalog.Catalog["placeDictionary"]!["items"]!.AsArray().OfType<JsonObject>().ToDictionary(o => StrictJson.Text(o["id"])!, o => (JsonObject)o.DeepClone());

    private sealed class OldLoadContext(string folder) : AssemblyLoadContext("heritage-1.1.0", isCollectible: true)
    {
        protected override Assembly? Load(AssemblyName name)
        {
            string path = Path.Combine(folder, name.Name + ".dll");
            return File.Exists(path) ? LoadFromAssemblyPath(path) : null;
        }
    }
}
