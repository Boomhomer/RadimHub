using RadimHub.ImageProcessing;

namespace RadimHub.PdfEngine.Probe;

internal sealed record BatchFile(string Source, IReadOnlyList<string> Outputs, string? Error, PdfErrorCode? Code = null);

/// <summary>The smallest batch that shows the planned flow: all names first, then page after page.</summary>
internal static class Batch
{
    public static string NewFolder(string parent, DateTime now)
    {
        string name = Path.Combine(parent, $"Scribe_{now:yyyy-MM-dd_HH-mm-ss}"), folder = name;
        for (int i = 2; Directory.Exists(folder) || File.Exists(folder); i++) folder = $"{name} ({i})";
        Directory.CreateDirectory(folder);
        return folder;
    }

    /// <summary>base.jpg, base_2.jpg, …; a name already planned in this batch gets " (2)", " (3)", …</summary>
    public static string[] PlanNames(string source, int pages, HashSet<string> taken)
    {
        string stem = Path.GetFileNameWithoutExtension(source);
        return Enumerable.Range(1, pages).Select(page =>
        {
            string wanted = page == 1 ? stem : $"{stem}_{page}", name = wanted + ".jpg";
            for (int i = 2; !taken.Add(name); i++) name = $"{wanted} ({i}).jpg";
            return name;
        }).ToArray();
    }

    public static async Task<List<BatchFile>> RunAsync(IEnumerable<string> sources, string folder, int dpi, int quality, CancellationToken cancellation = default,
        Action<string>? published = null)
    {
        var processor = new ImageProcessor();
        var options = new ImageConversionOptions { Format = ImageFileFormat.Jpeg, Quality = quality, JpegProgressive = true };
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var results = new List<BatchFile>();
        foreach (string source in sources)
        {
            var outputs = new List<string>();
            try
            {
                cancellation.ThrowIfCancellationRequested();
                using var pdf = new PdfFile(source);
                string[] names = PlanNames(source, pdf.PageCount, taken);
                for (int page = 0; page < names.Length; page++)
                {
                    cancellation.ThrowIfCancellationRequested();
                    string target = Path.Combine(folder, names[page]);
                    await WriteAsync(processor, pdf.RenderBmp(page, dpi), target, options, cancellation);
                    outputs.Add(target);
                    published?.Invoke(target);
                }
                results.Add(new(source, outputs, null));
            }
            catch (PdfException e) { results.Add(new(source, outputs, e.Message, e.Code)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { results.Add(new(source, outputs, e.Message)); }
        }
        return results;
    }

    private static async Task WriteAsync(ImageProcessor processor, byte[] bmp, string target, ImageConversionOptions options, CancellationToken cancellation)
    {
        string temp = Path.Combine(Path.GetDirectoryName(target)!, $"{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                ImageConversionResult result = await processor.ConvertAsync(new MemoryStream(bmp, false), output, options, cancellation);
                if (!result.Succeeded) throw new IOException($"{result.Error!.Message} {result.Error.Detail}".Trim());
                output.Flush(true);
            }
            File.Move(temp, target, overwrite: false);
        }
        finally { File.Delete(temp); }
    }
}
