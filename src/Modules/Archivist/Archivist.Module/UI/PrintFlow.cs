using System.Drawing.Printing;
using RadimHub.Archivist;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>The steps that need a printer. Tests replace them, the application never does.</summary>
internal sealed record PrintSteps
{
    public Func<IWin32Window, IPrintSource, PrinterSettings?> Ask { get; init; } = PrintJob.AskPrinter;
    public Func<PrinterSettings, RectMm> Area { get; init; } = PrintJob.PrintableArea;
    public Func<IPrintSource, PrinterSettings, CancellationToken, IProgress<double>?, PrintOutcome> Send { get; init; } = PrintJob.Send;
}

/// <param name="Note">What the printer leaves out although the user does not have to decide about it.</param>
internal sealed record PrintChoice(PrinterSettings Printer, string Note);

internal static class PrintFlow
{
    /// <summary>Lets the user choose a printer and tells what it cannot reach. Null when the user gave the print up.</summary>
    public static PrintChoice? Choose(IWin32Window owner, IPrintSource source, PrintSteps steps, DialogTheme look, Func<Form, DialogResult> show)
    {
        if (steps.Ask(owner, source) is not { } printer) return null;
        var area = steps.Area(printer);
        var (content, guides) = PrintJob.Unreachable(source, PrintJob.Pages(printer, source.PageCount), area);
        if (content > 0)
        {
            string[] facts =
            [
                $"{CatalogText.Count(content, "strana má", "strany mají", "stran má")} text nebo obrázek mimo oblast, kterou tiskárna potiskne.",
                $"Nepotištěný okraj tiskárny: vlevo {LabelSettings.Mm(area.X)} mm, nahoře {LabelSettings.Mm(area.Y)} mm, vpravo {LabelSettings.Mm(LabelSettings.PageWidth - area.Right)} mm, dole {LabelSettings.Mm(LabelSettings.PageHeight - area.Bottom)} mm."
            ];
            using var dialog = new ConfirmDialog(look, "Okraje tiskárny", $"Na tiskárně „{CatalogText.OneLine(printer.PrinterName, 60)}“ by část obsahu chyběla", facts,
                "Rozměry se kvůli tiskárně nikdy nezmění. Rozložení štítků můžete posunout v Nastavení, nebo zvolit jinou tiskárnu.", "Přesto tisknout", destructive: true);
            if (show(dialog) != DialogResult.OK) return null;
        }
        return new(printer, guides ? " Pomocné čáry u kraje papíru jsou mimo dosah tiskárny." : "");
    }
}
