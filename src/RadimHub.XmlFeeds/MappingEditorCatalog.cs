using System.Security.Cryptography;
using System.Text.Json.Serialization;
using RadimHub.XmlProcessing;

namespace RadimHub.XmlFeeds;

public sealed record MappingProfileHead(Guid Profile, Guid Revision, int Number, DateTimeOffset Created, bool Confirmed,
    int Fields, string? EvidenceHash);
public sealed record MappingFeedSummary(Guid Id, string Name, string Groups, MappingProfileHead? Latest,
    MappingProfileHead? Confirmed, int Drafts, Guid? PolicyRevision, Guid? ActiveRevision, Guid? ActiveGeneration,
    string? CurrentHash, bool SnapshotAvailable, bool StructureObserved, bool Review, bool? Compatible);
public sealed record MappingFieldReference(Guid Id, string Key, string Name, string Category, Interpretation Type,
    string Unit, bool Required, bool Multiple, bool Archived, Guid? Previous,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] UnitTarget? PhysicalTarget=null);
public sealed record MappingConfiguration(int Version, MappingPlan Plan, Guid[] Keys, MappingFieldReference[] Fields);
public sealed record MappingStructureEntry(Guid Id, string Hash, DateTimeOffset Created);

public sealed partial class FeedCatalog
{
    public MappingFeedSummary[] ReadMappingFeeds() => Use(s =>
    {
        using var query = s.Command("""
            SELECT f.id,f.name,coalesce((SELECT group_concat(x.name,', ') FROM
                    (SELECT g.name FROM FeedGroupMembers m JOIN FeedGroups g ON g.id=m.grp WHERE m.feed=f.id ORDER BY g.name) x),''),
                r.definition,c.definition,(SELECT count(*) FROM MappingProfiles p JOIN MappingRevisions d ON d.profile=p.id
                    WHERE p.feed=f.id AND json_extract(d.definition,'$.Confirmed') IS NULL),
                json_extract(u.policy,'$.Definition.RevisionId'),g.revision,f.snapshot,
                EXISTS(SELECT 1 FROM FeedAcquisitions a JOIN SnapshotFiles sf ON sf.hash=a.hash
                    WHERE a.feed=f.id AND sf.state='Available'),
                EXISTS(SELECT 1 FROM StructureHistory h WHERE h.feed=f.id AND h.hash=f.snapshot AND h.algorithm=$p0),
                EXISTS(SELECT 1 FROM UpdateAttempts a WHERE a.feed=f.id AND a.result='Review'
                    AND a.id=(SELECT id FROM UpdateAttempts WHERE feed=f.id ORDER BY started DESC LIMIT 1)),
                g.id, (SELECT json_extract(a.report,'$.Compatible') FROM UpdateAttempts a
                    WHERE a.feed=f.id AND json_extract(a.report,'$.Mapping')=c.id AND json_extract(a.report,'$.Hash')=f.snapshot
                        AND json_extract(a.report,'$.Compatible') IS NOT NULL ORDER BY a.started DESC LIMIT 1)
            FROM Feeds f
            LEFT JOIN UpdatePolicies u ON u.feed=f.id
            LEFT JOIN FeedGenerations g ON g.feed=f.id AND g.state='Active'
            LEFT JOIN MappingRevisions r ON r.id=(SELECT v.id FROM MappingProfiles p JOIN MappingRevisions v ON v.profile=p.id
                WHERE p.feed=f.id ORDER BY v.rowid DESC LIMIT 1)
            LEFT JOIN MappingRevisions c ON c.id=coalesce(g.revision,json_extract(u.policy,'$.Definition.RevisionId'),
                (SELECT v.id FROM MappingProfiles p JOIN MappingRevisions v ON v.profile=p.id
                    WHERE p.feed=f.id AND json_extract(v.definition,'$.Confirmed') IS NOT NULL
                    ORDER BY json_extract(v.definition,'$.Confirmed') DESC LIMIT 1))
            ORDER BY f.name
            """, SchemaDiff.Algorithm);
        using var rows = query.ExecuteReader();
        var result = new List<MappingFeedSummary>();
        while (rows.Read())
        {
            MappingProfileHead? Head(int column)
            {
                if (rows.IsDBNull(column)) return null;
                var r = Decode<MappingRevision>(rows.GetString(column));
                return new(r.ProfileId, r.RevisionId, r.Number, r.Created, r.Confirmed != null, r.Plan.Fields.Length, r.Evidence?.Hash);
            }
            Guid? Id(int column) => rows.IsDBNull(column) ? null : rows.GetGuid(column);
            result.Add(new(rows.GetGuid(0), rows.GetString(1), rows.GetString(2), Head(3), Head(4), rows.GetInt32(5),
                Id(6), Id(7), Id(12), rows.IsDBNull(8) ? null : rows.GetString(8), rows.GetBoolean(9), rows.GetBoolean(10),
                rows.GetBoolean(11), rows.IsDBNull(13) ? null : rows.GetBoolean(13)));
        }
        return result.ToArray();
    }, false);

    internal FeedAcquisitionEntry MappingSnapshot(Guid feed, Guid id) => Use(s => MappingSnapshot(s, feed, id), false);

    public FeedAcquisitionEntry? AvailableMappingSnapshot(Guid feed,Guid id)=>Use(s=>
    {
        try { return MappingSnapshot(s,feed,id); }
        catch(InvalidOperationException error) when(error.Message=="NoSnapshot") {return null;}
    },false);

    private static FeedAcquisitionEntry MappingSnapshot(Session s, Guid feed, Guid id)
    {
        using var query = s.Command("""
            SELECT a.hash,a.acquired,n.bytes FROM FeedAcquisitions a JOIN Snapshots n ON n.hash=a.hash
            JOIN SnapshotFiles b ON b.hash=a.hash AND b.state='Available' WHERE a.feed=$p0 AND a.id=$p1
            """, feed.ToString(), id.ToString());
        using var row = query.ExecuteReader();
        if (!row.Read()) throw new InvalidOperationException("NoSnapshot");
        return new FeedAcquisitionEntry(id, row.GetString(0), row.GetDateTimeOffset(1), row.GetInt64(2), "Available");
    }

    public StructureSnapshot? MappingStructure(Guid feed, string hash) => Use(s =>
        s.One("SELECT definition FROM StructureHistory WHERE feed=$p0 AND hash=$p1 AND algorithm=$p2",
            feed.ToString(), hash, SchemaDiff.Algorithm) is string value ? PublicSnapshot(Decode<StructureSnapshot>(value)) : null, false);

    public StructureSnapshot ReadMappingStructure(Guid id) => Use(s => PublicSnapshot(Snapshot(s, id)), false);

    internal StructureSnapshot ObserveCachedMappingStructure(Guid feed,FeedAcquisitionEntry receipt,Guid profile,bool forUpdate)=>Use(s=>
    {
        if(forUpdate) RequireActive(s,feed);
        var stored=Snapshot(s,profile);
        Policy.Check(stored.FeedId==feed && stored.Hash==receipt.Hash && stored.Algorithm==SchemaDiff.Algorithm);
        ObserveAcquisition(s,receipt.Id,stored,null);
        return PublicSnapshot(stored);
    });

    public MappingStructureEntry[] MappingStructures(Guid feed, int offset = 0, int limit = 50)
    {
        if (offset < 0 || limit is < 1 or > 256) throw new ArgumentOutOfRangeException(nameof(limit));
        return Use(s =>
        {
            using var query = s.Command("""
                SELECT id,hash,json_extract(definition,'$.At') FROM StructureHistory
                WHERE feed=$p0 ORDER BY rowid DESC LIMIT $p1 OFFSET $p2
                """, feed.ToString(), limit, offset);
            using var rows = query.ExecuteReader();
            var list = new List<MappingStructureEntry>();
            while (rows.Read()) list.Add(new(rows.GetGuid(0), rows.GetString(1), rows.GetDateTimeOffset(2)));
            return list.ToArray();
        }, false);
    }

    internal StructureSnapshot RecordMappingStructure(Guid feed, FeedAcquisitionEntry receipt, MappingResult result, bool forUpdate) => Use(s =>
    {
        if(forUpdate) RequireActive(s,feed);
        Policy.Check(receipt.Hash == result.Footer.Hash);
        StoreValueLengths(s, receipt.Hash, result.ValueLengths);
        return PublicSnapshot(ObserveVerified(s, feed, receipt.Id, receipt.Hash, result.Structure, null));
    });

    private static Guid[] RecordKeys(Session s, Guid id) =>
        s.One("SELECT fields FROM MappingRecordKeys WHERE revision=$p0", id.ToString()) is string value
            ? Decode<Guid[]>(value) : [];

    public Guid[] ReadMappingKeys(Guid id) => Use(s =>
    {
        var keys = RecordKeys(s, id);
        if (keys.Length > 0 || s.One("SELECT fields FROM MappingRecordKeys WHERE revision=$p0", id.ToString()) != null)
            return keys;
        var r = Revision(s, id);
        var definition = ReadPolicy(s, r.FeedId).Definition;
        return definition.RevisionId == id ? definition.KeyFields ?? [] : [];
    }, false);

    private static bool CanBeRecordKey(MappingField f) => f.Parameters == null && (f.Policy != Multiplicity.All || f.Maximum == 1);

    private static void ValidateEditorPlan(Session s, MappingPlan plan, Guid[] keys, SemanticSchema schema, bool confirming)
    {
        ValidatePlan(s, plan);
        if (keys.Length > 8 || keys.Distinct().Count() != keys.Length ||
            keys.Any(k => !plan.Fields.Any(f => f.FieldId == k && CanBeRecordKey(f)))) throw new InvalidDataException("MappingRecordKey");
        MappingRules.ValidateOverflowKeys(plan, keys);
        var definitions = schema.Fields.ToDictionary(f => f.Id);
        foreach (var binding in plan.Fields)
        {
            if (!definitions.TryGetValue(binding.FieldId, out var f))
            {
                if(binding.Parameters!=null) throw new InvalidDataException("MappingSemanticMismatch");
                continue;
            }
            if(binding.Parameters!=null && f.Key!="parameters") throw new InvalidDataException("MappingSemanticMismatch");
            if (!f.Accepts(binding))
                throw new InvalidDataException("MappingSemanticMismatch");
        }
        if (confirming && schema.Fields.Any(f => !f.Archived && f.Required && plan.Fields.All(b => b.FieldId != f.Id)))
            throw new InvalidDataException("MappingRequired");
    }

    public MappingRevision SaveEditorDraft(Guid feed, Guid? previous, MappingPlan plan, Guid[] keys) => Use(s =>
    {
        var schema = ReadSemanticSchema(s);
        ValidateEditorPlan(s, plan, keys, schema, false);
        var revision = previous is Guid id ? Revision(s, id) : null;
        if (revision != null && revision.FeedId != feed) throw new InvalidDataException("InvalidConfiguration");
        var known = schema.Fields.Select(f => f.Id).ToHashSet();
        if (revision != null) known.UnionWith(revision.Plan.Fields.Select(f => f.FieldId));
        if (plan.Fields.Any(f => !known.Contains(f.FieldId))) throw new InvalidDataException("SemanticConflict");
        if (revision is { Confirmed: null })
        {
            revision = revision with { Plan = plan };
            s.Exec("UPDATE MappingRevisions SET definition=$p1 WHERE id=$p0", revision.RevisionId.ToString(), Pack(revision));
        }
        else
        {
            var profile = revision?.ProfileId ?? Guid.NewGuid();
            var latest = (long)s.One("SELECT coalesce(max(number),0) FROM MappingRevisions WHERE profile=$p0", profile.ToString())!;
            revision = InsertRevision(s, new(profile, Guid.NewGuid(), feed, checked((int)latest + 1), DateTimeOffset.UtcNow, null, plan));
        }
        s.Exec("INSERT OR REPLACE INTO MappingRecordKeys VALUES($p0,$p1)", revision.RevisionId.ToString(), Pack(keys));
        return revision;
    });

    public void DiscardEditorDraft(Guid revision) => Use(s =>
    {
        var draft = Revision(s, revision);
        if (draft.Confirmed != null) throw new InvalidOperationException("MappingConfirmed");
        // A revision waiting for its local confirmation or verification after a restore is kept (SPB-07D.4.4.1).
        if (HasSuspension(s, revision, RestoreSuspensionKind.RevisionConfirmation) ||
            HasSuspension(s, revision, RestoreSuspensionKind.EvidenceVerification))
            throw new InvalidOperationException("RestoreSuspended");
        s.Exec("DELETE FROM MappingRevisions WHERE id=$p0", revision.ToString());
        s.Exec("DELETE FROM MappingProfiles WHERE id=$p0 AND NOT EXISTS(SELECT 1 FROM MappingRevisions WHERE profile=$p0)",
            draft.ProfileId.ToString());
        return true;
    });

    internal MappingPreviewContext PrepareEditorPreview(Guid feed, Guid snapshotId, Guid structureId, MappingPlan plan, Guid[] keys) =>
        Use(s =>
        {
            var schema = ReadSemanticSchema(s);
            ValidateEditorPlan(s, plan, keys, schema, false);
            return EditorPreviewContext(s, feed, snapshotId, structureId, plan, keys, schema);
        }, false);

    private MappingPreviewContext EditorPreviewContext(Session s, Guid feed, Guid snapshotId, Guid structureId,
        MappingPlan plan, Guid[] keys, SemanticSchema schema)
    {
        var receipt = MappingSnapshot(s, feed, snapshotId);
        if (s.One("""
            SELECT 1 FROM StructureHistory WHERE id=$p0 AND feed=$p1 AND hash=$p2 AND algorithm=$p3
                AND json_extract(definition,'$.Complete')=1
            """, structureId.ToString(), feed.ToString(), receipt.Hash, SchemaDiff.Algorithm) == null)
            throw new InvalidDataException("MappingPreviewMismatch");

        var fields = plan.Fields.Select(f => f.FieldId).ToHashSet();
        var configuration = new
        {
            Plan = plan with { Namespaces = plan.Namespaces.OrderBy(p => p.Key, StringComparer.Ordinal).ToDictionary() },
            Keys = keys,
            Definitions = schema.Fields.Where(f => fields.Contains(f.Id)).OrderBy(f => f.Id)
                .Select(f => new { f.Id, f.Type, f.Category, f.Unit, f.Required, f.Multiple, f.Archived, f.Previous }),
            Required = schema.Fields.Where(f => f.Required && !f.Archived).Select(f => f.Id).Order()
        };
        using var digest=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        digest.AppendData(MappingWire.Encode(configuration));
        if(MappingRules.ValueBindings(plan).Any(f=>f.Normalization!=null)) digest.AppendData(MappingWire.Encode(UnitNormalization.InterpretationVersion));
        return new(this, feed, snapshotId, receipt.Hash, structureId,Convert.ToHexString(digest.GetHashAndReset()));
    }

    public MappingRevision ConfirmEditorDraft(Guid id, Guid snapshotId, Guid structureId, MappingPreviewProof? proof,
        CancellationToken cancellation = default) => Use(s =>
    {
        cancellation.ThrowIfCancellationRequested();
        if (proof == null) throw new InvalidOperationException("MappingPreviewRequired");
        var revision = Revision(s, id);
        if (revision.Confirmed != null) throw new InvalidOperationException("MappingConfirmed");
        var keys = RecordKeys(s, id);
        var schema = ReadSemanticSchema(s);
        if (proof.Context != EditorPreviewContext(s, revision.FeedId, snapshotId, structureId, revision.Plan, keys, schema))
            throw new InvalidDataException("MappingPreviewMismatch");
        ValidateEditorPlan(s, revision.Plan, keys, schema, true);
        var structure = Snapshot(s, structureId);
        var paths = structure.Paths.ToDictionary(p => p.Path.Canonical, StringComparer.Ordinal);
        var dependencies = MappingRules.Dependencies(revision.Plan);
        // Záznamová cesta a cesty povinných a klíčových vazeb musí ve snapshotu existovat; volitelné ne.
        if (revision.Plan.Fields.Length == 0 || !paths.ContainsKey(revision.Plan.RecordPath) ||
            revision.Plan.Fields.Any(f => MappingRules.RequiresObservedPaths(f, keys) &&
                dependencies[f.FieldId].Any(p => !paths.ContainsKey(p))))
            throw new InvalidDataException("MappingPathsAbsent");
        var fieldPaths=MappingRules.FieldPaths(revision.Plan);
        var parameterPaths=MappingRules.ParameterPaths(revision.Plan);
        foreach (var binding in MappingRules.ValueBindings(revision.Plan))
        {
            if (!paths.TryGetValue(parameterPaths.TryGetValue(binding.FieldId,out var parameterPath)?parameterPath:fieldPaths[binding.FieldId],
                out var observed)) continue;
            if (MappingRules.HasObservedCardinalityConflict(revision.Plan.RecordPath, binding, observed))
                throw new InvalidDataException("MappingCardinalityConflict");
        }
        cancellation.ThrowIfCancellationRequested();
        return ConfirmRevision(s, id, structureId, revision.Plan.RecordPath);
    });

    public void ConfigureSemanticIndex(Guid id) => Use(s =>
    {
        var r = Revision(s, id);
        if (r.Confirmed == null || r.Evidence == null) throw new InvalidOperationException("MappingNotConfirmed");
        var policy = ReadPolicy(s, r.FeedId);
        var keys = RecordKeys(s, id);
        StorePolicy(s, r.FeedId, policy with
        {
            Definition = new(IndexMode.Semantic, RevisionId: id, Trigram: policy.Definition.Trigram,
                KeyFields: keys.Length > 0 ? keys : policy.Definition.RevisionId == id &&
                    s.One("SELECT 1 FROM MappingRecordKeys WHERE revision=$p0", id.ToString()) == null ? policy.Definition.KeyFields : null)
        });
        return true;
    });

    public string ExportMappingConfiguration(Guid revision)
    {
        var r = LoadRevision(revision);
        var schema = ReadSemanticSchema();
        var fields = r.Plan.Fields.Select(b => schema.Fields.FirstOrDefault(f => f.Id == b.FieldId) ??
            throw new InvalidDataException("MappingLegacyFields")).Select(f => new MappingFieldReference(f.Id, f.Key, f.Name, f.Category,
                f.Type, f.Unit, f.Required, f.Multiple, f.Archived, f.Previous,f.PhysicalTarget)).ToArray();
        ValidatePortableProfile(r.Plan);
        bool modern=fields.Any(f=>f.PhysicalTarget!=null) || r.Plan.Fields.Any(f=>f.Normalization!=null);
        int version=MappingRules.ValueBindings(r.Plan).Any(f=>f.Overflow!=null)?4:
            r.Plan.Fields.Any(ProductParameterLimits.IsCollection)?3:modern?2:1;
        return Pack(new MappingConfiguration(version, r.Plan, ReadMappingKeys(revision), fields));
    }

    private static bool ContainsEndpoint(string value) => value.Contains("://", StringComparison.Ordinal) ||
        value.Contains('\\') || value.Contains("mailto:", StringComparison.OrdinalIgnoreCase);

    internal static void ValidatePortableProfile(MappingPlan plan)
    {
        static bool PortableNamespace(string value)
        {
            if (!value.Contains("://", StringComparison.Ordinal)) return !ContainsEndpoint(value);
            return PortableWebUri(value);
        }

        static bool PortableWebUri(string value)
        {
            return Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" &&
                uri.HostNameType == UriHostNameType.Dns && uri.IdnHost.Contains('.') && !uri.IsLoopback &&
                !new[] { ".local", ".localhost", ".internal", ".lan", ".home", ".corp", ".private", ".test" }
                    .Any(suffix => uri.IdnHost.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) &&
                uri.UserInfo.Length == 0 && uri.Query.Length == 0;
        }
        static bool PortableTransform(Transform transform) =>
            !ContainsEndpoint(transform.Replacement) &&
            (!ContainsEndpoint(transform.Argument) ||
                transform.Kind==TransformKind.Prefix && PortableWebUri(transform.Argument) &&
                !transform.Argument.Contains('#') && !transform.Argument.Contains('\\') &&
                Uri.IsWellFormedUriString(transform.Argument,UriKind.Absolute));

        if (plan.Namespaces.Values.Any(uri => !PortableNamespace(uri)) ||
            plan.Fields.SelectMany(f=>f.Parameters??[]).Any(p=>ContainsEndpoint(p.Unit) || ContainsEndpoint(p.ComparisonKey)) ||
            plan.Fields.Concat(MappingRules.ValueBindings(plan)).Any(f => ContainsEndpoint(f.Name) ||
            ContainsEndpoint(f.Selector) || ContainsEndpoint(f.Separator) ||
            (f.Transforms ?? []).Any(t => !PortableTransform(t)) ||
            f.Normalization is { } units && units.Sources.Any(s=>ContainsEndpoint(s.Selector))))
            throw new InvalidDataException("MappingPrivateConfiguration");
    }

    public MappingConfiguration ReadMappingConfiguration(string json, bool acknowledgePresentation = false,
        bool excludeConflictingFields = false) => Use(s =>
    {
        var config = Decode<MappingConfiguration>(json);
        Policy.Check(config.Version is >=1 and <=4 &&
            (config.Version>=3 || !config.Plan.Fields.Any(ProductParameterLimits.IsCollection)) && (config.Version>=2 ||
            config.Fields.All(f=>f.PhysicalTarget==null) && config.Plan.Fields.All(f=>f.Normalization==null)) &&
            config.Fields.Length == config.Plan.Fields.Length &&
            config.Fields.Select(f => f.Id).ToHashSet().SetEquals(config.Plan.Fields.Select(f => f.FieldId)));
        _=MappingRules.FieldPaths(config.Plan);
        Policy.Check(config.Version==4 || MappingRules.ValueBindings(config.Plan).All(f=>f.Overflow==null));
        MappingRules.ValidateOverflowKeys(config.Plan, config.Keys);
        ValidatePortableProfile(config.Plan);
        var excluded = new HashSet<Guid>();
        bool presentationConflict = false;
        foreach (var foreign in config.Fields)
        {
            var local = FindField(s, foreign.Id);
            if(foreign.PhysicalTarget is { } target && (foreign.Type!=Interpretation.Number || !PhysicalUnits.IsValid(target) ||
                foreign.Unit!=PhysicalUnits.Find(target.UnitId)!.Symbol)) throw new InvalidDataException("SemanticUnitTarget");
            if (local == null || local.Type != foreign.Type || local.Unit != foreign.Unit || local.Category != foreign.Category ||
                local.EffectiveTarget!=(foreign.PhysicalTarget??SemanticField.LegacyTarget(foreign.Type,foreign.Unit)) ||
                local.Multiple != foreign.Multiple || local.Required != foreign.Required || local.Previous != foreign.Previous)
                excluded.Add(foreign.Id);
            else if (local.Key != foreign.Key || local.Name != foreign.Name || local.Archived != foreign.Archived)
                presentationConflict = true;
        }
        if (excluded.Count > 0 && !excludeConflictingFields) throw new InvalidDataException("SemanticConflict");
        if (presentationConflict && !acknowledgePresentation) throw new InvalidDataException("SemanticPresentationConflict");
        if (excluded.Count > 0)
            config = config with
            {
                Plan = config.Plan with { Fields = config.Plan.Fields.Where(f => !excluded.Contains(f.FieldId)).ToArray() },
                Fields = config.Fields.Where(f => !excluded.Contains(f.Id)).ToArray(),
                Keys = config.Keys.Where(k => !excluded.Contains(k)).ToArray()
            };
        ValidateEditorPlan(s, config.Plan, config.Keys, ReadSemanticSchema(s), false);
        return config;
    }, false);
}
