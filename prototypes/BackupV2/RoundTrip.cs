using System.IO.Compression;
using System.Text;

namespace BackupV2;

internal static class RoundTrip
{
    public static async Task RunAsync(string root)
    {
        await VerifyRoundTripAsync(root);
        await VerifyCancellationAsync(root, writing: true);
        await VerifyCancellationAsync(root, writing: false);
    }

    private static async Task VerifyRoundTripAsync(string root)
    {
        using var capture = new OwnedStage(root);
        using var extraction = new OwnedStage(root);
        byte[] binary = new byte[1024 * 1024];
        new Random(772).NextBytes(binary);
        string source = Path.Combine(capture.DirectoryPath, "source.bin");
        await using (var fixture = capture.Create("source.bin"))
            await fixture.WriteAsync(binary);
        byte[] json = Encoding.UTF8.GetBytes("{\"text\":\"" + new string('a', 8192) + " Příliš žluťoučký kůň\"}");
        CaptureComponent[] components =
        [
            new("Example", 1, new(json.LongLength, () => new MemoryStream(json, writable: false), true),
                [new(binary.LongLength, () => new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read,
                    1, FileOptions.Asynchronous | FileOptions.SequentialScan), false, "binary")])
        ];
        await using var archive = capture.Create("fixture.rhbackup");
        Warning[] warnings = [new("Example", "example.partial", "example.optional")];
        Manifest written = await Container.WriteAsync(archive, components, warnings, CancellationToken.None);
        await archive.FlushAsync();
        int position = 0;
        Manifest read = await Container.VerifyAsync(archive, Budgets.Qualification,
            _ => extraction.Create($"item{++position}.bin"), CancellationToken.None);
        Container.Require(written.BackupId == read.BackupId && read.Components.Single().Files.Single().Id == "binary"
            && read.Warnings.SequenceEqual(warnings), "Manifest did not round-trip.");
        Container.Require(File.ReadAllBytes(Path.Combine(extraction.DirectoryPath, "item1.bin")).SequenceEqual(json)
            && File.ReadAllBytes(Path.Combine(extraction.DirectoryPath, "item2.bin")).SequenceEqual(binary),
            "Fixture bytes did not round-trip.");

        archive.Position = 0;
        using var inspect = new ZipArchive(archive, ZipArchiveMode.Read, leaveOpen: true);
        var text = inspect.GetEntry(read.Components.Single().Payload)!;
        var opaque = inspect.GetEntry(read.Components.Single().Files.Single().Entry)!;
        Container.Require(text.CompressedLength < text.Length && opaque.CompressedLength == opaque.Length,
            "Unexpected per-entry compression.");
        Console.WriteLine("PASS manifest, streaming round-trip, per-entry compression, size and SHA-256");
    }

    private static async Task VerifyCancellationAsync(string root, bool writing)
    {
        string path = "";
        using var cancelled = new CancellationTokenSource();
        var json = Encoding.UTF8.GetBytes("{\"text\":\"" + new string('x', 512 * 1024) + "\"}");
        CaptureComponent[] components =
        [
            new("Example", 1, new(json.LongLength, () => new MemoryStream(json, writable: false), true), [])
        ];
        try
        {
            using var stage = new OwnedStage(root);
            path = stage.DirectoryPath;
            await using var archive = stage.Create("cancel.rhbackup");
            if (writing)
                await Container.WriteAsync(archive, components, [], cancelled.Token, _ => cancelled.Cancel());
            else
            {
                await Container.WriteAsync(archive, components, [], CancellationToken.None);
                await Container.VerifyAsync(archive, Budgets.Qualification, _ => stage.Create("partial.bin"),
                    cancelled.Token, _ => cancelled.Cancel());
            }
            throw new InvalidDataException("Expected cancellation.");
        }
        catch (OperationCanceledException) when (cancelled.IsCancellationRequested)
        {
            Container.Require(!Directory.Exists(path), "Cancelled operation left test files.");
            Console.WriteLine($"PASS {(writing ? "write" : "verify")} cancellation and owned stage cleanup");
        }
    }
}
