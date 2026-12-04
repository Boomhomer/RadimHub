using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.Restore;
using static XmlRestoreFixture;
using ArchiveKind = RadimHub.XmlFeeds.ArchiveKind;
using Authentication = RadimHub.XmlFeeds.Authentication;
using MappingField = RadimHub.XmlProcessing.MappingField;
using Multiplicity = RadimHub.XmlProcessing.Multiplicity;
using OverflowPolicy = RadimHub.XmlProcessing.OverflowPolicy;
using SourceKind = RadimHub.XmlFeeds.SourceKind;
using TransformKind = RadimHub.XmlProcessing.TransformKind;
using UpdateTrigger = RadimHub.XmlFeeds.UpdateTrigger;

/// <summary>
/// SPB-07D.3.3: merge of the catalog. The block implements <c>IXmlCatalogMerge</c> in <c>src/Modules/XmlFeedExplorer/XmlRestoreMerge.cs</c> and
/// registers its tests here, on the shared fixtures in <see cref="XmlRestoreFixture"/>.
/// </summary>
internal static class XmlRestoreMergeTests
{
    private static readonly Guid SourceB = Id(24), SourceC = Id(25);
    private static readonly IXmlHistoryDependencies None = XmlHistoryDependencies.None;

    internal static void Register(Action<string, Action> run)
    {
        run("SPB-07D.3.3 merge into a missing, an existing and from an absent or empty catalog", EmptyAndExisting);
        run("SPB-07D.3.3 equal items stay unchanged and new items keep their identity", SameAndNew);
        run("SPB-07D.3.3 KeepLocal, UseIncoming and CopyIncoming follow the confirmed decisions", Decisions);
        run("SPB-07D.3.3 a copied feed remaps its whole dependent graph and a repeated import changes nothing", DependentGraph);
        run("SPB-07D.3.3 a taken-over feed keeps omitted local sources after the incoming ones", SourceOrder);
        run("SPB-07D.3.3 author revisions stay immutable and imported bindings keep every setting", Revisions);
        run("SPB-07D.3.3 the result keeps fields, keys, predecessors and policies valid", Validity);
        run("SPB-07D.3.3 new and changed configuration waits for local completion and activation", LocalState);
        run("SPB-07D.3.3 analysis compares remapped references and separates field and binding IDs", SharedAnalysis);
    }

    private static void Assert(bool condition, string message = "XML restore merge assertion failed")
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

    // Analyses and merges; a candidate without conflicts must pass the domain validation of the portable model.
    private static XmlCatalogProjection Merge(XmlRestoreFixture local, XmlRestoreFixture incoming, params RestoreResolution[] decisions)
    {
        var analysis = Analyze(local, incoming, RestoreMode.Merge, decisions);
        Assert(analysis.ConflictsOf(XmlIdentity.CatalogTarget).IsEmpty, "Analysis conflicts: " + Describe(analysis.Conflicts));
        var projection = new XmlRestoreMerge().Merge(analysis, local.Payload().Catalog.Data, incoming.Payload().Catalog.Data, None);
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

    private static XmlBackupSource NewSource(Guid id) => new(id, SourceKind.File, @"C:\Synthetic\feed.xml", ArchiveKind.None, null,
        $"feed-{id.ToString("N")[^4..]}.xml", false, Authentication.None, false);

    private static XmlBackupFeed FeedWith(Guid id, bool fallback, params Guid[] sources) =>
        new(id, "Syntetický feed", null, true, fallback, null, [], [.. sources.Select(NewSource)]);

    private static XmlBackupRevision RevisionOf(XmlBackupCatalog catalog, Guid id) =>
        catalog.MappingProfiles.SelectMany(profile => profile.Revisions).Single(revision => revision.Id == id);

    // The local sources of every local feed stay listed by the same feed.
    private static void SourcesKept(XmlRestoreFixture local, XmlBackupCatalog candidate)
    {
        foreach (var feed in local.Feeds)
        {
            var result = candidate.Feeds.Single(item => item.Id == feed.Id).Sources.Select(source => source.Id).ToHashSet();
            Assert(feed.Sources.All(source => result.Contains(source.Id)), "A local source was removed from its feed.");
        }
    }

    private static void EmptyAndExisting()
    {
        // Into a missing catalog: everything is new and keeps its identity.
        var incoming = Base();
        var created = Merge(new XmlRestoreFixture { CatalogAbsent = true }, incoming);
        Clean(created);
        Assert(Canonical(created.Candidate) == Canonical(CatalogOf(incoming)));
        Assert(created.Changes.All(change => change.Kind == RestoreChangeKind.Added) && created.SourceOrders.Single().After.SequenceEqual([Source]));
        Assert(Requires(created, XmlLocalRequirementKind.SourceCompletion, Identity(XmlItemKind.Source, Source)) &&
            Requires(created, XmlLocalRequirementKind.RevisionConfirmation, Identity(XmlItemKind.Revision, Revision)) &&
            Requires(created, XmlLocalRequirementKind.PolicyActivation, XmlIdentity.Policy(Feed)) &&
            !created.Requirements.Any(requirement => requirement.Kind == XmlLocalRequirementKind.FeedEvidence));

        // A present empty catalog adds nothing and removes nothing.
        var local = Base();
        var empty = new XmlRestoreFixture();
        empty.SchemaGroups.Clear();
        var merged = Merge(local, empty);
        Clean(merged);
        Assert(Unchanged(merged) && merged.Changes.Length > 0 && Canonical(merged.Candidate) == Canonical(CatalogOf(local)));
        Assert(merged.Requirements.IsEmpty && merged.SourceOrders.IsEmpty);

        // An absent catalog leaves the local catalog as it is, and a missing one missing.
        var localCatalog = CatalogOf(local);
        var absent = new XmlRestoreFixture { CatalogAbsent = true };
        var kept = new XmlRestoreMerge().Merge(Analyze(local, absent), localCatalog, null, None);
        Assert(ReferenceEquals(kept.Candidate, localCatalog) && Unchanged(kept) && kept.Requirements.IsEmpty);
        var none = new XmlRestoreMerge().Merge(Analyze(new XmlRestoreFixture { CatalogAbsent = true }, absent), null, null, None);
        Assert(none.Candidate is null && none.Changes.IsEmpty);

        // The merge refuses another mode, a blocked analysis and parts the analysis was not computed from.
        Assert(Failure(() => new XmlRestoreMerge().Merge(Analyze(local, incoming, RestoreMode.Replace), localCatalog, CatalogOf(incoming), None))
            == "XmlRestoreMergeMode");
        var renamed = Base();
        renamed.Feeds[0] = renamed.Feeds[0] with { Name = "Nový název" };
        Assert(Failure(() => new XmlRestoreMerge().Merge(Analyze(local, renamed), localCatalog, CatalogOf(renamed), None)) == "XmlRestoreMergeBlocked");
        Assert(Failure(() => new XmlRestoreMerge().Merge(Analyze(local, incoming), CatalogOf(renamed), CatalogOf(incoming), None)) == "XmlRestoreMergeMismatch");
        Assert(Failure(() => new XmlRestoreMerge().Merge(Analyze(local, incoming), localCatalog, null, None)) == "XmlRestoreMergeMismatch");
    }

    private static void SameAndNew()
    {
        var local = Base();
        var incoming = Base();
        incoming.Groups.Add(new(Id(70), "Skupina"));
        incoming.Categories.Add(new("barva", "Barva", []));
        incoming.Fields.Add(Field(Id(12), "kod") with { Category = "barva" });
        incoming.Feeds.Add(NewFeed(OtherFeed, OtherSource, "Druhý") with { Groups = [Id(70)] });
        var merged = Merge(local, incoming);
        Clean(merged);
        var candidate = merged.Candidate!;

        foreach (var identity in new[] { Identity(XmlItemKind.Feed, Feed), Identity(XmlItemKind.Source, Source),
            Identity(XmlItemKind.Revision, Revision), Identity(XmlItemKind.Field, NameField), XmlIdentity.Policy(Feed) })
            Assert(Change(merged, identity) == RestoreChangeKind.Preserved, identity.ToString());
        foreach (var identity in new[] { Identity(XmlItemKind.Feed, OtherFeed), Identity(XmlItemKind.Source, OtherSource),
            Identity(XmlItemKind.Group, Id(70)), Identity(XmlItemKind.Field, Id(12)), XmlIdentity.Category("barva") })
            Assert(Change(merged, identity) == RestoreChangeKind.Added, identity.ToString());
        // New items keep their identity and follow the local items.
        Assert(candidate.Feeds.Select(feed => feed.Id).SequenceEqual([Feed, OtherFeed]) && candidate.Feeds[1].Groups.SequenceEqual([Id(70)]));
        Assert(candidate.SemanticSchema.Fields.Single(field => field.Id == Id(12)).Category == "barva");
        Assert(ReferenceEquals(candidate.Feeds[0], local.Feeds[0]) && ReferenceEquals(candidate.MappingProfiles[0].Revisions[0], local.Profiles[0].Revisions[0]));
        // The equal revision proves only its projection; the merge keeps the local item and its local state.
        Assert(merged.Requirements.All(requirement => requirement.Item is { Kind: XmlItemKind.Source } or { Kind: XmlItemKind.Policy }) &&
            Requires(merged, XmlLocalRequirementKind.SourceCompletion, Identity(XmlItemKind.Source, OtherSource)) &&
            Requires(merged, XmlLocalRequirementKind.PolicyActivation, XmlIdentity.Policy(OtherFeed)) &&
            !Requires(merged, XmlLocalRequirementKind.PolicyActivation, XmlIdentity.Policy(Feed)));
    }

    private static void Decisions()
    {
        var local = Base();
        var incoming = Base();
        incoming.Feeds[0] = incoming.Feeds[0] with { Name = "Nový název" };
        var feed = Identity(XmlItemKind.Feed, Feed);
        var key = Key(feed, RestoreConflictKind.Identity);

        var kept = Merge(local, incoming, Choose(key, RestoreChoice.KeepLocal));
        Clean(kept);
        Assert(Unchanged(kept) && kept.Candidate!.Feeds[0].Name == local.Feeds[0].Name && kept.Requirements.IsEmpty);

        // A presentation change is taken over in place and is no evidence change.
        var taken = Merge(local, incoming, Choose(key, RestoreChoice.UseIncoming));
        Clean(taken);
        Assert(Change(taken, feed) == RestoreChangeKind.Changed && taken.Changes.Count(change => change.Kind != RestoreChangeKind.Preserved) == 1);
        Assert(taken.Candidate!.Feeds.Single().Name == "Nový název" && taken.Candidate.Feeds[0].Sources.Single().Id == Source);
        Assert(taken.Requirements.IsEmpty && taken.SourceOrders.IsEmpty);

        // Taking over a field changes the definition a local revision binds: its confirmation must be checked again.
        var renamed = Base();
        renamed.Fields[0] = renamed.Fields[0] with { Name = "Název produktu" };
        var field = Identity(XmlItemKind.Field, NameField);
        var takenField = Merge(local, renamed, Choose(Key(field, RestoreConflictKind.Identity), RestoreChoice.UseIncoming));
        Clean(takenField);
        Assert(Change(takenField, field) == RestoreChangeKind.Changed && takenField.Candidate!.SemanticSchema.Fields.Single().Name == "Název produktu");
        Assert(Requires(takenField, XmlLocalRequirementKind.EvidenceVerification, Identity(XmlItemKind.Revision, Revision)) &&
            Requires(takenField, XmlLocalRequirementKind.PolicyActivation, XmlIdentity.Policy(Feed)) && takenField.Requirements.Length == 2);
    }

    private static void DependentGraph()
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
        var merged = Merge(local, incoming, decisions);
        Clean(merged);
        var candidate = merged.Candidate!;

        // The local graph stays as it was; the copy is a separate graph under the new identities.
        Assert(ReferenceEquals(candidate.Feeds[0], local.Feeds[0]) && candidate.MappingProfiles[0].Id == Profile &&
            ReferenceEquals(candidate.MappingProfiles[0].Revisions[0], local.Profiles[0].Revisions[0]) &&
            ReferenceEquals(candidate.UpdatePolicies[0], local.Policies[0]));
        var copyFeed = candidate.Feeds.Single(item => item.Id == Id(60));
        Assert(copyFeed.Name == "Nový název" && copyFeed.Sources.Single().Id == Id(61) && copyFeed.Sources[0].Pattern == local.Feeds[0].Sources[0].Pattern);
        var copyProfile = candidate.MappingProfiles.Single(item => item.Id == Id(62));
        var copyRevision = copyProfile.Revisions.Single();
        Assert(copyProfile.Feed == Id(60) && copyRevision.Id == Id(63) && copyRevision.Number == 1);
        Assert(copyRevision.Plan.Fields.Select(binding => binding.FieldId).SequenceEqual([NameField, LocalField]) && copyRevision.LocalFieldIds.SequenceEqual([LocalField]));
        Assert(candidate.UpdatePolicies.Single(item => item.Feed == Id(60)).Policy.Definition.RevisionId == Id(63));
        foreach (var added in new[] { Identity(XmlItemKind.Feed, Id(60)), Identity(XmlItemKind.Source, Id(61)), Identity(XmlItemKind.Profile, Id(62)),
            Identity(XmlItemKind.Revision, Id(63)), XmlIdentity.LocalBinding(Id(62), LocalField), XmlIdentity.Policy(Id(60)) })
            Assert(Change(merged, added) == RestoreChangeKind.Added, added.ToString());
        Assert(merged.Changes.Count(change => change.Kind != RestoreChangeKind.Preserved) == 6);
        Assert(merged.Requirements.SequenceEqual(
        [
            new(XmlLocalRequirementKind.SourceCompletion, Identity(XmlItemKind.Source, Id(61))),
            new(XmlLocalRequirementKind.RevisionConfirmation, Identity(XmlItemKind.Revision, Id(63))),
            new(XmlLocalRequirementKind.PolicyActivation, XmlIdentity.Policy(Id(60)))
        ]));
        SourcesKept(local, candidate);

        // The same file with the same decisions against the merged catalog finds the earlier copies.
        var applied = From(candidate);
        var again = Merge(applied, incoming, decisions);
        Clean(again);
        Assert(Unchanged(again) && again.Requirements.IsEmpty && again.SourceOrders.IsEmpty);
        Assert(Canonical(again.Candidate) == Canonical(candidate) && again.Candidate!.Feeds.Length == 2 && again.Candidate.MappingProfiles.Length == 2);
        var analysis = Analyze(applied, incoming, RestoreMode.Merge, decisions);
        Assert(analysis.Map.Find(feed)!.Result == Identity(XmlItemKind.Feed, Id(60)) &&
            !analysis.Map.Entries.Any(entry => entry.Disposition is XmlDisposition.New or XmlDisposition.Copy or XmlDisposition.UseIncoming));
    }

    private static void SourceOrder()
    {
        var feed = Identity(XmlItemKind.Feed, Feed);
        var feedKey = Key(feed, RestoreConflictKind.Identity);
        ConflictKey Kept(Guid source) => Key(feed, RestoreConflictKind.Reference, Identity(XmlItemKind.Source, source));
        XmlRestoreFixture With(XmlBackupFeed value)
        {
            var fixture = Base();
            fixture.Feeds[0] = value;
            return fixture;
        }

        // With fallback, a kept local source becomes another fallback: it needs a decision.
        var local = With(FeedWith(Feed, true, Source, SourceB));
        var incoming = With(FeedWith(Feed, true, SourceC, Source));
        var open = Merge(local, incoming, Choose(feedKey, RestoreChoice.UseIncoming));
        Assert(open.Conflicts.Single().Key == Kept(SourceB));
        Assert(Merge(local, incoming, Choose(feedKey, RestoreChoice.UseIncoming), Choose(Kept(SourceB), RestoreChoice.UseIncoming)).Conflicts.Single().Key == Kept(SourceB));
        var ordered = Merge(local, incoming, Choose(feedKey, RestoreChoice.UseIncoming), Choose(Kept(SourceB), RestoreChoice.KeepLocal));
        Clean(ordered);
        Assert(ordered.Candidate!.Feeds.Single().Sources.Select(source => source.Id).SequenceEqual([SourceC, Source, SourceB]));
        Assert(ordered.SourceOrders.Single() is { } order && order.Feed == feed && order.Before.SequenceEqual([Source, SourceB]) &&
            order.After.SequenceEqual([SourceC, Source, SourceB]) && order.Retained.SequenceEqual([SourceB]));
        Assert(Change(ordered, feed) == RestoreChangeKind.Changed && Change(ordered, Identity(XmlItemKind.Source, SourceB)) == RestoreChangeKind.Preserved);
        SourcesKept(local, ordered.Candidate);

        // Without fallback and with the local order intact, the kept source is never tried: no decision, but shown.
        var quiet = Merge(With(FeedWith(Feed, false, Source, SourceB)), With(FeedWith(Feed, false, Source) with { Name = "Jiný" }),
            Choose(feedKey, RestoreChoice.UseIncoming));
        Clean(quiet);
        Assert(quiet.Candidate!.Feeds.Single().Sources.Select(source => source.Id).SequenceEqual([Source, SourceB]));
        Assert(quiet.SourceOrders.Single().Retained.SequenceEqual([SourceB]) && quiet.SourceOrders[0].Before.SequenceEqual(quiet.SourceOrders[0].After));

        // A changed relative order of local sources changes priority even without fallback.
        var reordered = Merge(With(FeedWith(Feed, false, Source, SourceB)), With(FeedWith(Feed, false, SourceB)), Choose(feedKey, RestoreChoice.UseIncoming));
        Assert(reordered.Conflicts.Single().Key == Kept(Source));

        // A merged feed may not exceed the source limit.
        var many = With(FeedWith(Feed, false, [.. Enumerable.Range(0, 40).Select(index => Id(1000 + index))]));
        var more = With(FeedWith(Feed, false, [.. Enumerable.Range(0, 30).Select(index => Id(2000 + index))]));
        var limited = Merge(many, more, Choose(feedKey, RestoreChoice.UseIncoming));
        Assert(limited.Conflicts.Single().Key == new ConflictKey(XmlIdentity.CatalogTarget, Feed, RestoreConflictKind.Reference));
    }

    private static void Revisions()
    {
        // The incoming field has another unit, so it is copied under a new key; a new revision binds it.
        var local = Base();
        var incoming = Base();
        incoming.Fields[0] = incoming.Fields[0] with { Unit = "ks" };
        MappingField[] bindings =
        [
            Semantic(NameField),
            Local(Id(41), "Kód") with { Selector = "code", Policy = Multiplicity.First, Overflow = OverflowPolicy.Stop },
            Local(Id(42), "Popis") with
            {
                Selector = "description",
                Overflow = OverflowPolicy.Omit,
                Transforms = [new(TransformKind.Trim), new(TransformKind.Replace, "a", "b"), new(TransformKind.Upper)]
            }
        ];
        var added = NewRevision(Id(34), 2, bindings) with { RecordKeys = [NameField, Id(41)] };
        incoming.Profiles[0] = new(Profile, Feed, [.. incoming.Profiles[0].Revisions, added]);
        var field = Identity(XmlItemKind.Field, NameField);
        var copy = Identity(XmlItemKind.Field, Id(11));
        RestoreResolution[] decisions =
        [
            Choose(Key(field, RestoreConflictKind.Identity), RestoreChoice.CopyIncoming, id: Id(11)),
            Choose(Key(copy, RestoreConflictKind.Name, field), RestoreChoice.RenameIncoming, "nazev_kusy"),
            Choose(Key(Identity(XmlItemKind.Revision, Revision), RestoreConflictKind.Identity), RestoreChoice.KeepLocal)
        ];
        var merged = Merge(local, incoming, decisions);
        Clean(merged);
        var candidate = merged.Candidate!;

        // The local revision is the same object and still binds the original field.
        var kept = RevisionOf(candidate, Revision);
        Assert(ReferenceEquals(kept, local.Profiles[0].Revisions[0]) && kept.Plan.Fields[0].FieldId == NameField);
        Assert(candidate.SemanticSchema.Fields.Single(item => item.Id == NameField).Unit == "" &&
            candidate.SemanticSchema.Fields.Single(item => item.Id == Id(11)) is { Key: "nazev_kusy", Unit: "ks" });

        // Only the references of the imported revision change; every binding setting stays as authored.
        var imported = RevisionOf(candidate, Id(34));
        Assert(imported.Number == 2 && imported.Plan.Fields[0].FieldId == Id(11) && imported.RecordKeys!.SequenceEqual([Id(11), Id(41)]));
        Assert(imported.LocalFieldIds.SequenceEqual([Id(41), Id(42)]));
        static XmlBackupRevision Neutral(XmlBackupRevision revision) => revision with
        {
            RecordKeys = null,
            Plan = revision.Plan with { Fields = [.. revision.Plan.Fields.Select(binding => binding with { FieldId = Guid.Empty })] }
        };
        Assert(Canonical(Neutral(imported)) == Canonical(Neutral(added)));
        Assert(imported.Plan.Fields.Select(binding => binding.Overflow).SequenceEqual([null, OverflowPolicy.Stop, OverflowPolicy.Omit]));
        Assert(imported.Plan.Fields[2].Transforms!.Select(transform => transform.Kind).SequenceEqual([TransformKind.Trim, TransformKind.Replace, TransformKind.Upper]));
        Assert(merged.Requirements.SequenceEqual([new XmlLocalRequirement(XmlLocalRequirementKind.RevisionConfirmation, Identity(XmlItemKind.Revision, Id(34)))]));

        // Repeating the import finds the copied field and the remapped revision and adds no further revision.
        var again = Merge(From(candidate), incoming, decisions);
        Clean(again);
        Assert(Unchanged(again) && Canonical(again.Candidate) == Canonical(candidate) && again.Requirements.IsEmpty);
        Assert(again.Candidate!.MappingProfiles.Single().Revisions.Length == 2);
    }

    private static void Validity()
    {
        var field = Identity(XmlItemKind.Field, NameField);
        var revision = Identity(XmlItemKind.Revision, Revision);
        var keepRevision = Choose(Key(revision, RestoreConflictKind.Identity), RestoreChoice.KeepLocal);

        // A field taken over as required would break the local revision that binds it as optional.
        var local = Base();
        var required = Base();
        required.Fields[0] = required.Fields[0] with { Required = true };
        required.Profiles[0] = new(Profile, Feed, [NewRevision(Revision, 1, Semantic(NameField) with { Required = true }, Local(LocalField))]);
        var broken = Merge(local, required, keepRevision, Choose(Key(field, RestoreConflictKind.Identity), RestoreChoice.UseIncoming));
        Assert(broken.Conflicts.Single().Key == Key(field, RestoreConflictKind.Reference, revision));
        Clean(Merge(local, required, keepRevision, Choose(Key(field, RestoreConflictKind.Identity), RestoreChoice.KeepLocal)));

        // A new revision must be accepted by the field it binds in the result, here the kept local field.
        var added = Identity(XmlItemKind.Revision, Id(34));
        var optional = Base();
        optional.Profiles[0] = new(Profile, Feed, [.. optional.Profiles[0].Revisions, NewRevision(Id(34), 2, Semantic(NameField))]);
        var unaccepted = Merge(required, optional, keepRevision, Choose(Key(field, RestoreConflictKind.Identity), RestoreChoice.KeepLocal));
        Assert(unaccepted.Conflicts.Single().Key == Key(added, RestoreConflictKind.Reference, field));

        // A policy taken over must be valid for the revision it uses in the result: Omit may not apply to a key.
        var omitted = Base();
        omitted.Profiles[0] = new(Profile, Feed, [NewRevision(Revision, 1, Semantic(NameField) with { Overflow = OverflowPolicy.Omit }, Local(LocalField))]);
        var keyed = Base();
        keyed.Policies[0] = keyed.Policies[0] with
        {
            Policy = keyed.Policies[0].Policy with { Definition = keyed.Policies[0].Policy.Definition with { Fields = [NameField], KeyFields = [NameField] } }
        };
        var policy = XmlIdentity.Policy(Feed);
        var invalid = Merge(omitted, keyed, keepRevision, Choose(Key(policy, RestoreConflictKind.Identity), RestoreChoice.UseIncoming));
        Assert(invalid.Conflicts.Single().Key == Key(policy, RestoreConflictKind.Reference, revision));
        Clean(Merge(omitted, keyed, keepRevision, Choose(Key(policy, RestoreConflictKind.Identity), RestoreChoice.KeepLocal)));
        var valid = Merge(local, keyed, Choose(Key(policy, RestoreConflictKind.Identity), RestoreChoice.UseIncoming));
        Clean(valid);
        Assert(valid.Candidate!.UpdatePolicies.Single().Policy.Definition.KeyFields!.SequenceEqual([NameField]));

        // A predecessor in the result must be archived; the kept local field is active.
        Guid prior = Id(81), next = Id(82);
        var active = Base();
        active.Fields.Add(Field(prior, "p"));
        var lineage = Base();
        lineage.Fields.Add(Field(prior, "p") with { Archived = true });
        lineage.Fields.Add(Field(next, "g") with { Previous = prior });
        var predecessor = Identity(XmlItemKind.Field, prior);
        var unarchived = Merge(active, lineage, Choose(Key(predecessor, RestoreConflictKind.Identity), RestoreChoice.KeepLocal));
        Assert(unarchived.Conflicts.Single().Key == Key(Identity(XmlItemKind.Field, next), RestoreConflictKind.Reference, predecessor));
        var archived = Merge(active, lineage, Choose(Key(predecessor, RestoreConflictKind.Identity), RestoreChoice.UseIncoming));
        Clean(archived);
        Assert(archived.Candidate!.SemanticSchema.Fields.Single(item => item.Id == next).Previous == prior);
    }

    private static void LocalState()
    {
        // The requested policy is kept as authored, but it waits for local activation.
        var local = Base();
        var automatic = Base();
        automatic.Policies[0] = automatic.Policies[0] with
        {
            Policy = automatic.Policies[0].Policy with { Triggers = UpdateTrigger.Open | UpdateTrigger.Interval, Automatic = true, IntervalMinutes = 15 }
        };
        var policy = XmlIdentity.Policy(Feed);
        var merged = Merge(local, automatic, Choose(Key(policy, RestoreConflictKind.Identity), RestoreChoice.UseIncoming));
        Clean(merged);
        Assert(Canonical(merged.Candidate!.UpdatePolicies.Single()) == Canonical(automatic.Policies[0]));
        Assert(merged.Requirements.SequenceEqual([new XmlLocalRequirement(XmlLocalRequirementKind.PolicyActivation, policy)]));

        // A changed source of an existing feed loses its local address and approval, and so does the evidence of the
        // feed, the confirmation of its revisions and the activation of its policy.
        var changed = Base();
        changed.Feeds[0] = changed.Feeds[0] with { Sources = [changed.Feeds[0].Sources[0] with { Pattern = "feed2.xml" }] };
        var source = Identity(XmlItemKind.Source, Source);
        var taken = Merge(local, changed, Choose(Key(source, RestoreConflictKind.Identity), RestoreChoice.UseIncoming));
        Clean(taken);
        Assert(taken.Candidate!.Feeds.Single().Sources.Single().Pattern == "feed2.xml");
        Assert(taken.Requirements.SequenceEqual(
        [
            new(XmlLocalRequirementKind.FeedEvidence, Identity(XmlItemKind.Feed, Feed)),
            new(XmlLocalRequirementKind.SourceCompletion, source),
            new(XmlLocalRequirementKind.EvidenceVerification, Identity(XmlItemKind.Revision, Revision)),
            new(XmlLocalRequirementKind.PolicyActivation, policy)
        ]));

        // A source whose address is not portable stays the local source as long as the projection is equal.
        var redacted = Base();
        redacted.Feeds[0] = redacted.Feeds[0] with { Sources = [redacted.Feeds[0].Sources[0] with { Location = null }] };
        var same = Merge(redacted, redacted.Copy());
        Clean(same);
        Assert(Unchanged(same) && same.Requirements.IsEmpty && ReferenceEquals(same.Candidate!.Feeds[0], redacted.Feeds[0]));
    }

    private static void SharedAnalysis()
    {
        // Decisions reach the projections through the analysis.
        var key = Key(Identity(XmlItemKind.Feed, Feed), RestoreConflictKind.Identity);
        var analysis = Analyze(Base(), Base(), RestoreMode.Merge, Choose(key, RestoreChoice.KeepLocal));
        Assert(analysis.Decision(key)?.Choice == RestoreChoice.KeepLocal && analysis.Decision(Key(Identity(XmlItemKind.Feed, OtherFeed), RestoreConflictKind.Identity)) is null);

        // References are compared by order: the same sources in another order are a change of the feed.
        var local = Base();
        local.Feeds[0] = FeedWith(Feed, true, Source, SourceB);
        var reordered = Base();
        reordered.Feeds[0] = FeedWith(Feed, true, SourceB, Source);
        Assert(Analyze(local, reordered).Conflicts.Single().Key == key);

        // A semantic field may not take the GUID of a local binding.
        var clash = Base();
        clash.Fields.Clear();
        clash.Profiles.Clear();
        clash.Policies.Clear();
        clash.Fields.Add(Field(LocalField, "lokalni"));
        var field = Identity(XmlItemKind.Field, LocalField);
        var clashKey = Key(field, RestoreConflictKind.Identity, XmlIdentity.LocalBinding(Profile, LocalField));
        Assert(Analyze(Base(), clash).Conflicts.Single().Key == clashKey);
        Assert(Analyze(Base(), clash, RestoreMode.Merge, Choose(clashKey, RestoreChoice.CopyIncoming, id: Id(45))).Conflicts.IsEmpty);
        // Nor may a copy take that GUID.
        var copyKey = Key(Identity(XmlItemKind.Field, NameField), RestoreConflictKind.Identity);
        var unit = Base();
        unit.Fields[0] = unit.Fields[0] with { Unit = "ks" };
        Assert(Analyze(Base(), unit, RestoreMode.Merge, Choose(copyKey, RestoreChoice.CopyIncoming, id: LocalField)).Conflicts.Any(c => c.Key == copyKey));

        // A reference held as a binding and as a record key is retargeted once.
        var incoming = Base();
        incoming.Fields.Clear();
        incoming.Policies.Clear();
        incoming.Fields.Add(Field(Id(12), "NAZEV"));
        incoming.Profiles[0] = new(Profile, Feed, [NewRevision(Id(34), 2, Semantic(Id(12))) with { RecordKeys = [Id(12)] }]);
        var added = Identity(XmlItemKind.Field, Id(12));
        var revision = Identity(XmlItemKind.Revision, Id(34));
        var nameKey = Key(added, RestoreConflictKind.Name, Identity(XmlItemKind.Field, NameField));
        var retarget = Choose(Key(revision, RestoreConflictKind.Reference, added), RestoreChoice.RetargetReference, id: NameField);
        var retargeted = Analyze(Base(), incoming, RestoreMode.Merge, Choose(nameKey, RestoreChoice.KeepLocal), retarget);
        Assert(retargeted.Conflicts.IsEmpty && retargeted.Map.Retargets.Single() == new XmlRetarget(revision, added, Identity(XmlItemKind.Field, NameField)),
            Describe(retargeted.Conflicts));
        // The merged revision binds the retarget, and a repeated import compares it with the same decision.
        var merged = Merge(Base(), incoming, Choose(nameKey, RestoreChoice.KeepLocal), retarget);
        Clean(merged);
        var bound = RevisionOf(merged.Candidate!, Id(34));
        Assert(bound.Plan.Fields.Single().FieldId == NameField && bound.RecordKeys!.SequenceEqual([NameField]));
        var again = Merge(From(merged.Candidate!), incoming, Choose(nameKey, RestoreChoice.KeepLocal), retarget);
        Clean(again);
        Assert(Unchanged(again));
    }
}
