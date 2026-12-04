using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.Restore;
using static XmlRestoreFixture;
using ArchiveKind = RadimHub.XmlFeeds.ArchiveKind;
using Authentication = RadimHub.XmlFeeds.Authentication;
using FeedCatalog = RadimHub.XmlFeeds.FeedCatalog;
using IndexDefinition = RadimHub.XmlFeeds.IndexDefinition;
using IndexMode = RadimHub.XmlProcessing.IndexMode;
using MappingField = RadimHub.XmlProcessing.MappingField;
using MappingPlan = RadimHub.XmlProcessing.MappingPlan;
using SemanticGroup = RadimHub.XmlFeeds.SemanticGroup;
using SourceKind = RadimHub.XmlFeeds.SourceKind;
using UpdatePolicy = RadimHub.XmlFeeds.UpdatePolicy;
using UpdateTrigger = RadimHub.XmlFeeds.UpdateTrigger;

/// <summary>
/// SPB-07D.3.4: replace of the catalog and protection of history. The block implements <c>IXmlCatalogReplace</c> in <c>src/Modules/XmlFeedExplorer/XmlRestoreReplace.cs</c> and
/// registers its tests here, on the shared fixtures in <see cref="XmlRestoreFixture"/>.
/// </summary>
internal static class XmlRestoreReplaceTests
{
    private static readonly Guid SourceB = Id(24), SourceC = Id(25), SecondRevision = Id(35);
    private static readonly Guid Active = Id(500), Body = Id(501), Candidate = Id(502), Acquisition = Id(510);
    private static readonly string ActiveHash = new('a', 64), CandidateHash = new('b', 64), SuccessHash = new('c', 64);
    private static readonly IXmlHistoryDependencies None = XmlHistoryDependencies.None;

    internal static void Register(Action<string, Action> run)
    {
        run("SPB-07D.3.4 replace follows the incoming catalog and keeps equal and kept local objects", ReplaceExisting);
        run("SPB-07D.3.4 an absent part keeps the catalog and a present empty part removes every local item", AbsentAndEmpty);
        run("SPB-07D.3.4 removal lists its scope and local history blocks it", HistoryBlocksRemoval);
        run("SPB-07D.3.4 semantic fields and revisions keep their historical meaning", HistoricalMeaning);
        run("SPB-07D.3.4 references are remapped and a repeated replace is idempotent and deterministic", Remapping);
        run("SPB-07D.3.4 changed source, mapping, keys or definition invalidate and protect current generations", GenerationInvalidation);
        run("SPB-07D.3.4 new and changed configuration waits for local completion and activation", LocalActivation);
        run("SPB-07D.3.4 history is read from a consistent read-only v14 snapshot", CatalogHistory);
    }

    private static void Assert(bool condition, string message = "XML restore replace assertion failed")
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static string Failure(Action action)
    {
        try { action(); }
        catch (Exception error) when (error is InvalidOperationException or InvalidDataException) { return error.Message; }
        throw new InvalidOperationException("The operation was expected to fail.");
    }

    private static RestoreResolution Choose(ConflictKey key, RestoreChoice choice, string? name = null, Guid? id = null) =>
        new(key, choice, name, id);

    private static string Describe(IEnumerable<RestoreConflict> conflicts) =>
        string.Join("; ", conflicts.Select(c => $"{c.Key} {c.Description}"));

    // Analyses and replaces; a candidate without conflicts must pass the domain validation of the portable model.
    private static XmlCatalogProjection Replace(XmlRestoreFixture local, XmlRestoreFixture incoming, IXmlHistoryDependencies history,
        params RestoreResolution[] decisions)
    {
        var analysis = Analyze(local, incoming, RestoreMode.Replace, decisions);
        Assert(analysis.ConflictsOf(XmlIdentity.CatalogTarget).IsEmpty, "Analysis conflicts: " + Describe(analysis.Conflicts));
        var projection = new XmlRestoreReplace().Replace(analysis, local.Payload().Catalog.Data, incoming.Payload().Catalog.Data, history);
        if (projection.Conflicts.IsEmpty && projection.Candidate is { } candidate)
            XmlBackupValidation.Check(new(new(XmlBackupState.present, candidate), new(XmlBackupState.absent)));
        return projection;
    }

    private static void Clean(XmlCatalogProjection projection) =>
        Assert(projection.Conflicts.IsEmpty, "Unexpected conflicts: " + Describe(projection.Conflicts));

    private static RestoreChangeKind Change(XmlCatalogProjection projection, XmlIdentity identity) =>
        projection.Changes.Single(change => change.ItemId == identity.ConflictId).Kind;

    private static bool Unchanged(XmlCatalogProjection projection) =>
        projection.Changes.All(change => change.Kind == RestoreChangeKind.Preserved);

    private static bool Requires(XmlCatalogProjection projection, XmlLocalRequirementKind kind, XmlIdentity item) =>
        projection.Requirements.Contains(new(kind, item));

    private static string Canonical(object? value) => XmlRestoreGraph.Canonical(value);

    private static XmlBackupCatalog CatalogOf(XmlRestoreFixture fixture) => fixture.Payload().Catalog.Data!;

    private static ConflictKey Removal(XmlIdentity item) => new(XmlIdentity.CatalogTarget, item.ConflictId, RestoreConflictKind.Reference);

    // Everything a projection states, as text, to compare runs.
    private static string Text(XmlCatalogProjection projection) => string.Join("\n",
        Canonical(projection.Candidate),
        string.Join(";", projection.Changes),
        string.Join(";", projection.Conflicts),
        string.Join(";", projection.SourceOrders.Select(order => $"{order.Feed}:{string.Join(",", order.Before)}>{string.Join(",", order.After)}/{string.Join(",", order.Retained)}")),
        string.Join(";", projection.Requirements),
        string.Join(";", projection.Removals.Select(removal => $"{removal.Item}:{string.Join(",", removal.Dependencies)}")),
        string.Join(";", projection.Protections.Select(Text)));

    private static string Text(XmlGenerationProtection protection) =>
        $"{protection.Feed}/{protection.Generation}/{protection.State}/{string.Join(",", protection.Reasons)}/{protection.Revision}/" +
        $"{protection.Acquisition}/{string.Join(",", protection.Bodies)}/{string.Join(",", protection.Snapshots)}";

    private static XmlBackupSource NewSource(Guid id, string pattern = "feed.xml") =>
        new(id, SourceKind.File, @"C:\Synthetic\feed.xml", ArchiveKind.None, null, pattern, false, Authentication.None, false);

    private static XmlHistoryDependencies History(params (XmlIdentity Item, XmlHistoryKind Kind, long Count)[] counts) =>
        new(counts, [], []);

    // Two current generations of the base feed: the active one shares bodies of an older generation.
    private static XmlHistoryDependencies Generations(params (XmlIdentity Item, XmlHistoryKind Kind, long Count)[] counts) => new(counts,
        [
            (Feed, new XmlCurrentGeneration(Active, XmlGenerationState.Active, Revision, ActiveHash, Acquisition, [Body])),
            (Feed, new XmlCurrentGeneration(Candidate, XmlGenerationState.Ready, Revision, CandidateHash, null, []))
        ],
        [(Feed, SuccessHash)]);

    private static void ReplaceExisting()
    {
        var local = Base();
        local.Groups.Add(new(Id(70), "Skupina"));
        local.Feeds.Add(NewFeed(OtherFeed, OtherSource, "Druhý") with { Groups = [Id(70)] });
        var incoming = Base();
        incoming.Feeds[0] = incoming.Feeds[0] with { Name = "Nový název" };
        incoming.Categories.Add(new("barva", "Barva", []));
        incoming.Fields.Add(Field(Id(12), "kod") with { Category = "barva" });
        var replaced = Replace(local, incoming, None);
        Clean(replaced);
        var candidate = replaced.Candidate!;

        // The result is the incoming catalog; equal local objects stay the same objects.
        Assert(Canonical(candidate) == Canonical(CatalogOf(incoming)));
        Assert(ReferenceEquals(candidate.MappingProfiles[0].Revisions[0], local.Profiles[0].Revisions[0]) &&
            ReferenceEquals(candidate.UpdatePolicies[0], local.Policies[0]) && ReferenceEquals(candidate.Feeds[0].Sources[0], local.Feeds[0].Sources[0]));
        Assert(Change(replaced, Identity(XmlItemKind.Feed, Feed)) == RestoreChangeKind.Changed &&
            Change(replaced, Identity(XmlItemKind.Revision, Revision)) == RestoreChangeKind.Preserved &&
            Change(replaced, Identity(XmlItemKind.Field, Id(12))) == RestoreChangeKind.Added &&
            Change(replaced, XmlIdentity.Category("barva")) == RestoreChangeKind.Added);
        // Local items missing from the incoming catalog are removed, and each removal is listed.
        XmlIdentity[] removed = [Identity(XmlItemKind.Group, Id(70)), Identity(XmlItemKind.Feed, OtherFeed), Identity(XmlItemKind.Source, OtherSource)];
        Assert(removed.All(item => Change(replaced, item) == RestoreChangeKind.Removed));
        Assert(replaced.Removals.Select(removal => removal.Item).SequenceEqual(removed) && replaced.Removals.All(removal => removal.Dependencies.IsEmpty));
        Assert(replaced.Changes.Count(change => change.Kind != RestoreChangeKind.Preserved) == 6);
        // A presentation change is no evidence change.
        Assert(replaced.Requirements.IsEmpty && replaced.SourceOrders.IsEmpty && replaced.Protections.IsEmpty);

        // A kept item stays the local object; items the incoming catalog lists in the same order follow its order.
        var kept = Replace(local, incoming, None, Choose(Key(Identity(XmlItemKind.Feed, Feed), RestoreConflictKind.Identity), RestoreChoice.KeepLocal));
        Clean(kept);
        Assert(ReferenceEquals(kept.Candidate!.Feeds.Single(), local.Feeds[0]) && Change(kept, Identity(XmlItemKind.Feed, Feed)) == RestoreChangeKind.Preserved);

        // The replace refuses another mode, a blocked analysis and parts the analysis was not computed from.
        var localCatalog = CatalogOf(local);
        Assert(Failure(() => new XmlRestoreReplace().Replace(Analyze(local, incoming), localCatalog, CatalogOf(incoming), None)) == "XmlRestoreReplaceMode");
        var changedRevision = Base();
        changedRevision.Profiles[0] = new(Profile, Feed, [NewRevision(Revision, 1, Semantic(NameField, "Jiný název"))]);
        Assert(Failure(() => new XmlRestoreReplace().Replace(Analyze(local, changedRevision, RestoreMode.Replace), localCatalog,
            CatalogOf(changedRevision), None)) == "XmlRestoreReplaceBlocked");
        Assert(Failure(() => new XmlRestoreReplace().Replace(Analyze(local, incoming, RestoreMode.Replace), CatalogOf(incoming),
            CatalogOf(incoming), None)) == "XmlRestoreReplaceMismatch");
        Assert(Failure(() => new XmlRestoreReplace().Replace(Analyze(local, incoming, RestoreMode.Replace), localCatalog, null, None))
            == "XmlRestoreReplaceMismatch");
    }

    private static void AbsentAndEmpty()
    {
        var local = Base();
        var localCatalog = CatalogOf(local);
        var absent = new XmlRestoreFixture { CatalogAbsent = true };
        var history = Generations((Identity(XmlItemKind.Feed, Feed), XmlHistoryKind.Generation, 2));

        // An absent part carries no content: the local catalog stays, even with history, and a missing one stays missing.
        var kept = new XmlRestoreReplace().Replace(Analyze(local, absent, RestoreMode.Replace), localCatalog, null, history);
        Assert(ReferenceEquals(kept.Candidate, localCatalog) && Unchanged(kept) && kept.Changes.Length > 0);
        Assert(kept.Conflicts.IsEmpty && kept.Removals.IsEmpty && kept.Protections.IsEmpty && kept.Requirements.IsEmpty);
        var none = new XmlRestoreReplace().Replace(Analyze(new XmlRestoreFixture { CatalogAbsent = true }, absent, RestoreMode.Replace), null, null, None);
        Assert(none.Candidate is null && none.Changes.IsEmpty);

        // A present empty part asks to empty the catalog: every local item is removed and listed.
        var empty = new XmlRestoreFixture();
        empty.SchemaGroups.Clear();
        var emptied = Replace(local, empty, None);
        Clean(emptied);
        Assert(emptied.Candidate is { Feeds.Length: 0, Groups.Length: 0, MappingProfiles.Length: 0, UpdatePolicies.Length: 0 } candidate &&
            candidate.SemanticSchema is { Categories.Length: 0, Groups.Length: 0, Fields.Length: 0 });
        Assert(emptied.Changes.Length == 8 && emptied.Changes.All(change => change.Kind == RestoreChangeKind.Removed && change.AfterName is null));
        Assert(emptied.Removals.Length == 8 && !emptied.Removals.Any(removal => removal.Blocked));
        Assert(emptied.Requirements.IsEmpty && emptied.Protections.IsEmpty);

        // With history the same request is blocked for the item that has it; nothing else changes.
        var blocked = Replace(local, empty, history);
        Assert(blocked.Conflicts.Single().Key == Removal(Identity(XmlItemKind.Feed, Feed)));
        Assert(Canonical(blocked.Candidate) == Canonical(emptied.Candidate) && blocked.Removals.Single(removal => removal.Blocked).Item.Id == Feed);
        // Also a missing local catalog with an empty part stays an empty, valid result.
        var created = Replace(new XmlRestoreFixture { CatalogAbsent = true }, empty, None);
        Clean(created);
        Assert(created.Candidate is { Feeds.Length: 0 } && created.Changes.IsEmpty);
    }

    private static void HistoryBlocksRemoval()
    {
        var local = Base();
        local.Feeds.Add(NewFeed(OtherFeed, OtherSource, "Druhý"));
        local.Profiles[0] = local.Profiles[0] with
        {
            Revisions = [.. local.Profiles[0].Revisions, NewRevision(SecondRevision, 2, Semantic(NameField))]
        };
        var incoming = Base();
        XmlIdentity otherFeed = Identity(XmlItemKind.Feed, OtherFeed), otherSource = Identity(XmlItemKind.Source, OtherSource),
            second = Identity(XmlItemKind.Revision, SecondRevision);

        // Without history the removals are listed and allowed.
        var free = Replace(local, incoming, None);
        Clean(free);
        Assert(free.Removals.Select(removal => removal.Item).SequenceEqual([otherFeed, otherSource, second]));
        Assert(free.Candidate!.Feeds.Single().Id == Feed && free.Candidate.MappingProfiles.Single().Revisions.Single().Id == Revision);

        // History blocks the removal of its item; a source's validator and permissions are listed but are no history.
        var history = History((otherFeed, XmlHistoryKind.Generation, 2), (otherFeed, XmlHistoryKind.Acquisition, 3),
            (second, XmlHistoryKind.Confirmation, 1), (otherSource, XmlHistoryKind.Validator, 1), (otherSource, XmlHistoryKind.Permission, 1));
        var blocked = Replace(local, incoming, history);
        Assert(blocked.Conflicts.Select(conflict => conflict.Key).SequenceEqual([Removal(otherFeed), Removal(second)]), Describe(blocked.Conflicts));
        Assert(blocked.Conflicts[0].Description.Contains("generace: 2, akvizice: 3", StringComparison.Ordinal));
        var source = blocked.Removals.Single(removal => removal.Item == otherSource);
        Assert(!source.Blocked && source.Dependencies.SequenceEqual([new(XmlHistoryKind.Validator, 1), new(XmlHistoryKind.Permission, 1)]));
        Assert(blocked.Removals.Single(removal => removal.Item == otherFeed).Dependencies.SequenceEqual(
            [new(XmlHistoryKind.Generation, 2), new(XmlHistoryKind.Acquisition, 3)]));

        // Every kind of history blocks on its own; no decision unblocks it.
        foreach (var kind in new[] { XmlHistoryKind.Generation, XmlHistoryKind.Acquisition, XmlHistoryKind.Snapshot,
            XmlHistoryKind.Observation, XmlHistoryKind.Operation, XmlHistoryKind.Confirmation })
            Assert(Replace(local, incoming, History((otherFeed, kind, 1))).Conflicts.Single().Key == Removal(otherFeed), kind.ToString());
        foreach (var choice in new[] { RestoreChoice.KeepLocal, RestoreChoice.UseIncoming })
            Assert(Replace(local, incoming, history, Choose(Removal(otherFeed), choice)).Conflicts.Length == 2);

        // A merge of the same file removes nothing, so history never blocks it.
        var merged = new XmlRestoreMerge().Merge(Analyze(local, incoming), CatalogOf(local), CatalogOf(incoming), history);
        Assert(merged.Conflicts.IsEmpty && merged.Removals.IsEmpty && Unchanged(merged));
    }

    private static void HistoricalMeaning()
    {
        var local = Base();
        XmlIdentity field = Identity(XmlItemKind.Field, NameField), revision = Identity(XmlItemKind.Revision, Revision);

        // A field with another meaning is never taken over under its ID, not even implicitly by a replace.
        var unit = Base();
        unit.Fields[0] = unit.Fields[0] with { Unit = "ks" };
        var analysis = Analyze(local, unit, RestoreMode.Replace);
        Assert(analysis.Conflicts.Any(conflict => conflict.Key == Key(field, RestoreConflictKind.Identity)) &&
            analysis.Map.Find(field)!.Disposition == XmlDisposition.Unresolved);
        // A copy keeps the incoming meaning apart, but the local field and revision would be removed: their history blocks it.
        RestoreResolution[] copies =
        [
            Choose(Key(field, RestoreConflictKind.Identity), RestoreChoice.CopyIncoming, id: Id(11)),
            Choose(Key(revision, RestoreConflictKind.Identity), RestoreChoice.CopyIncoming, id: Id(34))
        ];
        var history = History((revision, XmlHistoryKind.Generation, 1), (field, XmlHistoryKind.Generation, 1));
        var blocked = Replace(local, unit, history, copies);
        Assert(blocked.Conflicts.Select(conflict => conflict.Key).ToHashSet().SetEquals([Removal(field), Removal(revision)]), Describe(blocked.Conflicts));
        var copied = Replace(local, unit, None, copies);
        Clean(copied);
        Assert(copied.Candidate!.SemanticSchema.Fields.Single() is { Unit: "ks" } copy && copy.Id == Id(11) &&
            copied.Candidate.MappingProfiles.Single().Revisions.Single().Plan.Fields[0].FieldId == Id(11));

        // An author revision is never replaced under its ID: the local revision stays the same object with its references.
        var changed = Base();
        changed.Profiles[0] = new(Profile, Feed, [NewRevision(Revision, 1, Semantic(NameField, "Jiný název"), Local(LocalField))]);
        Assert(Analyze(local, changed, RestoreMode.Replace).Map.Find(revision)!.Disposition == XmlDisposition.Unresolved);
        var kept = Replace(local, changed, history, Choose(Key(revision, RestoreConflictKind.Identity), RestoreChoice.KeepLocal));
        Clean(kept);
        Assert(ReferenceEquals(kept.Candidate!.MappingProfiles.Single().Revisions.Single(), local.Profiles[0].Revisions[0]) && Unchanged(kept));

        // A required field taken over by the replace would break the kept local revision that binds it as optional.
        var required = Base();
        required.Fields[0] = required.Fields[0] with { Required = true };
        required.Profiles[0] = new(Profile, Feed, [NewRevision(Revision, 1, Semantic(NameField) with { Required = true }, Local(LocalField))]);
        var broken = Replace(local, required, None, Choose(Key(revision, RestoreConflictKind.Identity), RestoreChoice.KeepLocal));
        Assert(broken.Conflicts.Single().Key == Key(field, RestoreConflictKind.Reference, revision), Describe(broken.Conflicts));
    }

    private static void Remapping()
    {
        var local = Base();
        var incoming = Base();
        incoming.Feeds[0] = incoming.Feeds[0] with { Name = "Nový název" };
        XmlIdentity feed = Identity(XmlItemKind.Feed, Feed), source = Identity(XmlItemKind.Source, Source),
            profile = Identity(XmlItemKind.Profile, Profile), revision = Identity(XmlItemKind.Revision, Revision);
        RestoreResolution[] decisions =
        [
            Choose(Key(feed, RestoreConflictKind.Identity), RestoreChoice.CopyIncoming, id: Id(60)),
            Choose(Key(source, RestoreConflictKind.Identity, feed), RestoreChoice.CopyIncoming, id: Id(61)),
            Choose(Key(profile, RestoreConflictKind.Identity, feed), RestoreChoice.CopyIncoming, id: Id(62)),
            Choose(Key(revision, RestoreConflictKind.Identity, profile), RestoreChoice.CopyIncoming, id: Id(63))
        ];
        var replaced = Replace(local, incoming, None, decisions);
        Clean(replaced);
        var candidate = replaced.Candidate!;

        // The copied graph references only its own copies; the shared field and schema group stay.
        var copyFeed = candidate.Feeds.Single();
        Assert(copyFeed.Id == Id(60) && copyFeed.Name == "Nový název" && copyFeed.Sources.Single().Id == Id(61));
        var copyProfile = candidate.MappingProfiles.Single();
        var copyRevision = copyProfile.Revisions.Single();
        Assert(copyProfile.Id == Id(62) && copyProfile.Feed == Id(60) && copyRevision.Id == Id(63) && copyRevision.Number == 1);
        Assert(copyRevision.Plan.Fields.Select(binding => binding.FieldId).SequenceEqual([NameField, LocalField]) && copyRevision.LocalFieldIds.SequenceEqual([LocalField]));
        Assert(candidate.UpdatePolicies.Single() is { Feed: var policyFeed } policy && policyFeed == Id(60) && policy.Policy.Definition.RevisionId == Id(63));
        Assert(ReferenceEquals(candidate.SemanticSchema.Fields.Single(), local.Fields[0]));
        // The originals are removed and listed; with history their removal is blocked.
        Assert(replaced.Removals.Select(removal => removal.Item).SequenceEqual(
            [feed, source, profile, XmlIdentity.LocalBinding(Profile, LocalField), revision, XmlIdentity.Policy(Feed)]));
        Assert(Replace(local, incoming, History((revision, XmlHistoryKind.Generation, 1)), decisions).Conflicts.Single().Key == Removal(revision));

        // A repeated replace with the same decisions finds the earlier copies although the originals are gone.
        var applied = From(candidate);
        var again = Replace(applied, incoming, None, decisions);
        Clean(again);
        Assert(Unchanged(again) && again.Removals.IsEmpty && again.Requirements.IsEmpty && again.SourceOrders.IsEmpty && again.Protections.IsEmpty);
        Assert(Canonical(again.Candidate) == Canonical(candidate));
        var analysis = Analyze(applied, incoming, RestoreMode.Replace, decisions);
        Assert(analysis.Map.Find(feed)!.Result == Identity(XmlItemKind.Feed, Id(60)) && analysis.Map.Find(revision)!.Result == Identity(XmlItemKind.Revision, Id(63)) &&
            !analysis.Map.Entries.Any(entry => entry.Disposition is XmlDisposition.New or XmlDisposition.Copy or XmlDisposition.UseIncoming));
        // A merge after the user removed the originals finds the copies too and adds no duplicate.
        var merged = new XmlRestoreMerge().Merge(Analyze(applied, incoming, RestoreMode.Merge, decisions), candidate, CatalogOf(incoming), None);
        Assert(merged.Conflicts.IsEmpty && Unchanged(merged));
        // Without the decisions the original identities are new again: the copies would be removed.
        Assert(Replace(applied, incoming, None).Removals.Any(removal => removal.Item == Identity(XmlItemKind.Feed, Id(60))));

        // The same input gives the same projection, including removals, requirements and protections.
        var history = Generations((revision, XmlHistoryKind.Generation, 1));
        var changed = Base();
        changed.Feeds[0] = changed.Feeds[0] with { Sources = [NewSource(SourceC), NewSource(Source, "other.xml")] };
        Assert(Text(Replace(local, changed, history)) == Text(Replace(Base(), changed, history)));
        Assert(Text(Replace(local, incoming, None, decisions)) == Text(Replace(local, incoming, None, [.. decisions.Reverse()])));
    }

    private static void GenerationInvalidation()
    {
        var local = Base();
        var feed = Identity(XmlItemKind.Feed, Feed);
        var history = Generations();
        XmlCatalogProjection With(Action<XmlRestoreFixture> change)
        {
            var incoming = Base();
            change(incoming);
            var projection = Replace(local, incoming, history);
            Clean(projection);
            return projection;
        }
        XmlInvalidationReason[] Reasons(XmlCatalogProjection projection)
        {
            Assert(projection.Protections.Length == 2, "Both current generations are protected.");
            var reasons = projection.Protections[0].Reasons;
            Assert(projection.Protections[1].Reasons.SequenceEqual(reasons));
            return [.. reasons];
        }

        // Equal configuration and presentation changes keep the current generations.
        Assert(With(_ => { }).Protections.IsEmpty);
        Assert(With(incoming => incoming.Feeds[0] = incoming.Feeds[0] with { Name = "Jiný", UpdateIntervalMinutes = 15 }).Protections.IsEmpty);

        // A changed source: both current generations become historical and protected with what they need.
        var source = With(incoming => incoming.Feeds[0] = incoming.Feeds[0] with { Sources = [NewSource(Source, "other.xml")] });
        Assert(source.Protections.Length == 2 && Reasons(source).SequenceEqual([XmlInvalidationReason.Source]));
        Assert(Text(source.Protections[0]) == Text(new XmlGenerationProtection(feed, Active, XmlGenerationState.Active,
            [XmlInvalidationReason.Source], Revision, Acquisition, [Body], [ActiveHash, SuccessHash])));
        Assert(Text(source.Protections[1]) == Text(new XmlGenerationProtection(feed, Candidate, XmlGenerationState.Ready,
            [XmlInvalidationReason.Source], Revision, null, [], [CandidateHash, SuccessHash])));
        Assert(Reasons(With(incoming => incoming.Feeds[0] = incoming.Feeds[0] with { Fallback = true })).SequenceEqual([XmlInvalidationReason.Source]));

        // A field definition bound by the indexed revision, or another revision of the index.
        Assert(Reasons(With(incoming => incoming.Fields[0] = incoming.Fields[0] with { Name = "Název produktu" }))
            .SequenceEqual([XmlInvalidationReason.Mapping]));
        Assert(Reasons(With(incoming =>
        {
            incoming.Profiles[0] = incoming.Profiles[0] with { Revisions = [.. incoming.Profiles[0].Revisions, NewRevision(SecondRevision, 2, Semantic(NameField))] };
            incoming.Policies[0] = new(Feed, new UpdatePolicy(new IndexDefinition(IndexMode.Semantic, "/Element:0:4:root/Element:0:4:item", RevisionId: SecondRevision)));
        })).SequenceEqual([XmlInvalidationReason.Mapping]));

        // Record keys, the index definition and its budgets.
        Assert(Reasons(With(incoming => incoming.Policies[0] = incoming.Policies[0] with
        {
            Policy = incoming.Policies[0].Policy with { Definition = incoming.Policies[0].Policy.Definition with { KeyFields = [NameField] } }
        })).SequenceEqual([XmlInvalidationReason.RecordKeys]));
        Assert(Reasons(With(incoming => incoming.Policies[0] = incoming.Policies[0] with
        {
            Policy = incoming.Policies[0].Policy with { Definition = incoming.Policies[0].Policy.Definition with { Trigram = true } }
        })).SequenceEqual([XmlInvalidationReason.IndexDefinition]));
        // Triggers, automation and retention are activation, not index content.
        var automatic = With(incoming => incoming.Policies[0] = incoming.Policies[0] with
        {
            Policy = incoming.Policies[0].Policy with { Triggers = UpdateTrigger.Interval, Automatic = true, Retention = new(1, 1) }
        });
        Assert(automatic.Protections.IsEmpty && Requires(automatic, XmlLocalRequirementKind.PolicyActivation, XmlIdentity.Policy(Feed)));
        // A removed explicit policy falls back to the structural domain default.
        var fallback = With(incoming => incoming.Policies.Clear());
        Assert(Reasons(fallback).SequenceEqual([XmlInvalidationReason.Mapping, XmlInvalidationReason.IndexDefinition]));
        Assert(Change(fallback, XmlIdentity.Policy(Feed)) == RestoreChangeKind.Removed &&
            Requires(fallback, XmlLocalRequirementKind.PolicyActivation, XmlIdentity.Policy(Feed)));

        // The merge plans the same protection for the same change, through the shared planner.
        var changed = Base();
        changed.Feeds[0] = changed.Feeds[0] with { Sources = [NewSource(Source, "other.xml")] };
        var merged = new XmlRestoreMerge().Merge(Analyze(local, changed, RestoreMode.Merge,
            Choose(Key(Identity(XmlItemKind.Source, Source), RestoreConflictKind.Identity), RestoreChoice.UseIncoming)),
            CatalogOf(local), CatalogOf(changed), history);
        Assert(merged.Conflicts.IsEmpty && string.Join("|", merged.Protections.Select(Text)) == string.Join("|", source.Protections.Select(Text)));
        // Without current generations nothing is planned.
        Assert(Replace(local, changed, None).Protections.IsEmpty);
    }

    private static void LocalActivation()
    {
        // Into a missing catalog: everything is new and waits for local completion, confirmation and activation.
        var created = Replace(new XmlRestoreFixture { CatalogAbsent = true }, Base(), None);
        Clean(created);
        Assert(created.Changes.All(change => change.Kind == RestoreChangeKind.Added) && created.Removals.IsEmpty);
        Assert(created.Requirements.SequenceEqual(
        [
            new(XmlLocalRequirementKind.SourceCompletion, Identity(XmlItemKind.Source, Source)),
            new(XmlLocalRequirementKind.RevisionConfirmation, Identity(XmlItemKind.Revision, Revision)),
            new(XmlLocalRequirementKind.PolicyActivation, XmlIdentity.Policy(Feed))
        ]));

        // The incoming order replaces the local one; an omitted source is removed and the preview shows both orders.
        var local = Base();
        local.Feeds[0] = local.Feeds[0] with { Fallback = true, Sources = [NewSource(Source), NewSource(SourceB)] };
        var incoming = Base();
        incoming.Feeds[0] = incoming.Feeds[0] with { Fallback = true, Sources = [NewSource(SourceC), NewSource(Source)] };
        var reordered = Replace(local, incoming, Generations());
        Clean(reordered);
        var feed = Identity(XmlItemKind.Feed, Feed);
        Assert(reordered.Candidate!.Feeds.Single().Sources.Select(source => source.Id).SequenceEqual([SourceC, Source]));
        Assert(reordered.SourceOrders.Single() is { } order && order.Feed == feed && order.Before.SequenceEqual([Source, SourceB]) &&
            order.After.SequenceEqual([SourceC, Source]) && order.Retained.IsEmpty);
        Assert(reordered.Removals.Single().Item == Identity(XmlItemKind.Source, SourceB) &&
            Change(reordered, Identity(XmlItemKind.Source, Source)) == RestoreChangeKind.Preserved);
        // The equal local source keeps its local state; the new one and the feed's evidence wait, and so do the
        // confirmation of the revision and the policy.
        Assert(reordered.Requirements.SequenceEqual(
        [
            new(XmlLocalRequirementKind.FeedEvidence, feed),
            new(XmlLocalRequirementKind.SourceCompletion, Identity(XmlItemKind.Source, SourceC)),
            new(XmlLocalRequirementKind.EvidenceVerification, Identity(XmlItemKind.Revision, Revision)),
            new(XmlLocalRequirementKind.PolicyActivation, XmlIdentity.Policy(Feed))
        ]), string.Join("; ", reordered.Requirements));
        Assert(reordered.Protections.Length == 2 && reordered.Protections.All(protection => protection.Reasons.SequenceEqual([XmlInvalidationReason.Source])));

        // An incoming automatic policy stays as authored in the candidate and waits for local activation.
        var automatic = Base();
        automatic.Policies[0] = automatic.Policies[0] with
        {
            Policy = automatic.Policies[0].Policy with { Triggers = UpdateTrigger.Interval | UpdateTrigger.Open, Automatic = true, PreferFull = true }
        };
        var activated = Replace(Base(), automatic, None);
        Clean(activated);
        Assert(Canonical(activated.Candidate!.UpdatePolicies.Single()) == Canonical(automatic.Policies[0]));
        Assert(activated.Requirements.SequenceEqual([new XmlLocalRequirement(XmlLocalRequirementKind.PolicyActivation, XmlIdentity.Policy(Feed))]));

        // A source the projection cannot prove equal (hidden address) but that is unchanged keeps its local state.
        var hidden = Base();
        hidden.Feeds[0] = hidden.Feeds[0] with { Sources = [hidden.Feeds[0].Sources[0] with { Location = null, Kind = SourceKind.Http }] };
        var same = Replace(hidden, hidden.Copy(), None);
        Clean(same);
        Assert(Unchanged(same) && same.Requirements.IsEmpty && ReferenceEquals(same.Candidate!.Feeds[0], hidden.Feeds[0]));
    }

    private sealed class Folder : IDisposable
    {
        internal Folder()
        {
            var parent = Path.GetFullPath("artifacts/spb-07d3/tests");
            Directory.CreateDirectory(parent);
            Root = Path.Combine(parent, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Root);
        }

        internal string Root { get; }
        internal string Module => Path.Combine(Root, "xml");
        internal string Catalog => Path.Combine(Module, "library", "feed.db");

        public void Dispose() => Directory.Delete(Root, recursive: true);
    }

    private static void Sql(SqliteConnection connection, string sql, params object?[] values)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        for (int index = 0; index < values.Length; index++) command.Parameters.AddWithValue($"$p{index}", values[index] ?? DBNull.Value);
        command.ExecuteNonQuery();
    }

    private static void CatalogHistory()
    {
        using var folder = new Folder();
        var catalog = new FeedCatalog(folder.Module);
        var group = new SemanticGroup(Guid.NewGuid(), "Syntetická skupina", 0);
        catalog.SaveSemanticGroup(group);
        var field = catalog.SaveSemanticField(Field(Guid.NewGuid(), "nazev_historie") with { Group = group.Id });
        var secret = new RadimHub.XmlFeeds.Source(Guid.NewGuid(), SourceKind.File, @"C:\Synthetic\second.xml", TrustNetwork: true);
        var feed = new RadimHub.XmlFeeds.Feed(Guid.NewGuid(), "Syntetický feed",
            [new(Guid.NewGuid(), SourceKind.File, @"C:\Synthetic\feed.xml"), secret], []);
        catalog.SaveFeed(feed);
        var other = new RadimHub.XmlFeeds.Feed(Guid.NewGuid(), "Bez historie", [new(Guid.NewGuid(), SourceKind.File, @"C:\Synthetic\other.xml")], []);
        catalog.SaveFeed(other);
        var localField = new MappingField(Guid.NewGuid(), "Lokální", "value");
        var revision = catalog.CreateDraft(feed.Id, new MappingPlan("/Element:0:4:root/Element:0:4:item", new(),
            [new MappingField(field.Id, "Název", "name", "name", Policy: RadimHub.XmlProcessing.Multiplicity.First), localField]));
        catalog.SaveUpdatePolicy(feed.Id, new(new(IndexMode.Semantic, revision.Plan.RecordPath, RevisionId: revision.RevisionId)));

        // Synthetic history: a retired generation holding bodies, an active one sharing them, an acquisition with a
        // structure observation of the revision, an attempt, the last success and a source validator.
        Guid retired = Guid.NewGuid(), active = Guid.NewGuid(), acquisition = Guid.NewGuid(), structure = Guid.NewGuid();
        string hash = Convert.ToHexString(SHA256.HashData([1, 2, 3])).ToLowerInvariant();
        using (var sql = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = folder.Catalog, Pooling = false, ForeignKeys = true }.ToString()))
        {
            sql.Open();
            string feedId = feed.Id.ToString(), revisionId = revision.RevisionId.ToString();
            Sql(sql, "INSERT INTO Snapshots(hash,bytes) VALUES($p0,3)", hash);
            Sql(sql, "INSERT INTO FeedAcquisitions(id,feed,sequence,hash,acquired) VALUES($p0,$p1,1,$p2,'2026-12-01T08:00:00Z')", acquisition.ToString(), feedId, hash);
            Sql(sql, "INSERT INTO StructureHistory(id,feed,hash,algorithm,definition) VALUES($p0,$p1,$p2,1,'{}')", structure.ToString(), feedId, hash);
            Sql(sql, "INSERT INTO StructureObservations(acquisition,algorithm,structure,observed) VALUES($p0,1,$p1,'2026-12-01T08:00:00Z')",
                acquisition.ToString(), structure.ToString());
            Sql(sql, "INSERT INTO ObservationRevisions(acquisition,algorithm,revision) VALUES($p0,1,$p1)", acquisition.ToString(), revisionId);
            const string generation = """
                INSERT INTO FeedGenerations(g,id,feed,acquisition,hash,revision,mode,algorithm,budgets,definition,trigram,state,created)
                VALUES($p0,$p1,$p2,$p3,$p4,$p5,'Semantic',1,'{}','{}',0,$p6,'2026-12-01T08:00:00Z')
                """;
            Sql(sql, generation, 1, retired.ToString(), feedId, acquisition.ToString(), hash, revisionId, "Retired");
            Sql(sql, generation, 2, active.ToString(), feedId, acquisition.ToString(), hash, revisionId, "Active");
            Sql(sql, "INSERT INTO GenerationOrigins(g,origin) VALUES(2,1),(2,2),(1,1)");
            Sql(sql, "INSERT INTO UpdateAttempts(id,feed,started,ended,result,report) VALUES($p0,$p1,'2026-12-01T08:00:00Z',NULL,'Current','{}')",
                Guid.NewGuid().ToString(), feedId);
            Sql(sql, "UPDATE Feeds SET snapshot=$p0,success='{}' WHERE id=$p1", hash, feedId);
            Sql(sql, "INSERT INTO Validators(source,hash,endpoint) VALUES($p0,$p1,'synthetic')", feed.Sources[0].Id.ToString(), hash);
            Sql(sql, "UPDATE MappingRevisions SET definition=$p0 WHERE id=$p1",
                System.Text.Json.JsonSerializer.Serialize(revision with { Confirmed = DateTimeOffset.UtcNow }), revisionId);
            Sql(sql, "PRAGMA wal_checkpoint(TRUNCATE)");
        }
        SqliteConnection.ClearAllPools();

        // The read is read-only: no file of the module changes.
        // SQLite may update the shared-memory index of a WAL reader; every other file must stay byte for byte.
        string[] Files() => [.. Directory.GetFiles(folder.Module, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
            .Select(path => path.EndsWith("-shm", StringComparison.Ordinal) ? path
                : path + ":" + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))))];
        var before = Files();
        var (payload, history) = XmlFeedExplorerBackup.CaptureForRestore(folder.Module, CancellationToken.None, XmlFeedExplorerBackup.OpenExisting);
        Assert(before.SequenceEqual(Files()), "The history read changed module files.");
        Assert(payload.Catalog.Data!.Feeds.Length == 2);

        Assert(history.Of(Identity(XmlItemKind.Feed, feed.Id)).SequenceEqual(
        [
            new(XmlHistoryKind.Generation, 2), new(XmlHistoryKind.Acquisition, 1), new(XmlHistoryKind.Snapshot, 1),
            new(XmlHistoryKind.Observation, 1), new(XmlHistoryKind.Operation, 1)
        ]), string.Join(",", history.Of(Identity(XmlItemKind.Feed, feed.Id))));
        Assert(history.Of(Identity(XmlItemKind.Revision, revision.RevisionId)).SequenceEqual(
            [new(XmlHistoryKind.Generation, 2), new(XmlHistoryKind.Observation, 1), new(XmlHistoryKind.Confirmation, 1)]));
        Assert(history.Of(Identity(XmlItemKind.Field, field.Id)).SequenceEqual([new(XmlHistoryKind.Generation, 2)]) &&
            history.Of(XmlIdentity.LocalBinding(revision.ProfileId, localField.FieldId)).SequenceEqual([new(XmlHistoryKind.Generation, 2)]) &&
            history.Of(XmlIdentity.Category("name")).SequenceEqual([new(XmlHistoryKind.Generation, 2)]));
        Assert(history.Of(Identity(XmlItemKind.Source, feed.Sources[0].Id)).SequenceEqual([new(XmlHistoryKind.Validator, 1)]) &&
            history.Of(Identity(XmlItemKind.Source, secret.Id)).SequenceEqual([new(XmlHistoryKind.Permission, 1)]));
        Assert(history.Of(Identity(XmlItemKind.Feed, other.Id)).IsEmpty && history.Of(Identity(XmlItemKind.Profile, revision.ProfileId)).IsEmpty);
        Assert(history.CurrentGenerations(feed.Id).Single() is { State: XmlGenerationState.Active } current && current.Id == active &&
            current.Bodies.SequenceEqual([retired]) && current.Snapshot == hash && current.Acquisition == acquisition &&
            current.Revision == revision.RevisionId && history.Snapshot(feed.Id) == hash && history.Snapshot(other.Id) is null);

        // The real snapshot drives a replace: the feed with history cannot go, the other one can.
        var local = XmlRestoreFixture.From(payload.Catalog.Data!);
        var withoutFeed = local.Copy();
        withoutFeed.Feeds.RemoveAll(item => item.Id == feed.Id);
        withoutFeed.Profiles.Clear();
        withoutFeed.Policies.Clear();
        var blocked = new XmlRestoreReplace().Replace(Analyze(local, withoutFeed, RestoreMode.Replace), payload.Catalog.Data, CatalogOf(withoutFeed), history);
        // The local binding is indexed by the generations of its revision, so its removal is blocked with them.
        Assert(blocked.Conflicts.Select(conflict => conflict.Key).ToHashSet().SetEquals(
            [Removal(Identity(XmlItemKind.Feed, feed.Id)), Removal(Identity(XmlItemKind.Revision, revision.RevisionId)),
             Removal(XmlIdentity.LocalBinding(revision.ProfileId, localField.FieldId))]), Describe(blocked.Conflicts));
        var withoutOther = local.Copy();
        withoutOther.Feeds.RemoveAll(item => item.Id == other.Id);
        var free = new XmlRestoreReplace().Replace(Analyze(local, withoutOther, RestoreMode.Replace), payload.Catalog.Data, CatalogOf(withoutOther), history);
        Assert(free.Conflicts.IsEmpty && free.Removals.Select(removal => removal.Item.Id).SequenceEqual([other.Id, other.Sources[0].Id]));
        // A changed source of the feed protects its active generation, the shared bodies and the snapshot.
        var changed = local.Copy();
        changed.Feeds[changed.Feeds.FindIndex(item => item.Id == feed.Id)] = changed.Feeds.Single(item => item.Id == feed.Id) with
        {
            Sources = [.. changed.Feeds.Single(item => item.Id == feed.Id).Sources.Reverse()]
        };
        var protectedPlan = new XmlRestoreReplace().Replace(Analyze(local, changed, RestoreMode.Replace), payload.Catalog.Data, CatalogOf(changed), history);
        Assert(protectedPlan.Conflicts.IsEmpty && protectedPlan.Protections.Single() is { } protection && protection.Generation == active &&
            protection.Bodies.SequenceEqual([retired]) && protection.Snapshots.SequenceEqual([hash]) &&
            protection.Reasons.SequenceEqual([XmlInvalidationReason.Source]));
        Assert(before.SequenceEqual(Files()), "Planning changed module files.");
    }
}
