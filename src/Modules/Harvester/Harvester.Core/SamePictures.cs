using ImageMagick;
using RadimHub.ImageProcessing;

namespace RadimHub.Harvester;

/// <summary>The automatic detection can find one shot in two sizes under unrelated addresses. Only the larger file stays.</summary>
internal static class SamePictures
{
    private const int Side = 32;
    private sealed record Look(int Width, int Height, byte[] Pixels, byte[] File);

    /// <summary>Removes smaller copies from the just saved files, given in gallery order, and closes the gaps in their names. Returns the number of removed files.
    /// Any size joins also copies of one size that were only saved or cut a little differently.</summary>
    internal static int Remove(IReadOnlyList<string> files, bool anySize = false, CancellationToken token = default)
    {
        var kept = new List<(string Path, Look? Look)>();
        var extra = new List<string>();
        foreach (string path in files)
        {
            token.ThrowIfCancellationRequested();
            var look = Read(path);
            int same = look == null ? -1 : kept.FindIndex(item => item.Look is { } other && Same(other, look, anySize));
            if (same < 0) { kept.Add((path, look)); continue; }
            // The larger file takes the place of the first one, so the main picture stays first.
            bool larger = look!.Width > kept[same].Look!.Width;
            extra.Add(larger ? kept[same].Path : path);
            if (larger) kept[same] = (path, look);
        }
        if (extra.Count == 0) return 0;
        foreach (string path in extra) File.Delete(path);
        // Two steps, because a kept file can need the name of another kept one.
        var moves = kept.Select((item, index) => (From: item.Path, To: files[index])).Where(move => move.From != move.To).ToArray();
        foreach (var (from, _) in moves) File.Move(from, from + ".part");
        foreach (var (from, to) in moves) File.Move(from + ".part", to);
        return extra.Count;
    }

    /// <summary>Without a rule of the web, two different shots of one size are never joined, so variants of a photo stay.</summary>
    private static bool Same(Look a, Look b, bool anySize)
    {
        if (a.File.AsSpan().SequenceEqual(b.File)) return true;
        double scale = (double)Math.Max(a.Width, b.Width) / Math.Min(a.Width, b.Width);
        if (scale < 1.15 && !anySize || Math.Abs((double)a.Width / a.Height / ((double)b.Width / b.Height) - 1) > 0.03) return false;
        int sum = 0, most = 0;
        for (int i = 0; i < a.Pixels.Length; i++)
        {
            int difference = Math.Abs(a.Pixels[i] - b.Pixels[i]);
            sum += difference;
            most = Math.Max(most, difference);
        }
        return anySize ? sum <= a.Pixels.Length * 8 && most <= 48 : sum <= a.Pixels.Length * 3 && most <= 32;
    }

    private static Look? Read(string path)
    {
        ImageRuntime.EnsureInitialized();
        try
        {
            byte[] file = File.ReadAllBytes(path);
            using var image = new MagickImage(file) { BackgroundColor = MagickColors.White };
            image.Alpha(AlphaAction.Remove);
            // The versions can have a different white border.
            image.ColorFuzz = new Percentage(4);
            image.Trim();
            image.ResetPage();
            int width = (int)image.Width, height = (int)image.Height;
            image.Resize(new MagickGeometry(Side, Side) { IgnoreAspectRatio = true });
            using var pixels = image.GetPixels();
            return new(width, height, pixels.ToByteArray(PixelMapping.RGB)!, System.Security.Cryptography.SHA256.HashData(file));
        }
        catch (MagickException) { return null; }
    }
}
