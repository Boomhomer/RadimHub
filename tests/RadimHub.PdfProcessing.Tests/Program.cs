using System.Diagnostics;
using System.Text;

namespace RadimHub.PdfProcessing.Tests;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        switch (args.FirstOrDefault())
        {
            case null or "verify": return await Verification.RunAsync(args.ElementAtOrDefault(1));
            case "modes": return await Verification.RunModesAsync(args.ElementAtOrDefault(1), args.ElementAtOrDefault(2));
            case "photos": return await Verification.PhotosAsync(args.ElementAtOrDefault(1));
            case "fuzz" when args.Length == 4: return Verification.Fuzz(args[1], int.Parse(args[2]), int.Parse(args[3]));
            case "convert" when args.Length >= 3: return await ConvertAsync(args);
            default:
                Console.WriteLine("""
                    Testy RadimHub.PdfProcessing
                      verify [složka]                                       kontroly s umělými PDF
                      modes [složka] [část názvu]                           jen PNG, rozsah stránek, skládání a vytažení obrázků
                      photos [složka]                                       100 fotek do jednoho PDF, čas a paměť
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
            if (args[i] is "--dpi" or "--quality")
            {
                if (!int.TryParse(args.ElementAtOrDefault(i + 1), out int value)) { Console.WriteLine($"{args[i]} potřebuje celé číslo."); return 2; }
                if (args[i++] == "--dpi") dpi = value; else quality = value;
            }
            else if (Directory.Exists(args[i])) sources.AddRange(Directory.GetFiles(args[i], "*.pdf").Order(StringComparer.OrdinalIgnoreCase));
            else sources.Add(args[i]);
        }
        if (dpi is < PdfLimits.MinDpi or > PdfLimits.MaxDpi || quality is < 1 or > 100)
        {
            Console.WriteLine($"DPI musí být {PdfLimits.MinDpi} až {PdfLimits.MaxDpi} a kvalita 1 až 100.");
            return 2;
        }
        string folder = PdfBatch.CreateOutputFolder(args[1], DateTime.Now);
        var watch = Stopwatch.StartNew();
        IReadOnlyList<PdfFileResult> results = (await PdfBatch.RunAsync(sources, folder, new() { Dpi = dpi, Quality = quality })).Files;
        foreach (PdfFileResult file in results)
            Console.WriteLine($"{(file.Error is null ? "OK   " : "CHYBA")} {Path.GetFileName(file.Source)}: {file.Outputs.Count} stran {file.Error}");
        Console.WriteLine($"{results.Sum(f => f.Outputs.Count)} obrázků za {watch.Elapsed.TotalSeconds:0.0} s, {dpi} DPI, kvalita {quality}\n{folder}");
        return results.All(f => f.Error is null) ? 0 : 1;
    }
}
