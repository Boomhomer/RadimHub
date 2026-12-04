using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using RadimHub.Backup;
using RadimHub.Restore;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed record XmlCatalogCandidate(RestoreMode Mode, XmlCatalogProjection Projection, ImmutableArray<XmlPathChange> Paths);
internal sealed record XmlWorkspaceCandidate(RestoreMode Mode, XmlWorkspaceProjection Projection, WorkingFeed? WorkingFeed);

internal static partial class XmlRestorePlanDocument
{
    private const int CollectionLimit = 100_000;

    internal static void VerifyPaths(XmlCatalogCandidate catalog, ComponentRestoreValidation confirmation)
    {
        if (catalog.Paths.IsEmpty) return;
        using var encoded = JsonDocument.Parse(confirmation.IdentityMap.AsMemory(),
            new() { AllowDuplicateProperties = false, MaxDepth = BackupLimits.JsonDepth });
        var sources = encoded.RootElement.GetProperty("entries").EnumerateArray()
            .Where(item => item.GetProperty("incoming").GetProperty("kind").GetString() == nameof(XmlItemKind.Source))
            .ToDictionary(item => Identity(item, "incoming", XmlItemKind.Source));
        var chosen = confirmation.Resolutions.Where(row => row.Key is { TargetId: XmlIdentity.CatalogTarget,
                Kind: RestoreConflictKind.Path, RelatedId: null } && row.Choice == RestoreChoice.RemapItemPath)
            .ToDictionary(row => row.Key.ItemId, row => row.Path);
        var projected = (catalog.Projection.Candidate?.Feeds ?? []).SelectMany(feed => feed.Sources).ToDictionary(source => source.Id);
        foreach (var path in catalog.Paths)
        {
            bool individual = chosen.TryGetValue(path.Source.Id, out var selected);
            var after = individual ? selected : confirmation.Paths.Remap(new(path.Before));
            Require(individual == path.Individual && after?.Value == path.After && sources.ContainsKey(path.Source));
            var entry = sources[path.Source];
            var disposition = EnumValue<XmlDisposition>(entry.GetProperty("disposition"));
            if (disposition is XmlDisposition.New or XmlDisposition.Copy or XmlDisposition.UseIncoming)
                Require(projected.TryGetValue(Identity(entry, "result", XmlItemKind.Source).Id, out var source) &&
                    source.Kind != RadimHub.XmlFeeds.SourceKind.Http && source.Location == path.After);
        }
    }

    internal static XmlCatalogCandidate ReadCatalog(ReadOnlyMemory<byte> candidate) => ReadConfirmed(candidate, "catalog",
        ["catalog", "sourceOrders", "requirements", "removals", "protections", "paths"], (document, mode) =>
    {
        var catalog = Part<XmlBackupCatalog>(document, "catalog", BackupLimits.PayloadBytes);
        var orders = Items(document, "sourceOrders", row =>
        {
            Members(row, "feed", "before", "after", "retained");
            var before = Ids(row, "before", 64);
            var after = Ids(row, "after", 64);
            var retained = Ids(row, "retained", 64);
            Require(!after.IsEmpty && retained.All(before.Contains) && after.Skip(after.Length - retained.Length).SequenceEqual(retained));
            return new XmlSourceOrder(Identity(row, "feed", XmlItemKind.Feed), before, after, retained);
        });
        var requirements = Items(document, "requirements", row =>
        {
            Members(row, "kind", "item");
            var kind = EnumValue<XmlLocalRequirementKind>(row.GetProperty("kind"));
            var item = Identity(row, "item", kind switch
            {
                XmlLocalRequirementKind.SourceCompletion => XmlItemKind.Source,
                XmlLocalRequirementKind.FeedEvidence => XmlItemKind.Feed,
                XmlLocalRequirementKind.PolicyActivation => XmlItemKind.Policy,
                _ => XmlItemKind.Revision
            });
            return new XmlLocalRequirement(kind, item);
        });
        var removals = Items(document, "removals", row =>
        {
            Members(row, "blocked", "dependencies", "item");
            var item = Identity(row, "item");
            Require(item.TargetId == XmlIdentity.CatalogTarget && !row.GetProperty("blocked").GetBoolean());
            var dependencies = Items(row, "dependencies", dependency =>
            {
                Members(dependency, "kind", "count");
                var result = new XmlHistoryDependency(EnumValue<XmlHistoryKind>(dependency.GetProperty("kind")),
                    dependency.GetProperty("count").GetInt64());
                Require(!result.Blocking && result.Count > 0);
                return result;
            }, Enum.GetValues<XmlHistoryKind>().Length);
            Unique(dependencies.Select(d => d.Kind));
            return new XmlRemoval(item, dependencies);
        });
        var protections = Items(document, "protections", row =>
        {
            Members(row, "feed", "generation", "state", "reasons", "revision", "acquisition", "bodies", "snapshots");
            var reasons = Items(row, "reasons", EnumValue<XmlInvalidationReason>, Enum.GetValues<XmlInvalidationReason>().Length);
            var snapshots = Items(row, "snapshots", value => String(value, 64), 2);
            Require(!reasons.IsEmpty && !snapshots.IsEmpty && snapshots.All(hash => hash.Length == 64 && hash.All(char.IsAsciiHexDigit)));
            Unique(reasons);
            Unique(snapshots);
            return new XmlGenerationProtection(Identity(row, "feed", XmlItemKind.Feed), Id(row.GetProperty("generation")),
                EnumValue<XmlGenerationState>(row.GetProperty("state")), reasons, OptionalId(row.GetProperty("revision")),
                OptionalId(row.GetProperty("acquisition")), Ids(row, "bodies", CollectionLimit), snapshots);
        });
        var paths = Items(document, "paths", row =>
        {
            Members(row, "source", "before", "after", "individual");
            string before = String(row.GetProperty("before"), 8192), after = String(row.GetProperty("after"), 8192);
            Require(new WindowsAbsolutePath(before) != new WindowsAbsolutePath(after) && new WindowsAbsolutePath(after).Value == after);
            return new XmlPathChange(Identity(row, "source", XmlItemKind.Source), before, after, row.GetProperty("individual").GetBoolean());
        });
        Unique(orders.Select(o => o.Feed));
        Unique(requirements);
        Unique(removals.Select(r => r.Item));
        Unique(protections.Select(p => p.Generation));
        Unique(paths.Select(p => p.Source));
        Require(catalog is not null || orders.IsEmpty && requirements.IsEmpty && removals.IsEmpty && protections.IsEmpty && paths.IsEmpty);
        return new XmlCatalogCandidate(mode, new(catalog, [], [], orders, requirements, removals, protections), paths);
    });

    internal static XmlWorkspaceCandidate ReadWorkspace(ReadOnlyMemory<byte> candidate) => ReadConfirmed(candidate, "workspace",
        ["workspace", "workingFeed", "resets", "publicHttpApprovals"], (document, mode) =>
    {
        var workspace = Part<XmlBackupWorkspace>(document, "workspace", XmlFeedExplorerBackup.WorkspaceLimit);
        var selected = document.GetProperty("workingFeed");
        WorkingFeed? working = null;
        if (selected.ValueKind != JsonValueKind.Null)
        {
            Members(selected, "id", "name");
            working = new(Id(selected.GetProperty("id")), String(selected.GetProperty("name"), 256));
        }
        var resets = Items(document, "resets", row =>
        {
            Members(row, "item", "preference", "target", "neutral");
            var item = Identity(row, "item");
            var neutral = EnumValue<XmlPreferenceNeutral>(row.GetProperty("neutral"));
            Require(item.TargetId == XmlIdentity.WorkspaceTarget && neutral != XmlPreferenceNeutral.None);
            return new XmlPreferenceReset(item, String(row.GetProperty("preference"), 1024), Identity(row, "target"), neutral);
        });
        var approvals = Items(document, "publicHttpApprovals", node => IdentityValue(node, XmlItemKind.ImageProfile), 32);
        Unique(resets.Select(r => (r.Item, r.Preference)));
        Unique(approvals);
        Require(workspace is not null || working is null && resets.IsEmpty && approvals.IsEmpty);
        return new XmlWorkspaceCandidate(mode, new(workspace, [], [], resets, approvals), working);
    });

    private static T ReadConfirmed<T>(ReadOnlyMemory<byte> candidate, string target, string[] members, Func<JsonElement, RestoreMode, T> read)
    {
        Require(candidate.Length is > 0 and <= BackupLimits.DocumentBytes);
        try
        {
            using var parsed = JsonDocument.Parse(candidate, new() { AllowDuplicateProperties = false, MaxDepth = BackupLimits.JsonDepth });
            var document = parsed.RootElement;
            Members(document, ["format", "version", "target", "mode", "blocked", "projected", .. members]);
            Require(document.GetProperty("format").GetString() == Format && document.GetProperty("version").GetInt32() == 1 &&
                document.GetProperty("target").GetString() == target && !document.GetProperty("blocked").GetBoolean() &&
                document.GetProperty("projected").GetBoolean());
            return read(document, EnumValue<RestoreMode>(document.GetProperty("mode")));
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or ArgumentException or
            FormatException or KeyNotFoundException or OverflowException)
        {
            throw new InvalidDataException(Format);
        }
    }

    private static T? Part<T>(JsonElement document, string name, int maximum) where T : class
    {
        var part = document.GetProperty(name);
        string? state = part.GetProperty("state").GetString();
        if (state == "absent")
        {
            Members(part, "state");
            return null;
        }
        Require(state == "present");
        Members(part, "state", "data");
        var data = part.GetProperty("data");
        Require(Encoding.UTF8.GetByteCount(data.GetRawText()) <= maximum);
        CheckCollections(data);
        return XmlBackupContract.ReadPart<T>(part).Data;
    }

    private static void CheckCollections(JsonElement node)
    {
        if (node.ValueKind == JsonValueKind.Array)
        {
            Require(node.GetArrayLength() <= CollectionLimit);
            foreach (var item in node.EnumerateArray()) CheckCollections(item);
        }
        else if (node.ValueKind == JsonValueKind.Object)
        {
            Require(node.GetPropertyCount() <= CollectionLimit);
            foreach (var property in node.EnumerateObject()) CheckCollections(property.Value);
        }
    }

    private static ImmutableArray<T> Items<T>(JsonElement document, string name, Func<JsonElement, T> read, int limit = CollectionLimit)
    {
        var rows = document.GetProperty(name);
        Require(rows.GetArrayLength() <= limit);
        return [.. rows.EnumerateArray().Select(read)];
    }

    private static ImmutableArray<Guid> Ids(JsonElement document, string name, int limit)
    {
        var ids = Items(document, name, Id, limit);
        Unique(ids);
        return ids;
    }

    private static void Members(JsonElement document, params string[] exact)
    {
        Require(document.GetPropertyCount() == exact.Length && exact.All(name => document.TryGetProperty(name, out _)));
    }

    private static XmlIdentity Identity(JsonElement row, string name, XmlItemKind? expected = null) =>
        IdentityValue(row.GetProperty(name), expected);

    private static XmlIdentity IdentityValue(JsonElement row, XmlItemKind? expected)
    {
        var kind = EnumValue<XmlItemKind>(row.GetProperty("kind"));
        Require(expected is null || kind == expected);
        Members(row, kind switch
        {
            XmlItemKind.Category => ["kind", "id", "key"],
            XmlItemKind.LocalBinding or XmlItemKind.Policy => ["kind", "id", "owner"],
            _ => ["kind", "id"]
        });
        Guid id = Id(row.GetProperty("id"));
        var identity = kind switch
        {
            XmlItemKind.Category => XmlIdentity.Category(String(row.GetProperty("key"), 64)),
            XmlItemKind.LocalBinding => XmlIdentity.LocalBinding(Id(row.GetProperty("owner")), id),
            XmlItemKind.Policy => XmlIdentity.Policy(Id(row.GetProperty("owner"))),
            XmlItemKind.Workspace => XmlIdentity.Workspace,
            _ => new XmlIdentity(kind, id)
        };
        Require(identity.Id == id);
        return identity;
    }

    private static T EnumValue<T>(JsonElement value) where T : struct, Enum =>
        Enum.TryParse<T>(value.GetString(), out var parsed) && Enum.IsDefined(parsed) && parsed.ToString() == value.GetString()
            ? parsed : throw new InvalidDataException(Format);

    private static Guid? OptionalId(JsonElement value) => value.ValueKind == JsonValueKind.Null ? null : Id(value);

    private static Guid Id(JsonElement value) =>
        Guid.TryParseExact(value.GetString(), "D", out var id) && id != Guid.Empty ? id : throw new InvalidDataException(Format);

    private static string String(JsonElement value, int limit) => value.GetString() is { Length: > 0 } text && text.Length <= limit
        ? text : throw new InvalidDataException(Format);

    private static void Unique<T>(IEnumerable<T> values)
    {
        var seen = new HashSet<T>();
        Require(values.All(seen.Add));
    }

    private static void Require(bool condition)
    {
        if (!condition) throw new InvalidDataException(Format);
    }
}
