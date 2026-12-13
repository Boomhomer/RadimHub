using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using static BackupV2.Container;

namespace BackupV2;

internal static class RecoveryChecks
{
    public static async Task RunAsync(string root)
    {
        foreach (RecoveryPoint point in Enum.GetValues<RecoveryPoint>().Where(point => point != RecoveryPoint.BeforeRollback))
        {
            await ScenarioAsync(async (path, operation, engine, expected) =>
            {
                await ChildAsync(operation, "apply", point, "kill");
                var outcome = point switch
                {
                    RecoveryPoint.BeforeIntent => RecoveryOutcome.NoIntent,
                    RecoveryPoint.IntentFlushed => RecoveryOutcome.Blocked,
                    < RecoveryPoint.NewMoved => RecoveryOutcome.RolledBack,
                    _ => RecoveryOutcome.Committed
                };
                await AssertRecoveryAsync(operation, outcome);
                await AssertRecoveryAsync(operation, outcome);
                CheckEvidence(engine, expected, outcome, blockedBeforeRename: true);
                if (point == RecoveryPoint.IntentFlushed)
                    Require(File.Exists(Path.Combine(path, CollectionRecovery.Pending)), "Unpublished journal evidence was discarded.");
                Console.WriteLine($"PASS kill at {point} -> {outcome} -> repeat {outcome}");
            }, merge: point == RecoveryPoint.Confirmed);
        }

        await ScenarioAsync(async (path, operation, engine, expected) =>
        {
            await ChildAsync(operation, "apply", RecoveryPoint.OldMoved, "throw", RecoveryOutcome.Blocked);
            await AssertRecoveryAsync(operation, RecoveryOutcome.Blocked, RecoveryPoint.BeforeRollback, "throw");
            Require(engine.Revision(CollectionRecovery.Live) is null && engine.Revision(CollectionRecovery.Backup) == expected.Original,
                "Rollback failure discarded evidence.");
            Move(path, CollectionRecovery.Stage, "parked");
            await AssertRecoveryAsync(operation, RecoveryOutcome.RolledBack);
            CheckEvidence(engine, expected, RecoveryOutcome.RolledBack, blockedBeforeRename: false);
        });

        await ScenarioAsync(async (path, operation, engine, expected) =>
        {
            await ChildAsync(operation, "apply", RecoveryPoint.NewMoved, "kill");
            Move(path, CollectionRecovery.Backup, "parked");
            await AssertRecoveryAsync(operation, RecoveryOutcome.Blocked);
            Require(engine.Revision(CollectionRecovery.Live) == expected.Candidate && engine.Revision("parked") == expected.Original,
                "Absent protection caused unsafe completion.");
        });

        await ScenarioAsync(async (path, operation, engine, expected) =>
        {
            await ChildAsync(operation, "apply", RecoveryPoint.OldMoved, "kill");
            Move(path, CollectionRecovery.Backup, "parked");
            WriteCollection(path, CollectionRecovery.Backup, "original");
            await AssertRecoveryAsync(operation, RecoveryOutcome.Blocked);
            Require(engine.Revision("parked") == expected.Original && engine.Revision(CollectionRecovery.Live) is null,
                "Replacement protection was trusted.");
        });

        await ScenarioAsync(async (path, operation, engine, expected) =>
        {
            await ChildAsync(operation, "apply", RecoveryPoint.NewStored, "kill");
            File.WriteAllText(Path.Combine(path, CollectionRecovery.Journal), "{");
            await AssertRecoveryAsync(operation, RecoveryOutcome.Blocked);
            Require(engine.Revision(CollectionRecovery.Backup) == expected.Original
                && engine.Revision(CollectionRecovery.Live) == expected.Candidate, "Malformed journal caused a write.");
        });

        await ScenarioAsync(async (path, operation, engine, expected) =>
        {
            await ChildAsync(operation, "apply", RecoveryPoint.OldMoved, "kill");
            string original = Path.Combine(path, CollectionRecovery.Backup, "notes.txt");
            using (var locked = new FileStream(original, FileMode.Open, FileAccess.Read, FileShare.None))
                await AssertRecoveryAsync(operation, RecoveryOutcome.Blocked);
            await AssertRecoveryAsync(operation, RecoveryOutcome.RolledBack);
            CheckEvidence(engine, expected, RecoveryOutcome.RolledBack, blockedBeforeRename: false);
        });

        await ScenarioAsync(async (path, operation, engine, expected) =>
        {
            await ChildAsync(operation, "apply", RecoveryPoint.BeforeOldMove, "cancel", RecoveryOutcome.Blocked);
            await AssertRecoveryAsync(operation, RecoveryOutcome.RolledBack);
            CheckEvidence(engine, expected, RecoveryOutcome.RolledBack, blockedBeforeRename: false);
        });

        await ScenarioAsync(async (path, operation, engine, expected) =>
        {
            File.WriteAllText(Path.Combine(path, CollectionRecovery.Stage, "index.txt"), "bad");
            await ChildAsync(operation, "apply", null, "normal", RecoveryOutcome.Blocked);
            Require(engine.Revision(CollectionRecovery.Live) == expected.Original
                && engine.Revision(CollectionRecovery.Backup) is null && !File.Exists(Path.Combine(path, CollectionRecovery.Journal)),
                "Invalid candidate caused a journal or live write.");
        });

        await ScenarioAsync(async (path, operation, engine, expected) =>
        {
            Rewrite(path, CollectionRecovery.Live, "changed after plan");
            await ChildAsync(operation, "apply", null, "normal", RecoveryOutcome.Blocked);
            Require(engine.Revision(CollectionRecovery.Live) != expected.Original && engine.Revision(CollectionRecovery.Backup) is null
                && !File.Exists(Path.Combine(path, CollectionRecovery.Journal)), "Changed live revision was overwritten.");
        });

        await ScenarioAsync(async (path, operation, engine, expected) =>
        {
            string lockPath = Path.Combine(path, CollectionRecovery.Lock);
            using (var busy = new FileStream(lockPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
                await ChildAsync(operation, "apply", null, "normal", RecoveryOutcome.Blocked);
            await ChildAsync(operation, "apply", null, "normal", RecoveryOutcome.Committed);
            CheckEvidence(engine, expected, RecoveryOutcome.Committed, blockedBeforeRename: false);
        }, merge: true);

        Console.WriteLine("PASS 11 process-kill checkpoints and 9 additional recovery/domain/fault scenarios");

        async Task ScenarioAsync(Func<string, Guid, CollectionRecovery, CollectionJournal, Task> action, bool merge = false)
        {
            var sandbox = new OwnedStage(root);
            string path = sandbox.DirectoryPath;
            Guid operation = Guid.ParseExact(Path.GetFileName(path), "N");
            try
            {
                using (var marker = sandbox.Create(CollectionRecovery.Marker))
                    marker.Write(Encoding.ASCII.GetBytes(operation.ToString("N")));
                using (var sentinel = sandbox.Create("unrelated.bin"))
                    sentinel.WriteByte(42);
                WriteCollection(path, CollectionRecovery.Live, "original");
                WriteCollection(path, CollectionRecovery.Stage, merge ? "original\nnew" : "replacement");
                var engine = new CollectionRecovery(path, operation);
                var expected = new CollectionJournal(1, operation, engine.Revision(CollectionRecovery.Live)!,
                    engine.Revision(CollectionRecovery.Stage)!, JournalState.Intent);
                using (var plan = sandbox.Create(CollectionRecovery.Plan))
                    JsonSerializer.Serialize(plan, expected, Manifest.Json);
                await action(path, operation, engine, expected);
                Require(File.ReadAllBytes(Path.Combine(path, "unrelated.bin")).SequenceEqual(new byte[] { 42 }),
                    "Recovery changed unrelated data.");
                CleanKnown(path);
                sandbox.Dispose();
            }
            catch (Exception error)
            {
                throw new InvalidOperationException($"Synthetic scenario evidence preserved in {path}", error);
            }
        }

        Task AssertRecoveryAsync(Guid operation, RecoveryOutcome result, RecoveryPoint? point = null, string effect = "normal") =>
            ChildAsync(operation, "recover", point, effect, result);
    }

    private static void CheckEvidence(CollectionRecovery engine, CollectionJournal expected, RecoveryOutcome outcome, bool blockedBeforeRename)
    {
        if (outcome == RecoveryOutcome.Committed)
            Require(engine.Revision(CollectionRecovery.Live) == expected.Candidate && engine.Revision(CollectionRecovery.Backup) == expected.Original
                && engine.Revision(CollectionRecovery.Stage) is null, "Committed contents or protection do not match.");
        else
            Require((outcome != RecoveryOutcome.Blocked || blockedBeforeRename) && engine.Revision(CollectionRecovery.Live) == expected.Original
                && engine.Revision(CollectionRecovery.Backup) is null, "Original was not retained.");
    }

    internal static int Child(string root, string id, string mode, string pointText, string effect)
    {
        if (!Guid.TryParseExact(id, "N", out var operation) || operation.ToString("N") != id
            || mode is not ("apply" or "recover") || effect is not ("normal" or "kill" or "throw" or "cancel"))
            return 2;
        RecoveryPoint? point = pointText == "-" ? null : Enum.Parse<RecoveryPoint>(pointText);
        var engine = new CollectionRecovery(Path.Combine(root, id), operation);
        RecoveryOutcome result;
        try { result = mode == "apply" ? engine.Apply(Checkpoint) : engine.Recover(Checkpoint); }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException
            or JsonException or OperationCanceledException)
        {
            result = RecoveryOutcome.Blocked;
        }
        Console.WriteLine(result);
        return 0;

        void Checkpoint(RecoveryPoint current)
        {
            if (current != point)
                return;
            if (effect == "kill")
            {
                Console.WriteLine("CHECKPOINT");
                Console.Out.Flush();
                Thread.Sleep(Timeout.Infinite);
            }
            if (effect == "throw")
                throw new IOException("Synthetic fault.");
            if (effect == "cancel")
                throw new OperationCanceledException("Synthetic cancellation.");
        }
    }

    private static async Task ChildAsync(Guid operation, string mode, RecoveryPoint? point, string effect, RecoveryOutcome? expected = null)
    {
        var config = new ProcessStartInfo(Environment.ProcessPath!)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        if (Path.GetFileNameWithoutExtension(config.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            config.ArgumentList.Add(typeof(RecoveryChecks).Assembly.Location);
        foreach (string value in new[] { "recovery-child", operation.ToString("N"), mode, point?.ToString() ?? "-", effect })
            config.ArgumentList.Add(value);
        using var child = Process.Start(config) ?? throw new IOException("Unable to start owned child.");
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        try
        {
            string? line = await child.StandardOutput.ReadLineAsync(timeout.Token);
            if (effect == "kill")
            {
                Require(line == "CHECKPOINT", $"Child never reached {point}. Output: {line}");
                child.Kill();
                await child.WaitForExitAsync(timeout.Token);
                Require(child.ExitCode != 0, "The child did not exit via termination.");
            }
            else
            {
                await child.WaitForExitAsync(timeout.Token);
                Require(child.ExitCode == 0 && line == expected.ToString(), $"Expected {expected}, child reported {line}.");
            }
        }
        finally
        {
            if (!child.HasExited)
            {
                child.Kill();
                await child.WaitForExitAsync();
            }
        }
    }

    private static void WriteCollection(string path, string name, string text)
    {
        Directory.CreateDirectory(Path.Combine(path, name));
        Rewrite(path, name, text);
    }

    private static void Rewrite(string path, string name, string text)
    {
        string directory = Path.Combine(path, name);
        byte[] notes = Encoding.UTF8.GetBytes(text);
        File.WriteAllBytes(Path.Combine(directory, "notes.txt"), notes);
        File.WriteAllText(Path.Combine(directory, "index.txt"), Convert.ToHexStringLower(SHA256.HashData(notes)), Encoding.ASCII);
    }

    private static void Move(string path, string from, string to) =>
        Directory.Move(Path.Combine(path, from), Path.Combine(path, to));

    private static void CleanKnown(string path)
    {
        OwnedStage.RejectReparseAncestors(path);
        foreach (string name in new[] { CollectionRecovery.Live, CollectionRecovery.Stage, CollectionRecovery.Backup, "parked" })
        {
            string directory = Path.Combine(path, name);
            if (!Directory.Exists(directory))
                continue;
            OwnedStage.RejectReparseAncestors(directory);
            foreach (string file in new[] { "notes.txt", "index.txt" })
            {
                string member = Path.Combine(directory, file);
                OwnedStage.RejectReparseAncestors(member);
                File.Delete(member);
            }
            Directory.Delete(directory);
        }
        foreach (string name in new[] { CollectionRecovery.Journal, CollectionRecovery.Pending, CollectionRecovery.Lock })
        {
            string file = Path.Combine(path, name);
            if (!File.Exists(file))
                continue;
            OwnedStage.RejectReparseAncestors(file);
            File.Delete(file);
        }
    }
}
