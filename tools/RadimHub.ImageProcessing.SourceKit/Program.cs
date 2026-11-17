using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

if (args.Length != 3 || args[0] is not ("--inventory" or "--bundle" or "--verify"))
{
    Console.Error.WriteLine("Usage: --inventory|--bundle|--verify package-directory output-directory");
    return 2;
}
string package = Path.GetFullPath(args[1]), output = Path.GetFullPath(args[2]);
if (args[0] != "--verify" && (Directory.Exists(output) || File.Exists(output)))
{
    Console.Error.WriteLine("Refusing to overwrite output: " + output); return 2;
}
try
{
    string notice = Path.Combine(package, "Notice.txt"), native = Path.Combine(package, "runtimes/win-x64/native/Magick.Native-Q8-x64.dll");
    using (var input = File.OpenRead(native))
        if (Convert.ToHexString(SHA256.HashData(input)) != "D0A95D90AED4B7A0012C15363012639DB7F5F3099412027890E2C4305FAF63AA")
            throw new InvalidDataException("This source inventory is for the verified 15.1.0 Windows x64 binary only.");
    var sources = Regex.Matches(File.ReadAllText(notice), @"https://github\.com/(?<owner>[A-Za-z0-9_.-]+)/(?<repo>[A-Za-z0-9_.-]+)/tree/(?<commit>[a-f0-9]{40})")
        .Select(m => new Source(m.Groups["owner"].Value, m.Groups["repo"].Value, m.Groups["commit"].Value)).ToList();
    sources.AddRange([
        new("dlemstra", "Magick.NET", "80d8318173db37bd2ee9f3b53c4c736a1267e689"),
        new("dlemstra", "Magick.Native", "ce236bfba506817317517c3d6113b5566ecd03cd"),
        new("ImageMagick", "Dependencies", "8889f5cd9f0e0c1937a89350d95078d28a647a41"),
        new("ImageMagick", "Configure", "cd4f71087861df15d781fb90b33556393825cf40"),
    ]);
    sources = sources.Distinct().OrderBy(s => s.Owner).ThenBy(s => s.Repository).ToList();
    if (sources.Count != 42 || sources.All(s => s.Repository != "heif")) throw new InvalidDataException("Incomplete upstream source inventory.");
    if (args[0] == "--verify")
    {
        using var complete = JsonDocument.Parse(File.ReadAllText(Path.Combine(output, "bundle-complete.json")));
        if (!complete.RootElement.GetProperty("complete").GetBoolean()) throw new InvalidDataException("Source bundle is not complete.");
        var archives = complete.RootElement.GetProperty("sourceArchives").EnumerateArray().ToArray();
        var expected = sources.Select(s => s.Owner + "-" + s.Repository + "-" + s.Commit + ".zip").ToHashSet(StringComparer.Ordinal);
        if (archives.Length != expected.Count) throw new InvalidDataException("Source bundle archive count mismatch.");
        foreach (var archive in archives)
        {
            string name = archive.GetProperty("name").GetString()!;
            if (!expected.Remove(name) || Path.GetFileName(name) != name) throw new InvalidDataException("Unexpected or duplicate source archive.");
            using var file = File.OpenRead(Path.Combine(output, name));
            if (file.Length != archive.GetProperty("bytes").GetInt64() || Convert.ToHexString(SHA256.HashData(file)) != archive.GetProperty("sha256").GetString())
                throw new InvalidDataException("Source archive checksum mismatch: " + name);
        }
        if (expected.Count != 0) throw new InvalidDataException("Missing source archives.");
        Console.WriteLine("VERIFIED: 42 source archives, lengths and SHA-256 match the completed bundle"); return 0;
    }
    Directory.CreateDirectory(output);
    File.Copy(notice, Path.Combine(output, "Magick.NET-15.1.0-NOTICE.txt"));
    var options = new JsonSerializerOptions { WriteIndented = true };
    await File.WriteAllTextAsync(Path.Combine(output, "source-inventory.json"), JsonSerializer.Serialize(new
    {
        package = "Magick.NET-Q8-x64 15.1.0", nativeVersion = "2026.1101.825", platform = "win-x64",
        nativeSha256 = "D0A95D90AED4B7A0012C15363012639DB7F5F3099412027890E2C4305FAF63AA", sources,
    }, options));
    Console.WriteLine("Inventory: " + sources.Count + " immutable source commits");
    if (args[0] == "--inventory") return 0;

    using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
    http.DefaultRequestHeaders.UserAgent.ParseAdd("RadimHub-SourceKit/0.1");
    var artifacts = new List<object>();
    foreach (var source in sources)
    {
        string name = source.Owner + "-" + source.Repository + "-" + source.Commit + ".zip";
        string path = Path.Combine(output, name), partial = path + ".partial";
        Console.WriteLine("Download " + source.Owner + "/" + source.Repository);
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        using var response = await http.GetAsync(source.ArchiveUrl, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
        response.EnsureSuccessStatusCode();
        try
        {
            await using (var input = await response.Content.ReadAsStreamAsync(deadline.Token))
            await using (var file = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                byte[] buffer = new byte[65536]; long bytes = 0; int read;
                while ((read = await input.ReadAsync(buffer, deadline.Token)) > 0)
                {
                    bytes += read;
                    if (bytes > 256L * 1024 * 1024) throw new InvalidDataException("Source archive exceeds 256 MiB.");
                    await file.WriteAsync(buffer.AsMemory(0, read), deadline.Token);
                }
            }
            using (var zip = ZipFile.OpenRead(partial))
                if (zip.Entries.Count == 0 || zip.Entries.All(e => !e.FullName.Contains(source.Commit, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException("Source archive does not identify the pinned commit.");
            File.Move(partial, path, overwrite: false);
        }
        finally { if (File.Exists(partial)) File.Delete(partial); }
        using var downloaded = File.OpenRead(path);
        artifacts.Add(new { name, source.ArchiveUrl, bytes = downloaded.Length, sha256 = Convert.ToHexString(SHA256.HashData(downloaded)) });
    }
    string originalPackageArchive = Path.Combine(package, "magick.net-q8-x64.15.1.0.nupkg");
    File.Copy(originalPackageArchive, Path.Combine(output, Path.GetFileName(originalPackageArchive)));
    await File.WriteAllTextAsync(Path.Combine(output, "bundle-complete.json"), JsonSerializer.Serialize(new
    { complete = true, nativeRebuildTested = false, sourceArchives = artifacts, note = "Distribute with the full notices and LGPL instructions; not a claim of an independently reproduced native build." }, options));
    Console.WriteLine("COMPLETE: " + output); return 0;
}
catch (Exception e) { Console.Error.WriteLine(e); return 1; }

internal sealed record Source(string Owner, string Repository, string Commit)
{
    public string ArchiveUrl => $"https://codeload.github.com/{Owner}/{Repository}/zip/{Commit}";
}
