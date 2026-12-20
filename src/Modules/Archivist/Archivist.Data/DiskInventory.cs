using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Microsoft.Win32.SafeHandles;

namespace RadimHub.Archivist;

/// <param name="Format">By the first bytes only, "bin" for anything that is no known image.</param>
public sealed record DiskFile(string Path, long Length, string Sha256, string Format);

/// <summary>Evidence of the files below one chosen folder. Reads only; links are reported, never followed.</summary>
/// <param name="Problems">Anything that could not be read. With a problem the inventory cannot prove that a file is missing.</param>
public sealed record DiskInventory(IReadOnlyList<DiskFile> Files, IReadOnlyList<(string Path, string Reason)> Problems)
{
    public const string Format = "radimnexus.archivist.disk-inventory";
    public bool Complete => Problems.Count == 0;

    public static DiskInventory Scan(string root, CancellationToken token = default, IProgress<int>? progress = null)
    {
        using var media = MediaRoot.Open(root);
        var files = new List<DiskFile>();
        var problems = new List<(string, string)>();
        byte[] buffer = new byte[1 << 17];
        Walk(media.FullPath, "");
        return new([.. files.OrderBy(f => f.Path, StringComparer.Ordinal)], [.. problems.OrderBy(p => p.Item1, StringComparer.Ordinal)]);

        void Walk(string folder, string relative)
        {
            SafeFileHandle held;
            try { held = FileHandle.Folder(folder); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { problems.Add((relative, Reason(error))); return; }
            // Held while it is listed and entered, so it cannot become a link to another place.
            using (held)
            {
                FileSystemInfo[] entries;
                try { entries = [.. new DirectoryInfo(folder).EnumerateFileSystemInfos("*", new EnumerationOptions { AttributesToSkip = 0, IgnoreInaccessible = false })]; }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { problems.Add((relative, Reason(error))); return; }
                foreach (var entry in entries)
                {
                    token.ThrowIfCancellationRequested();
                    string path = relative.Length == 0 ? entry.Name : $"{relative}/{entry.Name}";
                    if ((entry.Attributes & FileAttributes.Directory) != 0) { Walk(Path.Join(folder, entry.Name), path); continue; }
                    try
                    {
                        using var file = media.OpenRead(path);
                        var (length, sha, format) = Digest(file, buffer, token);
                        files.Add(new(path, length, sha, format));
                        progress?.Report(files.Count);
                    }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException) { problems.Add((path, Reason(error))); }
                }
            }
        }
    }

    internal static (long Length, string Sha256, string Format) Digest(Stream file, byte[] buffer, CancellationToken token)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        string? format = null;
        long length = 0;
        for (int read; (read = file.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false)) > 0; length += read)
        {
            token.ThrowIfCancellationRequested();
            format ??= ImageFormat.Of(buffer.AsSpan(0, Math.Min(read, ImageFormat.HeaderBytes)));
            hash.AppendData(buffer, 0, read);
        }
        return (length, Convert.ToHexStringLower(hash.GetHashAndReset()), format ?? ImageFormat.Unknown);
    }

    private static string Reason(Exception error) => error switch { PathRefusedException refused => refused.Reason, FileNotFoundException => "changed", UnauthorizedAccessException => "accessDenied", _ => "unreadable" };

    public JsonObject ToJson() => new()
    {
        ["format"] = Format, ["version"] = 1, ["complete"] = Complete,
        ["files"] = new JsonArray([.. Files.Select(f => (JsonNode)new JsonObject { ["path"] = f.Path, ["bytes"] = f.Length, ["sha256"] = f.Sha256, ["type"] = f.Format })]),
        ["problems"] = new JsonArray([.. Problems.Select(p => (JsonNode)new JsonObject { ["path"] = p.Path, ["reason"] = p.Reason })])
    };

    public static DiskInventory Load(byte[] bytes)
    {
        try
        {
            var root = StrictJson.Parse(bytes).AsObject();
            if (StrictJson.Text(root["format"]) != Format || root["version"]!.ToJsonString() != "1") throw new InvalidOperationException();
            return new([.. root["files"]!.AsArray().Select(f => new DiskFile(f!["path"]!.GetValue<string>(), f["bytes"]!.GetValue<long>(), f["sha256"]!.GetValue<string>(), f["type"]!.GetValue<string>()))],
                [.. root["problems"]!.AsArray().Select(p => (p!["path"]!.GetValue<string>(), p["reason"]!.GetValue<string>()))]);
        }
        catch (Exception error) when (error is InvalidOperationException or NullReferenceException or FormatException) { throw new MigrationException("invalidInventory", "Soubor není platná inventura disku.", error); }
    }

    /// <summary>Counts only.</summary>
    public JsonObject Summary() => new()
    {
        ["recognizedFormat"] = Files.Count(f => f.Format != ImageFormat.Unknown), ["notRecognized"] = Files.Count(f => f.Format == ImageFormat.Unknown), ["empty"] = Files.Count(f => f.Length == 0), ["decoding"] = ImageFormat.NotVerified,
        ["complete"] = Complete, ["files"] = Files.Count, ["bytes"] = Files.Sum(f => f.Length), ["types"] = ImportPlan.Counts(Files.Select(f => f.Format)),
        ["distinctContents"] = Files.Select(f => f.Sha256).Distinct().Count(), ["problems"] = ImportPlan.Counts(Problems.Select(p => p.Reason))
    };
}
