using System.Diagnostics;
using System.Text;

namespace RadimHub.PdfEngine.Probe;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        switch (args.FirstOrDefault())
        {
            case "verify": return await Verification.RunAsync(args.ElementAtOrDefault(1));
            case "fuzz" when args.Length == 4: return Verification.Fuzz(args[1], int.Parse(args[2]), int.Parse(args[3]));
            case "convert" when args.Length >= 3: return await ConvertAsync(args);
            default:
                Console.WriteLine("""
                    Zkušební sonda Scribe PDF-A
                      verify [složka]                                       kontroly s umělými PDF
                      convert <cílová složka> [--dpi N] [--quality N] <PDF nebo složka>...
                      fuzz <PDF> <počáteční číslo> <počet>                  náhodně poškozené kopie
                    """);
                return 2;
        }
    }

    private static async Task<int> ConvertAsync(string[] args)
    {
        int dpi = 200, quality = 90;
        var sources = new List<string>();
        for (int i = 2; i < args.Length; i++)
        {
            if (args[i] == "--dpi") dpi = int.Parse(args[++i]);
            else if (args[i] == "--quality") quality = int.Parse(args[++i]);
            else if (Directory.Exists(args[i])) sources.AddRange(Directory.GetFiles(args[i], "*.pdf").Order(StringComparer.OrdinalIgnoreCase));
            else sources.Add(args[i]);
        }
        string folder = Batch.NewFolder(args[1], DateTime.Now);
        var watch = Stopwatch.StartNew();
        List<BatchFile> results = await Batch.RunAsync(sources, folder, dpi, quality);
        foreach (BatchFile file in results)
            Console.WriteLine($"{(file.Error is null ? "OK   " : "CHYBA")} {Path.GetFileName(file.Source)}: {file.Outputs.Count} stran {file.Error}");
        Console.WriteLine($"{results.Sum(f => f.Outputs.Count)} obrázků za {watch.Elapsed.TotalSeconds:0.0} s, {dpi} DPI, kvalita {quality}\n{folder}");
        return results.All(f => f.Error is null) ? 0 : 1;
    }
}
