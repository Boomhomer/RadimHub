using System.Text;
using System.Text.Json;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.Restore;
using static XmlRestoreFixture;

/// <summary>SPB-07D.3.2: identities, the reference graph, the identity map and post-remap validation.</summary>
internal static class XmlRestoreIdentityTests
{
    internal static void Register(Action<string, Action> run)
    {
        run("SPB-07D.3.2 derived identities are stable, versioned and separate from stored IDs", DerivedIdentities);
        run("SPB-07D.3.2 unique keys follow the collation of their own constraint", Collations);
        run("SPB-07D.3.2 graph rejects identity collisions and scopes local bindings by owner", GraphIdentities);
        run("SPB-07D.3.2 equal projections and repeated analyses give the same identity map", Determinism);
        run("SPB-07D.3.2 author revisions stay immutable and copies get the next free number", RevisionImmutability);
        run("SPB-07D.3.2 semantic fields keep their meaning and local references stay unchanged", FieldMeaning);
        run("SPB-07D.3.2 uniqueness is validated again after remapping and renaming", PostRemapNames);
        run("SPB-07D.3.2 owned items never move silently and owner-scoped items follow a copied owner", Ownership);
        run("SPB-07D.3.2 retargeting requires a compatible target of the same kind", Retargeting);
        run("SPB-07D.3.2 kind clashes block, excluded preferences become optional references", KindClash);
        run("SPB-07D.3.2 replace keeps only incoming and explicitly kept items", Replace);
        run("SPB-07D.3.2 identity map encoding is canonical and decisions are unique", Encoding_);
        run("SPB-07D.3.2.1 repeating an import after its copies were created changes nothing", RepeatedImport);
        run("SPB-07D.3.2.1 replace keeps an absent part and empties a present empty part", AbsentAndEmpty);
        run("SPB-07D.3.2.1 retargeted and remapped references stay valid in their context", ReferenceContext);
        run("SPB-07D.3.2.1 a changed resolved lineage blocks takeover, so predecessors cannot form a cycle", PredecessorLineage);
    }

    private static void Assert(bool condition, string message = "XML restore identity assertion failed")
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static string Failure(Action action)
    {
        try { action(); }
        catch (InvalidDataException error) { return error.Message; }
        throw new InvalidOperationException("The operation was expected to fail.");
    }

    private static XmlDisposition Disposition(XmlRestoreAnalysis analysis, XmlIdentity incoming) =>
        analysis.Map.Find(incoming)?.Disposition ?? throw new InvalidOperationException($"No map entry for {incoming}.");

    private static bool Has(XmlRestoreAnalysis analysis, ConflictKey key) => analysis.Conflicts.Any(conflict => conflict.Key == key);

    private static void Clean(XmlRestoreAnalysis analysis) => Assert(analysis.Conflicts.IsEmpty,
        "Unexpected conflicts: " + string.Join("; ", analysis.Conflicts.Select(c => $"{c.Key} {c.Description}")));

    // The feed and schema of Base() without fields, profiles and policies. An incoming payload cannot hold
    // two active keys that differ only in case, so collisions with the local field come from this one.
    private static XmlRestoreFixture Catalog()
    {
        var fixture = Base();
        fixture.Fields.Clear();
        fixture.Profiles.Clear();
        fixture.Policies.Clear();
        return fixture;
    }

    private static RestoreResolution Choose(ConflictKey key, RestoreChoice choice, string? name = null, Guid? id = null) =>
        new(key, choice, name, id);

    private static void DerivedIdentities()
    {
        // Golden value computed independently from the documented algorithm (SHA-256, UUID version 8).
        var brand = XmlIdentity.Category("brand");
        Assert(brand.Id == Guid.Parse("c03237f1-c8cd-8017-9ecf-1086cfc56fec"), brand.Id.ToString());
        Assert(brand == XmlIdentity.Category("brand") && brand.Id.Version == 8 && XmlIdentityIds.IsDerived(brand.Id));
        // The text key stays the identity and category keys are case-sensitive (SQLite BINARY).
        Assert(XmlIdentity.Category("Brand") != brand && XmlIdentity.Category("Brand").Id != brand.Id);
        Assert(!XmlIdentityIds.IsDerived(Guid.NewGuid()) && !XmlIdentityIds.IsDerived(NameField));
        Assert(XmlIdentityIds.Derive(XmlItemKind.Workspace, null, "brand") != brand.Id);

        var first = XmlIdentity.LocalBinding(Profile, LocalField);
        var second = XmlIdentity.LocalBinding(Id(32), LocalField);
        Assert(first != second && first.ConflictId != second.ConflictId && first.ConflictId != LocalField);
        Assert(XmlIdentityIds.IsDerived(first.ConflictId) && XmlIdentity.Policy(Feed).ConflictId != Feed);
        Assert(XmlIdentity.Workspace.TargetId == XmlIdentity.WorkspaceTarget && brand.TargetId == XmlIdentity.CatalogTarget);
    }

    private static void Collations()
    {
        Assert(new XmlUniqueKey("field.key", "KOD", XmlCollation.AsciiNoCase).Normalized == "kod");
        // SQLite NOCASE folds only ASCII letters, .NET OrdinalIgnoreCase folds all of them.
        Assert(new XmlUniqueKey("x", "ŽLUŤ", XmlCollation.AsciiNoCase).Normalized != new XmlUniqueKey("x", "žluť", XmlCollation.AsciiNoCase).Normalized);
        Assert(new XmlUniqueKey("x", "ŽLUŤ", XmlCollation.OrdinalIgnoreCase).Normalized == new XmlUniqueKey("x", "žluť", XmlCollation.OrdinalIgnoreCase).Normalized);
        Assert(new XmlUniqueKey("x", "A", XmlCollation.Ordinal).Normalized != new XmlUniqueKey("x", "a", XmlCollation.Ordinal).Normalized);
        var parent = Identity(XmlItemKind.Profile, Profile);
        Assert(new XmlUniqueKey("revision.number", "1", XmlCollation.Ordinal, PerParent: true).Scope(parent) !=
            new XmlUniqueKey("revision.number", "1", XmlCollation.Ordinal, PerParent: true).Scope(Identity(XmlItemKind.Profile, Id(32))));

        // Image names collide regardless of non-ASCII case, as the workspace library compares them.
        var local = Base();
        local.Workspace = NewWorkspace(images: "Žluté");
        var incoming = Base();
        incoming.Workspace = local.Workspace with { ImageProfiles = [local.Workspace.ImageProfiles![0] with { Id = Id(950), Name = "žluté" }] };
        var analysis = Analyze(local, incoming);
        Assert(Has(analysis, Key(Identity(XmlItemKind.ImageProfile, Id(950)), RestoreConflictKind.Name, Identity(XmlItemKind.ImageProfile, Id(900)))));
        Assert(analysis.ConflictsOf(XmlIdentity.WorkspaceTarget).Length == 1 && analysis.ConflictsOf(XmlIdentity.CatalogTarget).IsEmpty);
    }

    private static void GraphIdentities()
    {
        XmlRestoreNode Node(XmlIdentity identity) => new(identity, null, "x", "{}", "{}", XmlEvidence.Complete, []);
        Assert(Failure(() => XmlRestoreGraph.Create([Node(Identity(XmlItemKind.Feed, Id(5))), Node(Identity(XmlItemKind.Group, Id(5)))], []))
            == "XmlRestoreIdentityCollision");
        Assert(Failure(() => XmlRestoreGraph.Create([Node(Identity(XmlItemKind.Feed, Id(5))), Node(Identity(XmlItemKind.Feed, Id(5)))], []))
            == "XmlRestoreDuplicateIdentity");
        Assert(Failure(() => XmlRestoreGraph.Create([Node(Identity(XmlItemKind.Feed, Id(5)))],
            [new(Identity(XmlItemKind.Feed, Id(6)), Identity(XmlItemKind.Feed, Id(5)), XmlReferenceKind.Membership, true)]))
            == "XmlRestoreEdgeWithoutOwner");
        // Workspace and catalog are separate targets, so one GUID may appear once in each.
        _ = XmlRestoreGraph.Create([Node(Identity(XmlItemKind.Feed, Id(5))), Node(Identity(XmlItemKind.ImageProfile, Id(5)))], []);

        var fixture = Base();
        fixture.Feeds.Add(NewFeed(OtherFeed, OtherSource));
        fixture.Profiles.Add(new(Id(32), OtherFeed, [NewRevision(Id(33), 1, Local(LocalField))]));
        var graph = XmlRestoreGraph.Build(fixture.Payload());
        var first = XmlIdentity.LocalBinding(Profile, LocalField);
        var second = XmlIdentity.LocalBinding(Id(32), LocalField);
        Assert(graph.Nodes.ContainsKey(first) && graph.Nodes.ContainsKey(second));
        Assert(graph.From(Identity(XmlItemKind.Revision, Id(33))).Single().To == second);
        Assert(graph.From(Identity(XmlItemKind.Revision, Revision)).Any(edge => edge.To == first));
        Assert(graph.Nodes.Values.Count(node => node.BuiltIn) > 0 && graph.Nodes[Identity(XmlItemKind.Revision, Revision)].Evidence == XmlEvidence.ProjectionOnly);
        Assert(graph.From(Identity(XmlItemKind.Feed, Feed)).Single(edge => edge.Kind == XmlReferenceKind.Contains).To == Identity(XmlItemKind.Source, Source));
    }

    private static void Determinism()
    {
        var local = Base();
        local.Feeds.Add(NewFeed(OtherFeed, OtherSource, "Druhý"));
        var incoming = local.Copy();
        var analysis = Analyze(local, incoming);
        Clean(analysis);
        Assert(Disposition(analysis, Identity(XmlItemKind.Feed, Feed)) == XmlDisposition.Same);
        Assert(Disposition(analysis, Identity(XmlItemKind.Source, Source)) == XmlDisposition.Same);
        // The local mapping confirmation is not portable, so an equal revision proves only its projection.
        Assert(Disposition(analysis, Identity(XmlItemKind.Revision, Revision)) == XmlDisposition.SameProjection);
        Assert(Disposition(analysis, XmlIdentity.LocalBinding(Profile, LocalField)) == XmlDisposition.Same);

        var reordered = local.Copy();
        reordered.Feeds.Reverse();
        var again = Analyze(reordered, incoming);
        Assert(again.Map.Encode().SequenceEqual(analysis.Map.Encode()));
        Assert(Analyze(local, incoming).Map.Encode().SequenceEqual(analysis.Map.Encode()));
    }

    private static void RevisionImmutability()
    {
        var local = Base();
        var incoming = Base();
        incoming.Profiles[0] = new(Profile, Feed, [NewRevision(Revision, 1, Semantic(NameField, "Jiný název"), Local(LocalField))]);
        var revision = Identity(XmlItemKind.Revision, Revision);
        var key = Key(revision, RestoreConflictKind.Identity);

        var merge = Analyze(local, incoming);
        Assert(Has(merge, key) && Disposition(merge, revision) == XmlDisposition.Unresolved);
        Assert(Has(Analyze(local, incoming, RestoreMode.Merge, Choose(key, RestoreChoice.UseIncoming)), key));
        // Replace does not take over a changed revision either.
        Assert(Has(Analyze(local, incoming, RestoreMode.Replace), key));
        Assert(Has(Analyze(local, incoming, RestoreMode.Replace, Choose(key, RestoreChoice.UseIncoming)), key));

        var kept = Analyze(local, incoming, RestoreMode.Merge, Choose(key, RestoreChoice.KeepLocal));
        Clean(kept);
        Assert(Disposition(kept, revision) == XmlDisposition.KeepLocal);

        // The incoming policy follows the copied revision, so it differs from the local policy and needs its own decision.
        var policy = Key(XmlIdentity.Policy(Feed), RestoreConflictKind.Identity);
        Assert(Analyze(local, incoming, RestoreMode.Merge, Choose(key, RestoreChoice.CopyIncoming, id: Id(50))).Conflicts.Single().Key == policy);
        var copy = Analyze(local, incoming, RestoreMode.Merge, Choose(key, RestoreChoice.CopyIncoming, id: Id(50)),
            Choose(policy, RestoreChoice.KeepLocal));
        Clean(copy);
        var entry = copy.Map.Find(revision)!;
        Assert(entry.Disposition == XmlDisposition.Copy && entry.Result == Identity(XmlItemKind.Revision, Id(50)) && entry.Number == 2);
        var result = copy.Result.Nodes[entry.Result];
        Assert(result.Name == "r2" && result.Parent == Identity(XmlItemKind.Profile, Profile));
        Assert(copy.Result.Nodes.ContainsKey(revision) && copy.Result.From(XmlIdentity.Policy(Feed)).Single().To == revision);

        // A copy needs a new, unused, non-derived ID.
        foreach (Guid invalid in new[] { Guid.Empty, NameField, XmlIdentity.Category("brand").Id })
            Assert(Has(Analyze(local, incoming, RestoreMode.Merge, Choose(key, RestoreChoice.CopyIncoming, id: invalid)), key));
    }

    private static void FieldMeaning()
    {
        var local = Base();
        var field = Identity(XmlItemKind.Field, NameField);
        var key = Key(field, RestoreConflictKind.Identity);

        // Presentation may change under one ID.
        var renamed = Base();
        renamed.Fields[0] = renamed.Fields[0] with { Name = "Název produktu" };
        Assert(Has(Analyze(local, renamed), key));
        var taken = Analyze(local, renamed, RestoreMode.Merge, Choose(key, RestoreChoice.UseIncoming));
        Clean(taken);
        Assert(Disposition(taken, field) == XmlDisposition.UseIncoming && taken.Result.Nodes[field].Name == "Název produktu");
        var replaced = Analyze(local, renamed, RestoreMode.Replace);
        Clean(replaced);
        Assert(Disposition(replaced, field) == XmlDisposition.UseIncoming);

        // Meaning may not change under one ID.
        var changed = Base();
        changed.Fields[0] = changed.Fields[0] with { Unit = "ks" };
        Assert(Has(Analyze(local, changed, RestoreMode.Merge, Choose(key, RestoreChoice.UseIncoming)), key));
        Assert(Has(Analyze(local, changed, RestoreMode.Replace), key));

        // The copy needs a new key; the unchanged-looking revision now refers to the copy, so it is no
        // longer the same immutable revision and the user keeps the local one.
        var copyField = Identity(XmlItemKind.Field, Id(11));
        var revision = Identity(XmlItemKind.Revision, Revision);
        var copied = Analyze(local, changed, RestoreMode.Merge, Choose(key, RestoreChoice.CopyIncoming, id: Id(11)));
        Assert(Has(copied, Key(copyField, RestoreConflictKind.Name, field)) && Has(copied, Key(revision, RestoreConflictKind.Identity)));
        var resolved = Analyze(local, changed, RestoreMode.Merge,
            Choose(key, RestoreChoice.CopyIncoming, id: Id(11)),
            Choose(Key(copyField, RestoreConflictKind.Name, field), RestoreChoice.RenameIncoming, "nazev_kusy"),
            Choose(Key(revision, RestoreConflictKind.Identity), RestoreChoice.KeepLocal));
        Clean(resolved);
        Assert(resolved.Map.Find(field)!.Name == "nazev_kusy" && resolved.Result.Nodes[copyField].Keys.Single().Value == "nazev_kusy");
        // Remapping the incoming graph does not change references of retained local items.
        Assert(resolved.Result.From(revision).Any(edge => edge.To == field) && !resolved.Result.From(revision).Any(edge => edge.To == copyField));
        Assert(resolved.Map.Resolve(field) == copyField);
    }

    private static void PostRemapNames()
    {
        var local = Base();
        var incoming = Catalog();
        var added = Identity(XmlItemKind.Field, Id(12));
        var field = Identity(XmlItemKind.Field, NameField);
        incoming.Fields.Add(Field(Id(12), "NAZEV"));
        var key = Key(added, RestoreConflictKind.Name, field);
        Assert(Has(Analyze(local, incoming), key));
        // Field keys use SQLite NOCASE, so a new name differing only in ASCII case still collides.
        var stillTaken = Analyze(local, incoming, RestoreMode.Merge, Choose(key, RestoreChoice.RenameIncoming, "Nazev"));
        Assert(stillTaken.Conflicts.Single(c => c.Key == key).Description.StartsWith("Nový", StringComparison.Ordinal));
        Assert(Has(Analyze(local, incoming, RestoreMode.Merge, Choose(key, RestoreChoice.RenameIncoming, "neplatný klíč")), key));
        Clean(Analyze(local, incoming, RestoreMode.Merge, Choose(key, RestoreChoice.RenameIncoming, "nazev_b")));
        var excluded = Analyze(local, incoming, RestoreMode.Merge, Choose(key, RestoreChoice.KeepLocal));
        Clean(excluded);
        Assert(Disposition(excluded, added) == XmlDisposition.Excluded && !excluded.Result.Nodes.ContainsKey(added));

        // Two incoming items renamed onto one value collide with each other.
        incoming.Fields.Add(Field(Id(13), "NAZEV_B"));
        var both = Analyze(local, incoming, RestoreMode.Merge, Choose(key, RestoreChoice.RenameIncoming, "nazev_b"));
        Assert(Has(both, key) || Has(both, Key(Identity(XmlItemKind.Field, Id(13)), RestoreConflictKind.Name, added)));

        // Revision numbers are unique per profile; a decision assigns the next free number.
        var numbered = Base();
        numbered.Profiles[0] = new(Profile, Feed, [.. numbered.Profiles[0].Revisions, NewRevision(Id(35), 2, Local(LocalField))]);
        var newer = Base();
        newer.Profiles[0] = new(Profile, Feed, [.. newer.Profiles[0].Revisions, NewRevision(Id(34), 2, Semantic(NameField))]);
        var revision = Identity(XmlItemKind.Revision, Id(34));
        var numberKey = Key(revision, RestoreConflictKind.Name, Identity(XmlItemKind.Revision, Id(35)));
        Assert(Has(Analyze(numbered, newer), numberKey));
        var renumbered = Analyze(numbered, newer, RestoreMode.Merge, Choose(numberKey, RestoreChoice.RenameIncoming));
        Clean(renumbered);
        Assert(renumbered.Map.Find(revision)!.Number == 3 && renumbered.Result.Nodes[revision].Name == "r3");
    }

    private static void Ownership()
    {
        var local = Base();
        local.Feeds.Add(NewFeed(OtherFeed, OtherSource));
        var incoming = local.Copy();
        incoming.Policies.Clear();
        incoming.Profiles[0] = incoming.Profiles[0] with { Feed = OtherFeed };
        var profile = Identity(XmlItemKind.Profile, Profile);
        var key = Key(profile, RestoreConflictKind.Identity, Identity(XmlItemKind.Feed, Feed));

        var analysis = Analyze(local, incoming);
        Assert(Has(analysis, key) && Disposition(analysis, profile) == XmlDisposition.Unresolved);
        Assert(Has(Analyze(local, incoming, RestoreMode.Merge, Choose(key, RestoreChoice.UseIncoming)), key));
        Assert(Has(Analyze(local, incoming, RestoreMode.Replace), key));

        // A copied profile takes its local bindings with it; its revision must be copied too, because the
        // same revision ID already belongs to the local profile.
        var copyProfile = Identity(XmlItemKind.Profile, Id(60));
        var revision = Identity(XmlItemKind.Revision, Revision);
        var revisionKey = Key(revision, RestoreConflictKind.Identity, profile);
        var partly = Analyze(local, incoming, RestoreMode.Merge, Choose(key, RestoreChoice.CopyIncoming, id: Id(60)));
        Assert(partly.Conflicts.Single().Key == revisionKey);
        var copied = Analyze(local, incoming, RestoreMode.Merge, Choose(key, RestoreChoice.CopyIncoming, id: Id(60)),
            Choose(revisionKey, RestoreChoice.CopyIncoming, id: Id(61)));
        Clean(copied);
        var binding = copied.Map.Find(XmlIdentity.LocalBinding(Profile, LocalField))!;
        Assert(binding.Disposition == XmlDisposition.New && binding.Result == XmlIdentity.LocalBinding(Id(60), LocalField));
        var copyRevision = Identity(XmlItemKind.Revision, Id(61));
        Assert(copied.Result.Nodes[copyRevision].Parent == copyProfile && copied.Result.Nodes[copyRevision].Name == "r1");
        Assert(copied.Result.From(copyRevision).Any(edge => edge.To == XmlIdentity.LocalBinding(Id(60), LocalField)));
        Assert(copied.Result.From(revision).Any(edge => edge.To == XmlIdentity.LocalBinding(Profile, LocalField)));
    }

    private static void Retargeting()
    {
        var local = Base();
        local.Fields.Add(Field(Id(14), "hmotnost", unit: "kg"));
        var incoming = Catalog();
        var added = Identity(XmlItemKind.Field, Id(12));
        var field = Identity(XmlItemKind.Field, NameField);
        incoming.Fields.Add(Field(Id(12), "NAZEV"));
        incoming.Profiles.Add(new(Profile, Feed, [NewRevision(Id(34), 2, Semantic(Id(12)))]));
        var nameKey = Key(added, RestoreConflictKind.Name, field);
        var revision = Identity(XmlItemKind.Revision, Id(34));
        var referenceKey = Key(revision, RestoreConflictKind.Reference, added);

        var dropped = Analyze(local, incoming, RestoreMode.Merge, Choose(nameKey, RestoreChoice.KeepLocal));
        Assert(dropped.Conflicts.Single().Key == referenceKey);
        Assert(Has(Analyze(local, incoming, RestoreMode.Merge, Choose(nameKey, RestoreChoice.KeepLocal),
            Choose(referenceKey, RestoreChoice.RetargetReference, id: Id(14))), referenceKey));
        Assert(Has(Analyze(local, incoming, RestoreMode.Merge, Choose(nameKey, RestoreChoice.KeepLocal),
            Choose(referenceKey, RestoreChoice.RetargetReference, id: Feed)), referenceKey));
        var retargeted = Analyze(local, incoming, RestoreMode.Merge, Choose(nameKey, RestoreChoice.KeepLocal),
            Choose(referenceKey, RestoreChoice.RetargetReference, id: NameField));
        Clean(retargeted);
        Assert(retargeted.Map.Retargets.Single() == new XmlRetarget(revision, added, field));
        Assert(retargeted.Map.Resolve(revision, added) == field && retargeted.Result.From(revision).Any(edge => edge.To == field));
    }

    private static void KindClash()
    {
        var local = Base();
        local.Feeds.Add(NewFeed(Id(70), Id(71)));
        var incoming = Base();
        incoming.Groups.Add(new(Id(70), "Skupina"));
        incoming.Workspace = NewWorkspace(group: Id(70).ToString("D"));
        var group = Identity(XmlItemKind.Group, Id(70));
        var key = Key(group, RestoreConflictKind.Identity, Identity(XmlItemKind.Feed, Id(70)));
        var analysis = Analyze(local, incoming);
        Assert(Has(analysis, key) && Disposition(analysis, group) == XmlDisposition.Unresolved);
        Assert(Has(Analyze(local, incoming, RestoreMode.Merge, Choose(key, RestoreChoice.CopyIncoming, id: Feed)), key));

        var excluded = Analyze(local, incoming, RestoreMode.Merge, Choose(key, RestoreChoice.KeepLocal));
        Clean(excluded);
        Assert(Disposition(excluded, group) == XmlDisposition.Excluded);
        Assert(excluded.OptionalReferences.Single() == new XmlRestoreEdge(XmlIdentity.Workspace, group, XmlReferenceKind.Preference, false));

        var copied = Analyze(local, incoming, RestoreMode.Merge, Choose(key, RestoreChoice.CopyIncoming, id: Id(72)));
        Clean(copied);
        Assert(copied.OptionalReferences.IsEmpty && copied.Result.From(XmlIdentity.Workspace).Single().To == Identity(XmlItemKind.Group, Id(72)));
    }

    private static void Replace()
    {
        var local = Base();
        local.Feeds.Add(NewFeed(Id(70), Id(71)));
        var incoming = Base();
        incoming.Feeds[0] = incoming.Feeds[0] with { Name = "Nový název" };
        var feed = Identity(XmlItemKind.Feed, Feed);

        var replaced = Analyze(local, incoming, RestoreMode.Replace);
        Clean(replaced);
        Assert(Disposition(replaced, feed) == XmlDisposition.UseIncoming && replaced.Result.Nodes[feed].Name == "Nový název");
        Assert(!replaced.Result.Nodes.ContainsKey(Identity(XmlItemKind.Feed, Id(70))) && !replaced.Result.Nodes.ContainsKey(Identity(XmlItemKind.Source, Id(71))));
        Assert(replaced.Result.Nodes.Values.Any(node => node.BuiltIn) && replaced.Result.Nodes.ContainsKey(Identity(XmlItemKind.Revision, Revision)));

        var kept = Analyze(local, incoming, RestoreMode.Replace, Choose(Key(feed, RestoreConflictKind.Identity), RestoreChoice.KeepLocal));
        Clean(kept);
        Assert(Disposition(kept, feed) == XmlDisposition.KeepLocal && kept.Result.Nodes[feed].Name == local.Feeds[0].Name);

        var merged = Analyze(local, incoming);
        Assert(Has(merged, Key(feed, RestoreConflictKind.Identity)) && merged.Result.Nodes.ContainsKey(Identity(XmlItemKind.Feed, Id(70))));
    }

    private static void Encoding_()
    {
        var local = Base();
        var incoming = Catalog();
        incoming.Fields.Add(Field(Id(12), "NAZEV"));
        var key = Key(Identity(XmlItemKind.Field, Id(12)), RestoreConflictKind.Name, Identity(XmlItemKind.Field, NameField));
        var analysis = Analyze(local, incoming, RestoreMode.Merge, Choose(key, RestoreChoice.RenameIncoming, "nazev_b"));
        var bytes = analysis.Map.Encode();
        string text = Encoding.UTF8.GetString(bytes.AsSpan());
        using var document = JsonDocument.Parse(text);
        var root = document.RootElement;
        Assert(root.EnumerateObject().Select(p => p.Name).SequenceEqual(["entries", "resets", "retargets", "version"]) && root.GetProperty("version").GetInt32() == 1);
        var entries = root.GetProperty("entries").EnumerateArray().ToArray();
        Assert(entries.Length == analysis.Map.Entries.Length && entries.Any(e => e.TryGetProperty("name", out var n) && n.GetString() == "nazev_b"));
        Assert(entries.All(e => e.EnumerateObject().Select(p => p.Name).SequenceEqual(e.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal))));
        Assert(text.Contains("\"key\":\"brand\"", StringComparison.Ordinal));

        var repeated = Analyze(local, incoming, RestoreMode.Merge, Choose(key, RestoreChoice.RenameIncoming, "nazev_b"));
        Assert(repeated.Map.Encode().SequenceEqual(bytes));
        Assert(Failure(() => Analyze(local, incoming, RestoreMode.Merge, Choose(key, RestoreChoice.RenameIncoming, "a"),
            Choose(key, RestoreChoice.KeepLocal))) == "XmlRestoreDuplicateResolution");
    }

    private static void RepeatedImport()
    {
        // A changed revision is copied once; the next import of the same file with the same decisions finds
        // the copy and maps onto it instead of creating another one.
        var incoming = Base();
        incoming.Profiles[0] = new(Profile, Feed, [NewRevision(Revision, 1, Semantic(NameField, "Jiný název"), Local(LocalField))]);
        var revision = Identity(XmlItemKind.Revision, Revision);
        var copyRevision = Identity(XmlItemKind.Revision, Id(50));
        RestoreResolution[] decisions =
        [
            Choose(Key(revision, RestoreConflictKind.Identity), RestoreChoice.CopyIncoming, id: Id(50)),
            Choose(Key(XmlIdentity.Policy(Feed), RestoreConflictKind.Identity), RestoreChoice.KeepLocal)
        ];
        var first = Analyze(Base(), incoming, RestoreMode.Merge, decisions);
        Clean(first);
        Assert(first.Map.Find(revision)!.Disposition == XmlDisposition.Copy && first.Map.Find(revision)!.Number == 2);

        var applied = Base();
        applied.Profiles[0] = new(Profile, Feed, [.. applied.Profiles[0].Revisions,
            NewRevision(Id(50), 2, Semantic(NameField, "Jiný název"), Local(LocalField))]);
        var again = Analyze(applied, incoming, RestoreMode.Merge, decisions);
        Clean(again);
        var entry = again.Map.Find(revision)!;
        Assert(entry.Disposition == XmlDisposition.SameProjection && entry.Result == copyRevision && entry.Number is null);
        Assert(!again.Map.Entries.Any(item => item.Disposition is XmlDisposition.New or XmlDisposition.Copy or XmlDisposition.UseIncoming));
        Assert(again.Result.Nodes[copyRevision].Name == "r2" && Analyze(applied, incoming, RestoreMode.Merge, decisions).Map.Encode().SequenceEqual(again.Map.Encode()));
        // The same decision for a different copy target content is refused, not merged into it.
        var different = Base();
        different.Profiles[0] = new(Profile, Feed, [.. different.Profiles[0].Revisions, NewRevision(Id(50), 2, Semantic(NameField, "Jinak"))]);
        Assert(Has(Analyze(different, incoming, RestoreMode.Merge, decisions), Key(revision, RestoreConflictKind.Identity)));

        // A field copied under a new key: the key is compared as a unique value, not as content.
        var field = Identity(XmlItemKind.Field, NameField);
        var copyField = Identity(XmlItemKind.Field, Id(11));
        var changed = Base();
        changed.Fields[0] = changed.Fields[0] with { Unit = "ks" };
        RestoreResolution[] fieldDecisions =
        [
            Choose(Key(field, RestoreConflictKind.Identity), RestoreChoice.CopyIncoming, id: Id(11)),
            Choose(Key(copyField, RestoreConflictKind.Name, field), RestoreChoice.RenameIncoming, "nazev_kusy"),
            Choose(Key(revision, RestoreConflictKind.Identity), RestoreChoice.KeepLocal)
        ];
        Clean(Analyze(Base(), changed, RestoreMode.Merge, fieldDecisions));
        var withCopy = Base();
        withCopy.Fields.Add(changed.Fields[0] with { Id = Id(11), Key = "nazev_kusy" });
        var repeated = Analyze(withCopy, changed, RestoreMode.Merge, fieldDecisions);
        Clean(repeated);
        Assert(repeated.Map.Find(field)! == new XmlIdentityMapEntry(field, copyField, XmlDisposition.Same));
        Assert(repeated.Result.Nodes[copyField].Keys.Single().Value == "nazev_kusy");
    }

    private static void AbsentAndEmpty()
    {
        var local = Base();
        local.Groups.Add(new(Id(70), "Skupina"));
        local.Workspace = NewWorkspace(Id(70).ToString("D"), "Žluté");

        // An absent catalog keeps the local catalog even in a replace; the present workspace replaces the local one.
        var workspaceOnly = new XmlRestoreFixture { CatalogAbsent = true, Workspace = NewWorkspace(null, "Modré") };
        var kept = Analyze(local, workspaceOnly, RestoreMode.Replace);
        Clean(kept);
        Assert(kept.IsAbsent(XmlIdentity.CatalogTarget) && !kept.IsAbsent(XmlIdentity.WorkspaceTarget));
        foreach (var identity in new[] { Identity(XmlItemKind.Feed, Feed), Identity(XmlItemKind.Revision, Revision), Identity(XmlItemKind.Group, Id(70)) })
            Assert(kept.Result.Nodes.ContainsKey(identity), identity.ToString());
        Assert(kept.Result.Nodes[Identity(XmlItemKind.ImageProfile, Id(900))].Name == "Modré" && kept.OptionalReferences.IsEmpty);

        // A present empty catalog is content: the replace removes the local catalog. The absent workspace stays
        // and its preference for the removed group is an explicit reset bound to the confirmation.
        var empty = new XmlRestoreFixture();
        empty.SchemaGroups.Clear();
        var emptied = Analyze(local, empty, RestoreMode.Replace);
        Clean(emptied);
        Assert(emptied.IsAbsent(XmlIdentity.WorkspaceTarget) && !emptied.IsAbsent(XmlIdentity.CatalogTarget));
        Assert(emptied.Result.Nodes.Values.All(node => node.BuiltIn || node.Identity.TargetId == XmlIdentity.WorkspaceTarget));
        Assert(emptied.Result.Nodes.ContainsKey(Identity(XmlItemKind.ImageProfile, Id(900))));
        var reset = new XmlRestoreEdge(XmlIdentity.Workspace, Identity(XmlItemKind.Group, Id(70)), XmlReferenceKind.Preference, false);
        Assert(emptied.OptionalReferences.Single() == reset && emptied.Map.Resets.Single() == reset);
        using var encoded = JsonDocument.Parse(emptied.Map.Encode().ToArray());
        var item = encoded.RootElement.GetProperty("resets").EnumerateArray().Single();
        Assert(item.GetProperty("kind").GetString() == "Preference" && item.GetProperty("to").GetProperty("id").GetString() == Id(70).ToString("D"));
        // The same empty catalog in a merge removes nothing.
        Assert(Analyze(local, empty).Result.Nodes.ContainsKey(Identity(XmlItemKind.Feed, Feed)));
    }

    private static void ReferenceContext()
    {
        // Locally, revision Revision belongs to the profile of the other feed; incoming, the policy of Feed uses it.
        var local = Base();
        local.Policies.Clear();
        local.Feeds.Add(NewFeed(OtherFeed, OtherSource));
        local.Profiles[0] = new(Profile, Feed, [NewRevision(Id(35), 1, Semantic(NameField), Local(LocalField))]);
        local.Profiles.Add(new(Id(32), OtherFeed, [NewRevision(Revision, 1, Semantic(NameField))]));
        var incoming = Base();
        incoming.Feeds.Add(NewFeed(OtherFeed, OtherSource));
        incoming.Policies[0] = new(Feed, new(new(RadimHub.XmlProcessing.IndexMode.Semantic, "/Element:0:4:root/Element:0:4:item", RevisionId: Revision, Fields: [NameField])));
        var revision = Identity(XmlItemKind.Revision, Revision);
        var policy = XmlIdentity.Policy(Feed);
        var identityKey = Key(revision, RestoreConflictKind.Identity, Identity(XmlItemKind.Profile, Id(32)));
        var referenceKey = Key(policy, RestoreConflictKind.Reference, revision);
        var exclude = Choose(identityKey, RestoreChoice.KeepLocal);

        Assert(Analyze(local, incoming, RestoreMode.Merge, exclude).Conflicts.Single().Key == referenceKey);
        // The local revision with that ID belongs to another feed, so it is not a valid target.
        Assert(Has(Analyze(local, incoming, RestoreMode.Merge, exclude, Choose(referenceKey, RestoreChoice.RetargetReference, id: Revision)), referenceKey));
        var valid = Analyze(local, incoming, RestoreMode.Merge, exclude, Choose(referenceKey, RestoreChoice.RetargetReference, id: Id(35)));
        Clean(valid);
        Assert(valid.Map.Retargets.Single() == new XmlRetarget(policy, revision, Identity(XmlItemKind.Revision, Id(35))));

        // A revision of the right feed that does not bind the policy field is valid only as a target, not in context.
        local.Profiles[0] = new(Profile, Feed, [NewRevision(Id(35), 1, Local(LocalField))]);
        var unbound = Analyze(local, incoming, RestoreMode.Merge, exclude, Choose(referenceKey, RestoreChoice.RetargetReference, id: Id(35)));
        Assert(unbound.Conflicts.Single().Key == Key(policy, RestoreConflictKind.Reference, Identity(XmlItemKind.Field, NameField)));

        // A copied source must be listed by its feed: keeping the local feed leaves the copy unlisted.
        var sourceIncoming = Base();
        sourceIncoming.Feeds[0] = sourceIncoming.Feeds[0] with { Sources = [sourceIncoming.Feeds[0].Sources[0] with { Pattern = "feed2.xml" }] };
        var source = Identity(XmlItemKind.Source, Source);
        var feed = Identity(XmlItemKind.Feed, Feed);
        var copySource = Choose(Key(source, RestoreConflictKind.Identity), RestoreChoice.CopyIncoming, id: Id(60));
        // The feed lists the copy only after its source is decided, which the repeated pass detects.
        Assert(Has(Analyze(Base(), sourceIncoming, RestoreMode.Merge, copySource), Key(feed, RestoreConflictKind.Identity)));
        var unlisted = Analyze(Base(), sourceIncoming, RestoreMode.Merge, copySource, Choose(Key(feed, RestoreConflictKind.Identity), RestoreChoice.KeepLocal));
        Assert(unlisted.Conflicts.Single().Key == Key(Identity(XmlItemKind.Source, Id(60)), RestoreConflictKind.Reference, feed));
        Clean(Analyze(Base(), sourceIncoming, RestoreMode.Merge, copySource, Choose(Key(feed, RestoreConflictKind.Identity), RestoreChoice.UseIncoming)));
    }

    private static void PredecessorLineage()
    {
        // Local lineage G -> F -> P, incoming lineage F -> P -> G with a changed P. Copying P, keeping G and
        // taking over F would close the cycle F -> P' -> G -> F; F's resolved lineage changed, so it is refused.
        Guid f = Id(80), p = Id(81), g = Id(82);
        var local = Base();
        local.Fields.Add(Field(p, "p") with { Archived = true });
        local.Fields.Add(Field(f, "f") with { Archived = true, Previous = p });
        local.Fields.Add(Field(g, "g") with { Previous = f });
        var incoming = Base();
        incoming.Fields.Add(Field(g, "g") with { Archived = true });
        incoming.Fields.Add(Field(p, "p", unit: "x") with { Archived = true, Previous = g });
        incoming.Fields.Add(Field(f, "f") with { Previous = p });
        XmlIdentity F = Identity(XmlItemKind.Field, f), P = Identity(XmlItemKind.Field, p), G = Identity(XmlItemKind.Field, g);
        var copyP = Choose(Key(P, RestoreConflictKind.Identity), RestoreChoice.CopyIncoming, id: Id(91));
        var keepG = Choose(Key(G, RestoreConflictKind.Identity), RestoreChoice.KeepLocal);
        var takeF = Choose(Key(F, RestoreConflictKind.Identity), RestoreChoice.UseIncoming);

        // Without the copy, the lineage of F is unchanged and F may be taken over.
        Clean(Analyze(local, incoming, RestoreMode.Merge, Choose(Key(P, RestoreConflictKind.Identity), RestoreChoice.KeepLocal), keepG, takeF));
        var refused = Analyze(local, incoming, RestoreMode.Merge, copyP, keepG, takeF);
        Assert(refused.Conflicts.Single().Key == Key(F, RestoreConflictKind.Identity));
        Assert(Has(Analyze(local, incoming, RestoreMode.Replace, copyP, keepG), Key(F, RestoreConflictKind.Identity)));

        var copied = Analyze(local, incoming, RestoreMode.Merge, copyP, keepG, Choose(Key(F, RestoreConflictKind.Identity), RestoreChoice.CopyIncoming, id: Id(90)));
        Clean(copied);
        var chain = new List<XmlIdentity> { Identity(XmlItemKind.Field, Id(90)) };
        while (copied.Result.From(chain[^1]).FirstOrDefault(edge => edge.Kind == XmlReferenceKind.Predecessor) is { } edge)
        {
            Assert(!chain.Contains(edge.To) && chain.Count < 10, "Predecessor cycle in the result graph.");
            chain.Add(edge.To);
        }
        Assert(chain.SequenceEqual([Identity(XmlItemKind.Field, Id(90)), Identity(XmlItemKind.Field, Id(91)), G, F, P]));
    }
}