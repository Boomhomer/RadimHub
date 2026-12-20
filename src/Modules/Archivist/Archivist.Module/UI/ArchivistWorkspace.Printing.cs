using System.ComponentModel;
using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// Printing: the page of labels with its settings and the printed state, and the print of the shown record. A job that was
/// sent changes nothing in the catalogue; only the user knows what came out of the printer.
/// </summary>
internal sealed partial class ArchivistWorkspace
{
    private readonly ModuleNavigationItem _printItem = new("Tisk štítků", "\uE749") { Name = "ArchivistNavPrint" };
    private LabelPrintView? _printPage;
    private readonly FluentButton _printRecord = new() { Name = "ArchivistPrintRecord", Text = "Tisk…", AccessibleName = "Tisk líce a rubu", Size = new(72, 34), Visible = false };
    private WeakReference<NativeCatalog>? _printed;

    internal LabelPrintView PrintPage => _printPage ??= MakePrintPage();
    /// <summary>Test seam instead of the dialog and the queue of a printer.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal PrintSteps PrintSteps { get; set; } = new();

    private void BuildPrintLayer()
    {
        _printItem.Click += (_, _) => _ = NavigateGuarded(Place.Labels);
        _printRecord.Click += (_, _) => { if (ShownEntry is { } entry) PrintRecord(entry.Id); };
        _tips.SetToolTip(_printRecord, "Vytisknout líc a rub záznamu na A4");
    }

    private LabelPrintView MakePrintPage()
    {
        var page = Late(new LabelPrintView());
        page.PrintAsked += () => _ = PrintLabels();
        page.TestAsked += () => _ = PrintTestPage();
        page.SaveAsked += () => _ = SavePrintSettings();
        page.StateAsked += (ids, printed, after) => _ = SetPrinted(ids, printed, after);
        page.ApplyTheme(_look);
        page.Allow(!_work.Busy);
        return page;
    }

    private void ThemePrintLayer()
    {
        _printItem.ApplyTheme(ArchivistModule.Id, _look.Dark);
        _printPage?.ApplyTheme(_look);
        _look.Apply(_printRecord, _look.Tokens.Canvas);
    }

    /// <summary>The page reads a version of the catalogue once, when it is first seen.</summary>
    private void ShowPrintPage()
    {
        if (_catalog is not { } open || _printed?.TryGetTarget(out var shown) == true && ReferenceEquals(shown, open.Catalog)) return;
        _printed = new(open.Catalog);
        PrintPage.Show(new LabelCatalog(open.Catalog), open.Name);
    }

    // ---- Settings -------------------------------------------------------------------------------------------------------

    /// <summary>Before the catalogue goes away. Elsewhere in the module unsaved settings simply wait on their page.</summary>
    internal async Task<bool> LeavePrintSettings()
    {
        if (_printPage?.SettingsDirty != true) return true;
        if (Blocked) return false;
        using var dialog = new UnsavedDialog(_look, "Nastavení tisku štítků");
        switch (Ask(dialog))
        {
            case DialogResult.Yes: return await SavePrintSettings();
            case DialogResult.No: PrintPage.RevertSettings(); return true;
            default: return false;
        }
    }

    internal async Task<bool> SavePrintSettings()
    {
        if (PrintPage.Draft is not { } settings)
        {
            if (_place != Place.Labels) Navigate(Place.Labels);
            PrintPage.ShowSettings();
            ShowNotice("Nastavení tisku má chybu, proto se neuložilo.");
            return false;
        }
        if (await Ready() is not { } open || !await Change(open, "Nastavení tisku", "Ukládám nastavení tisku", "nastavení tisku uloženo", c => c.SetPrintSettings(settings))) return false;
        ShowPrintPage();
        return true;
    }

    // ---- Print ----------------------------------------------------------------------------------------------------------

    internal async Task PrintLabels()
    {
        if (Blocked) return;
        PrintPage.Complete();
        // From here on the job has its own list of records: neither a filter nor a check changes what is sent and confirmed.
        if (PrintPage.Source is not { } source) return;
        if (await Send(source, "Tisk štítků") is not var (outcome, printer, note)) return;
        string[] ids = [.. outcome.Pages.SelectMany(source.OnPage).Select(r => r.RecordId)];
        PrintPage.AskAfterPrint(ids, $"Odesláno na „{printer}“: {CatalogText.Count(ids.Length, "štítek", "štítky", "štítků")}, {CatalogText.Count(outcome.Pages.Count, "strana", "strany", "stran")}. Až papír zkontrolujete, označte záznamy jako vytištěné.{note}");
    }

    internal async Task PrintTestPage()
    {
        if (Blocked || PrintPage.Draft is not { } settings) return;
        var test = LabelPrintSource.Test(new(settings));
        if (test.Refusal is { } refusal) { ShowNotice("Zkušební strana se nedá vytisknout. " + refusal); return; }
        if (await Send(test, "Zkušební strana") is var (_, printer, note))
            ShowNotice($"Zkušební strana odešla do fronty tiskárny „{printer}“.{note} Úsečka u spodního okraje má měřit 100 mm, nejvýš o 1 mm víc nebo míň.", error: false);
    }

    /// <summary>Null when nothing was sent; the reason is already on the screen.</summary>
    private async Task<(PrintOutcome Outcome, string Printer, string Note)?> Send(IPrintSource source, string task)
    {
        PrintChoice? choice;
        try
        {
            _dialog = true;
            try { choice = PrintFlow.Choose(FindForm() ?? (IWin32Window)this, source, PrintSteps, _look, dialog => ShowOverride?.Invoke(dialog) ?? dialog.ShowDialog(FindForm())); } finally { _dialog = false; }
        }
        catch (InvalidOperationException error) { ShowNotice(ModuleWork.Describe(error)); return null; }
        if (choice == null) { ShowNotice("Tisk byl zrušen, nic se neodeslalo.", error: false); return null; }
        PrintOutcome? outcome = null;
        PrintPage.ForgetSent();
        if (!await Run(task, "Odesílám na tiskárnu", (token, progress) => PrintSteps.Send(source, choice.Printer, token, progress), done => outcome = done)) return null;
        if (outcome is not { Sent: true }) { ShowNotice("Tisk byl zrušen. Stav štítků se nezměnil.", error: false); return null; }
        return (outcome, CatalogText.OneLine(choice.Printer.PrinterName, 60), choice.Note);
    }

    /// <summary>The front and the back of one record from its originals.</summary>
    internal void PrintRecord(string id)
    {
        if (Blocked || _catalog is not { } open || _imageService is not { } images || _index?.Search.Find(id) is not { } entry) return;
        using var dialog = new RecordPrintDialog(_look, entry.Item, images, _store.MediaFolder(open.Name), _work, PrintSteps, ShowOverride);
        Ask(dialog);
    }

    // ---- State ----------------------------------------------------------------------------------------------------------

    /// <param name="after">The user confirms a job that names its exact number of labels, so there is nothing more to ask.</param>
    internal async Task<bool> SetPrinted(IReadOnlyList<string> ids, bool printed, bool after = false)
    {
        if (ids.Count == 0 || await Ready() is not { } open) return false;
        var impact = open.Catalog.PreviewPrinted(ids, printed);
        int changed = impact.Changed(printed);
        if (changed == 0 && impact.Missing == 0)
        {
            ShowNotice(impact.Kept > 0 ? "Stav má neobvyklou podobu, proto zůstává beze změny." : printed ? "Není co označit." : "Žádný z vybraných záznamů není označený jako vytištěný.", error: false);
            return false;
        }
        if (!after && ids.Count > 1)
        {
            string[] facts =
            [
                printed ? $"Jako vytištěné se označí {CatalogText.Records(changed)}." : $"Označení ztratí {CatalogText.Records(changed)}.",
                .. impact.Already > 0 ? [printed ? $"Z toho {CatalogText.Records(impact.Already)} už označení má a dostane nový čas." : $"{CatalogText.Records(impact.Already)} označení nemá, zůstane beze změny."] : Array.Empty<string>(),
                .. impact.Kept > 0 ? [$"{CatalogText.Records(impact.Kept)} má stav v neobvyklé podobě, zůstane beze změny."] : Array.Empty<string>()
            ];
            if (!Confirm(printed ? "Označit jako vytištěné" : "Zrušit označení", $"Vybráno: {CatalogText.Records(ids.Count)}", facts, "Ostatní údaje záznamů se nemění.", $"{(printed ? "Označit" : "Zrušit označení")} ({changed:N0})", destructive: false)) return false;
        }
        if (!await Change(open, "Stav štítků", "Ukládám stav štítků", printed ? $"vytištěno: {CatalogText.Records(changed)}" : $"označení zrušeno: {CatalogText.Records(changed)}", c => c.SetPrinted(ids, printed, DateTimeOffset.UtcNow))) return false;
        if (after) _printPage?.ForgetSent();
        if (after || ids.Count > 1) _printPage?.Uncheck(ids);
        return true;
    }
}
