using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// AR-07B / HER-142-01: independent gallery (media) backup settings. Heritage backs up, verifies and restores only
/// original media files (no generated thumbnails/cache). Heritage catalogues are backed up and restored exclusively by
/// Shell Backup V2. Shows live repository status read off the UI thread plus read-only backup age-mismatch diagnostics.
/// </summary>
internal sealed partial class SettingsView
{
    private readonly List<Control> _ofRepository = [];
    private TableLayoutPanel _pending = null!;
    private Label _pendingHead = null!, _modeNote = null!, _pendingState = null!, _repositoryState = null!, _complete = null!, _paired = null!, _incomplete = null!, _checked = null!, _running = null!;
    private FluentTextBox _repository = null!;
    private readonly List<FlowLayoutPanel> _flows = [];
    private CancellationTokenSource? _asking;
    private int _mediaTurn;
    private bool _busy;
    private string? _repositoryFolder;

    private static FluentButton Command(string name, string text, int width, string? accessible = null) => new() { Name = "ArchivistSettings" + name, Text = text, AccessibleName = accessible ?? text.TrimEnd('…'), Size = new(width, 32), Margin = new(0, 2, 8, 2) };
    public FluentButton ChooseRepository { get; } = new() { Name = "ArchivistSettingsRepository", Text = "Vybrat…", AccessibleName = "Vybrat úložiště galerie", Size = new(96, 32), Margin = new(8, 2, 0, 2) };
    public FluentButton BackUp { get; } = Command("BackUp", "Zálohovat galerii…", 156);
    public FluentButton Verify { get; } = Command("Verify", "Ověřit úložiště…", 142);
    public FluentButton RestoreMedia { get; } = Command("Restore", "Obnovit galerii…", 146);
    public FluentButton StopMedia { get; } = Command("StopMedia", "Přerušit", 96, "Přerušit operaci s galerií");
    /// <summary>The first answer to a waiting restore: finish it, or connect the restored folders.</summary>
    public FluentButton PendingOn { get; } = Command("PendingOn", "Dokončit…", 110);
    /// <summary>The second one: clean it up, or leave the folders unconnected.</summary>
    public FluentButton PendingOff { get; } = Command("PendingOff", "Uklidit…", 130);

    /// <summary>What was read last, for the list of the history.</summary>
    public MediaStatus? Media { get; private set; }
    internal bool ReadingMedia { get; private set; }
    internal string CatalogDiagnosticText => _paired.Text;

    private IEnumerable<FluentButton> MediaButtons => [ChooseRepository, BackUp, Verify, RestoreMedia, StopMedia, PendingOn, PendingOff];

    private void BuildPending()
    {
        _pending = Section("Nedokončená obnova galerie");
        _pending.Visible = false;
        _pendingHead = _heads[^1];
        _pendingState = State("PendingState");
        Below(_pending, _pendingState, whole: true);
        Flow(_pending, PendingOn, PendingOff);
    }

    private void BuildMedia()
    {
        var section = Section("Záloha galerie (média)");
        _modeNote = Line("ModeNote",
            "Heritage samostatně zálohuje, ověřuje a obnovuje pouze originální obrázky (galerii), bez náhledů a mezipaměti. " +
            "Katalogy Heritage zálohuje a obnovuje výhradně RadimNexus (Nastavení › Zálohování / Backup V2). " +
            $"Zálohu galerie spouštíte ručně. {MediaText.NotEncrypted} Nastavení platí jen na tomto počítači.");
        _warnings.Add(_modeNote);
        Below(section, _modeNote, whole: true);
        _repository = Box("Repository", "Úložiště záloh galerie");
        _repository.PlaceholderText = "Nevybráno";
        _repositoryState = State("RepositoryState");
        Row(section, "Úložiště", _repository, ChooseRepository);
        Below(section, _repositoryState);
        Fact("Poslední úplná", _complete = State("LastComplete"));
        Fact("Katalog (Backup V2)", _paired = State("Paired"));
        Fact("Poslední neúplná", _incomplete = State("LastIncomplete"));
        Fact("Ověření obsahu", _checked = State("Checked"));
        _ofRepository.Add(Flow(section, BackUp, Verify, RestoreMedia));
        _running = State("Running");
        Below(section, _running, whole: true);
        _running.Visible = false;
        Flow(section, StopMedia);
        StopMedia.Visible = false;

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

    /// <summary>Reads the repository folder on this computer at once and inspects the repository and read-only catalog backup status in the background.</summary>
    public async void ShowMedia(CatalogStore store, ICatalogBackupBridge? bridge = null)
    {
        int turn = ++_mediaTurn;
        _asking?.Cancel();
        var asking = _asking = new();
        _repositoryFolder = store.MediaBackupFolder;
        Media = null;
        _repository.Text = _repositoryFolder ?? "";
        foreach (var control in _ofRepository) control.Visible = _repositoryFolder != null;
        var waiting = MediaRestore.Pending(store);
        _pending.Visible = waiting != null;
        if (waiting != null)
        {
            bool restored = waiting.Stage == MediaRestoreStage.Restored;
            _pending.AccessibleName = _pendingHead.Text = restored ? "Obnovená média čekají na připojení" : "Nedokončená obnova galerie";
            Say(_pendingState, restored
                ? $"Obrázky ze zálohy {MediaText.When(waiting.SnapshotUtc)} jsou obnovené, ale žádný katalog je nepoužívá. Obnovte katalogy v Nastavení RadimNexusu › Zálohování › Obnova ze zálohy\n{waiting.ArchivePath}\na po restartu tu potvrďte Připojit."
                : $"Obnova ze zálohy {MediaText.When(waiting.SnapshotUtc)} není uzavřená. " + (waiting.Stage == MediaRestoreStage.Publishing ? "Soubory už jsou na místě, možná ale ne všechny." : "Cílové složky zatím obsahují jen pracovní data.") + " Dokončení naváže na to, co je zapsané a ověřené. Úklid smaže jen nedokončená data obnovy.", error: !restored);
            (PendingOn.Text, PendingOn.AccessibleName) = restored ? ("Připojit…", "Připojit obnovená média") : ("Dokončit", "Dokončit obnovu galerie");
            (PendingOff.Text, PendingOff.AccessibleName) = restored ? ("Nepřipojovat…", "Nepřipojovat obnovená média") : ("Uklidit…", "Uklidit nedokončenou obnovu");
        }
        if (_repositoryFolder == null)
        {
            Say(_repositoryState, "Není vybrané. Vyberte prázdnou složku nebo stávající úložiště na místním či síťovém disku.");
            Refresh(null);
            Fit();
            ReadingMedia = false;
            return;
        }
        foreach (var label in (Label[])[_repositoryState, _complete, _incomplete, _checked, _paired]) Say(label, "Zjišťuji stav…");
        Refresh(null);
        Fit();
        ReadingMedia = true;
        try
        {
            var status = await Task.Run(() => MediaStatus.Read(store, asking.Token));
            if (IsDisposed || turn != _mediaTurn) return;
            Media = status;
            var (text, bad) = MediaText.State(status);
            Say(_repositoryState, text, bad);
            bool known = status.Look.State == RepositoryState.Ready && status.Problem == null, damaged = status.Check is { Healthy: false };
            Say(_complete, !known ? "Teď nejde zjistit." : status.LastComplete is { } c ? $"{MediaText.When(c.CreatedUtc)} · {MediaText.Contents(c)}" + (c.IsIndependent ? "" : " · starší R4 v1") + (damaged ? "\nÚložiště má poškozená data, na tuto zálohu teď nespoléhejte." : "") : "Nikdy", known && damaged && status.LastComplete != null);
            Say(_paired, !known ? "Teď nejde zjistit." : bridge == null ? "Katalogy spravuje RadimNexus (Backup V2)." : "Zjišťuji stav katalogové zálohy…");
            Say(_incomplete, !known ? "Teď nejde zjistit." : status.LastIncomplete is { } i ? $"{MediaText.When(i.CreatedUtc)} · {MediaText.Contents(i)} · {CatalogText.Count(i.Exceptions.Count, "výjimka", "výjimky", "výjimek")}: {string.Join(", ", i.Exceptions.Select(e => e.Reason).Distinct().Take(2).Select(MediaText.Reason))}" : "Žádná");
            Say(_checked, !known ? "Teď nejde zjistit." : status.Check is not { } check ? "Ještě neproběhlo. Rychlá kontrola při záloze obsah uložených objektů neověřuje."
                : $"{MediaText.When(check.AtUtc)} · " + (check.Healthy ? "v pořádku" + (status.Snapshots.Any(s => s.Snapshot?.CreatedUtc.UtcDateTime > check.AtUtc) ? ", novější zálohy v tom nejsou" : "") : check.Damaged.Count > 0 ? $"poškozených objektů {check.Damaged.Count}" : "některá záloha je nepoužitelná"), damaged);
            Refresh(status);
            Fit();
            if (known && bridge != null)
            {
                var diag = await Task.Run(() => MediaText.CatalogAgeDiagnostic(store, status.LastComplete, bridge, asking.Token));
                if (IsDisposed || turn != _mediaTurn) return;
                Say(_paired, diag.Text, error: diag.Warn);
                Fit();
            }
        }
        catch (OperationCanceledException) { return; }
        ReadingMedia = false;
    }

    private void Refresh(MediaStatus? status)
    {
        bool ready = !_busy && status is { Look.State: RepositoryState.Ready, Problem: null };
        ChooseRepository.Enabled = PendingOn.Enabled = PendingOff.Enabled = !_busy;
        BackUp.Enabled = ready;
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
