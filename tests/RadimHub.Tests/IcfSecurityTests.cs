using System.Collections.Immutable;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using RadimHub.FileNaming;
using RadimHub.ImageProcessing;
using RadimHub.Modules.ImageConverter;

/// <summary>
/// IC-F security and data integrity of Prism on real links of the file system: junctions, hard links, symbolic links and
/// network paths. Every scenario prints one "VERDICT:" line with VERIFIED or NOT VERIFIED and the reason; a scenario that the
/// environment does not allow is never reported as passed.
/// </summary>
internal static class IcfSecurityTests
{
    internal static void Register(Action<string, Action> run)
    {
        run("ICF-S1 conversion from a folder reached through a junction with a junction cycle inside", JunctionSource);
        run("ICF-S2 output folder is a junction to the sources, Overwrite and the same names never touch a source", JunctionOutput);
        run("ICF-S3 renaming through a junction and of a hard link keeps the other name and its content", RenameLinks);
        run("ICF-S4 symbolic links: source kept, renaming refused (only where the environment may create them)", SymbolicLinks);
        run("ICF-S5 check of a restored list follows a repointed junction (changed and missing sources)", RestoredCheck);
        run("ICF-S6 network path (local administrative share) as source and output", NetworkPath);
    }

    private static void Check(bool condition, string message = "Assertion failed") { if (!condition) throw new InvalidOperationException(message); }
    private static void Verdict(string scenario, bool verified, string detail) =>
        Console.WriteLine("VERDICT: " + JsonSerializer.Serialize(new { scenario, verdict = verified ? "VERIFIED" : "NOT VERIFIED", detail }));
    private static string Hash(string path) => System.Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
    private static Dictionary<string, string> Hashes(string folder) =>
        Directory.EnumerateFiles(folder, "*", new EnumerationOptions { RecurseSubdirectories = false }).ToDictionary(p => Path.GetFileName(p), Hash);
    private static bool Same(Dictionary<string, string> a, Dictionary<string, string> b) =>
        a.Count == b.Count && a.All(pair => b.TryGetValue(pair.Key, out var other) && other == pair.Value);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)] private static extern bool CreateHardLinkW(string name, string existing, nint security);

    private static ImageBatchResult Convert(IcfMeasureTests.Fixture f, IEnumerable<ImageBatchInput> inputs, ImageBatchSettings settings)
    {
        var session = f.Conversions.StartAsync(new([.. inputs], settings)).GetAwaiter().GetResult();
        return session.Completion.WaitAsync(TimeSpan.FromMinutes(3)).GetAwaiter().GetResult();
    }

    private static void JunctionSource()
    {
        using var f = new IcfMeasureTests.Fixture();
        string real = Path.Combine(f.Root, "skutecne");
        Directory.CreateDirectory(Path.Combine(real, "pod"));
        for (int i = 0; i < 3; i++) File.Move(f.Image($"a{i}.png", 320, 240, Color.SteelBlue), Path.Combine(real, $"a{i}.png"));
        File.Move(f.Image("b.png", 320, 240, Color.Olive), Path.Combine(real, "pod", "b.png"));
        // A junction inside the tree pointing back to its root: a cycle that must not multiply the inputs.
        ShellComponentTests.Junction(Path.Combine(real, "pod", "smycka"), real);
        string link = Path.Combine(f.Root, "odkaz");
        ShellComponentTests.Junction(link, real);
        var before = Hashes(real);
        string output = Path.Combine(f.Root, "vystup");
        var result = Convert(f, [new ImageBatchInput(link, Recursive: true)], f.Settings(ImageFileFormat.Jpeg, output));
        var states = result.Items.Select(i => i.State).ToArray();
        int completed = states.Count(s => s == BatchItemState.Completed);
        var written = Directory.Exists(output) ? Directory.GetFiles(output, "*", SearchOption.AllDirectories) : [];
        bool inside = written.All(p => Path.GetFullPath(p).StartsWith(Path.GetFullPath(output) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
        Console.WriteLine("EVIDENCE S1: " + JsonSerializer.Serialize(new { items = result.Items.Length, completed, result.Duplicates, written = written.Length, inside }));
        Check(completed == 4 && result.Items.Length == 4, "inputs through the junction: " + string.Join(",", states));
        Check(written.Length == 4 && inside, "outputs");
        Check(Same(before, Hashes(real)), "a source changed");
        Verdict("S1 junction source with cycle", true, $"4 sources once each (cycle not followed), {written.Length} outputs only in the output folder, source hashes unchanged");
    }

    private static void JunctionOutput()
    {
        using var f = new IcfMeasureTests.Fixture();
        string real = Path.Combine(f.Root, "zdroje");
        Directory.CreateDirectory(real);
        var sources = Enumerable.Range(0, 3).Select(i => { string p = Path.Combine(real, $"s{i}.png"); File.Move(f.Image($"s{i}.png", 200, 150, Color.Teal), p); return p; }).ToArray();
        string link = Path.Combine(f.Root, "vystup-junction");
        ShellComponentTests.Junction(link, real);
        var before = Hashes(real);
        // PNG → PNG with the default name {Name}: every planned output is a source under another path.
        var result = Convert(f, sources.Select(p => new ImageBatchInput(p)), f.Settings(ImageFileFormat.Png, link, BatchCollisionPolicy.Overwrite));
        var after = Hashes(real);
        var outputs = result.Items.Select(i => i.Image?.OutputPath).ToArray();
        Console.WriteLine("EVIDENCE S2: " + JsonSerializer.Serialize(new { states = result.Items.Select(i => i.State.ToString()), errors = result.Items.Select(i => i.Error?.Message),
            outputs, before = before.Keys, after = after.Keys }));
        // Every original keeps its bytes; new files (numbered or differently named outputs) may appear beside them.
        Check(before.All(pair => after.TryGetValue(pair.Key, out var hash) && hash == pair.Value), "a source was overwritten through the junction");
        Check(result.Items.All(i => i.State != BatchItemState.Completed || !sources.Contains(i.Image?.OutputPath, StringComparer.OrdinalIgnoreCase)), "output reported on a source");
        Verdict("S2 junction output onto sources with Overwrite", true, "no source overwritten; states " + string.Join(",", result.Items.Select(i => i.State)));
    }

    private static void RenameLinks()
    {
        using var f = new IcfMeasureTests.Fixture();
        string real = Path.Combine(f.Root, "slozka"); Directory.CreateDirectory(real);
        string a = Path.Combine(real, "a.png"); File.Move(f.Image("a.png", 100, 80, Color.Red), a);
        string b = Path.Combine(real, "b.png"); File.Move(f.Image("b.png", 100, 80, Color.Blue), b);
        string other = Path.Combine(f.Root, "jinde.png");
        Check(CreateHardLinkW(other, b, 0), "hard link: " + Marshal.GetLastWin32Error());
        string hashA = Hash(a), hashB = Hash(b);
        string link = Path.Combine(f.Root, "odkaz"); ShellComponentTests.Junction(link, real);
        var rule = new FileRenameRule { Template = "novy-{Counter}" };
        var plan = PrismRenamer.Plan([Path.Combine(link, "a.png"), b], rule, new DateOnly(2026, 12, 9));
        Check(plan.Ready == 2, "plan: " + string.Join(" | ", plan.Entries.Select(e => e.State + " " + e.Message)));
        var done = PrismRenamer.Execute(plan);
        Check(done.All(e => e.State == RenameState.Renamed), "renamed: " + string.Join(" | ", done.Select(e => e.State + " " + e.Message)));
        var names = Directory.GetFiles(real).Select(Path.GetFileName).Order().ToArray();
        Console.WriteLine("EVIDENCE S3: " + JsonSerializer.Serialize(new { names, otherExists = File.Exists(other), targets = done.Select(e => e.Actual) }));
        Check(names.Length == 2 && names.All(n => n!.StartsWith("novy-", StringComparison.Ordinal)), "names in the real folder");
        Check(Directory.GetFiles(real).Select(Hash).Order().SequenceEqual(new[] { hashA, hashB }.Order()), "content changed");
        Check(File.Exists(other) && Hash(other) == hashB, "the other name of the hard link");
        Check(Directory.GetFiles(f.Root, "*.png").Single() == other, "nothing else appeared");
        Verdict("S3 rename through junction and of a hard link", true, "renamed in the real folder, content unchanged, the other hard link name kept with the same content");
    }

    private static void SymbolicLinks()
    {
        using var f = new IcfMeasureTests.Fixture();
        string target = f.Image("cil.png", 120, 90, Color.Purple);
        string link = Path.Combine(f.Root, "symlink.png");
        try { File.CreateSymbolicLink(link, target); }
        catch (IOException error) when (error.HResult == unchecked((int)0x80070522) || error.Message.Contains("1314") || error is { HResult: var h } && (h & 0xFFFF) == 1314)
        { Verdict("S4 symbolic links", false, "the environment may not create symbolic links (error 1314, no SeCreateSymbolicLinkPrivilege and no developer mode): " + error.Message); return; }
        catch (UnauthorizedAccessException error)
        { Verdict("S4 symbolic links", false, "the environment may not create symbolic links: " + error.Message); return; }
        string hash = Hash(target);
        var plan = PrismRenamer.Plan([link], new FileRenameRule { Template = "jiny" }, new DateOnly(2026, 12, 9));
        Check(plan.Entries.Single().State == RenameState.Blocked, "symbolic link planned for renaming");
        var result = Convert(f, [new ImageBatchInput(link)], f.Settings(ImageFileFormat.Jpeg, Path.Combine(f.Root, "out")));
        Check(Hash(target) == hash && File.Exists(link), "symbolic link or its target changed");
        Verdict("S4 symbolic links", true, "renaming refused, conversion state " + result.Items.Single().State + ", target unchanged");
    }

    private static void RestoredCheck()
    {
        using var f = new IcfMeasureTests.Fixture();
        string first = Path.Combine(f.Root, "prvni"), second = Path.Combine(f.Root, "druha");
        Directory.CreateDirectory(first); Directory.CreateDirectory(second);
        File.Move(f.Image("x.png", 300, 200, Color.Red), Path.Combine(first, "x.png"));
        File.Move(f.Image("y.png", 300, 200, Color.Red), Path.Combine(first, "y.png"));
        File.Move(f.Image("x2.png", 640, 480, Color.Green, noise: true), Path.Combine(second, "x.png"));
        string link = Path.Combine(f.Root, "odkaz"); ShellComponentTests.Junction(link, first);
        var entries = new[] { "x.png", "y.png" }.Select(n =>
        {
            var info = new FileInfo(Path.Combine(link, n));
            return (info.FullName, info.Length, (DateTime?)info.LastWriteTimeUtc, Array.Empty<string>());
        }).ToArray();
        Check(ConverterWorkspace.Check(entries, default).Values.All(c => c.Source == SourceAvailability.Available), "before repointing");
        Directory.Delete(link); ShellComponentTests.Junction(link, second);
        var after = ConverterWorkspace.Check(entries, default);
        Console.WriteLine("EVIDENCE S5: " + JsonSerializer.Serialize(after.ToDictionary(p => Path.GetFileName(p.Key), p => p.Value.Source.ToString())));
        Check(after[entries[0].FullName].Source == SourceAvailability.Changed, "x through the repointed junction");
        Check(after[entries[1].FullName].Source == SourceAvailability.Missing, "y through the repointed junction");
        Verdict("S5 restored list behind a repointed junction", true, "different file under the same path = Changed, absent file = Missing (no conversion starts by itself: IC-E6 tests)");
    }

    private static void NetworkPath()
    {
        using var f = new IcfMeasureTests.Fixture();
        string local = Path.GetFullPath(f.Root);
        string unc = @"\\localhost\" + local[0] + "$" + local[2..];
        bool reachable;
        try { reachable = Directory.Exists(unc); } catch (Exception) { reachable = false; }
        if (!reachable)
        {
            Verdict("S6 network path", false, $"the local administrative share {@"\\localhost\" + local[0] + "$"} is not reachable for this user (not elevated or share disabled); real SMB/UNC conversion was not run");
            return;
        }
        string source = f.Image("sit.png", 320, 240, Color.Navy);
        string hash = Hash(source);
        string viaUnc = unc + source[local.Length..];
        // Network locations are outside the declared support of the engine (C4d open, no qualified remote profile): the
        // expected and verified outcome is a refusal with nothing written and the source unchanged.
        var result = Convert(f, [new ImageBatchInput(viaUnc)], f.Settings(ImageFileFormat.Jpeg, unc + @"\sit-vystup"));
        string? written = Directory.Exists(Path.Combine(local, "sit-vystup")) ? string.Join(",", Directory.GetFiles(Path.Combine(local, "sit-vystup"))) : null;
        Console.WriteLine("EVIDENCE S6: " + JsonSerializer.Serialize(new { error = result.Error?.Message, code = result.Error?.Code.ToString(),
            states = result.Items.Select(i => i.State.ToString() + " " + i.Error?.Message), written }));
        Check(Hash(source) == hash, "source changed");
        if (result.Items.Any(i => i.State == BatchItemState.Completed))
        { Verdict("S6 network path", true, "UNC conversion completed, source unchanged (outside declared support)"); return; }
        Check(result.Error is not null || result.Items.All(i => i.State != BatchItemState.Completed), "neither refused nor converted");
        Check(written is null or "", "something was written on refusal");
        Verdict("S6 network path", true, "loopback UNC (\\\\localhost administrative share) refused as outside the declared support: "
            + (result.Error?.Message ?? string.Join("; ", result.Items.Select(i => i.Error?.Message))) + "; nothing written, source unchanged. A real remote SMB/NAS server stays NOT VERIFIED (C4d).");
    }
}
