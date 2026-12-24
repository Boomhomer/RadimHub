using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// AR-07B: the part of the settings about the backup of the media (R4). It shows what the repository says now, not what was
/// done once: a backup whose archive of the catalogues is gone or whose content was found damaged is not shown as a good one.
/// </summary>
internal sealed partial class SettingsView
{
    private static readonly string[] Modes = ["Jen katalog (výchozí)", "Katalog a média"];
    private readonly FluentComboBox _mode = new() { Name = "ArchivistSettingsMode", AccessibleName = "Režim zálohy médií", DropDownStyle = ComboBoxStyle.DropDownList, Width = 230, Anchor = AnchorStyles.Left, Margin = new(0, 2, 0, 2) };
    private readonly List<Control> _ofRepository = [];
    private TableLayoutPanel _pending = null!;
    private Label _pendingHead = null!, _modeNote = null!, _pendingState = null!, _repositoryState = null!, _complete = null!, _paired = null!, _incomplete = null!, _checked = null!, _running = null!;
    private FluentTextBox _repository = null!;
    private readonly List<FlowLayoutPanel> _flows = [];
    private CancellationTokenSource? _asking;
    private int _mediaTurn;
    private bool _busy;
    private MediaBackupSettings _chosen = MediaBackupSettings.Default;

    private static FluentButton Command(string name, string text, int width, string? accessible = null) => new() { Name = "ArchivistSettings" + name, Text = text, AccessibleName = accessible ?? text.TrimEnd('…'), Size = new(width, 32), Margin = new(0, 2, 8, 2) };
    public FluentButton ChooseRepository { get; } = new() { Name = "ArchivistSettingsRepository", Text = "Vybrat…", AccessibleName = "Vybrat úložiště médií", Size = new(96, 32), Margin = new(8, 2, 0, 2) };
    public FluentButton BackUp { get; } = Command("BackUp", "Zálohovat média…", 148);
    public FluentButton Verify { get; } = Command("Verify", "Ověřit úložiště…", 138);
    public FluentButton RestoreMedia { get; } = Command("Restore", "Obnovit média…", 138);
    public FluentButton StopMedia { get; } = Command("StopMedia", "Přerušit", 96, "Přerušit operaci s médii");
    /// <summary>The first answer to a waiting restore: finish it, or connect the restored folders.</summary>
    public FluentButton PendingOn { get; } = Command("PendingOn", "Dokončit…", 110);
    /// <summary>The second one: clean it up, or leave the folders unconnected.</summary>
    public FluentButton PendingOff { get; } = Command("PendingOff", "Uklidit…", 130);

    /// <summary>The user chose another mode. The page shows the former one until it is stored.</summary>
    public event Action<MediaBackupMode>? ModeChosen;

    /// <summary>What was read last, for the list of the history.</summary>
    public MediaStatus? Media { get; private set; }
    internal bool ReadingMedia { get; private set; }

    private IEnumerable<FluentButton> MediaButtons => [ChooseRepository, BackUp, Verify, RestoreMedia, StopMedia, PendingOn, PendingOff];

    private void BuildPending()
    {
        _pending = Section("Nedokončená obnova médií");
        _pending.Visible = false;
        _pendingHead = _heads[^1];
        _pendingState = State("PendingState");
        Below(_pending, _pendingState, whole: true);
        Flow(_pending, PendingOn, PendingOff);
    }

    private void BuildMedia()
    {
        var section = Section("Záloha médií");
        _mode.Items.AddRange([.. Modes]);
        _mode.SelectedIndex = 0;
        Row(section, "Režim", _mode);
        _modeNote = Line("ModeNote", "");
        _warnings.Add(_modeNote);
        Below(section, _modeNote, whole: true);
        _repository = Box("Repository", "Úložiště médií");
        _repository.PlaceholderText = "Nevybráno";
        _repositoryState = State("RepositoryState");
        _ofRepository.AddRange([Row(section, "Úložiště", _repository, ChooseRepository), _repository, ChooseRepository]);
        Below(section, _repositoryState);
        _ofRepository.Add(_repositoryState);
        Fact("Poslední úplná", _complete = State("LastComplete"));
        Fact("Její katalogy", _paired = State("Paired"));
        Fact("Poslední neúplná", _incomplete = State("LastIncomplete"));
        Fact("Ověření obsahu", _checked = State("Checked"));
        _ofRepository.Add(Flow(section, BackUp, Verify, RestoreMedia));
        _running = State("Running");
        Below(section, _running, whole: true);
        _running.Visible = false;
        Flow(section, StopMedia);
        StopMedia.Visible = false;
        _mode.SelectionChangeCommitted += (_, _) =>
        {
            var wanted = _mode.SelectedIndex == 1 ? MediaBackupMode.CatalogAndMedia : MediaBackupMode.CatalogOnly;
            if (wanted != _chosen.Mode) BeginInvoke(() => ModeChosen?.Invoke(wanted)); // the list closes first, a dialog may follow
        };

        void Fact(string caption, Label value) => _ofRepository.AddRange([Row(section, caption, value), value]);
    }

    private FlowLayoutPanel Flow(TableLayoutPanel section, params FluentButton[] buttons)
    {
        var flow = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Margin = new(0, 2, 0, 2) };
        flow.Controls.AddRange(buttons);
        int row = ++section.RowCount;
        section.Controls.Add(flow, 0, row);
        section.SetColumnSpan(flow, 3);
        _flows.Add(flow);
        return flow;
    }

    /// <summary>Reads the choice of this computer at once and the repository in the background.</summary>
    public async void ShowMedia(CatalogStore store, ICatalogBackupBridge? bridge = null)
    {
        int turn = ++_mediaTurn;
        _asking?.Cancel();
        var asking = _asking = new();
        _chosen = store.MediaBackup;
        Media = null;
        _mode.SelectedIndex = _chosen.Mode == MediaBackupMode.CatalogAndMedia ? 1 : 0;
        _modeNote.Text = _chosen.Mode == MediaBackupMode.CatalogAndMedia
            ? $"Zálohu médií spouštíte ručně. {MediaText.ManualOnly} {MediaText.NotEncrypted} Nastavení platí jen na tomto počítači."
            : "Originály obrázků RadimNexus nezálohuje, zálohujte si je sami. Přepnutí režimu nic nekopíruje ani nemaže. Nastavení platí jen na tomto počítači a obnova zálohy ho nemění.";
        _repository.Text = _chosen.Folder ?? "";
        foreach (var control in _ofRepository) control.Visible = _chosen.Folder != null;
        var waiting = MediaRestore.Pending(store);
        _pending.Visible = waiting != null;
        if (waiting != null)
        {
            bool restored = waiting.Stage == MediaRestoreStage.Restored;
            _pending.AccessibleName = _pendingHead.Text = restored ? "Obnovená média čekají na připojení" : "Nedokončená obnova médií";
            Say(_pendingState, restored
                ? $"Obrázky ze zálohy {MediaText.When(waiting.SnapshotUtc)} jsou obnovené, ale žádný katalog je nepoužívá. Obnovte katalogy v Nastavení RadimNexusu › Zálohování › Obnova ze zálohy\n{waiting.ArchivePath}\na po restartu tu potvrďte Připojit."
                : $"Obnova ze zálohy {MediaText.When(waiting.SnapshotUtc)} není uzavřená. " + (waiting.Stage == MediaRestoreStage.Publishing ? "Soubory už jsou na místě, možná ale ne všechny." : "Cílové složky zatím obsahují jen pracovní data.") + " Dokončení naváže na to, co je zapsané a ověřené. Úklid smaže jen nedokončená data obnovy.", error: !restored);
            (PendingOn.Text, PendingOn.AccessibleName) = restored ? ("Připojit…", "Připojit obnovená média") : ("Dokončit", "Dokončit obnovu médií");
            (PendingOff.Text, PendingOff.AccessibleName) = restored ? ("Nepřipojovat…", "Nepřipojovat obnovená média") : ("Uklidit…", "Uklidit nedokončenou obnovu");
        }
        foreach (var label in (Label[])[_repositoryState, _complete, _incomplete, _checked, _paired]) Say(label, "Zjišťuji stav…");
        Refresh(null);
        Fit();
        if (_chosen.Folder == null) { ReadingMedia = false; return; }
        ReadingMedia = true;
        try
        {
            var status = await Task.Run(() => MediaStatus.Read(store, asking.Token));
            if (IsDisposed || turn != _mediaTurn) return;
            Media = status;
            var (text, bad) = MediaText.State(status);
            Say(_repositoryState, text, bad);
            bool known = status.Look.State == RepositoryState.Ready && status.Problem == null, damaged = status.Check is { Healthy: false };
            Say(_complete, !known ? "Teď nejde zjistit." : status.LastComplete is { } c ? $"{MediaText.When(c.CreatedUtc)} · {MediaText.Contents(c)}" + (damaged ? "\nÚložiště má poškozená data, na tuto zálohu teď nespoléhejte." : "") : "Nikdy", known && damaged && status.LastComplete != null);
            Say(_paired, !known ? "Teď nejde zjistit." : status.LastComplete == null ? "Žádná spárovaná záloha katalogů" : "Ověřuji katalogovou zálohu…");
            Say(_incomplete, !known ? "Teď nejde zjistit." : status.LastIncomplete is { } i ? $"{MediaText.When(i.CreatedUtc)} · {MediaText.Contents(i)} · {CatalogText.Count(i.Exceptions.Count, "výjimka", "výjimky", "výjimek")}: {string.Join(", ", i.Exceptions.Select(e => e.Reason).Distinct().Take(2).Select(MediaText.Reason))}" : "Žádná");
            Say(_checked, !known ? "Teď nejde zjistit." : status.Check is not { } check ? "Ještě neproběhlo. Rychlá kontrola při záloze obsah uložených objektů neověřuje."
                : $"{MediaText.When(check.AtUtc)} · " + (check.Healthy ? "v pořádku" + (status.Snapshots.Any(s => s.Snapshot?.CreatedUtc.UtcDateTime > check.AtUtc) ? ", novější zálohy v tom nejsou" : "") : check.Damaged.Count > 0 ? $"poškozených objektů {check.Damaged.Count}" : "některá záloha je nepoužitelná"), damaged);
            Refresh(status);
            Fit();
            if (known && status.LastComplete is { } last)
            {
                string? archive = await Task.Run(() => MediaStatus.FindArchive(store, last, bridge, asking.Token));
                if (IsDisposed || turn != _mediaTurn) return;
                Say(_paired, archive != null
                    ? bridge != null
                        ? $"Spárováno s katalogovou zálohou z {MediaText.When(last.CatalogBackup.CreatedUtc)} ({Path.GetFileName(archive)}) · dostupná v RadimNexusu"
                        : $"Záloha katalogů z {MediaText.When(last.CatalogBackup.CreatedUtc)} je dostupná:\n{archive}"
                    : $"Chybí odpovídající katalogová záloha „{CatalogText.OneLine(last.CatalogBackup.HintName, 80)}“. Obrázky obnovíte samostatně, společně s katalogy ne, dokud ji nenajdete.", error: archive == null);
                Fit();
            }
        }
        catch (OperationCanceledException) { return; }
        ReadingMedia = false;
    }

    private void Refresh(MediaStatus? status)
    {
        bool ready = !_busy && status is { Look.State: RepositoryState.Ready, Problem: null };
        _mode.Enabled = ChooseRepository.Enabled = PendingOn.Enabled = PendingOff.Enabled = !_busy;
        BackUp.Enabled = ready && _chosen.Mode == MediaBackupMode.CatalogAndMedia;
        Verify.Enabled = ready;
        RestoreMedia.Enabled = ready && !_pending.Visible;
        foreach (var button in MediaButtons) _look.Apply(button, _look.Tokens.Panel);
    }

    /// <summary>A long operation with the media: how far it is, or how the last one ended. The rest of the module stays free.</summary>
    /// <param name="text">Null hides the line.</param>
    public void ShowRunning(string? text, bool busy, bool error = false)
    {
        bool changed = _busy != busy || _running.Visible != (text != null);
        _busy = busy;
        _running.Visible = text != null;
        StopMedia.Visible = busy;
        Say(_running, text ?? "", error);
        if (changed) { Refresh(Media); Fit(); }
    }

    private void StopMediaReading() { ++_mediaTurn; _asking?.Cancel(); ReadingMedia = false; }
}
