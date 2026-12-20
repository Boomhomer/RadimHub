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

    private static void RunChildCrash(string mode, string folder)
    {
        var info = new ProcessStartInfo(Environment.ProcessPath!)
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
            CreateNoWindow = true, WorkingDirectory = Environment.CurrentDirectory
        };
        if (Path.GetFileNameWithoutExtension(info.FileName) == "dotnet")
            info.ArgumentList.Add(typeof(Suite).Assembly.Location);
        info.ArgumentList.Add(mode);
        info.ArgumentList.Add(folder);
        using var child = Process.Start(info)!;
        if (!child.WaitForExit(30000)) { child.Kill(true); child.WaitForExit(); throw new TimeoutException(); }
        Check(child.ExitCode != 0, $"child did not crash for {mode}");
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

            // Explicit dismissal removes only the journal file, never user directories
            store.DismissConflict(pending[0]);
            Check(store.Inspect().Length == 0 && File.ReadAllText(Path.Combine(pub, "foreign.txt")) == "do-not-touch");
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
