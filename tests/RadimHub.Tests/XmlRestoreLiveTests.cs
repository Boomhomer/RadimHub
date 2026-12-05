using System.Text;
using System.Text.Json.Nodes;
using RadimHub.Backup;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.Restore;
using RadimHub.XmlFeeds;
using static XmlRestoreFixture;
using FeedCatalog = RadimHub.XmlFeeds.FeedCatalog;

internal static partial class XmlRestorePlanTests
{
    internal static void RegisterLiveValidation(Action<string, Action> run)
    {
        run("SPB-07D.4.4.2 strict candidate headers, types, properties and limits", StrictCandidates);
        run("SPB-07D.4.4.2 paired verification under the restore gate is read-only and binds candidate bytes", ReadOnlyValidation);
        run("SPB-07D.4.4.2 changes to workspace, history, permissions and protection invalidate confirmation", LiveRevisionChanges);
        run("SPB-07D.4.4.2 validates confirmed requirements, source order, removals and generation protection against the live result", LiveConditions);
        run("SPB-07D.4.4.2 a subsequent restore preserves existing protections and cannot orphan a suspended source", ExistingLocalState);
        run("SPB-07D.4.4.2 handle identity resolves junctions, symbolic links and local UNC and refuses protected targets", HandlePaths);
        run("SPB-07D.4.4.2 a remote or unavailable path gains no approval and no store is created", UnavailablePath);
    }

    private static void StrictCandidates()
    {
        using var env = new Env();
        Seed(env.Source);
        var plan = env.Preview(env.Export(), RestoreMode.Merge);
        var original = plan.Steps[0].Preview.Candidate;
        var workspace = plan.Steps[1].Preview.Candidate;
        Assert(XmlRestorePlanDocument.ReadCatalog(original).Projection.Candidate!.Feeds.Length == 1);
        Assert(XmlRestorePlanDocument.ReadWorkspace(workspace).WorkingFeed?.Id == FeedId);
        Assert(Failure(() => XmlRestorePlanDocument.ReadCatalog(workspace)) == XmlRestorePlanDocument.Format);
        Assert(Failure(() => XmlRestorePlanDocument.ReadWorkspace(original)) == XmlRestorePlanDocument.Format);
        foreach (Action<JsonObject> change in new Action<JsonObject>[]
        {
            obj => obj["format"] = "other", obj => obj["version"] = 2, obj => obj["version"] = "1",
            obj => obj["mode"] = "0", obj => obj["mode"] = "merge", obj => obj["blocked"] = true,
            obj => obj["projected"] = false, obj => obj.Remove("requirements"), obj => obj["protections"] = null,
            obj => obj["extra"] = false, obj => obj["catalog"]!["state"] = "absent",
            obj => obj["catalog"]!["data"]!["feeds"]![0]!["enabled"] = 1,
            obj => obj["catalog"]!["data"]!["feeds"]![0]!.AsObject().Remove("enabled"),
            obj => obj["catalog"]!["data"]!["feeds"]![0]!["sources"]![0]!["secretId"] = Id(901).ToString("D"),
            obj => obj["requirements"]!.AsArray().Add(obj["requirements"]![0]!.DeepClone()),
            obj => obj["requirements"]![0]!["item"]!["kind"] = "ImageProfile",
            obj => obj["sourceOrders"]![0]!["after"]!.AsArray().Add(FileSource.ToString("D")),
            obj => obj["paths"] = JsonNode.Parse("""[{"source":{"kind":"Source","id":"78420000-0000-0000-0000-000000000001"},"before":"C:\\safe","after":"C:\\..\\unsafe","individual":false}]"""),
        })
        {
            var candidate = JsonNode.Parse(original)!.AsObject();
            change(candidate);
            _ = Failure(() => XmlRestorePlanDocument.ReadCatalog(Encoding.UTF8.GetBytes(candidate.ToJsonString())));
        }
        string text = Encoding.UTF8.GetString(original);
        foreach (string bad in new[]
        {
            "{\"version\":1," + text[1..],
            text.Replace("\"enabled\":true", "\"enabled\":true,\"enabled\":true", StringComparison.Ordinal),
            new string('[', 60) + "0" + new string(']', 60),
            text.Replace("\"paths\":[]", "\"paths\":[" + string.Join(',', Enumerable.Repeat("null", 100_001)) + "]", StringComparison.Ordinal)
        })
        {
            Assert(bad != text);
            Assert(Failure(() => XmlRestorePlanDocument.ReadCatalog(Encoding.UTF8.GetBytes(bad))) == XmlRestorePlanDocument.Format);
        }
        Assert(Failure(() => XmlRestorePlanDocument.ReadCatalog(new byte[BackupLimits.DocumentBytes + 1])) == XmlRestorePlanDocument.Format);
    }

    private static void ReadOnlyValidation()
    {
        using var env = new Env();
        Seed(env.Source);
        var backup = env.Export();
        var planner = env.Restore;
        var gate = new RestoreGate(env.Gate) { ExclusiveWait = TimeSpan.FromMilliseconds(300) };
        var coordinator = new RestoreCoordinator(gate, planner);
        var plan = env.Preview(backup, RestoreMode.Merge, planner: planner);
        // A writer of another flow keeps the validation out; the validating flow itself holds no lease (SPB-07E.2).
        using (var held = new ManualResetEventSlim())
        using (var release = new ManualResetEventSlim())
        {
            var writer = Task.Run(() => { using (gate.EnterWriter()) { held.Set(); release.Wait(); } });
            held.Wait();
            try { coordinator.Validate(plan, plan.ConfirmationHash); throw new InvalidOperationException("The gate was not required"); }
            catch (IOException) { }
            finally { release.Set(); writer.Wait(); }
        }
        var files = env.Files(env.Gate);
        coordinator.Validate(plan, plan.ConfirmationHash);
        Assert(!Directory.Exists(env.Target) && env.Files(env.Gate).SequenceEqual(files));

        env.Install();
        _ = Upgrade(env);
        plan = env.Preview(backup, RestoreMode.Replace, planner: planner);
        var module = env.Files(env.Target);
        coordinator.Validate(plan, plan.ConfirmationHash);
        Assert(env.Files(env.Target).SequenceEqual(module) && env.Files(env.Gate).SequenceEqual(files));
        var bytes = plan.Steps[0].Preview.Candidate;
        // A syntactically valid, same-length mutation still cannot use the confirmed hash.
        int modeOffset = bytes.AsSpan().IndexOf("\"mode\":\"Replace\""u8);
        Assert(modeOffset >= 0);
        "\"mode\":\"Merge  \""u8.CopyTo(bytes.AsSpan(modeOffset));
        Assert(Failure(() => coordinator.Validate(plan, plan.ConfirmationHash)) == "RestoreCandidateChanged");
        Assert(env.Files(env.Target).SequenceEqual(module) && env.Files(env.Gate).SequenceEqual(files));
    }

    private static void LiveRevisionChanges()
    {
        using var env = new Env();
        var seeded = Seed(env.Source);
        env.Install();
        _ = Upgrade(env);
        var backup = env.Export();
        var catalog = new FeedCatalog(env.Target);
        var planner = env.Restore;
        var coordinator = new RestoreCoordinator(new RestoreGate(env.Gate), planner);
        void StaleAfter(Action change)
        {
            var selected = Resolve(env, backup, RestoreMode.Merge, conflict => new(conflict.Key, RestoreChoice.KeepLocal)).Decisions;
            var plan = env.Preview(backup, RestoreMode.Merge, selected, planner: planner);
            coordinator.Validate(plan, plan.ConfirmationHash);
            change();
            try { coordinator.Validate(plan, plan.ConfirmationHash); throw new InvalidOperationException("A stale plan was accepted"); }
            catch (RestorePlanChangedException) { }
        }
        StaleAfter(() => File.AppendAllText(Path.Combine(env.Target, "workspace.json"), " "));
        StaleAfter(() =>
        {
            var feed = catalog.Load(FeedId).Definition;
            catalog.SaveFeed(feed with { Sources = feed.Sources.Select(source => source.Id == FileSource
                ? source with { ApprovalRequired = true } : source).ToArray() });
        });
        Guid generation = Guid.Empty;
        StaleAfter(() => generation = AddHistory(env.Target, seeded));
        var operation = Guid.NewGuid();
        StaleAfter(() => catalog.AddLocalState(operation, [new(RestoreSuspensionKind.FeedEvidence, FeedId, operation)],
            [new(generation, GenerationProtectionReason.Mapping, operation)]));
        StaleAfter(() => catalog.ReleaseProtection(new(generation, GenerationProtectionReason.Mapping, operation)));
    }

    private static void LiveConditions()
    {
        using var env = new Env();
        var existing = Seed(env.Source);
        env.Install();
        _ = Upgrade(env);
        _ = AddHistory(env.Target, existing);
        new FeedCatalog(env.Source).SaveFeed(existing.Feed with { Sources = [.. existing.Feed.Sources.Reverse()] });
        var backup = env.Export();
        var (state, choices) = Resolve(env, backup, RestoreMode.Merge, conflict => new(conflict.Key, RestoreChoice.UseIncoming));
        Assert(state.Catalog is { SourceOrders.Length: 1, Protections.Length: 1 } && state.Catalog.Requirements.Length > 0);
        var planner = env.Restore;
        var plan = env.Preview(backup, RestoreMode.Merge, choices, planner: planner);
        new RestoreCoordinator(new RestoreGate(env.Gate), planner).Validate(plan, plan.ConfirmationHash);
        var catalog = XmlRestorePlanDocument.ReadCatalog(plan.Steps[0].Preview.Candidate);
        var workspace = XmlRestorePlanDocument.ReadWorkspace(plan.Steps[1].Preview.Candidate);
        var local = env.Planner.Read();
        void Invalid(XmlCatalogProjection projection) => Assert(Failure(() =>
            XmlRestoreFinal.VerifyLive(local, RestoreMode.Merge, catalog with { Projection = projection },
                workspace, [.. plan.Steps[1].Preview.Changes])) == "XmlRestorePlanInconsistent");
        Invalid(catalog.Projection with { Requirements = [.. catalog.Projection.Requirements.Where(r => r.Kind != XmlLocalRequirementKind.FeedEvidence)] });
        Invalid(catalog.Projection with { SourceOrders = [] });
        Invalid(catalog.Projection with { Protections = [] });
        Invalid(catalog.Projection with { Removals = [new(new(XmlItemKind.Source, FileSource), [])] });
    }

    private static void ExistingLocalState()
    {
        using var env = new Env();
        var seeded = Seed(env.Source);
        var backup = env.Export();
        env.Install();
        _ = Upgrade(env);
        var catalog = new FeedCatalog(env.Target);
        var generation = AddHistory(env.Target, seeded);
        var extra = seeded.Feed.Sources[0] with { Id = Id(904), Location = @"C:\synthetic-extra.xml" };
        catalog.SaveFeed(seeded.Feed with { Sources = [.. seeded.Feed.Sources, extra] });
        var operation = Guid.NewGuid();
        catalog.AddLocalState(operation, [new(RestoreSuspensionKind.SourceCompletion, extra.Id, operation)],
            [new(generation, GenerationProtectionReason.Source, operation)]);
        var planner = env.Restore;
        var coordinator = new RestoreCoordinator(new RestoreGate(env.Gate), planner);
        var merge = Resolve(env, backup, RestoreMode.Merge, conflict => new(conflict.Key, RestoreChoice.KeepLocal)).Decisions;
        var keep = env.Preview(backup, RestoreMode.Merge, merge, planner: planner);
        var files = env.Files(env.Target);
        coordinator.Validate(keep, keep.ConfirmationHash);
        var replace = Resolve(env, backup, RestoreMode.Replace, conflict => new(conflict.Key, RestoreChoice.UseIncoming)).Decisions;
        var remove = env.Preview(backup, RestoreMode.Replace, replace, planner: planner);
        Assert(Failure(() => coordinator.Validate(remove, remove.ConfirmationHash)) == "XmlRestorePlanInconsistent");
        Assert(env.Files(env.Target).SequenceEqual(files) && catalog.ReadLocalState().Suspensions.Length == 1 &&
            catalog.ReadLocalState().Protections.Length == 1);
    }

    private static void HandlePaths()
    {
        using var env = new Env();
        string protectedFolder = Path.Combine(env.Root, "rozcestnik");
        Directory.CreateDirectory(protectedFolder);
        string file = Path.Combine(protectedFolder, "feed.xml");
        File.WriteAllText(file, "<r/>");
        string junction = Path.Combine(env.Root, "alias");
        ShellComponentTests.Junction(junction, protectedFolder);
        string link = Path.Combine(env.Root, "linked.xml");
        try { VerifyAliases(); }
        finally
        {
            if (File.Exists(link) && File.GetAttributes(link).HasFlag(FileAttributes.ReparsePoint)) File.Delete(link);
            if (File.GetAttributes(junction).HasFlag(FileAttributes.ReparsePoint)) Directory.Delete(junction);
        }

        void VerifyAliases()
        {
            var probe = new XmlRestorePathIdentity(CancellationToken.None);
            var direct = probe.Resolve(new(file));
            Assert(direct is { Present: true, Directory: false }, "Could not read the file's Windows identity");
            string alias = Path.Combine(junction, "feed.xml");
            Assert(probe.Resolve(new(alias)) is { Present: true } followed && followed.Ancestors[^1] == direct!.Ancestors[^1]);
            var same = probe.Resolve(new(@"\\localhost\" + file[0] + "$" + file[2..]));
            Assert(same is { Present: true } && same.Ancestors[^1] == direct!.Ancestors[^1]);
            var networkDrive = new XmlRestorePathIdentity(CancellationToken.None, drive => drive == "Q:" && file[0] != 'Q'
                ? @"\Device\Mup\;LanmanRedirector\;Q:0123456789\localhost\" + file[0] + "$" + file[2..file.LastIndexOf('\\')] : null);
            if (file[0] != 'Q')
                Assert(networkDrive.Resolve(new(@"Q:\feed.xml")) is { Present: true } mapped && mapped.Ancestors[^1] == direct!.Ancestors[^1]);

            bool symlink = true;
            try { File.CreateSymbolicLink(link, @"rozcestnik\feed.xml"); }
            catch (IOException error) when ((error.HResult & 0xFFFF) == 1314)
            {
                symlink = false;
                Console.WriteLine("SKIP real file symbolic link: Windows requires Developer Mode or link creation privilege.");
            }
            if (symlink)
                Assert(probe.Resolve(new(link)) is { Present: true } linked && linked.Ancestors[^1] == direct!.Ancestors[^1]);

            Seed(env.Source, junction);
            var planner = env.Restore;
            var plan = env.Preview(env.Export(), RestoreMode.Merge, planner: planner);
            Assert(Failure(() => new RestoreCoordinator(new RestoreGate(env.Gate), planner).Validate(plan, plan.ConfirmationHash)) ==
                "XmlRestorePathConflict");
            Assert(!Directory.Exists(env.Target));
        }
    }

    private static void UnavailablePath()
    {
        using var env = new Env();
        string missing = Path.Combine(env.Root, "missing");
        Seed(env.Source, missing);
        var noDevice = new XmlRestorePathIdentity(CancellationToken.None, _ => throw new InvalidOperationException("A remote UNC contacted a device"));
        Assert(noDevice.Resolve(new(@"\\untrusted.invalid\share\feed.xml")) is null);
        var probe = new XmlRestorePathIdentity(CancellationToken.None);
        Assert(probe.Resolve(new(Path.Combine(missing, "feed.xml"))) is { Present: false });
        var planner = env.Restore;
        string remapped = Path.Combine(env.Root, "also-missing");
        var plan = env.Preview(env.Export(), RestoreMode.Merge, rules: [new(new(missing), new(remapped))], planner: planner);
        var catalog = XmlRestorePlanDocument.ReadCatalog(plan.Steps[0].Preview.Candidate);
        // A remapped path is canonical: the drive letter is upper case even when the working directory gave it in lower case.
        string prefix = new WindowsAbsolutePath(remapped).Value + "\\";
        Assert(catalog.Paths.Length == 2 && catalog.Paths.All(path => path.After.StartsWith(prefix, StringComparison.Ordinal)),
            "Remapped paths: " + string.Join(" | ", catalog.Paths.Select(path => path.After)));
        var confirmed = new ComponentRestoreValidation(plan.Mode, [], plan.IdentityMaps[ComponentId], plan.Resolutions, plan.Paths);
        var changed = catalog.Paths[0] with { After = Path.Combine(remapped, "other.xml") };
        Assert(Failure(() => XmlRestorePlanDocument.VerifyPaths(catalog with { Paths = catalog.Paths.SetItem(0, changed) }, confirmed)) ==
            XmlRestorePlanDocument.Format);
        Assert(catalog.Projection.Requirements.Contains(new(XmlLocalRequirementKind.SourceCompletion, new(XmlItemKind.Source, FileSource))));
        new RestoreCoordinator(new RestoreGate(env.Gate), planner).Validate(plan, plan.ConfirmationHash);
        Assert(!Directory.Exists(env.Target) && !Directory.Exists(missing) && !Directory.Exists(remapped));
    }
}
