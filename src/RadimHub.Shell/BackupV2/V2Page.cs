using System.Security.Cryptography;
using RadimHub.Archivist;
using RadimHub.Backup;
using RadimHub.Backup.V2;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Core;
using RadimHub.Mastermind;
using RadimHub.Modules.Arcade;
using RadimHub.Modules.ArchiveTool;
using RadimHub.Modules.Archivist;
using RadimHub.Modules.Cookbook;
using RadimHub.Modules.Memoir.Data;
using RadimHub.Modules.Harvester;
using RadimHub.Modules.PdfConverter;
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
        MastermindModule.Id => "Mastermind", ArchiveToolModule.Id => "Singularity", ArchivistModule.Id => "Heritage", ScribeModule.Id => "Scribe",
        CookbookModule.Id => "Cookbook", MemoirMediaTransfer.ComponentId => "Memoir – obrázky a soubory", HarvesterModule.Id => "Harvester",
        ArcadeModule.Id => "Arcade",
        _ => "Neznámá komponenta"
    };
    internal static string Describe(string id) => id switch
    {
        BackupComponentIds.Shell => "vzhled, okno a předvolby záloh", BackupComponentIds.Rozcestnik => "rozcestník a odkazy",
        BackupComponentIds.ImageConverter => "profily převodu, plocha a podklady", BackupComponentIds.XmlFeedExplorer => "katalog a pracovní plocha",
        BackupComponentIds.Kalendar => "poznámky a rozložení", BackupComponentIds.Memoir => "bloky, stránky, poznámky a připnutí",
        MastermindModule.Id => "spravované mapy, knihovna a motivy", ArchiveToolModule.Id => "profily komprese a extrakce", ArchivistModule.Id => "katalogy bez obrázků",
        ScribeModule.Id => "profily převodu a výstupní složka", CookbookModule.Id => "recepty, suroviny, kolekce a fotografie",
        MemoirMediaTransfer.ComponentId => "obsah vložený do poznámek", HarvesterModule.Id => "seznam produktů a výstupní složka",
        ArcadeModule.Id => "statistiky, předvolby a rozehraná partie Sudoku",
        _ => "rozsah nedoložen"
    };
    internal static string Warn(Warning w) => w is { ComponentId: BackupComponentIds.Kalendar, Code: "calendar.layout.unreadable", TargetId: "kalendar.workspace" }
        ? "Nastavení rozložení kalendáře se nepodařilo přečíst; nebylo zahrnuto."
        : "Komponenta hlásí neúplný obsah. Zkontrolujte rozsah.";
    internal static string Summary(VerifiedBackup backup) =>
        string.Join(", ", backup.Components.Select(c => Caption(c.Id) + $" (v{c.PayloadVersion})")) +
        string.Concat(backup.Warnings.Select(w => Environment.NewLine + Warn(w)));

    /// <summary>
    /// MEM-RC: ticking the notes of Memoir ticks their images too and the other way round; the images are never chosen without
    /// the notes. The notes alone stay possible.
    /// </summary>
    protected static void LinkMemoir(IEnumerable<FluentCheckBox> boxes)
    {
        FluentCheckBox? Find(string id) => boxes.FirstOrDefault(box => (string)box.Tag! == id);
        if (Find(BackupComponentIds.Memoir) is not { } notes || Find(MemoirMediaTransfer.ComponentId) is not { } media) return;
        notes.CheckedChanged += (_, _) => { if (!notes.Checked || media.Enabled) media.Checked = notes.Checked; };
        media.CheckedChanged += (_, _) => { if (media.Checked && notes.Enabled) notes.Checked = true; };
    }

    protected FluentCheckBox Option(string name, string text, bool initial = false)
    {
        var box = new FluentCheckBox { Name = name, Text = text, AutoSize = true, AccessibleName = text, Checked = initial };
        Add(box);
        return box;
    }
    protected FluentComboBox Menu(string name, string caption, params string[] labels)
    {
        var combo = Choice(name, caption);
        combo.Items.AddRange(labels);
        if (labels.Length != 0) combo.SelectedIndex = 0;
        Row(caption, combo);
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
    private readonly HubButton _publish, _open;
    private readonly FluentComboBox _where;
    private readonly HubButton? _browse;
    private readonly Label _detail, _result, _folder, _sameDisk, _synapse;
    private readonly SettingsInfo _resultBox;
    private string? _custom, _published;
    private bool _running;

    // SET-R02: one page as a procedure of three numbered steps – what, where, create. One primary action; after success the
    // result with its folder and a secondary Otevřít složku. The order of the checks after the one click is unchanged.
    internal ManualPage(V2Session lab) : base(lab, "Ruční záloha")
    {
        Section("Co zálohovat", HubIcon.Archive, "manualStep1", step: 1);
        var mode = Menu("scope", "Rozsah", "Kompletní", "Konfigurační", "Vlastní");
        Tip(mode, "Zálohují se uložená data celých komponent. Koncepty, mezipaměť a původní externí soubory se nepřenášejí.");
        _items = lab.Engine.Registry.DefaultSelection.Select(id =>
        {
            var box = Option(id, Caption(id) + "  ·  " + Describe(id), true);
            box.Tag = id;
            return box;
        }).ToArray();
        _synapse = Info("", "synapseWarning", warning: true);

        Section("Kam uložit", HubIcon.Folder, "manualStep2", step: 2);
        _where = Menu("destination", "Umístění", "Datová složka RadimNexusu", "Vlastní složka na místním disku");
        _folder = Hint("", "destinationFolder");
        if (lab.Live)
        {
            _browse = Action("destinationBrowse", "Vybrat složku…", ChooseFolder);
            Actions(_browse);
            _custom = lab.RememberedFolder("backup");
        }
        else _where.Enabled = false;
        _sameDisk = Info("", "sameDisk", warning: true);

        Section("Vytvořit zálohu", HubIcon.Shield, "manualStep3", step: 3);
        _detail = Hint("", "selection");
        // SPB-V2-CLEANUP-00: one action. The checks run in order after the click; the user decides only when it is needed.
        _publish = Action("publish", "Vytvořit zálohu", async () => await Export());
        _publish.Primary = true;
        _open = Action("openDestination", "Otevřít složku", OpenDestination);
        _open.Enabled = false;
        _open.Visible = false;
        Actions(_publish, _open);
        _result = Info("", "publication");
        _resultBox = (SettingsInfo)_result.Parent!;
        BeginDetails("manualDetails");
        Note("Po kliknutí RadimNexus uloží rozepsané poznámky Memoiru, zkontroluje výběr, zeptá se jen při rozepsané " +
            "poznámce Calendaru, zálohu vytvoří a ověří její integritu. Existující soubor se nikdy nepřepíše.");
        Note(lab.Live ? "Místní ověření nedokládá obnovitelnost. Ve vlastní složce vznikne soukromá podsložka „" + V2Live.FolderName +
            "“ přístupná jen vašemu účtu Windows. Po úspěchu v ní zůstane jen soubor zálohy. Zálohu obnovíte na záložce Obnova."
            : "Místní ověření nedokládá obnovitelnost. Externí kopie se nevyžaduje a v testu není dostupná.");
        Note("Cílem může být místní disk, externí USB disk nebo USB flash disk či paměťová karta naformátované NTFS. " +
            "Média FAT/exFAT a síťová umístění podporované nejsou. Médium během zálohy neodpojujte; po odpojení záloha není potvrzena.");
        EndDetails();
        EndSection();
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
        LinkMemoir(_items);
        if (_custom is not null) _where.SelectedIndex = 1;
        _where.SelectedIndexChanged += (_, _) =>
        {
            if (_where.SelectedIndex == 1 && _custom is null) ChooseFolder();
            Reset();
        };
        Reset();
    }

    private void ChooseFolder()
    {
        using var dialog = new FolderBrowserDialog { Description = "Složka pro ruční zálohy", UseDescriptionForTitle = true,
            ShowNewFolderButton = true, InitialDirectory = _custom ?? "" };
        if (dialog.ShowDialog(this) != DialogResult.OK) { if (_custom is null) _where.SelectedIndex = 0; return; }
        ChooseFolder(dialog.SelectedPath);
    }

    /// <summary>Selects a custom folder (also the test entry). A refused folder keeps the previous choice.</summary>
    internal bool ChooseFolder(string folder)
    {
        if (V2Live.Unsupported(folder) is { } refused) { _resultBox.Warning = true; Reveal(_result, refused); return false; }
        _custom = folder;
        Context.RememberFolder("backup", folder);
        if (_where.SelectedIndex != 1) _where.SelectedIndex = 1;
        else Reset();
        return true;
    }

    private void OpenDestination()
    {
        if (_published is not { } folder || !Directory.Exists(folder)) return;
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", "\"" + folder + "\"") { UseShellExecute = true }); }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }

    private string[] Selected => _items.Where(x => x.Checked).Select(x => (string)x.Tag!).ToArray();
    private void Reset()
    {
        bool custom = Context.Live && _where.SelectedIndex == 1 && _custom is not null;
        Context.Destination = custom ? _custom : null;
        string next = Context.Next, folder = Path.GetDirectoryName(next) ?? "";
        _folder.Text = Context.Live ? "Složka  •  " + folder : "Testovací složka archives";
        if (_browse is not null) _browse.Visible = _where.SelectedIndex == 1;
        // SET-07: a backup on the same volume as the data does not survive a disk failure.
        string? data = Context.DataRoot;
        _sameDisk.Text = data is not null && string.Equals(Path.GetPathRoot(Path.GetFullPath(folder)), Path.GetPathRoot(Path.GetFullPath(data)),
            StringComparison.OrdinalIgnoreCase) ? "Záloha bude na stejném disku jako data RadimNexusu. Před poruchou disku nechrání; " +
            "zvolte jiný disk nebo zálohu později zkopírujte jinam." : "";
        _detail.Text = Selected.Length == 0 ? "Vyberte alespoň jednu komponentu." :
            (Context.Live ? $"Název souboru  •  {Path.GetFileName(next)}" : $"Místní soubor  •  archives\\{Path.GetFileName(next)}") +
            (!Selected.Contains(BackupComponentIds.Kalendar) ? ""
                : "\nZálohují se uložené poznámky Calendaru; rozepsaná neuložená poznámka se nezahrne.") +
            (!Selected.Contains(MastermindModule.Id) ? ""
                : "\nMastermind zálohuje uložené mapy ze spravované složky, knihovnu a motivy. Samostatné soubory a cíle odkazů zůstávají mimo zálohu.") +
            (!Selected.Contains(ArchivistModule.Id) ? ""
                : "\nHeritage zálohuje katalogy se všemi údaji. Původní obrázky v záloze nejsou, ty si zálohujte zvlášť.");
        _synapse.Text = !Selected.Contains(BackupComponentIds.XmlFeedExplorer) ? ""
            : "Výběrem Synapse souhlasíte se zahrnutím jeho volného textu (názvy a popisy feedů, adresy a cesty zdrojů) " +
              "do nešifrovaného archivu.";
        _result.Text = "";
        _open.Visible = _open.Enabled = false;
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
        _open.Visible = _open.Enabled = false;
        _published = null;
        RefreshActions();
        _resultBox.Warning = false;
        _result.Text = "Připravuji zálohu…";
        try
        {
            string? text = await ExportCore(ids);
            if (!IsDisposed && text is not null)
            {
                // A verified backup reads as information with Otevřít složku; anything else is a visible warning.
                _resultBox.Warning = _published is null;
                Reveal(_result, text);
            }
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
            if (publication.State == V2PublicationState.Verified)
            {
                _published = folder;
                _open.Visible = _open.Enabled = Context.Live;
            }
            else if (await RefusedReason(ids) is { } reason) text = "Záloha nevznikla. " + reason;
            return text;
        }
        catch (Exception error)
        {
            if (!IsDisposed) Reset();
            if (error is RadimHub.Restore.RecoveryRootPermissionsException)
                return "Záloha nevznikla: podsložka „" + V2Live.FolderName + "“ ve vybrané složce už existuje a není soukromá. " +
                    "Zvolte jinou složku.";
            if (Context.Destination is { } target && V2Live.Unsupported(Path.GetDirectoryName(target)!) is { } refused)
                return "Záloha nevznikla. " + refused;
            if (await RefusedReason(ids) is { } reason) return "Záloha nevznikla. " + reason;
            return "Záloha není potvrzena. Data se mezitím změnila nebo zápis selhal; zkuste zálohu vytvořit znovu.";
        }
    }

    /// <summary>A damaged or unfinished module stops the whole backup, so the user has to learn which one it is.</summary>
    private async Task<string?> RefusedReason(string[] ids)
    {
        if (Context.DataRoot is not { } root) return null;
        var paths = new HubPaths(root);
        // AR-07A: the text names the catalogue.
        if (ids.Contains(ArchivistModule.Id) && await Task.Run(() => ArchivistTransfer.Refusal(paths.ModuleDirectory(ArchivistModule.Id))) is { } catalogue)
            return catalogue + " Ostatní moduly můžete zálohovat bez Heritage.";
        if (ids.Contains(CookbookModule.Id) && await Task.Run(() => CookbookTransfer.Refusal(paths.ModuleDirectory(CookbookModule.Id))) is { } cookbook)
            return cookbook + " Ostatní moduly můžete zálohovat bez Cookbooku.";
        if (ids.Contains(MemoirMediaTransfer.ComponentId) && await Task.Run(() => MemoirMediaTransfer.Refusal(paths.ModuleDirectory(BackupComponentIds.Memoir))) is { } media)
            return media + " Samotné poznámky můžete zálohovat bez nich.";
        return null;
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
