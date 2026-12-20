using System.Diagnostics;

internal static partial class Suite
{
    static int CrashRecoveryHook(string stagePoint, string folder)
    {
        var store = new RecoveryStore(Path.Combine(folder, "rec-store"));
        using var s = ZipSession.Open(Path.Combine(folder, "rv01.zip"));
        var plan = Extraction.Plan(s, Path.Combine(folder, "published"));
        plan.Execute(null, default, null, null, store, hook =>
        {
            if (hook == stagePoint) Process.GetCurrentProcess().Kill();
        });
        return 0;
    }

    static int CrashDuringRecoveryHook(string recoveryPoint, string folder)
    {
        var store = new RecoveryStore(Path.Combine(folder, "rec-store"));
        var pending = store.Inspect();
        if (pending.Length != 1) return 2;
        store.RecoverInternal(pending[0], hook =>
        {
            if (hook == recoveryPoint) Process.GetCurrentProcess().Kill();
        });
        return 0;
    }

    private static void RunChildCrash(params string[] cliArgs)
    {
        var info = new ProcessStartInfo(Environment.ProcessPath!)
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
            CreateNoWindow = true, WorkingDirectory = Environment.CurrentDirectory
        };
        if (Path.GetFileNameWithoutExtension(info.FileName) == "dotnet")
            info.ArgumentList.Add(typeof(Suite).Assembly.Location);
        foreach (string a in cliArgs) info.ArgumentList.Add(a);
        using var child = Process.Start(info)!;
        if (!child.WaitForExit(30000)) { child.Kill(true); child.WaitForExit(); throw new TimeoutException(); }
        Check(child.ExitCode != 0, $"child did not crash for {string.Join(' ', cliArgs)}");
    }

    static void AtC00Tests()
    {
        Test("Rv01BeforePublishCrash", () =>
        {
            string dir = "rv01-before";
            Directory.CreateDirectory(dir);
            byte[] payload = "AT-B-RV-01 before publish test payload"u8.ToArray();
            File.WriteAllBytes(Path.Combine(dir, "rv01.zip"), Fixture("sub/file.txt", payload));
            RunChildCrash("crash-before-rename", dir);

            string pub = Path.Combine(dir, "published");
            Check(!Directory.Exists(pub), "target must not exist before rename");
            var store = new RecoveryStore(Path.Combine(dir, "rec-store"));
            var pending = store.Inspect();
            Check(pending.Length == 1 && pending[0].Kind == RecoveryKind.UnpublishedStaging, $"expected UnpublishedStaging, got count={pending.Length}");
            Check(Directory.Exists(pending[0].Journal.StageRoot), "staging root present before explicit recovery");

            // Inspect is read-only: calling it twice changes nothing
            Check(store.Inspect().Length == 1 && Directory.Exists(pending[0].Journal.StageRoot));

            var outcome = store.Recover(pending[0]);
            Check(outcome.Resolved && outcome.Kind == RecoveryKind.UnpublishedStaging, outcome.Detail);
            Check(!Directory.Exists(pending[0].Journal.StageRoot) && !Directory.Exists(pub));
            Check(store.Inspect().Length == 0, "journal removed after confirmed cleanup");
        });

        Test("Rv01AfterPublishCrash", () =>
        {
            string dir = "rv01-after";
            Directory.CreateDirectory(dir);
            byte[] payload = "AT-B-RV-01 after publish test payload - must survive intact!"u8.ToArray();
            byte[] expectedHash = SHA256.HashData(payload);
            File.WriteAllBytes(Path.Combine(dir, "rv01.zip"), Fixture("sub/file.txt", payload));
            RunChildCrash("crash-after-rename", dir);

            string pub = Path.Combine(dir, "published");
            string file = Path.Combine(pub, "sub", "file.txt");
            Check(Directory.Exists(pub) && File.Exists(file), "published tree must exist");
            Check(Hash(file).SequenceEqual(expectedHash), "published data intact");

            // Published file is still read-only because ACL restoration was interrupted
            bool blockedWrite = false;
            try { File.AppendAllText(file, "x"); }
            catch (UnauthorizedAccessException) { blockedWrite = true; }
            Check(blockedWrite, "published file should be read-only before recovery");

            var store = new RecoveryStore(Path.Combine(dir, "rec-store"));
            var pending = store.Inspect();
            Check(pending.Length == 1 && pending[0].Kind == RecoveryKind.PublishedAclPending, $"expected PublishedAclPending, got count={pending.Length}");

            // Explicit user recovery restores writable private ACL without deleting or modifying published data
            var outcome = store.Recover(pending[0]);
            Check(outcome.Resolved && outcome.Kind == RecoveryKind.PublishedAclPending, outcome.Detail);
            Check(Hash(file).SequenceEqual(expectedHash), "published data untouched after ACL recovery");
            Check(store.Inspect().Length == 0, "journal removed after confirmed ACL recovery");

            // Now normal owner write succeeds!
            File.AppendAllText(file, "!");
            File.WriteAllText(Path.Combine(pub, "sub", "new.txt"), "ok");
        });

        Test("Rv01ConflictMovedAndReplaced", () =>
        {
            string dir = "rv01-conflict";
            string box = Path.Combine(dir, "box");
            Directory.CreateDirectory(box);
            byte[] payload = "AT-B-RV-01 conflict test"u8.ToArray();
            File.WriteAllBytes(Path.Combine(box, "rv01.zip"), Fixture("sub/file.txt", payload));
            RunChildCrash("crash-after-rename", box);

            string recDir = Path.Combine(dir, "rec-copy");
            Directory.Move(Path.Combine(box, "rec-store"), recDir);
            // Move the parent folder and create a foreign folder at the exact old TargetPath
            Directory.Move(box, Path.Combine(dir, "box-moved"));
            string pub = Path.Combine(box, "published");
            Directory.CreateDirectory(pub);
            File.WriteAllText(Path.Combine(pub, "foreign.txt"), "do-not-touch");

            var store = new RecoveryStore(recDir);
            var pending = store.Inspect();
            Check(pending.Length == 1 && pending[0].Kind == RecoveryKind.Conflict, $"replaced folder must be Conflict, got count={pending.Length}");

            var outcome = store.Recover(pending[0]);
            Check(!outcome.Resolved && outcome.Kind == RecoveryKind.Conflict, "Recover must refuse Conflict");
            Check(store.Inspect().Length == 1, "journal retained on Conflict");
            Check(File.ReadAllText(Path.Combine(pub, "foreign.txt")) == "do-not-touch", "foreign folder untouched");

            // Explicit dismissal defers only the journal file preserving original bytes, never touching user directories
            byte[] originalJournal = File.ReadAllBytes(pending[0].JournalPath);
            string deferred = store.DeferConflict(pending[0]);
            Check(store.InspectDetailed().IsClean && File.ReadAllText(Path.Combine(pub, "foreign.txt")) == "do-not-touch");
            Check(File.Exists(deferred) && File.ReadAllBytes(deferred).SequenceEqual(originalJournal),
                "deferred conflict journal must preserve exact original bytes");
        });

        Test("AtCRv01CrashDuringStageCreate", () =>
        {
            string dir = "atcrv01-stage-create";
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, "rv01.zip"), Fixture("a.txt", "hello"u8.ToArray()));
            RunChildCrash("crash-hook", "beforeStageNodeRecord", dir);

            var store = new RecoveryStore(Path.Combine(dir, "rec-store"));
            var insp = store.InspectDetailed();
            Check(!insp.HasError && insp.Entries.Length == 1 && insp.Entries[0].Kind == RecoveryKind.Conflict,
                $"expected Conflict when killed before root Node record, got {insp.Entries.Length}");
            string stageRoot = insp.Entries[0].Journal.StageRoot;
            Check(Directory.Exists(stageRoot), "staging dir must remain untouched on Conflict");
            var outcome = store.Recover(insp.Entries[0]);
            Check(!outcome.Resolved && outcome.Kind == RecoveryKind.Conflict, "Recover must refuse unrecorded root");
            Check(Directory.Exists(stageRoot) && store.InspectDetailed().Entries.Length == 1,
                "both staging dir and journal must be preserved");
        });

        Test("AtCRv01CrashMidExtractionAndRepeatableRecovery", () =>
        {
            string dir = "atcrv01-mid-extract";
            Directory.CreateDirectory(dir);
            string zip = Path.Combine(dir, "rv01.zip");
            using (var fs = File.Create(zip))
            using (var za = new ZipArchive(fs, ZipArchiveMode.Create, false, Encoding.UTF8))
            {
                foreach (string name in new[] { "dir1/f1.txt", "dir1/f2.txt", "dir2/f3.txt", "dir2/f4.txt" })
                {
                    var e = za.CreateEntry(name, CompressionLevel.Optimal);
                    using var es = e.Open();
                    byte[] data = Encoding.UTF8.GetBytes("payload-" + name);
                    es.Write(data, 0, data.Length);
                }
            }

            // 1. Kill child mid-extraction right after creating dir2/f3.txt (before dir2/f4.txt and before publish)
            RunChildCrash("crash-hook", "afterEntryCreate:dir2\\f3.txt", dir);

            var store = new RecoveryStore(Path.Combine(dir, "rec-store"));
            var insp1 = store.InspectDetailed();
            Check(!insp1.HasError && insp1.Entries.Length == 1 && insp1.Entries[0].Kind == RecoveryKind.UnpublishedStaging,
                $"expected UnpublishedStaging after mid-extract crash, got {insp1.Entries.FirstOrDefault()?.Kind}");
            Check(insp1.Entries[0].Journal.Receipts.Length >= 5, "incremental journal must contain root + dirs + created files");
            string stageRoot = insp1.Entries[0].Journal.StageRoot;
            Check(Directory.Exists(stageRoot) && File.Exists(Path.Combine(stageRoot, "dir2", "f3.txt")));

            // 2. Interrupt recovery itself mid-cleanup (after deleting dir2\f3.txt, before deleting dir1\f1.txt)
            RunChildCrash("crash-recover", "delete:dir1\\f1.txt", dir);
            Check(!File.Exists(Path.Combine(stageRoot, "dir2", "f3.txt")), "leaf f3 should have been deleted before recovery crash");
            Check(File.Exists(Path.Combine(stageRoot, "dir1", "f1.txt")), "f1 must remain after interrupted recovery");

            // 3. Re-run recovery -> must safely resume CleaningStaging and remove remaining verified nodes + journal
            var insp2 = store.InspectDetailed();
            Check(!insp2.HasError && insp2.Entries.Length == 1 && insp2.Entries[0].Kind == RecoveryKind.UnpublishedStaging,
                $"interrupted recovery must remain recoverable, got {insp2.Entries.FirstOrDefault()?.Kind}");
            var outcome = store.Recover(insp2.Entries[0]);
            Check(outcome.Resolved && outcome.Kind == RecoveryKind.UnpublishedStaging, outcome.Detail);
            Check(!Directory.Exists(stageRoot), "staging root cleanly removed after resumed recovery");
            Check(store.InspectDetailed().IsClean, "journal removed only after complete cleanup");
        });

        Test("AtCRv01UnrecordedEntryAndCorruptJournalConflict", () =>
        {
            // Mutation A: kill between Intent and Node for a child file -> unresolved intent on disk => Conflict
            string dirA = "atcrv01-mut-intent";
            Directory.CreateDirectory(dirA);
            File.WriteAllBytes(Path.Combine(dirA, "rv01.zip"), Fixture("sub/file.txt", "abc"u8.ToArray()));
            RunChildCrash("crash-hook", "beforeEntryNodeRecord:sub\\file.txt", dirA);

            var storeA = new RecoveryStore(Path.Combine(dirA, "rec-store"));
            var inspA = storeA.InspectDetailed();
            Check(inspA.Entries.Length == 1 && inspA.Entries[0].Kind == RecoveryKind.Conflict,
                "unresolved intent on disk must be classified as Conflict");
            Check(!storeA.Recover(inspA.Entries[0]).Resolved, "Recover must refuse unresolved intent");

            // Mutation B: foreign unrecorded file injected into staging directory => Conflict, never deleted!
            string dirB = "atcrv01-mut-foreign";
            Directory.CreateDirectory(dirB);
            File.WriteAllBytes(Path.Combine(dirB, "rv01.zip"), Fixture("sub/file.txt", "abc"u8.ToArray()));
            RunChildCrash("crash-hook", "afterEntryCreate:sub\\file.txt", dirB);
            var storeB = new RecoveryStore(Path.Combine(dirB, "rec-store"));
            var entryB = storeB.InspectDetailed().Entries.Single();
            string foreignFile = Path.Combine(entryB.Journal.StageRoot, "foreign-unrecorded.txt");
            File.WriteAllText(foreignFile, "keep-me");
            var inspB = storeB.InspectDetailed();
            Check(inspB.Entries.Length == 1 && inspB.Entries[0].Kind == RecoveryKind.Conflict,
                "foreign file in staging must trigger Conflict");
            Check(!storeB.Recover(inspB.Entries[0]).Resolved && File.Exists(foreignFile),
                "foreign file must never be deleted");

            // Mutation C: truncated / corrupt journal file => Conflict, never treated as resolved!
            string dirC = "atcrv01-mut-corrupt";
            Directory.CreateDirectory(dirC);
            var storeC = new RecoveryStore(Path.Combine(dirC, "rec-store"));
            Directory.CreateDirectory(storeC.DirectoryPath);
            string brokenLog = Path.Combine(storeC.DirectoryPath, Guid.NewGuid().ToString("N") + ".recovery.log");
            File.WriteAllText(brokenLog, "{\"t\":\"H\",\"v\":2,\"op\":\"partial"); // truncated without newline
            var inspC = storeC.InspectDetailed();
            Check(inspC.Entries.Length == 1 && inspC.Entries[0].Kind == RecoveryKind.Conflict,
                "truncated journal must be Conflict");
            Check(!storeC.Recover(inspC.Entries[0]).Resolved && File.Exists(brokenLog),
                "corrupt journal must not be marked resolved or deleted");
        });

        Test("AtCRv01IncrementalPerformance2000Entries", () =>
        {
            string dir = "atcrv01-perf-2k";
            Directory.CreateDirectory(dir);
            string zip = Path.Combine(dir, "many.zip");
            using (var fs = File.Create(zip))
            using (var za = new ZipArchive(fs, ZipArchiveMode.Create, false, Encoding.UTF8))
            {
                for (int i = 0; i < 2000; i++)
                {
                    var e = za.CreateEntry($"g{i / 200}/f{i:D4}.txt", CompressionLevel.NoCompression);
                    using var es = e.Open();
                    es.WriteByte((byte)(i & 0xFF));
                }
            }
            var store = new RecoveryStore(Path.Combine(dir, "rec-store"));
            var sw = Stopwatch.StartNew();
            using var session = ZipSession.Open(zip);
            var res = Extraction.Plan(session, Path.Combine(dir, "out")).RunWithRecovery(store);
            sw.Stop();
            Check(res.Status == Outcome.Completed && res.Entries == 2000, res.ToString());
            Check(store.InspectDetailed().IsClean, "journal removed on completion");
            Console.WriteLine($"  [PERF AT-C-RV-01] 2000 entries with incremental journal: {sw.ElapsedMilliseconds} ms");
            Check(sw.ElapsedMilliseconds < 15000, $"incremental journal too slow: {sw.ElapsedMilliseconds} ms");
        });

        Test("AtCRv04JournalRemovalFailurePreservesPublished", () =>
        {
            string dir = "atcrv04-journal-remove-fail";
            Directory.CreateDirectory(dir);
            byte[] payload = "Published output must stay valid even if journal delete fails"u8.ToArray();
            byte[] expectedHash = SHA256.HashData(payload);
            string zip = Path.Combine(dir, "rv01.zip");
            File.WriteAllBytes(zip, Fixture("ok.txt", payload));
            var store = new RecoveryStore(Path.Combine(dir, "rec-store"));
            using var s = ZipSession.Open(zip);
            string target = Path.Combine(dir, "published");
            var plan = Extraction.Plan(s, target);
            var res = plan.Execute(null, default, null, null, store, hook =>
            {
                if (hook == "beforeJournalRemove") throw new IOException("Simulated locked journal file");
            });
            Check(res.Status == Outcome.Partial && res.CreatedPath == Path.GetFullPath(target),
                $"expected Partial with CreatedPath=target, got {res}");
            Check(File.Exists(Path.Combine(target, "ok.txt")) && Hash(Path.Combine(target, "ok.txt")).SequenceEqual(expectedHash),
                "published file must exist with intact SHA-256");
        });

        Test("Rv02DeflateTrailingProbe", () =>
        {
            // 1. Valid Deflate stream passes
            byte[] raw = Encoding.UTF8.GetBytes("Singularity RV-02 Deflate stream check 1234567890");
            using (var sValid = ZipSession.Open(Save(Fixture("a", raw, method: 8))))
                Check(sValid.Verify().Bytes == raw.Length);

            // 2. Trailing bytes exceeding .NET 10 DeflateStream 8 KiB read-ahead window MUST be rejected as Corrupt
            byte[] compressed;
            using (var ms = new MemoryStream())
            {
                using (var ds = new DeflateStream(ms, CompressionLevel.Optimal, true)) ds.Write(raw, 0, raw.Length);
                compressed = ms.ToArray();
            }
            byte[] withLargeTail = [.. compressed, .. new byte[9000]];
            string largeTailZip = Save(BuildRawMethod8Zip("a", raw, withLargeTail));
            using (var sLarge = ZipSession.Open(largeTailZip))
                Reject(() => sLarge.Verify(), Problem.Corrupt);

            // 3. Truncated Deflate stream MUST be rejected as Corrupt
            byte[] truncated = compressed[..^1];
            string truncZip = Save(BuildRawMethod8Zip("a", raw, truncated));
            using (var sTrunc = ZipSession.Open(truncZip))
                Reject(() => sTrunc.Verify(), Problem.Corrupt);
        });
    }

    private static byte[] BuildRawMethod8Zip(string name, byte[] uncompressed, byte[] packedBytes)
    {
        byte[] nb = Encoding.UTF8.GetBytes(name);
        uint crc = Checksum.Of(uncompressed);
        using var m = new MemoryStream();
        using var w = new BinaryWriter(m, Encoding.UTF8, true);
        w.Write(0x04034b50u); w.Write((ushort)20); w.Write((ushort)0x800); w.Write((ushort)8);
        w.Write((ushort)0); w.Write((ushort)0); w.Write(crc);
        w.Write((uint)packedBytes.Length); w.Write((uint)uncompressed.Length);
        w.Write((ushort)nb.Length); w.Write((ushort)0); w.Write(nb);
        w.Write(packedBytes);
        uint cdOffset = (uint)m.Position;
        w.Write(0x02014b50u); w.Write((ushort)20); w.Write((ushort)20); w.Write((ushort)0x800); w.Write((ushort)8);
        w.Write((ushort)0); w.Write((ushort)0); w.Write(crc);
        w.Write((uint)packedBytes.Length); w.Write((uint)uncompressed.Length);
        w.Write((ushort)nb.Length); w.Write((ushort)0); w.Write((ushort)0); w.Write((ushort)0);
        w.Write((ushort)0); w.Write(0u); w.Write(0u); w.Write(nb);
        uint cdSize = (uint)m.Position - cdOffset;
        w.Write(0x06054b50u); w.Write((ushort)0); w.Write((ushort)0);
        w.Write((ushort)1); w.Write((ushort)1); w.Write(cdSize); w.Write(cdOffset); w.Write((ushort)0);
        return m.ToArray();
    }
}
