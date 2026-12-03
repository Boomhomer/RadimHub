using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static Checks;

/// <summary>Blok 6a: měření délek hodnot ve workeru, uložení v katalogu a provázání s retencí snapshotů.</summary>
internal static class ValueLengthChecks
{
    private const string Feed = "/Element:0:4:feed", Record = Feed + "/Element:0:1:r";

    internal static async Task Run(string root, WorkerClient worker)
    {
        string directory = Path.Combine(root, "catalog");
        var catalog = new FeedCatalog(directory);
        string xml = Path.Combine(root, "lengths.xml");
        await File.WriteAllTextAsync(xml, "<feed><r id='😀ab'><name>x😀</name><name>12345</name><d>hi<i>there</i>!<!--komentář--></d></r>" +
            "<r id='z'><d><![CDATA[c]]></d></r></feed>");
        var feed = new Feed(Guid.NewGuid(), "Délky", [new(Guid.NewGuid(), SourceKind.File, xml)], []);
        catalog.SaveFeed(feed);
        var acquirer = new FeedAcquirer(catalog, worker);
        var first = await acquirer.AcquireAsync(feed.Id);
        var mapper = new FeedMapping(catalog, worker);
        That(catalog.ReadValueLengths(first.Hash) == null, "no measurement before analysis");
        await mapper.ProfileSnapshotAsync(feed.Id, first.AcquisitionId!.Value);
        var lengths = catalog.ReadValueLengths(first.Hash) ?? throw new InvalidOperationException("lengths missing after analysis");
        That(lengths[Record + "/Attribute:0:2:id"] is { Text: 3, Deep: 3 } &&
            lengths[Record + "/Element:0:4:name"] is { Text: 5, Deep: 5 } &&
            lengths[Record + "/Element:0:1:d"] is { Text: 3, Deep: 8 } &&
            lengths[Record] is { Text: 0, Deep: 15 } && lengths[Feed] is { Text: 0, Deep: 16 },
            "worker transports code point lengths for attributes, direct text and string value");
        Console.WriteLine("PASS worker structure analysis stores value lengths");

        // Starší analýza bez měření: struktura je v cache, délky doměří samostatný průchod.
        catalog.Use(s => { s.Exec("DELETE FROM StructureValueLengths WHERE hash=$p0", first.Hash); return true; });
        await mapper.ProfileSnapshotAsync(feed.Id, first.AcquisitionId!.Value);
        That(catalog.ReadValueLengths(first.Hash) == null, "cached structure does not invent lengths");
        var measured = await mapper.MeasureValueLengthsAsync(feed.Id, first.AcquisitionId!.Value);
        That(measured[Record + "/Element:0:1:d"] is { Text: 3, Deep: 8 } && catalog.ReadValueLengths(first.Hash)!.Count == measured.Count,
            "explicit measurement of an older snapshot");
        Console.WriteLine("PASS explicit measurement of a snapshot analysed without lengths");

        // Retence: nový snapshot nahradí starý, údržba smaže jeho soubor a s ním i měření.
        await File.WriteAllTextAsync(xml, "<feed><r id='a'><name>novější</name></r></feed>");
        var second = await acquirer.AcquireAsync(feed.Id);
        await mapper.ProfileSnapshotAsync(feed.Id, second.AcquisitionId!.Value);
        That(second.Hash != first.Hash && catalog.ReadValueLengths(second.Hash) != null, "second snapshot measured");
        await catalog.MaintainAsync(feed.Id, new(1, 0, 1), acquirer, default);
        That(catalog.Use(s => Equals(s.One("SELECT state FROM SnapshotFiles WHERE hash=$p0", first.Hash), "Missing"), false),
            "retention removed the older snapshot file");
        That(catalog.ReadValueLengths(first.Hash) == null && catalog.ReadValueLengths(second.Hash) != null,
            "retention deletes measurements of removed snapshots only");
        catalog.Use(s =>
        {
            s.Exec("INSERT INTO StructureValueLengths VALUES($p0,$p1,$p2,1,1)", first.Hash, ValueLength.Algorithm, Feed);
            return true;
        });
        That(catalog.ReadValueLengths(first.Hash) == null, "no measurement is stored for a missing snapshot");
        Console.WriteLine("PASS value lengths follow snapshot retention");

        // Migrace z verze 12 vytvoří tabulku i triggery a nemění ostatní data.
        catalog.Use(s =>
        {
            s.Exec("""
                DROP TRIGGER StructureValueLengthsRetention; DROP TRIGGER StructureValueLengthsAvailable;
                DROP TABLE StructureValueLengths; PRAGMA user_version=12;
                """);
            return true;
        });
        var migrated = new FeedCatalog(directory);
        That(migrated.Use(s => (long)s.One("PRAGMA user_version")! == 13 &&
            (long)s.One("SELECT count(*) FROM sqlite_master WHERE name LIKE 'StructureValueLengths%'")! == 3, false),
            "migration 12 to 13 creates table and retention triggers");
        That(migrated.ReadValueLengths(second.Hash) == null && migrated.MappingStructure(feed.Id, second.Hash) != null,
            "existing structure history survives without measurements");
        Console.WriteLine("PASS catalog migration 12 to 13");

        // Běžná aktualizace archivuje strukturu přes indexaci; měření se uloží ve stejné transakci jako generace.
        await File.WriteAllTextAsync(xml, "<feed><r id='b'><name>indexovaná hodnota</name></r></feed>");
        var third = await new FeedAcquirer(migrated, worker).AcquireAsync(feed.Id);
        That(migrated.ReadValueLengths(third.Hash) == null, "new snapshot not measured yet");
        await new FeedIndex(migrated, worker).BuildAsync(feed.Id, new(IndexMode.Structural));
        That(migrated.ReadValueLengths(third.Hash) is { } indexed && indexed[Record + "/Element:0:4:name"] is { Text: 18, Deep: 18 },
            "structural indexing stores value lengths");
        Console.WriteLine("PASS indexing stores value lengths with the generation");
    }
}
