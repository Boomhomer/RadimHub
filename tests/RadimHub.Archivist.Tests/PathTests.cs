using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using RadimHub.Archivist;

internal static partial class Program
{
    private static (string, Action)[] PathTests =>
    [
        ("Path texts: the 33 fixtures and 40 more, including traversal, devices, streams and Unicode", PathTexts),
        ("Real files: long path, both Unicode forms, other case, hidden sibling folder, directory, missing file", RealPaths),
        ("Junctions in the root, above the root and in a segment are refused for reading and for writing", Junctions),
        ("A symbolic link to a file or folder is refused", SymbolicLinks),
        ("A folder replaced by a junction after the check is refused; a held folder cannot be replaced", ReplacedFolder),
        ("Short 8.3 alias, alternate stream, locked and cloud-only files are refused", Aliases),
        ("Roots: relative, UNC, device and drive root forms", Roots)
    ];

    private static void PathTexts()
    {
        var fixtures = StrictJson.Parse(Fixture("paths.json")).AsArray();
        Equal(33, fixtures.Count, "fixtures");
        foreach (var item in fixtures) Equal((string)item!["verdict"]!, RelativePath.Refusal((string)item["value"]!, out _) == null ? "ok" : "reject", (string)item["value"]!);
        (string Path, string? Reason)[] more =
        [
            ("a\\..\\b", "parent"), ("..", "parent"), ("a/b/../../../c", "parent"), ("..\\", "parent"), (".", "empty"), ("./", "empty"), ("/", "rooted"), ("\\", "rooted"), ("/??/C:/a", "rooted"),
            ("d:", "driveRelative"), ("d:a\\b", "driveRelative"), ("Z:\\a", "absolute"), ("\\\\.\\PhysicalDrive0", "device"), ("//?/UNC/s/a", "device"), ("\\\\.\\pipe\\x", "device"), ("\\\\s\\a", "network"), ("\\/s/a", "network"),
            ("a:b:$DATA", "driveRelative"), ("ab:s:$DATA", "illegalCharacter"), ("a/b::$INDEX_ALLOCATION", "illegalCharacter"), ("a\tb", "controlCharacter"), ("a\u0085b", "controlCharacter"), ("a\r\n", "controlCharacter"),
            ("a/CON", "reservedName"), ("aux.tar.gz", "reservedName"), ("NUL .txt", "reservedName"), ("conin$", "reservedName"), ("COM0.jpg", "reservedName"), ("lpt9", "reservedName"), ("prn/a.jpg", "reservedName"),
            ("a/...", "trailingDotOrSpace"), ("a./b", "trailingDotOrSpace"), (" ", "trailingDotOrSpace"), ("a\ud800b", "unpairedSurrogate"), (new string('x', 256), "tooLong"), (string.Join('/', Enumerable.Repeat("abcdefghi", 103)), "tooLong"),
            ("CONSOLE.jpg", null), (" a.jpg", null), ("a\u202Egpj.exe", null), ("a／b.jpg", null)
        ];
        Equal(40, more.Length, "cases");
        foreach (var (path, reason) in more) Equal(reason ?? "ok", RelativePath.Refusal(path, out _) ?? "ok", path);
        RelativePath.Refusal("./a//b\\c.jpg", out var segments);
        Equal("a/b/c.jpg", string.Join('/', segments), "segments");
    }

    private static string Content(MediaRoot root, string path) { using var reader = new StreamReader(root.OpenRead(path)); return reader.ReadToEnd(); }

    private static void Reads(string content, MediaRoot root, string path) => Equal(content, Content(root, path), path);
    private static void Denied<T>(MediaRoot root, string path, string? reason = null) where T : Exception
    {
        try { Content(root, path); }
        catch (T error) { if (reason != null) Equal(reason, (error as PathRefusedException)?.Reason, path); return; }
        throw new InvalidOperationException("opened: " + path);
    }

    private static void RealPaths()
    {
        string deep = string.Join('/', Enumerable.Repeat("složka s diakritikou a mezerou", 10)) + "/soubor.jpg";
        Directory.CreateDirectory(Path.GetDirectoryName(At("root", deep))!);
        Save("root/" + deep, Utf8("deep")); Save("root/P\u0159i.jpg", Utf8("nfc")); Save("root/Pr\u030Ci.jpg", Utf8("nfd")); Save("root/A.jpg", Utf8("a")); Save("root-vedle/a.jpg", Utf8("sibling")); Save("mimo.jpg", Utf8("outside"));
        using var root = MediaRoot.Open(At("root"));
        Check(At("root", deep).Length > 320, "the path is not long");
        Reads("deep", root, deep); Reads("nfc", root, "P\u0159i.jpg"); Reads("nfd", root, "Pr\u030Ci.jpg"); Reads("a", root, "a.JPG");
        Denied<PathRefusedException>(root, "../root-vedle/a.jpg", "parent"); Denied<PathRefusedException>(root, "..\\mimo.jpg", "parent");
        Denied<FileNotFoundException>(root, "chybi/a.jpg"); Denied<Exception>(root, "složka s diakritikou a mezerou");
    }

    private static void Junction(string link, string target)
    {
        using var process = Process.Start(new ProcessStartInfo("cmd.exe", $"/d /c mklink /J \"{link}\" \"{target}\"") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false })!;
        process.WaitForExit();
        Check(process.ExitCode == 0 && (File.GetAttributes(link) & FileAttributes.ReparsePoint) != 0, "the junction was not created");
    }

    private static void Junctions()
    {
        Save("outside/a.jpg", Utf8("outside")); Save("root/in/b.jpg", Utf8("b")); Save("root/inner/c.jpg", Utf8("c"));
        Junction(At("root", "in", "link"), At("outside")); Junction(At("root", "inside"), At("root", "inner")); Junction(At("rootlink"), At("root"));
        Check(File.Exists(At("root", "in", "link", "a.jpg")), "Windows follows the junction, so the check matters");
        using (var root = MediaRoot.Open(At("root")))
        {
            Denied<PathRefusedException>(root, "in/link/a.jpg", "link");
            // Even a link that stays inside is refused: one file would have two names.
            Denied<PathRefusedException>(root, "inside/c.jpg", "link");
            Denied<Exception>(root, "in/link");
            Reads("b", root, "in/b.jpg");
        }
        foreach (string path in (string[])[At("rootlink"), At("rootlink", "in")]) try { MediaRoot.Open(path).Dispose(); throw new InvalidOperationException("opened a redirected root"); } catch (IOException) { }
        // Writing through a redirected parent would leave the place the user sees.
        string source = Save("export.json", Fixture("typical.json"));
        var plan = ImportPlan.Create(CatalogFolder.ReadSource(source));
        string before = Snapshot(At("outside"));
        foreach (Action write in (Action[])[() => CatalogFolder.Apply(source, plan, plan.Id, At("root", "in", "link", "catalog")), () => NewFile.Write(At("root", "in", "link", "x.json"), [1])])
            try { write(); throw new InvalidOperationException("wrote through a junction"); } catch (IOException) { }
        Equal(before, Snapshot(At("outside")), "outside");
        // The inventory reports links, does not enter them and cannot claim to be complete.
        var inventory = DiskInventory.Scan(At("root"));
        Equal("in/b.jpg inner/c.jpg | in/link:link inside:link | False", $"{string.Join(' ', inventory.Files.Select(f => f.Path))} | {string.Join(' ', inventory.Problems.Select(p => $"{p.Path}:{p.Reason}"))} | {inventory.Complete}", "inventory");
    }

    private static void SymbolicLinks()
    {
        Save("outside/a.jpg", Utf8("outside")); Save("root/b.jpg", Utf8("b"));
        try { File.CreateSymbolicLink(At("root", "file.jpg"), At("outside", "a.jpg")); Directory.CreateSymbolicLink(At("root", "folder"), At("outside")); }
        catch (IOException) { throw new SkipException("this Windows account may not create symbolic links"); }
        using var root = MediaRoot.Open(At("root"));
        Denied<PathRefusedException>(root, "file.jpg", "link"); Denied<PathRefusedException>(root, "folder/a.jpg", "link");
    }

    private static void ReplacedFolder()
    {
        Save("outside/a.jpg", Utf8("outside")); Save("root/sub/a.jpg", Utf8("inside"));
        using var root = MediaRoot.Open(At("root"));
        Reads("inside", root, "sub/a.jpg");
        Directory.Move(At("root", "sub"), At("root", "old"));
        Junction(At("root", "sub"), At("outside"));
        Denied<PathRefusedException>(root, "sub/a.jpg", "link");
        Directory.Delete(At("root", "sub"));
        Directory.Move(At("root", "old"), At("root", "sub"));
        // While a checked folder is open, Windows refuses to exchange it; this closes the gap between check and use.
        using (MediaRoot.Directory(At("root", "sub")))
            try { Directory.Move(At("root", "sub"), At("root", "old")); throw new InvalidOperationException("a held folder was replaced"); } catch (IOException) { }
        try { Directory.Move(At("root"), At("moved")); throw new InvalidOperationException("the open root was replaced"); } catch (IOException) { }
        // An open image cannot be changed or removed until it is read.
        using var image = root.OpenRead("sub/a.jpg");
        try { File.WriteAllText(At("root", "sub", "a.jpg"), "x"); throw new InvalidOperationException("an open image was changed"); } catch (IOException) { }
    }

    private static void Aliases()
    {
        Save("root/dlouhy nazev souboru.jpg", Utf8("long")); Save("root/a.jpg", Utf8("a")); Save("root/cloud.jpg", Utf8("c"));
        File.WriteAllText(At("root", "a.jpg") + ":skryty", "stream");
        File.SetAttributes(At("root", "cloud.jpg"), FileAttributes.Offline);
        using var root = MediaRoot.Open(At("root"));
        Denied<PathRefusedException>(root, "a.jpg:skryty", "illegalCharacter"); Denied<PathRefusedException>(root, "cloud.jpg", "notLocal");
        using (new FileStream(At("root", "a.jpg"), FileMode.Open, FileAccess.ReadWrite, FileShare.None)) Denied<IOException>(root, "a.jpg");
        Reads("a", root, "a.jpg");
        var buffer = new StringBuilder(1024);
        string name = GetShortPathNameW(At("root", "dlouhy nazev souboru.jpg"), buffer, 1024) > 0 ? Path.GetFileName(buffer.ToString()) : "";
        if (!name.Contains('~')) { Console.WriteLine("  note: this volume creates no 8.3 names, the alias was not tested"); return; }
        Denied<PathRefusedException>(root, name, "alias");
    }

    private static void Roots()
    {
        foreach (string path in (string[])["\\\\server\\share\\x", "\\\\?\\C:\\x", "\\\\.\\C:\\x"])
            try { MediaRoot.Open(path).Dispose(); throw new InvalidOperationException("opened " + path); } catch (IOException) { }
        try { MediaRoot.Open(At("nowhere")).Dispose(); throw new InvalidOperationException("opened a missing root"); } catch (FileNotFoundException) { }
        Save("file", [1]);
        try { MediaRoot.Open(At("file")).Dispose(); throw new InvalidOperationException("opened a file as a root"); } catch (IOException) { }
        using var slash = MediaRoot.Open(_root + "\\");
        Check(!slash.FullPath.EndsWith('\\'), "trailing separator");
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern uint GetShortPathNameW(string path, StringBuilder buffer, uint size);
}
