using RadimHub.Backup;
using RadimHub.Core;
using RadimHub.Integration;
using RadimHub.Modules.ImageConverter;
using RadimHub.Restore;
using RadimHub.Shell;
using RadimHub.Shell.BackupV2;
using RadimHub.Shell.UI;
using System.Text.Json;

// SPB-V2-07B-CLOSE (FIN-6): the complete Prism set inside the internal composition itself. The four participants are
// registered in the target profile of V2Context, so its own planner previews and applies them and its own startup recovery
// (before any page or editor) resolves their journal. Unlike prism/prism-crash (FIN-6c) nothing here builds a planner,
// a gate or a coordinator of its own.
internal static partial class BackupLab
{
    private static string PrismDirectory(V2Context lab) => new HubPaths(lab.Target).ModuleDirectory(BackupComponentIds.ImageConverter);

    private static string PrismStamp(PrismRestoreSet store) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
        JsonSerializer.SerializeToUtf8Bytes(store.Inspect(default))));

    private static void Refused(Func<Task> run, string detail)
    {
        try { run().GetAwaiter().GetResult(); }
        catch (Exception e) when (e is not InvalidOperationException { Message: "unexpected" }) { return; }
        throw new InvalidOperationException(detail);
    }

    private static bool Frozen(ImageConverterModule module)
    {
        try { module.TryFreezeForRestore()?.Dispose(); return false; }
        catch (InvalidOperationException) { return true; }
    }

    private static void Released(PrismRestoreSet store, V2Context lab)
    {
        using (File.Open(store.LibraryLock, FileMode.Open, FileAccess.Read, FileShare.None)) { }
        using (new RestoreGate(lab.Recovery).EnterWriter()) { }
    }

    private static async Task PrismContext(string scenario)
    {
        string[] ids = [BackupComponentIds.ImageConverter];
        if (scenario.StartsWith("prism-context-crash-", StringComparison.Ordinal))
        {
            // Child: a transaction of the composition interrupted at one point; the parent kills this process.
            using var lab = Lab.Create();
            PrismStore(lab.Source, Color.Blue);
            var to = PrismStore(lab.Target, Color.Red);
            string original = PrismStamp(to);
            var selection = lab.InspectSelection(ids);
            Require((await lab.Publish(selection, true, null)).State == V2PublicationState.Verified, "export");
            var plan = await lab.Preview(selection.File, ids, RestoreMode.Replace, false, []);
            lab.Coordinator.Checkpoint = (point, i) =>
            {
                if (scenario.Contains("BeforeUndo") && point == RestorePoint.BeforeCommit) throw new IOException("synthetic");
                if (scenario != $"prism-context-crash-{point}-{i}") return;
                Console.WriteLine(Path.GetFileName(lab.Root) + "|" + (point == RestorePoint.AfterTerminal ? PrismStamp(to) : original));
                Console.Out.Flush();
                Thread.Sleep(TimeSpan.FromMinutes(2));
            };
            throw new Exception("missing interruption", lab.Apply(plan, plan.ConfirmationHash, default).Transaction.Failure);
        }

        // 1. Only a complete v3 Replace of a sole, provisioned Prism set plans over the participants; every other shape keeps
        //    the existing adapter, whose plan the composition offers as a preview only.
        using (var lab = Lab.Create())
        {
            PrismStore(lab.Source, Color.Blue);
            var prism = lab.InspectSelection(ids);
            Require((await lab.Publish(prism, true, null)).State == V2PublicationState.Verified, "export");
            await using (var none = await lab.Preview(prism.File, ids, RestoreMode.Replace, false, []))
                Require(none.Disk.Count == 0 && none.LegacyProjection.Steps.Any(s => !V2Context.Locatable(s.Target)), "unprovisioned");
            var to = PrismStore(lab.Target, Color.Red);
            await using (var merge = await lab.Preview(prism.File, ids, RestoreMode.Merge, false, []))
                Require(merge.Disk.Count == 0 && merge.LegacyProjection.Steps.Any(s => !V2Context.Locatable(s.Target)), "merge");
            string[] mixed = [BackupComponentIds.ImageConverter, BackupComponentIds.Shell];
            var both = lab.InspectSelection(mixed);
            Require((await lab.Publish(both, true, null)).State == V2PublicationState.Verified, "export mixed");
            await using (var plan = await lab.Preview(both.File, mixed, RestoreMode.Replace, false, []))
                Require(plan.Disk.Count == 0 && plan.LegacyProjection.Steps.Any(s => !V2Context.Locatable(s.Target)), "mixed");
            await using (var set = await lab.Preview(prism.File, ids, RestoreMode.Replace, false, []))
            {
                Require(set.Disk.Count == 4 && set.LegacyProjection.Steps.Length == 0 && set.UnknownCapacity.Count == 0 &&
                    set.Disk.All(s => s.Target is PrismProjection.Part && lab.Planner.Resolve(s.Target.TargetId, s.StorageIdentity) == s.Target),
                    "participants");
                lab.ValidateTargets(set);
            }
            // An incomplete provisioned library is refused before staging; nothing is repaired or created.
            string blob = Directory.GetFiles(to.Library.BlobDirectory).Single();
            string saved = Path.Combine(lab.Stage, "saved-blob");
            File.Move(blob, saved);
            string before = Fingerprint(lab.Target);
            Refused(async () => { await using var _ = await lab.Preview(prism.File, ids, RestoreMode.Replace, false, []); }, "incomplete");
            Require(Fingerprint(lab.Target) == before && !lab.Work.Blocked, "incomplete changed");
            File.Move(saved, blob);
            Released(to, lab);
            Console.WriteLine("PRISM CONTEXT registration PASS (unprovisioned, merge, mixed preview only; incomplete refused)");
        }

        // 2. Stale plan, editor that cannot freeze, writers and the library during the operation, identical blob, rollback,
        //    commit and the editors kept frozen after the commit.
        foreach (string test in new[] { "stale", "editor", "rollback", "commit" })
        {
            using var lab = Lab.Create();
            var from = PrismStore(lab.Source, Color.Blue);
            var to = PrismStore(lab.Target, test == "commit" ? Color.Blue : Color.Red);
            var selection = lab.InspectSelection(ids);
            Require((await lab.Publish(selection, true, null)).State == V2PublicationState.Verified, "export");
            var gate = new RestoreGate(lab.Recovery);
            var services = new ImageConverterServices(PrismDirectory(lab), gate.EnterWriter);
            Guid asset = ImageConverterTransfer.ReadAssets(PrismDirectory(lab)).Assets.Single().Id;
            using var module = new ImageConverterModule(services);
            var editors = new ShellRestoreEditors(
                [new(BackupComponentIds.ImageConverter, true, "Prism", () => test == "editor" ? null :
                    module.TryFreezeForRestore() is { } held ? (held, Task.CompletedTask) : null)], () => Task.FromResult(false));
            lab.Editors = editors;
            string original = PrismStamp(to);
            await using var plan = await lab.Preview(selection.File, ids, RestoreMode.Replace, false, []);
            Require(plan.Disk.Count == 4, "plan " + test);
            if (test == "stale")
            {
                services.Profiles!.Create("Mezitím", IcdReviewPrismTests.Uses(asset));
                string changed = PrismStamp(to);
                Refused(() => Task.FromResult(lab.Apply(plan, plan.ConfirmationHash, default)), "stale applied");
                Require(PrismStamp(to) == changed && !lab.Work.Blocked, "stale changed");
                Released(to, lab);
                continue;
            }
            if (test == "editor")
            {
                try { lab.Apply(plan, plan.ConfirmationHash, default); throw new Exception("editor ignored"); }
                catch (RestoreEditorsRefusedException) { }
                Require(PrismStamp(to) == original && !lab.Work.Blocked && !Frozen(module), "editor changed");
                Released(to, lab);
                continue;
            }
            bool writerRefused = false, libraryHeld = false;
            lab.Coordinator.Checkpoint = (point, i) =>
            {
                if (point == RestorePoint.BeforeCommit && test == "rollback") throw new IOException("synthetic rollback");
                if (point != RestorePoint.AfterProtection) return;
                try { services.Profiles!.Create("Během obnovy", IcdReviewPrismTests.Uses(asset)); }
                catch (Exception e) when (e is IOException or InvalidOperationException or TimeoutException) { writerRefused = true; }
                try { using (File.Open(to.LibraryLock, FileMode.Open, FileAccess.Read, FileShare.None)) { } }
                catch (IOException) { libraryHeld = true; }
            };
            var result = lab.Apply(plan, plan.ConfirmationHash, default).Transaction;
            lab.Coordinator.Checkpoint = null;
            Require(writerRefused && libraryHeld, $"owners not frozen writer={writerRefused} library={libraryHeld}");
            Require(result.Outcome == (test == "commit" ? RestoreOutcome.Committed : RestoreOutcome.RolledBack), test + result.Outcome);
            if (test == "rollback")
            {
                Require(PrismStamp(to) == original && !Frozen(module) && !lab.Work.Blocked, "rollback state");
                services.Profiles!.Create("Po vrácení", IcdReviewPrismTests.Uses(asset));
            }
            else
            {
                _ = to.Inspect(default);
                Require(Directory.GetFiles(from.Library.BlobDirectory).Select(Path.GetFileName)
                    .SequenceEqual(Directory.GetFiles(to.Library.BlobDirectory).Select(Path.GetFileName)), "identical blob set");
                Require(ImageConverterTransfer.ReadAssets(Path.GetDirectoryName(from.Library.Root)!).Assets.Select(a => (a.Id, a.Sha256))
                    .SequenceEqual(ImageConverterTransfer.ReadAssets(PrismDirectory(lab)).Assets.Select(a => (a.Id, a.Sha256))), "manifest");
                Require(Frozen(module), "editor released after commit");
                await using var again = await lab.Preview(selection.File, ids, RestoreMode.Replace, false, []);
                try { lab.Apply(again, again.ConfirmationHash, default); throw new Exception("retained editors ignored"); }
                catch (RestoreEditorsRefusedException) { }
            }
            Released(to, lab);
            Console.WriteLine($"PRISM CONTEXT {test} PASS");
        }

        // 3. A killed transaction of the composition: V2Context.Resume runs the startup recovery over the same registration
        //    before anything else, twice (the second start is Clean), and keeps the original or the complete commit.
        foreach (var mark in new[] { "ClaimPublished--1", "ProtectedOriginal-0", "PublishedCandidate-2", "BeforeCommit--1",
            "BeforeUndo-2", "AfterTerminal--1" })
        {
            var start = new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!)
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            if (Path.GetFileNameWithoutExtension(start.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
                start.ArgumentList.Add(typeof(BackupLab).Assembly.Location);
            start.ArgumentList.Add("--backup-v2-lab");
            start.ArgumentList.Add("prism-context-crash-" + mark);
            using var proc = System.Diagnostics.Process.Start(start)!;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(120));
            string[] parts;
            try { parts = (await proc.StandardOutput.ReadLineAsync(timeout.Token) ?? "").Split('|'); }
            finally { if (!proc.HasExited) proc.Kill(true); }
            await proc.WaitForExitAsync(timeout.Token);
            Require(parts.Length == 2, mark);
            for (int pass = 0; pass < 2; pass++)
            {
                using var lab = V2Context.Resume(Lab.Grant, parts[0]);
                var expected = pass == 1 ? RestoreOutcome.Clean : mark.StartsWith("AfterTerminal") ? RestoreOutcome.Committed :
                    RestoreOutcome.RolledBack;
                if (lab.Startup.Outcome != expected) throw new Exception(mark + " " + pass + " " + lab.Startup.Outcome, lab.Startup.Failure);
                var set = new PrismRestoreSet(PrismDirectory(lab));
                Require(PrismStamp(set) == parts[1] && !lab.Work.Blocked, mark + " state");
                Released(set, lab);
            }
            Console.WriteLine(mark + " recovered by the composition twice " + parts[1][..12]);
        }

        // 4. The internal restore page: Merge of the set stays a preview with its explanation; a v3 Replace of the provisioned
        //    set offers Apply with the four-part note, and the confirmed plan commits the archive's set.
        using (var lab = Lab.Create())
        {
            var from = PrismStore(lab.Source, Color.Blue);
            var to = PrismStore(lab.Target, Color.Red);
            var selection = lab.InspectSelection(ids);
            Require((await lab.Publish(selection, true, null)).State == V2PublicationState.Verified, "export window");
            var expected = ImageConverterTransfer.ReadAssets(Path.GetDirectoryName(from.Library.Root)!).Assets.Select(a => (a.Id, a.Sha256)).ToArray();
            Require(!expected.SequenceEqual(ImageConverterTransfer.ReadAssets(PrismDirectory(lab)).Assets.Select(a => (a.Id, a.Sha256))), "distinct sets");
            using var form = new V2Window(lab);
            Exception? failure = null;
            form.Shown += async (_, _) =>
            {
                try { await PrismWindow(form, expected); }
                catch (Exception ex) { failure = ex; }
                finally { form.Close(); }
            };
            Application.Run(form);
            if (failure != null) throw new Exception("prism window", failure);
            Released(to, lab);
            Console.WriteLine("PRISM CONTEXT window PASS");
        }
    }

    private static async Task PrismWindow(V2Window form, (Guid, string)[] expected)
    {
        form.Tabs.SelectedIndex = 2;
        var page = form.Restore;
        await page.Verify();
        var mode = Find<ComboBox>(page, "mode");
        var details = Find<Label>(page, "plan");
        var apply = Find<RadimHub.Shell.UI.HubButton>(page, "apply");
        var confirm = Find<CheckBox>(page, "confirm");
        mode.SelectedIndex = 0;
        await page.Preview(false);
        Require(details.Text.Contains("Pouze náhled") && details.Text.Contains("Prism lze obnovit jen samostatně") && !apply.Visible,
            "merge " + details.Text);
        form.ShotThemes("close-prism-merge");
        mode.SelectedIndex = 1;
        await page.Preview(false);
        Require(details.Text.Contains("jedna obnova čtyř částí") && !details.Text.Contains("Pouze náhled") && apply.Visible && !apply.Enabled,
            "replace " + details.Text);
        confirm.Checked = true;
        Require(apply.Enabled, "confirm");
        Control scroll = apply;
        while (scroll is not ScrollableControl { AutoScroll: true }) scroll = scroll.Parent!;
        ((ScrollableControl)scroll).ScrollControlIntoView(apply);
        form.ShotThemes("close-prism-replace");
        await page.ApplyPlan();
        string message = Find<Label>(page, "restoreStatus").Text;
        Require(message == "Obnova testovacích dat byla dokončena." && !form.Context.Work.Blocked && ImageConverterTransfer.ReadAssets(
            PrismDirectory(form.Context)).Assets.Select(a => (a.Id, a.Sha256)).SequenceEqual(expected), message);
        form.ShotThemes("close-prism-committed");
    }
}
