using ImageMagick;
using RadimHub.ImageProcessing;

// IC-B F-01 reproduction: two inputs of one batch with the same output name. Built once against the engine of HEAD
// (before IC-B) and once against the working tree; the scenario and the output are identical.
string root = Directory.CreateTempSubdirectory("RadimHub-F01-").FullName;
try
{
    string a = Path.Combine(root, "a", "same.png"), b = Path.Combine(root, "b", "same.png");
    foreach (var (path, color) in new[] { (a, "#102030"), (b, "#c04020") })
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var image = new MagickImage(new MagickColor(color), 32, 24); image.Write(path, MagickFormat.Png);
    }
    foreach (var policy in new[] { BatchCollisionPolicy.Overwrite, BatchCollisionPolicy.Number, BatchCollisionPolicy.Skip })
    {
        var outcomes = new Dictionary<string, int>();
        for (int round = 0; round < 20; round++)
        {
            string output = Path.Combine(root, "out");
            if (Directory.Exists(output)) Directory.Delete(output, true);
            var request = new ImageBatchRequest([new(a), new(b)], new ImageBatchSettings
            { OutputDirectory = output, CollisionPolicy = policy, Workers = 2, Conversion = new() { Format = ImageFileFormat.Png } });
            var result = await new ImageBatchEngine().RunAsync(request);
            string first = Path.Combine(output, "same.png");
            string winner = File.Exists(first) ? (new MagickImage(first).GetPixels().GetPixel(0, 0).ToColor()!.R == 0x10 ? "first" : "second") : "none";
            string key = string.Join(" | ", result.Items.Select(i => $"#{i.Index + 1} {i.State} {Path.GetFileName(i.Image?.OutputPath ?? "-")}")) +
                $" | same.png from {winner} input | files {Directory.GetFiles(output).Length}";
            outcomes[key] = outcomes.GetValueOrDefault(key) + 1;
        }
        Console.WriteLine($"== {policy}");
        foreach (var (key, count) in outcomes) Console.WriteLine($"{count,2}x {key}");
    }
}
finally { Directory.Delete(root, true); }
