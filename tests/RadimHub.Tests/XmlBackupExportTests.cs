using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using RadimHub.Backup;
using RadimHub.ImageDownloading;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

internal static class XmlBackupExportTests
{
    internal static void Register(Action<string, Action> run)
    {
        run("SPB-07D.2 all properties on portable and live input types are classified", XmlBackupContract.CheckClassification);
        run("SPB-07D.2 absent, explicit null, empty collections and workspace v1", MissingAndEmpty);
        run("SPB-07D.2 cold v14 round trip preserves complete author graph and saved workspace", AuthorGraph);
        run("SPB-07D.2 reads committed WAL with saved workspace and creates no module files", WalSnapshot);
        run("SPB-07D.2 unsupported, corrupt and inaccessible stores fail before publication", InvalidStores);
        run("SPB-07D.2 removes confidential source state and requires exact local text review", SourceAndApproval);
        run("SPB-07D.2 refuses prohibited text and excludes sensitive values from failure messages", SensitiveText);
        run("SPB-07D.2 validates reference closure, policy keys and portable JSON shape", InvalidGraph);
        run("SPB-07D.2 catalog above 4 MiB remains complete at the current envelope budget", LargeCatalog);
        run("SPB-07D.2.1 detects catalog creation after an absent open with saved workspace", CatalogAppearsWithWorkspace);
        run("SPB-07D.2.1 resolves local bindings in the saved feed scope and policy revision", ScopedLocalBindings);
        run("SPB-07D.2.1 distinguishes missing semantic definitions from explicit local bindings", MissingSemanticDefinition);
    }

    private sealed class Fixture : IDisposable
    {
        internal Fixture()
        {
            var parent = Path.GetFullPath("artifacts/spb-07d2/tests");
            Directory.CreateDirectory(parent);
            Root = Path.Combine(parent, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Root);
        }

        internal string Root { get; }
        internal string Module => Path.Combine(Root, "xml");
        internal string Catalog => Path.Combine(Module, "library", "feed.db");
        internal string Workspace => Path.Combine(Module, "workspace.json");
        internal string Backup => Path.Combine(Root, "configuration.json");
        internal FeedCatalog CreateCatalog() => new(Module);

        internal SqliteConnection OpenCatalog()
        {
            var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            { DataSource = Catalog, Pooling = false, ForeignKeys = true }.ToString());
            connection.Open();
            return connection;
        }

        internal void SaveWorkspace(int schema = 2, string? group = null, SearchPreferences? search = null, WorkLayout? layout = null)
        {
            Directory.CreateDirectory(Module);
            File.WriteAllBytes(Workspace, JsonSerializer.SerializeToUtf8Bytes(
                new { schemaVersion = schema, section = "Overview", group, search, layout }));
        }

        internal JsonElement Export(bool approved = true, string? output = null)
        {
            var fingerprint = approved ? XmlFeedExplorerBackup.Review(Module).Fingerprint : null;
            var engine = Engine(fingerprint);
            string path = output ?? Backup;
            engine.ExportManualAsync(path).GetAwaiter().GetResult();
            return engine.ValidateFile(path).Components.Single().Payload;
        }

        internal BackupEngine Engine(string? fingerprint = null) =>
            new(new([XmlFeedExplorerBackup.Create(Module, fingerprint)]));

        public void Dispose() => Directory.Delete(Root, recursive: true);
    }

    private static void Assert(bool condition, string message = "Synthetic backup assertion failed")
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static string Failure(Action action)
    {
        try { action(); }
        catch (BackupExportException error) { return error.ToString(); }
        catch (InvalidDataException error) { return error.ToString(); }
        catch (IOException error) { return error.ToString(); }
        throw new InvalidOperationException("The backup operation was expected to fail.");
    }

    private static void Sql(SqliteConnection connection, string sql, params (string Name, object Value)[] parameters) =>
        Sql(connection, null, sql, parameters);

    private static void Sql(SqliteConnection connection, SqliteTransaction? transaction, string sql,
        params (string Name, object Value)[] parameters)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        command.ExecuteNonQuery();
    }

    private static Feed NewFeed(Guid? group = null) => new(Guid.NewGuid(), "Zkušební zdroj",
        [new(Guid.NewGuid(), SourceKind.File, @"C:\Synthetic\feed.xml")], group is Guid id ? [id] : []);

    private static MappingPlan Plan(params MappingField[] fields) =>
        new("/Element:0:4:root/Element:0:4:item", new(), fields);

    private static JsonElement Catalog(JsonElement payload) => payload.GetProperty("catalog").GetProperty("data");
    private static JsonElement Workspace(JsonElement payload) => payload.GetProperty("workspace").GetProperty("data");

    private static void MissingAndEmpty()
    {
        using var folder = new Fixture();
        var empty = folder.Export(approved: false);
        foreach (var name in new[] { "catalog", "workspace" })
        {
            var part = empty.GetProperty(name);
            Assert(part.GetProperty("state").GetString() == "absent" && !part.TryGetProperty("data", out _));
        }
        Assert(!Directory.Exists(folder.Module));

        folder.CreateCatalog();
        folder.SaveWorkspace(schema: 1, search: new(MatchMode.Exact, false, [], [], null, [], false, 50));
        var present = folder.Export(output: Path.Combine(folder.Root, "second.json"));
        Assert(Catalog(present).GetProperty("feeds").GetArrayLength() == 0);
        var workspace = Workspace(present);
        Assert(workspace.GetProperty("schemaVersion").GetInt32() == 1 &&
            workspace.GetProperty("layout").ValueKind == JsonValueKind.Null &&
            workspace.GetProperty("search").GetProperty("feeds").GetArrayLength() == 0 &&
            workspace.GetProperty("search").GetProperty("field").ValueKind == JsonValueKind.Null);
    }

    private static void AuthorGraph()
    {
        using var folder = new Fixture();
        var catalog = folder.CreateCatalog();
        var group = new FeedGroup(Guid.NewGuid(), "Syntetická skupina");
        catalog.SaveGroup(group);
        var feed = NewFeed(group.Id) with
        {
            Sources = [new(Guid.NewGuid(), SourceKind.File, @"C:\Synthetic\second.xml"),
                       new(Guid.NewGuid(), SourceKind.Http, "https://synthetic.example.org/feed.xml")]
        };
        catalog.SaveFeed(feed);
        var schemaGroup = new SemanticGroup(Guid.NewGuid(), "Rozměry", 0);
        catalog.SaveSemanticGroup(schemaGroup);
        var unit = new UnitTarget(PhysicalQuantity.Mass, "kg");
        var field = new SemanticField(Guid.NewGuid(), schemaGroup.Id, "weight_test", "Váha", "", "weight",
            Interpretation.Number, "kg", false, false, [], 0, PhysicalTarget: unit);
        catalog.SaveSemanticField(field);
        var legacyField = new MappingField(Guid.NewGuid(), "Starší popis", "description",
            Policy: Multiplicity.First, ValueLimit: 2050);
        var normalized = new MappingField(field.Id, "Váha", "weight", "weight", Policy: Multiplicity.First, Type: Interpretation.Number,
            Normalization: new(unit, [], Fixed: new("kg", true)));
        const string ns = "https://synthetic.example.org/schema#";
        var first = catalog.CreateDraft(feed.Id, new($"/Element:{ns.Length}:{ns}4:root/Element:{ns.Length}:{ns}4:item",
            new() { ["p"] = ns }, [legacyField with { Selector = "p:description" }, normalized]));
        var second = catalog.Edit(first.RevisionId, Plan(legacyField with
        {
            Overflow = OverflowPolicy.Omit,
            Transforms = [new(TransformKind.Trim), new(TransformKind.Prefix, "Popis ")]
        }, normalized));
        catalog.SaveEditorDraft(feed.Id, second.RevisionId, second.Plan, []);
        var third = catalog.Edit(second.RevisionId, Plan(legacyField with { Overflow = OverflowPolicy.Stop }, normalized));
        catalog.SaveEditorDraft(feed.Id, third.RevisionId, third.Plan, [legacyField.FieldId]);
        catalog.SaveUpdatePolicy(feed.Id, new(new(IndexMode.Semantic, RevisionId: third.RevisionId, KeyFields: [legacyField.FieldId]),
            UpdateTrigger.Interval, Automatic: true, Retention: new(4, 17)));
        using (var sql = folder.OpenCatalog())
            Sql(sql, "UPDATE MappingRevisions SET definition=$definition WHERE id=$id",
                ("$definition", JsonSerializer.Serialize(first with
                {
                    Confirmed = DateTimeOffset.UtcNow, Evidence = new(Guid.NewGuid(), "synthetic-proof-excluded", 2)
                })), ("$id", first.RevisionId.ToString()));

        var analytics = new AnalyticsPreferences(null, null, null,
            Enrichment: [], Exports: [new(1, Guid.NewGuid(), "Přehled", "viewer", ExportFormat.Xlsx,
                [new("ordinal", "Záznam")])],
            ImageProfiles: [new(1, Guid.NewGuid(), "Ukázka", new(Network: new(AllowPublicHttp: true)))]);
        folder.SaveWorkspace(group: group.Id.ToString(), layout: new(
            new() { ["search"] = new(70, false, false) }, null, LibraryFeed: feed.Id,
            WorkingFeed: new(feed.Id, "synthetic-local-label"), Analytics: analytics));

        string[] files = ModuleFiles(folder);
        var originalCatalogHash = SHA256.HashData(File.ReadAllBytes(folder.Catalog));
        var payload = folder.Export();
        Assert(files.SequenceEqual(ModuleFiles(folder)) && originalCatalogHash.SequenceEqual(SHA256.HashData(File.ReadAllBytes(folder.Catalog))));
        var projected = Catalog(payload);
        var profile = projected.GetProperty("mappingProfiles")[0];
        var revisions = profile.GetProperty("revisions");
        Assert(profile.GetProperty("id").GetGuid() == first.ProfileId && profile.GetProperty("feed").GetGuid() == feed.Id &&
            revisions.EnumerateArray().Select(r => r.GetProperty("id").GetGuid()).SequenceEqual([first.RevisionId, second.RevisionId, third.RevisionId]) &&
            revisions.EnumerateArray().Select(r => r.GetProperty("number").GetInt32()).SequenceEqual([1, 2, 3]));
        var fields = revisions[0].GetProperty("plan").GetProperty("fields");
        Assert(!fields[0].TryGetProperty("overflow", out _) && fields[0].GetProperty("valueLimit").GetInt32() == 2050 &&
            fields[1].GetProperty("normalization").GetProperty("fixed").GetProperty("verified").GetBoolean() &&
            revisions[0].GetProperty("plan").GetProperty("recordPath").GetString() == first.Plan.RecordPath &&
            revisions[1].GetProperty("plan").GetProperty("fields")[0].GetProperty("overflow").GetInt32() == (int)OverflowPolicy.Omit &&
            revisions[2].GetProperty("plan").GetProperty("fields")[0].GetProperty("overflow").GetInt32() == (int)OverflowPolicy.Stop);
        Assert(revisions[0].GetProperty("recordKeys").ValueKind == JsonValueKind.Null &&
            revisions[1].GetProperty("recordKeys").GetArrayLength() == 0 &&
            revisions[2].GetProperty("recordKeys")[0].GetGuid() == legacyField.FieldId);
        Assert(projected.GetProperty("feeds")[0].GetProperty("sources").EnumerateArray().Select(s => s.GetProperty("id").GetGuid())
            .SequenceEqual(feed.Sources.Select(s => s.Id)));
        Assert(projected.GetProperty("updatePolicies")[0].GetProperty("policy").GetProperty("automatic").GetBoolean());
        var saved = Workspace(payload);
        Assert(saved.GetProperty("enrichmentPresets").GetArrayLength() == 0 &&
            saved.GetProperty("imageProfiles")[0].GetProperty("requiresPublicHttpApproval").GetBoolean() &&
            !saved.GetProperty("imageProfiles")[0].GetProperty("settings").GetProperty("network").TryGetProperty("allowPublicHttp", out _));
        Assert(!payload.GetRawText().Contains("synthetic-local-label", StringComparison.Ordinal) &&
            !payload.GetRawText().Contains("synthetic-proof-excluded", StringComparison.Ordinal));
        Assert(payload.GetRawText() == folder.Export(output: Path.Combine(folder.Root, "repeat.json")).GetRawText());
    }

    private static string[] ModuleFiles(Fixture folder) =>
        Directory.GetFiles(folder.Module, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal).ToArray();

    private static void WalSnapshot()
    {
        using var folder = new Fixture();
        var catalog = folder.CreateCatalog();
        var feed = NewFeed();
        catalog.SaveFeed(feed);
        folder.SaveWorkspace(layout: new(null, null, LibraryFeed: feed.Id));
        using var writer = folder.OpenCatalog();
        Sql(writer, "PRAGMA wal_autocheckpoint=0");
        Sql(writer, "UPDATE Feeds SET name='Zapsáno jen do WAL' WHERE id=$id", ("$id", feed.Id.ToString()));
        Assert(File.Exists(folder.Catalog + "-shm") && new FileInfo(folder.Catalog + "-wal").Length > 32);
        var files = ModuleFiles(folder);
        using (var transaction = writer.BeginTransaction())
        {
            Sql(writer, transaction, "UPDATE Feeds SET name='Nepotvrzená změna' WHERE id=$id", ("$id", feed.Id.ToString()));
            var payload = folder.Export();
            Assert(Catalog(payload).GetProperty("feeds")[0].GetProperty("name").GetString() == "Zapsáno jen do WAL" &&
                Workspace(payload).GetProperty("layout").GetProperty("libraryFeed").GetGuid() == feed.Id);
            transaction.Rollback();
        }
        Assert(files.SequenceEqual(ModuleFiles(folder)));
        using var workspaceWriter = File.Open(folder.Workspace, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert(Failure(() => XmlFeedExplorerBackup.Review(folder.Module)).Contains("XmlBackupStorageUnavailable", StringComparison.Ordinal));
    }

    private static void InvalidStores()
    {
        using var folder = new Fixture();
        folder.CreateCatalog();
        foreach (int version in new[] { 12, 13, 15 })
        {
            using (var sql = folder.OpenCatalog()) Sql(sql, $"PRAGMA user_version={version}");
            var files = ModuleFiles(folder);
            Assert(Failure(() => folder.Export(approved: false)).Contains("XmlBackupCatalogVersion", StringComparison.Ordinal) &&
                files.SequenceEqual(ModuleFiles(folder)) && !File.Exists(folder.Backup));
            using var check = folder.OpenCatalog();
            using var command = check.CreateCommand();
            command.CommandText = "PRAGMA user_version";
            Assert(Equals(command.ExecuteScalar(), (long)version));
        }
        File.WriteAllText(folder.Catalog, "synthetic corrupt database");
        var corrupt = File.ReadAllBytes(folder.Catalog);
        Assert(Failure(() => folder.Export(approved: false)).Contains("XmlBackup", StringComparison.Ordinal) &&
            corrupt.SequenceEqual(File.ReadAllBytes(folder.Catalog)) && !File.Exists(folder.Backup));
        Assert(Failure(() => XmlFeedExplorerBackup.Review(@"\\invalid.example.org\not-probed")).Contains("XmlBackup", StringComparison.Ordinal));
    }

    private static void SourceAndApproval()
    {
        using var folder = new Fixture();
        var catalog = folder.CreateCatalog();
        var feed = NewFeed();
        var secret = Guid.NewGuid();
        var source = new Source(Guid.NewGuid(), SourceKind.Http, "https://synthetic.example.org/synthetic-path-key/feed.xml",
            Auth: Authentication.Bearer, PrivateQuery: true, SecretId: secret, ApprovalRequired: true,
            RedirectOrigins: ["https://synthetic.example.net"]);
        feed = feed with { Sources = [source, new(Guid.NewGuid(), SourceKind.Folder, @"\\not-contacted.example.org\Synthetic",
            TrustNetwork: true, ApprovalRequired: true)] };
        catalog.SaveFeed(feed);
        Assert(Failure(() => folder.Export(approved: false)).Contains("XmlBackupReviewRequired", StringComparison.Ordinal) &&
            !File.Exists(folder.Backup));
        string approved = XmlFeedExplorerBackup.Review(folder.Module).Fingerprint;
        catalog.SaveFeed(feed with { Description = "Změněná autorská poznámka" });
        Assert(Failure(() => folder.Engine(approved).ExportManualAsync(folder.Backup).GetAwaiter().GetResult())
            .Contains("XmlBackupReviewRequired", StringComparison.Ordinal) && !File.Exists(folder.Backup));
        var payload = folder.Export();
        string output = payload.GetRawText();
        var sources = Catalog(payload).GetProperty("feeds")[0].GetProperty("sources");
        Assert(sources[0].GetProperty("location").ValueKind == JsonValueKind.Null &&
            sources[0].GetProperty("auth").GetInt32() == (int)Authentication.Bearer &&
            !output.Contains(secret.ToString(), StringComparison.Ordinal) &&
            !output.Contains("synthetic-path-key", StringComparison.Ordinal) && !output.Contains("redirectOrigins", StringComparison.Ordinal) &&
            !output.Contains("approvalRequired", StringComparison.Ordinal) && !output.Contains("trustNetwork", StringComparison.Ordinal));
    }

    private static void SensitiveText()
    {
        using var folder = new Fixture();
        var catalog = folder.CreateCatalog();
        var feed = NewFeed();
        const string marker = "syntheticSensitiveValue";
        catalog.SaveFeed(feed with { Description = "password=" + marker });
        Assert(!Failure(() => XmlFeedExplorerBackup.Review(folder.Module)).Contains(marker, StringComparison.Ordinal));
        catalog.SaveFeed(feed);
        var field = new MappingField(Guid.NewGuid(), "Test", "description",
            Transforms: [new(TransformKind.Replace, "suffix", "token=" + marker)]);
        var revision = catalog.CreateDraft(feed.Id, Plan(field));
        Assert(!Failure(() => XmlFeedExplorerBackup.Review(folder.Module)).Contains(marker, StringComparison.Ordinal));
        catalog.DiscardEditorDraft(revision.RevisionId);
        revision = catalog.CreateDraft(feed.Id, Plan(field with { Selector = "description[@token='" + marker + "']", Transforms = [] }));
        Assert(!Failure(() => XmlFeedExplorerBackup.Review(folder.Module)).Contains(marker, StringComparison.Ordinal));
        catalog.DiscardEditorDraft(revision.RevisionId);
        catalog.CreateDraft(feed.Id, Plan(field with { Transforms = [new(TransformKind.Prefix, "OpaqueText123")] }));
        Assert(Failure(() => folder.Export(approved: false)).Contains("XmlBackupReviewRequired", StringComparison.Ordinal) &&
            !File.Exists(folder.Backup));
    }

    private static void InvalidGraph()
    {
        using var folder = new Fixture();
        var catalog = folder.CreateCatalog();
        var feed = NewFeed();
        catalog.SaveFeed(feed);
        var field = new MappingField(Guid.NewGuid(), "Popis", "description") { Overflow = OverflowPolicy.Omit };
        catalog.CreateDraft(feed.Id, Plan(field));
        var original = folder.Export();
        void Invalid(Action<JsonNode> edit)
        {
            var node = JsonNode.Parse(original.GetRawText())!;
            edit(node);
            Assert(Failure(() => XmlBackupValidation.Read(JsonSerializer.SerializeToElement(node))).Contains("XmlBackup", StringComparison.Ordinal));
        }
        Invalid(node => node["catalog"]!["data"]!["feeds"]![0]!["groups"] = new JsonArray(JsonValue.Create(Guid.NewGuid())));
        Invalid(node => node["catalog"]!["data"]!["feeds"]![0]!["sources"]![0]!["secretId"] = JsonValue.Create(Guid.NewGuid()));
        Invalid(node => node["catalog"]!["data"]!["mappingProfiles"]![0]!["revisions"]![0]!["recordKeys"] =
            new JsonArray(JsonValue.Create(field.FieldId)));
        Invalid(node => node["workspace"]!["data"] = null);
    }

    private static void CatalogAppearsWithWorkspace()
    {
        using var folder = new Fixture();
        folder.SaveWorkspace();
        bool created = false;
        FileStream? Open(string path, FileShare share)
        {
            try { return File.Open(path, FileMode.Open, FileAccess.Read, share); }
            catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
            {
                if (path == folder.Catalog)
                {
                    folder.CreateCatalog();
                    created = true;
                }
                return null;
            }
        }
        Assert(Failure(() => XmlFeedExplorerBackup.Capture(folder.Module, default, Open))
            .Contains("XmlBackupSnapshotChanged", StringComparison.Ordinal));
        Assert(created && File.Exists(folder.Catalog));
        var retry = folder.Export(approved: false);
        Assert(Catalog(retry).GetProperty("feeds").GetArrayLength() == 0 &&
            Workspace(retry).GetProperty("schemaVersion").GetInt32() == 2);
    }

    private static void ScopedLocalBindings()
    {
        using var folder = new Fixture();
        var catalog = folder.CreateCatalog();
        var group = new FeedGroup(Guid.NewGuid(), "Zkušební skupina");
        catalog.SaveGroup(group);
        var first = NewFeed(group.Id);
        var second = NewFeed();
        catalog.SaveFeed(first);
        catalog.SaveFeed(second);
        var sharedId = new MappingField(Guid.NewGuid(), "Lokální klíč", "id", Policy: Multiplicity.First);
        var firstOnly = new MappingField(Guid.NewGuid(), "Lokální popis", "description", Policy: Multiplicity.First);
        var original = catalog.CreateDraft(first.Id, Plan(sharedId));
        var later = catalog.Edit(original.RevisionId, Plan(firstOnly));
        catalog.CreateDraft(second.Id, Plan(sharedId));
        catalog.SaveUpdatePolicy(first.Id, new(new(IndexMode.Semantic, RevisionId: original.RevisionId,
            Fields: [sharedId.FieldId], KeyFields: [sharedId.FieldId])));
        folder.SaveWorkspace(search: new(MatchMode.Exact, false, [], [group.Id], sharedId.FieldId, [], false, 50));
        var payload = folder.Export();
        Assert(Workspace(payload).GetProperty("search").GetProperty("field").GetGuid() == sharedId.FieldId);

        JsonNode Edit(Action<JsonNode> edit)
        {
            var node = JsonNode.Parse(payload.GetRawText())!;
            edit(node);
            return node;
        }
        static JsonNode Search(JsonNode node) => node["workspace"]!["data"]!["search"]!;
        static JsonNode Policy(JsonNode node) => node["catalog"]!["data"]!["updatePolicies"]![0]!;
        void Invalid(Action<JsonNode> edit) => Assert(Failure(() => XmlBackupValidation.Read(
            JsonSerializer.SerializeToElement(Edit(edit)))).Contains("XmlBackupInvalidConfiguration", StringComparison.Ordinal));

        Invalid(node => Search(node)["all"] = true);
        Invalid(node =>
        {
            Search(node)["groups"] = new JsonArray();
            Search(node)["feeds"] = new JsonArray(JsonValue.Create(second.Id));
            Search(node)["field"] = JsonValue.Create(firstOnly.FieldId);
        });
        Invalid(node => Policy(node)["feed"] = JsonValue.Create(second.Id));
        Invalid(node => Policy(node)["policy"]!["definition"]!["revisionId"] = JsonValue.Create(later.RevisionId));
        XmlBackupValidation.Read(JsonSerializer.SerializeToElement(Edit(node =>
        {
            Search(node)["groups"] = new JsonArray();
            Search(node)["feeds"] = new JsonArray(JsonValue.Create(second.Id));
        })));
    }

    private static void MissingSemanticDefinition()
    {
        using var folder = new Fixture();
        var catalog = folder.CreateCatalog();
        var feed = NewFeed();
        catalog.SaveFeed(feed);
        var group = new SemanticGroup(Guid.NewGuid(), "Schéma", 0);
        catalog.SaveSemanticGroup(group);
        var semantic = new SemanticField(Guid.NewGuid(), group.Id, "name", "Název", "", "name",
            Interpretation.Text, "", false, false, [], 0);
        catalog.SaveSemanticField(semantic);
        var local = new MappingField(Guid.NewGuid(), "Lokální", "value");
        catalog.CreateDraft(feed.Id, Plan(
            new(semantic.Id, "Název", "name", "name", Policy: Multiplicity.First), local));
        var payload = folder.Export();
        var catalogPart = Catalog(payload);
        var ids = catalogPart.GetProperty("mappingProfiles")[0].GetProperty("revisions")[0].GetProperty("localFieldIds");
        Assert(ids.GetArrayLength() == 1 && ids[0].GetGuid() == local.FieldId);

        void Invalid(Action<JsonNode> edit)
        {
            var node = JsonNode.Parse(payload.GetRawText())!;
            edit(node["catalog"]!["data"]!);
            Assert(Failure(() => XmlBackupValidation.Read(JsonSerializer.SerializeToElement(node)))
                .Contains("XmlBackupInvalidConfiguration", StringComparison.Ordinal));
        }
        Invalid(node => node["semanticSchema"]!["fields"] = new JsonArray());
        Invalid(node => node["mappingProfiles"]![0]!["revisions"]![0]!["localFieldIds"] =
            new JsonArray(JsonValue.Create(local.FieldId), JsonValue.Create(semantic.Id)));
        Invalid(node => node["mappingProfiles"]![0]!["revisions"]![0]!["localFieldIds"] = new JsonArray());
        folder.SaveWorkspace(layout: new(null, null, Analysis: new(new(Feeds: [feed.Id]), [local.FieldId], [semantic.Id])));
        Assert(Failure(() => XmlFeedExplorerBackup.Review(folder.Module))
            .Contains("XmlBackupInvalidConfiguration", StringComparison.Ordinal));
    }

    private static void LargeCatalog()
    {
        using var folder = new Fixture();
        var catalog = folder.CreateCatalog();
        var feed = NewFeed();
        catalog.SaveFeed(feed);
        var transforms = Enumerable.Range(1, 4).Select(i => new Transform(TransformKind.Prefix, new string((char)('a' + i), 120))).ToArray();
        var fields = Enumerable.Range(1, 12).Select(i => new MappingField(Guid.NewGuid(), "Popis " + i,
            "description" + i, Transforms: transforms)).ToArray();
        var first = catalog.CreateDraft(feed.Id, Plan(fields));
        const int revisions = 510;
        using (var db = folder.OpenCatalog())
        using (var transaction = db.BeginTransaction())
        {
            for (int i = 2; i <= revisions; i++)
            {
                var revision = first with { RevisionId = Guid.NewGuid(), Number = i };
                Sql(db, transaction, "INSERT INTO MappingRevisions VALUES($id,$profile,$number,$definition)",
                    ("$id", revision.RevisionId.ToString()), ("$profile", first.ProfileId.ToString()),
                    ("$number", i), ("$definition", JsonSerializer.Serialize(revision)));
            }
            transaction.Commit();
        }
        var exported = Catalog(folder.Export());
        int bytes = Encoding.UTF8.GetByteCount(exported.GetRawText());
        Console.WriteLine($"Synthetic catalog: {revisions} revisions, {bytes} UTF-8 bytes");
        Assert(bytes > 4 * 1024 * 1024 && exported.GetProperty("mappingProfiles")[0].GetProperty("revisions")
            .EnumerateArray().Select(r => r.GetProperty("number").GetInt32()).SequenceEqual(Enumerable.Range(1, revisions)));
    }
}
