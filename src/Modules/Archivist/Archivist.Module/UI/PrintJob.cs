using System.ComponentModel;
using System.Drawing.Printing;
using RadimHub.Archivist;

namespace RadimHub.Modules.Archivist.UI;

/// <param name="Sent">The job is in the queue of the printer. It does not mean that the paper is printed.</param>
/// <param name="Pages">Indexes of the pages in the job.</param>
internal sealed record PrintOutcome(bool Sent, IReadOnlyList<int> Pages);

/// <summary>
/// The way to a printer: the system dialog, the check of the paper and the job. The page is always A4 in its real size; what
/// cannot be printed so is refused with a reason.
/// </summary>
internal static class PrintJob
{
    /// <summary>The dialog of Windows. Null when the user gave it up.</summary>
    public static PrinterSettings? AskPrinter(IWin32Window owner, IPrintSource source)
    {
        RequirePrinter();
        using var document = new PrintDocument { DocumentName = source.Name };
        document.PrinterSettings.MinimumPage = document.PrinterSettings.FromPage = 1;
        document.PrinterSettings.MaximumPage = document.PrinterSettings.ToPage = source.PageCount;
        using var dialog = new PrintDialog { UseEXDialog = true, AllowSomePages = source.PageCount > 1, AllowPrintToFile = false, Document = document };
        return dialog.ShowDialog(owner) == DialogResult.OK ? document.PrinterSettings : null;
    }

    public static void RequirePrinter()
    {
        int count;
        try { count = PrinterSettings.InstalledPrinters.Count; }
        catch (Win32Exception) { throw new InvalidOperationException("Windows teď neposkytují seznam tiskáren. Zkontrolujte službu Zařazování tisku."); }
        if (count == 0) throw new InvalidOperationException("Ve Windows není nainstalovaná žádná tiskárna.");
    }

    /// <summary>The indexes of the pages that the user chose in the dialog.</summary>
    public static IReadOnlyList<int> Pages(PrinterSettings printer, int count) => printer.PrintRange != PrintRange.SomePages ? [.. Enumerable.Range(0, count)]
        : [.. Enumerable.Range(1, count).Where(p => p >= Math.Min(printer.FromPage, printer.ToPage) && p <= Math.Max(printer.FromPage, printer.ToPage)).Select(p => p - 1)];

    /// <summary>The part of the paper that the printer reaches, in mm.</summary>
    public static RectMm PrintableArea(PrinterSettings printer) => Guarded(() =>
    {
        var area = Page(printer).PrintableArea;
        return new RectMm(PrintUnits.FromHundredths(area.X), PrintUnits.FromHundredths(area.Y), PrintUnits.FromHundredths(area.Width), PrintUnits.FromHundredths(area.Height));
    });

    /// <summary>What lies outside of the reach of the printer: pages with a lost text or picture, and whether any help for cutting is lost.</summary>
    public static (int Content, bool Guides) Unreachable(IPrintSource source, IReadOnlyList<int> pages, RectMm area)
    {
        const double tolerance = .1;
        int content = 0;
        bool guides = false;
        foreach (int page in pages)
        {
            bool lost = false;
            foreach (var mark in source.Page(page).Marks)
            {
                var b = mark.Bounds;
                if (b.X >= area.X - tolerance && b.Y >= area.Y - tolerance && b.Right <= area.Right + tolerance && b.Bottom <= area.Bottom + tolerance) continue;
                if (mark.Guide) guides = true; else lost = true;
            }
            if (lost) content++;
        }
        return (content, guides);
    }

    /// <summary>Sends the pages to the printer. Runs on a thread of its own, because a driver may open windows.</summary>
    public static PrintOutcome Send(IPrintSource source, PrinterSettings printer, CancellationToken token, IProgress<double>? progress = null)
    {
        PrintOutcome? outcome = null;
        Exception? failure = null;
        var thread = new Thread(() => { try { outcome = Guarded(() => Print(source, printer, token, progress)); } catch (Exception error) { failure = error; } }) { IsBackground = true, Name = "Archivist print" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(failure);
        // AR06C-RV-04: a job that is in the queue stays sent, also when the user cancelled it just after the last page.
        if (outcome is not { Sent: true }) token.ThrowIfCancellationRequested();
        return outcome!;
    }

    private static PrintOutcome Print(IPrintSource source, PrinterSettings printer, CancellationToken token, IProgress<double>? progress)
    {
        var pages = Pages(printer, source.PageCount);
        if (pages.Count == 0) throw new InvalidOperationException("Zvolený rozsah neobsahuje žádnou stránku.");
        using var document = new PrintDocument { DocumentName = source.Name, PrinterSettings = printer, PrintController = new StandardPrintController(), OriginAtMargins = false };
        document.DefaultPageSettings = Page(printer);
        int at = 0;
        bool canceled = false;
        document.PrintPage += (_, e) =>
        {
            if (token.IsCancellationRequested) { e.Cancel = true; return; }
            e.Graphics!.PageUnit = GraphicsUnit.Millimeter;
            // The surface begins at the first point that the printer reaches, the page at the edge of the paper.
            PrintPainter.Draw(e.Graphics, source.Page(pages[at]), 1, PrintUnits.FromHundredths(e.PageSettings.HardMarginX), PrintUnits.FromHundredths(e.PageSettings.HardMarginY));
            e.HasMorePages = ++at < pages.Count;
            progress?.Report((double)at / pages.Count);
        };
        document.EndPrint += (_, e) => canceled = e.Cancel;
        document.Print();
        return canceled || at < pages.Count ? new(false, []) : new(true, pages);
    }

    private static PageSettings Page(PrinterSettings printer)
    {
        if (!printer.IsValid) throw Unavailable(printer);
        var paper = printer.PaperSizes.Cast<PaperSize>().FirstOrDefault(p => p.Kind == PaperKind.A4) ?? throw new InvalidOperationException($"Tiskárna „{printer.PrinterName}“ nenabízí papír A4.");
        return new PageSettings(printer) { PaperSize = paper, Landscape = false, Margins = new(0, 0, 0, 0) };
    }

    private static InvalidOperationException Unavailable(PrinterSettings printer) => new($"Tiskárna „{printer.PrinterName}“ není dostupná.");

    private static T Guarded<T>(Func<T> work)
    {
        try { return work(); }
        catch (InvalidPrinterException) { throw new InvalidOperationException("Zvolená tiskárna není dostupná. Zkontrolujte ji ve Windows a tisk zopakujte."); }
        catch (Win32Exception error) { throw new InvalidOperationException($"Tiskárna tisk odmítla: {error.Message.TrimEnd('.')}."); }
    }
}
