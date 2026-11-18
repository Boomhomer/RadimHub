using System.Runtime.InteropServices;
using System.Text.Json;
using RadimHub.ImageProcessing;
using static Program;

internal static class SmbLabTests
{
    internal static async Task Run(Func<string, Func<Task>, Task> test)
    {
        await test("C4d actual Windows SMB loopback: scoped integration lab (not remote-server qualification)", async () =>
        {
            using var t = new TestDirectory(); string source = t.Image("src/x.png"); string before = C4Tests.Hash(source);
            string nonce = C4Children.Own(t.Root);
            string uncRoot = @"\\localhost\" + t.Root[0] + "$" + t.Root[2..];
            using (var directory = WindowsFileSafety.Open(uncRoot, WindowsFileSafety.Read, 3, 3, WindowsFileSafety.Backup))
            {
                var facts = WindowsFileSafety.Describe(directory, directory: true);
                Check(facts.Transport == StorageTransport.Smb && facts.Protocol == 0x20000 && (facts.RemoteFlags & 1) != 0, JsonSerializer.Serialize(facts));
                Evidence.Add(new { test = "actual-SMB-transport", kind = "Windows SMB loopback only", facts.Protocol, facts.Major, facts.Minor, facts.Revision, facts.RemoteFlags, facts.FileSystem, facts.CaseMode, facts.Domain, externalServerQualified = false });
            }
            string uncSource = Path.Combine(uncRoot, "src/x.png");
            using (var pin = new FileStream(uncSource, FileMode.Open, FileAccess.Read, FileShare.Read))
                Check((await C4Children.Invoke("--c4-child-lock", uncRoot, nonce, uncSource)).Contains("LOCKS_DENIED=2", StringComparison.Ordinal));
            string caseProbe = Path.Combine(uncRoot, "case-probe.txt"); File.WriteAllText(caseProbe, "probe");
            try { using var collision = new FileStream(caseProbe.ToUpperInvariant(), FileMode.CreateNew, FileAccess.Write); throw new Exception("Case naming collision not enforced"); }
            catch (IOException e) when ((e.HResult & 0xffff) is 80 or 183) { }
            File.Delete(caseProbe);
            foreach (string format in new[] { "full", "share", "short" })
            {
                string target = Path.Combine(uncRoot, "native-format-" + format + ".png");
                string output = await C4Children.Invoke("--c4-child-publish-" + format, uncRoot, nonce, uncSource, target);
                Evidence.Add(new { test = "actual-SMB-rename-name-format", format, output });
            }
            string nativeTarget = Path.Combine(uncRoot, "native-winner.png");
            var nativeResults = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => C4Children.Invoke("--c4-child-publish", uncRoot, nonce, uncSource, nativeTarget)));
            int winners = nativeResults.Count(s => s.Contains("RENAME=0", StringComparison.Ordinal));
            int collisions = nativeResults.Count(s => s.Contains("RENAME=80", StringComparison.Ordinal) || s.Contains("RENAME=183", StringComparison.Ordinal));
            int denied = nativeResults.Count(s => s.Contains("RENAME=5", StringComparison.Ordinal));
            Check(winners <= 1 && winners + collisions + denied == 12);
            if (winners == 1) Check(C4Tests.Hash(nativeTarget) == before); else Check(!File.Exists(nativeTarget));
            bool noReplaceChecked = winners == 1 && collisions == 11;
            Evidence.Add(new { test = "actual-SMB-native-no-replace-probe", winners, collisions, denied, noReplaceChecked, externalServerQualified = false });
            var lab = new RemoteLabScope(uncRoot, ReadLocksChecked: true, NoReplaceChecked: noReplaceChecked, CaseInsensitiveNamesChecked: true);
            using (var checkedPlan = BatchPlan.Create(t.Request([new(uncSource)], C4Tests.Settings(t)), CancellationToken.None, lab)) Check(checkedPlan.Sources.Count == 1);
            var engine = new ImageBatchEngine { TestHooks = new() { RemoteLabScope = lab, BeforeTransaction = () => throw new Exception("TxF forbidden in SMB lab") } };
            using (var mapping = new TemporaryMapping(uncRoot))
            {
                string mappedSource = mapping.Drive + @"\src\x.png";
                using (var mappedPlan = BatchPlan.Create(t.Request([new(uncSource)], C4Tests.Settings(t) with { OutputDirectory = mapping.Drive + @"\frozen-output" }), CancellationToken.None, lab))
                    Check(mappedPlan.Sources.Single().OutputPath.StartsWith(Path.Combine(uncRoot, "frozen-output") + "\\", StringComparison.OrdinalIgnoreCase), "Mapped output was not frozen to UNC in the plan");
                var r = await engine.RunAsync(t.Request([new(uncSource), new(mappedSource), new(uncSource.ToUpperInvariant())], C4Tests.Settings(t)));
                C4Tests.Good(r); Check(r.Duplicates == 2);
                using (var released = new FileStream(uncSource, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
                Evidence.Add(new { test = "actual-SMB-UNC-mapped-case-dedup", r.Duplicates, externalServerQualified = false });
            }
            Directory.CreateDirectory(t.PathOf("remote-output"));
            foreach (var policy in new[] { BatchCollisionPolicy.Skip, BatchCollisionPolicy.Number, BatchCollisionPolicy.Overwrite })
            {
                string targetRoot = Path.Combine(uncRoot, "remote-output", policy.ToString());
                var r = await engine.RunAsync(t.Request([new(uncSource)], C4Tests.Settings(t, policy) with { OutputDirectory = targetRoot }));
                if (noReplaceChecked) C4Tests.Good(r);
                else Check(r.Items.Single().Error?.Code == ImageErrorCode.UnsupportedFeature && !Directory.Exists(targetRoot));
                Evidence.Add(new { test = "actual-SMB-new-output", policy = policy.ToString(), noReplaceChecked, operationAccepted = noReplaceChecked, externalServerQualified = false });
            }
            Directory.CreateDirectory(t.PathOf("remote-output/Overwrite"));
            var overwriteTarget = Path.Combine(uncRoot, "remote-output/Overwrite/x.png"); File.WriteAllText(overwriteTarget, "old complete output"); string old = C4Tests.Hash(overwriteTarget);
            var refused = await engine.RunAsync(t.Request([new(uncSource)], C4Tests.Settings(t, BatchCollisionPolicy.Overwrite) with { OutputDirectory = Path.GetDirectoryName(overwriteTarget) }));
            Check(refused.Items.Single().Error?.Code == ImageErrorCode.UnsupportedFeature && C4Tests.Hash(overwriteTarget) == old);
            // Remote/local views of the SAME physical object are not assumed
            // disjoint merely because their scoped identity domains differ.
            Directory.CreateDirectory(t.PathOf("local-alias-output"));
            string localAlias = t.PathOf("local-alias-output/x.png"); Check(C4Alternatives.Link(localAlias, source));
            refused = await engine.RunAsync(t.Request([new(uncSource)], C4Tests.Settings(t, BatchCollisionPolicy.Overwrite) with { OutputDirectory = t.PathOf("local-alias-output") }));
            Check(refused.Items.Single().Error?.Code == ImageErrorCode.UnsupportedFeature && C4Tests.Hash(localAlias) == before);
            Evidence.Add(new { test = "actual-SMB-local-domain-unknown-overwrite-refused", samePhysicalSourceRetained = C4Tests.Hash(source) == before });
            if (noReplaceChecked)
            {
                foreach (var policy in new[] { BatchCollisionPolicy.Skip, BatchCollisionPolicy.Number })
                {
                    string collisionRoot = Path.Combine(uncRoot, "collisions-" + policy);
                    var request = t.Request([new(uncSource)], C4Tests.Settings(t, policy) with { OutputDirectory = collisionRoot });
                    var races = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => engine.RunAsync(request)));
                    int completed = races.Sum(r => r.Items.Count(i => i.State == BatchItemState.Completed));
                    int skipped = races.Sum(r => r.Items.Count(i => i.State == BatchItemState.Skipped));
                    Check(policy == BatchCollisionPolicy.Skip ? completed == 1 && skipped == 11 : completed == 12 && skipped == 0);
                    Evidence.Add(new { test = "actual-SMB-engine-collisions", policy = policy.ToString(), completed, skipped, externalServerQualified = false });
                }
                Directory.CreateDirectory(t.PathOf("stress-source")); string seed = t.Image("stress-seed.png"); string seedHash = C4Tests.Hash(seed);
                for (int i = 0; i < 2000; i++) File.Copy(seed, t.PathOf("stress-source/x" + i + ".png"));
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var stress = await engine.RunAsync(t.Request([new(Path.Combine(uncRoot, "stress-source"))],
                    C4Tests.Settings(t) with { OutputDirectory = Path.Combine(uncRoot, "stress-output"), QueueCapacity = 3 }));
                C4Tests.Good(stress, 2000); Check(stress.PeakActive <= 2 && stress.PeakQueued <= 3);
                foreach (string path in Directory.EnumerateFiles(t.PathOf("stress-source"))) Check(C4Tests.Hash(path) == seedHash);
                foreach (string path in Directory.EnumerateFiles(t.PathOf("stress-output")))
                { using var decoded = new ImageMagick.MagickImage(path); Check(decoded.Width == 32 && decoded.Height == 24); }
                Check(Directory.GetFiles(t.PathOf("stress-output")).Length == 2000);
                Evidence.Add(new { test = "actual-SMB-loopback-stress", sources = 2000, outputsDecoded = 2000, allSourceHashesUnchanged = true,
                    stress.PeakActive, stress.PeakQueued, elapsedMilliseconds = watch.Elapsed.TotalMilliseconds, externalServerQualified = false });
            }
            else Evidence.Add(new { test = "SMB-loopback-stress-not-run", reason = "No-replace probe did not qualify this run", externalServerQualified = false });
            // Public/default engine has NO remote qualification profile. An unknown
            // remote write must not create a directory before capability rejection.
            var unqualified = await new ImageBatchEngine().RunAsync(t.Request([new(uncSource)], C4Tests.Settings(t)));
            Check(unqualified.Error?.Code == ImageErrorCode.UnsupportedFeature);
            string rejectedDirectory = Path.Combine(uncRoot, "unqualified-must-not-exist");
            unqualified = await new ImageBatchEngine().RunAsync(t.Request([new(source)], C4Tests.Settings(t) with { OutputDirectory = rejectedDirectory }));
            Check(unqualified.Items.Single().Error?.Code == ImageErrorCode.UnsupportedFeature && !Directory.Exists(rejectedDirectory));
            string rejectedSingle = Path.Combine(uncRoot, "unqualified-single.png");
            var single = await new ImageProcessor().ConvertFileAsync(source, rejectedSingle, new() { Format = ImageFileFormat.Png });
            Check(single.Error?.Code == ImageErrorCode.UnsupportedFeature && !File.Exists(rejectedSingle));
            Check(C4Tests.Hash(source) == before); t.CleanTemps();
            Evidence.Add(new { test = "SMB-lab-summary", nativeProcesses = 12, nativeWinners = winners, nativeCollisions = collisions, accessDeniedResults = denied, noReplaceChecked,
                sourceBefore = before, sourceAfter = C4Tests.Hash(source), productionRemoteEnabled = false,
                realCrossHostDisconnectTested = false, externalServerQualified = false });
        });
    }

    private sealed class TemporaryMapping : IDisposable
    {
        internal string Drive { get; }
        internal TemporaryMapping(string share)
        {
            Drive = Enumerable.Range('P', 11).Select(i => ((char)i) + ":").First(d => !Directory.Exists(d + "\\") && !DriveInfo.GetDrives().Any(x => x.Name.StartsWith(d, StringComparison.OrdinalIgnoreCase)));
            var resource = new NetResource { Type = 1, LocalName = Drive, RemoteName = share };
            int error = WNetAddConnection2W(ref resource, null, null, 0); Check(error == 0, "Temporary mapping: " + error);
        }
        public void Dispose()
        {
            int error = WNetCancelConnection2W(Drive, 0, false);
            // This drive was created by this fixture, points only at its private
            // GUID root, and all application handles have already been released.
            // A redirector's cached handles may still require forced removal of
            // this OWN mapping. Never disconnect a share name or another drive.
            if (error == 2401) error = WNetCancelConnection2W(Drive, 0, true);
            Check(error == 0, "Release own mapping: " + error);
        }
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NetResource
    {
        internal uint Scope, Type, DisplayType, Usage;
        internal string? LocalName, RemoteName, Comment, Provider;
    }
    [DllImport("mpr.dll", CharSet = CharSet.Unicode)]
    private static extern int WNetAddConnection2W(ref NetResource resource, string? password, string? user, uint flags);
    [DllImport("mpr.dll", CharSet = CharSet.Unicode)]
    private static extern int WNetCancelConnection2W(string name, uint flags, [MarshalAs(UnmanagedType.Bool)] bool force);
}
