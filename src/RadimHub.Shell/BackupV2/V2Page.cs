using System.Security.Cryptography;
using RadimHub.Backup;
using RadimHub.Backup.V2;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Core;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.Shell.UI;

namespace RadimHub.Shell.BackupV2;


internal abstract class V2Page(V2Session lab, string title) : SettingsPage(title)
{
    internal V2Session Context { get; } = lab ?? throw new ArgumentNullException(nameof(lab));
    internal static string Caption(string id) => id switch
    {
        BackupComponentIds.Shell => "Nastavení RadimNexusu", BackupComponentIds.Rozcestnik => "Pathfinder", BackupComponentIds.ImageConverter => "Prism",
        BackupComponentIds.XmlFeedExplorer => "Synapse", BackupComponentIds.Kalendar => "Calendar", BackupComponentIds.Memoir => "Memoir",
        _ => "Neznámá komponenta"
    };
    internal static string Describe(string id) => id switch
    {
        BackupComponentIds.Shell => "vzhled, okno a předvolby záloh", BackupComponentIds.Rozcestnik => "rozcestník a odkazy",
        BackupComponentIds.ImageConverter => "profily převodu, plocha a podklady", BackupComponentIds.XmlFeedExplorer => "katalog a pracovní plocha",
        BackupComponentIds.Kalendar => "poznámky a rozložení", BackupComponentIds.Memoir => "bloky, stránky, poznámky a připnutí",
        _ => "rozsah nedoložen"
    };
    internal static string Warn(Warning w) => w is { ComponentId: BackupComponentIds.Kalendar, Code: "calendar.layout.unreadable", TargetId: "kalendar.workspace" }
        ? "Nastavení rozložení kalendáře se nepodařilo přečíst; nebylo zahrnuto."
        : "Komponenta hlásí neúplný obsah. Zkontrolujte rozsah.";
    internal static string Summary(VerifiedBackup backup) =>
        string.Join(", ", backup.Components.Select(c => Caption(c.Id) + $" (v{c.PayloadVersion})")) +
        string.Concat(backup.Warnings.Select(w => Environment.NewLine + Warn(w)));

    protected FluentCheckBox Option(string name, string text, bool initial = false)
    {
        var box = new FluentCheckBox { Name = name, Text = text, AutoSize = true, AccessibleName = text, Checked = initial };
        Add(box);
        return box;
    }
    protected FluentComboBox Menu(string name, string caption, params string[] labels)
    {
        Note(caption);
        var combo = Choice(name, caption);
        combo.Items.AddRange(labels);
        if (labels.Length != 0) combo.SelectedIndex = 0;
        Add(combo);
        return combo;
    }
    protected void Reveal(Label label, string message)
    {
        label.Text = message;
        label.AccessibleName = message;
        ((ScrollableControl)Rows.Parent!).ScrollControlIntoView(label);
    }
    internal virtual void LeavePage() { }
}

internal sealed class ManualPage : V2Page
{
    private readonly FluentCheckBox[] _items;
    private readonly HubButton _publish;
    private readonly Label _detail, _result;
    private bool _running;

    internal ManualPage(V2Session lab) : base(lab, "Co chcete zálohovat?")
    {
        Note("Zálohují se publikovaná data celých komponent. Koncepty, mezipaměť a původní externí soubory se nepřenášejí.");
        var mode = Menu("scope", "Rozsah ručního exportu", "Kompletní", "Konfigurační", "Vlastní");
        Note("I konfigurace zahrnuje nedělitelné položky níže. Volba mění výběr v návrhu, typ archivu zůstává ruční.");
        _items = lab.Engine.Registry.DefaultSelection.Select(id =>
        {
            var box = Option(id, Caption(id) + "  ·  " + Describe(id), true);
            box.Tag = id;
            return box;
        }).ToArray();
        _detail = Note("", "selection");
        // SPB-V2-CLEANUP-00: one action. The checks run in order after the click; the user decides only when it is needed.
        _publish = Action("publish", "Vytvořit zálohu", async () => await Export());
        Actions(_publish);
        _result = Note("", "publication");
        Note("Po kliknutí RadimNexus uloží rozepsané poznámky Memoiru, zkontroluje výběr, zeptá se jen při rozepsané " +
            "poznámce Calendaru, zálohu vytvoří a ověří její integritu.");
        Note(lab.Live ? "Místní ověření nedokládá obnovitelnost. Archiv vznikne v soukromé složce záloh V2 v datové složce " +
            "RadimNexusu. Pro ochranu před poruchou disku ho zkopírujte na jiný disk; obnovíte ho na záložce Obnova V2."
            : "Místní ověření nedokládá obnovitelnost. Externí kopie se nevyžaduje a v testu není dostupná.");
        bool preset = false;
        foreach (var item in _items) item.CheckedChanged += (_, _) =>
        {
            if (preset) return;
            if (mode.SelectedIndex != 2)
            {
                preset = true;
                mode.SelectedIndex = 2;
                preset = false;
            }
            Reset();
        };
        mode.SelectedIndexChanged += (_, _) =>
        {
            if (preset) return;
            preset = true;
            foreach (var item in _items)
                item.Checked = mode.SelectedIndex == 0 || (mode.SelectedIndex == 1 && (string)item.Tag! == BackupComponentIds.Shell);
            preset = false;
            Reset();
        };
        Reset();
    }

    private string[] Selected => _items.Where(x => x.Checked).Select(x => (string)x.Tag!).ToArray();
    private void Reset()
    {
        _detail.Text = Selected.Length == 0 ? "Vyberte alespoň jednu komponentu." :
            (Context.Live ? $"Místní soubor  •  {Context.Next}" : $"Místní soubor  •  archives\\{Path.GetFileName(Context.Next)}") +
            (!Selected.Contains(BackupComponentIds.Kalendar) ? ""
                : "\nZálohují se uložené poznámky Calendaru; rozepsaná neuložená poznámka se nezahrne.") +
            (!Selected.Contains(BackupComponentIds.XmlFeedExplorer) ? ""
                : "\nVýběrem Synapse souhlasíte se zahrnutím jeho volného textu (názvy a popisy feedů, adresy a cesty zdrojů) " +
                  "do nešifrovaného archivu.");
        _result.Text = "";
        RefreshActions();
    }
    private void RefreshActions() => _publish.Enabled = !_running && Selected.Length != 0;

    /// <summary>Tests answer the decisions without a modal dialog; null asks the user.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<string, string, bool>? Confirm { get; set; }

    private bool Ask(string text, string caption) => Confirm?.Invoke(text, caption) ?? MessageBox.Show(this, text, caption,
        MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;

    /// <summary>
    /// SPB-V2-CLEANUP-00: the whole manual backup after one click, in the order of the former steps: Memoir saved, the
    /// Calendar draft decided (only when one exists), the selection reviewed, the Synapse free text approved (user decision
    /// 14. 12. 2026: selecting Synapse is the consent, nothing is asked; the approval of the exact snapshot is still recorded),
    /// the archive published and verified. <see cref="V2Session.Publish"/> checks the
    /// selection, the Calendar revision, the Synapse fingerprint and the approval again; nothing here relaxes them.
    /// </summary>
    internal async Task Export()
    {
        string[] ids = Selected;
        if (_running || ids.Length == 0 || Context.Work.Busy) return;
        _running = true;
        RefreshActions();
        _result.Text = "Připravuji zálohu…";
        try
        {
            string? text = await ExportCore(ids);
            if (!IsDisposed && text is not null) Reveal(_result, text);
        }
        finally
        {
            _running = false;
            if (!IsDisposed) RefreshActions();
        }
    }

    private async Task<string?> ExportCore(string[] ids)
    {
        // MEM-02C: what was typed in Memoir or on Home is saved first; a backup is never reported for unsaved notes.
        if (ids.Contains(BackupComponentIds.Memoir) && Context.SaveNotes() is { } unsaved) return unsaved;
        if (ids.Contains(BackupComponentIds.Kalendar) && Context.CalendarDraftPending &&
            !Ask("Calendar má rozepsanou neuloženou poznámku. Záloha obsahuje jen uložené poznámky, rozepsaná se nezahrne.\n\n" +
                "Pokračovat bez ní?", "Rozepsaná poznámka Calendaru"))
            return "Záloha nevznikla. Poznámku v Calendaru dokončete nebo zrušte, případně zálohu spusťte znovu a pokračujte bez ní.";
        V2Session.Review review;
        try { review = Context.InspectSelection(ids); }
        catch (Exception) { return "Záloha nevznikla: výběr nelze ověřit. Zkontrolujte dostupnost dat a stav zotavení."; }
        string? approved = null;
        if (review.XmlSnapshot is { Text.Count: > 0 } xml)
        {
            // Selecting Synapse is the consent (user decision); the approval of the exact snapshot is recorded as before.
            if (!Context.XmlApproved(xml))
            {
                try { if (!await Context.ApproveXmlAsync(xml)) return "Záloha nevznikla: souhlas s obsahem Synapse není platný."; }
                catch (Exception) { return "Záloha nevznikla: souhlas s obsahem Synapse se nepodařilo uložit. Zkuste to znovu."; }
            }
            approved = xml.Fingerprint;
        }
        if (IsDisposed) return null;
        _result.Text = "Vytvářím a ověřuji zálohu…";
        string folder = Path.GetDirectoryName(review.File) ?? "";
        try
        {
            // The user either has no Calendar draft or chose to continue without it: only saved notes are exported.
            var publication = await Context.Work.Run("Ruční záloha", ct => Context.Publish(review, true, approved, ct),
                r => new WorkResult(r.State switch { V2PublicationState.Verified => WorkState.Completed,
                    V2PublicationState.Cancelled => WorkState.Canceled, _ => WorkState.Failed }, Present(r)));
            if (IsDisposed) return null;
            string text = Present(publication, Context.Live ? folder : null);
            Reset();
            return text;
        }
        catch (Exception)
        {
            if (!IsDisposed) Reset();
            return "Záloha není potvrzena. Data se mezitím změnila nebo zápis selhal; zkuste zálohu vytvořit znovu.";
        }
    }

    internal static string Present(V2PublicationResult result, string? folder = null) => result switch
    {
        { State: V2PublicationState.Verified, Receipt: { Completed: true } proof, Archive: { } archive } =>
            (archive.IsIncomplete ? "Záloha ověřena s upozorněním – neúplná" : "Záloha vytvořena a její integrita ověřena") +
            $"\n{proof.FileName}  •  {proof.Length:N0} B" + (folder is null ? "" : $"\nUmístění  •  {folder}") +
            "\n" + RestorePage.Times(archive.CreatedUtc) + "\n" + Summary(archive),
        { State: V2PublicationState.Cancelled } => "Zrušeno před publikací.",
        { State: V2PublicationState.Conflict } => "Soubor již existuje. Nebyl přepsán.",
        { State: V2PublicationState.Failed or V2PublicationState.NotPerformed } => "Publikace se nezdařila. Ověřte prostor a zdroje.",
        _ => "Výsledek publikace je nejistý. Uchovejte důkazy pro diagnostiku."
    };
}
