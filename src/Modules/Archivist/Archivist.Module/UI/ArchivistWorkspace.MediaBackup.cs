using System.ComponentModel;
using RadimHub.Archivist;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// AR-07B: the backup, the check and the restore of the media, started from the settings. They may run for hours, so they have
/// a queue of their own: the catalogues can be read and edited meanwhile, only the closing and a restore of the application
/// have to wait. Every result is read from the disk again, see <see cref="SettingsView.ShowMedia"/>.
/// </summary>
internal sealed partial class ArchivistWorkspace
{
    /// <summary>Makes a fresh archive of Backup V2 in a folder, see <see cref="ArchivistModule.ArchiveCatalogs"/>.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<string, CancellationToken, Task<string>>? ArchiveCatalogs { get; set; }
    /// <summary>HER-13-02: automatic Shell Backup V2 bridge (find, create, pin against retention).</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal ICatalogBackupBridge? CatalogBackups { get; set; }
    /// <summary>Test seam instead of the system dialog.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<IWin32Window, string?>? PickArchive { get; set; }

    internal bool MediaBusy => _mediaWork.Busy;
    internal string? MediaSaid { get; private set; }
    private bool MediaBlocked => Blocked || _mediaWork.Busy;

    private void BuildMediaBackup(SettingsView page)
    {
        page.ChooseRepository.Click += (_, _) => _ = ChooseRepositoryAsync();
        page.BackUp.Click += (_, _) => _ = BackUpMediaAsync();
        page.Verify.Click += (_, _) => _ = VerifyMediaAsync();
        page.RestoreMedia.Click += (_, _) => _ = RestoreMediaAsync();
        page.StopMedia.Click += (_, _) => _mediaWork.Cancel();
        page.PendingOn.Click += (_, _) => _ = ContinueRestoreAsync();
        page.PendingOff.Click += (_, _) => _ = GiveUpRestoreAsync();
    }

    private void ShowMediaSettings() { if (!IsDisposed && _place == Place.Settings) SettingsPage.ShowMedia(_store, CatalogBackups); }

    /// <summary>A restore that waits must not be forgotten after the restart that follows a restore of the catalogues.</summary>
    private void RemindRestore()
    {
        if (NoticeText != null || MediaRestore.Pending(_store) is not { } waiting) return;
        ShowNotice(waiting.Stage == MediaRestoreStage.Restored ? "Obnovené obrázky čekají na připojení ke katalogům. Pokračujte v Nastavení." : "Obnova obrázků neskončila. Dokončete ji nebo ukliďte v Nastavení.", error: false);
    }

    /// <param name="cancelled">What to say after a cancellation. It is asked then, so it can look at what was left.</param>
    /// <param name="warn">The work is done, but the result needs the user, so it looks like a problem.</param>
    private async Task<bool> RunMedia<T>(string task, string text, Func<CancellationToken, IProgress<MediaProgress>, T> work, Func<T, string?> done, Func<string> cancelled, Func<T, bool>? warn = null)
    {
        if (_mediaWork.Busy || _frozen || IsDisposed) return false;
        bool ended = false, failed = false, stopped = false, warned = false;
        MediaSaid = null;
        try
        {
            var screen = new Progress<MediaProgress>(p => { if (!ended && !IsDisposed) SettingsPage.ShowRunning(MediaText.Progress(p), busy: true); });
            var running = _mediaWork.Run(task, (token, shell) => work(token, new MediaRelay(shell, screen)));
            SettingsPage.ShowRunning(text + "…", busy: true);
            T result = await running;
            ended = true;
            if (IsDisposed) return true;
            (MediaSaid, warned) = (done(result), warn?.Invoke(result) == true);
        }
        catch (OperationCanceledException) { (MediaSaid, failed, stopped) = (cancelled(), true, true); }
        catch (Exception error) { (MediaSaid, failed) = (ModuleWork.Describe(error), true); }
        ended = true;
        if (IsDisposed) return !failed;
        bool problem = warned || failed && !stopped;
        SettingsPage.ShowRunning(MediaSaid, busy: false, error: problem);
        ShowMediaSettings();
        // On another page the user would not see the line of the settings.
        if (MediaSaid != null && _place != Place.Settings) ShowNotice(MediaSaid, error: problem);
        return !failed;
    }

    internal async Task ChooseRepositoryAsync()
    {
        string? folder = null;
        if (!MediaBlocked)
        {
            _dialog = true;
            try { folder = (PickFolder ?? AskRepository)(this); } finally { _dialog = false; }
        }
        RepositoryLook? look = null;
        string? problem = null;
        if (folder == null || !await RunMedia("Kontrola úložiště galerie", "Kontroluji vybranou složku", (_, _) => (MediaRepository.Look(folder), MediaStatus.RepositoryProblem(_store, folder)), found => { (look, problem) = found; return null; }, () => "Přerušeno, nastavení se nezměnilo.")) { ShowMediaSettings(); return; }
        if (problem == null && look!.State is not (RepositoryState.Empty or RepositoryState.Ready)) problem = MediaText.Refusal(look.State);
        if (problem != null) { SettingsPage.ShowRunning(MediaSaid = problem, busy: false, error: true); ShowMediaSettings(); return; }
        string where = look!.Folder!;
        bool ready = look.State == RepositoryState.Ready;
        if (_frozen || !Confirm("Úložiště záloh galerie", ready ? "Připojit existující úložiště" : "Založit úložiště v prázdné složce", ready
                ? [where, $"Úložiště založené {MediaText.When(look.CreatedUtc!.Value)} se jen připojí. Jeho zálohy zůstanou, i když vznikly na jiném počítači."]
                : [where, "Heritage v ní založí vlastní strukturu pro originální obrázky (galerii). Katalog se sem nezálohuje."], MediaText.NotEncrypted, ready ? "Připojit" : "Založit", destructive: false)) { ShowMediaSettings(); return; }
        await RunMedia("Úložiště galerie", ready ? "Připojuji úložiště" : "Zakládám úložiště", (_, _) =>
        {
            if (!ready) MediaRepository.Create(where).Dispose();
            return _store.SetMediaBackupFolder(where) ? true : throw new MigrationException("settingsFailed", "Nastavení se nepodařilo uložit. Platí dosavadní volba.");
        }, _ => ready ? "Úložiště galerie je připojené." : "Úložiště galerie je založené. Zálohu spustíte tlačítkem Zálohovat galerii.", () => "Přerušeno, nastavení se nezměnilo.");
    }

    internal async Task BackUpMediaAsync()
    {
        if (MediaBlocked || _store.MediaBackupFolder is not { } repository || !await LeaveDraft() || MediaBlocked) return;
        if (_remember.Enabled) SaveLook();
        MediaPlan plan;
        bool incomplete;
        using (var dialog = new MediaBackupDialog(_look, _store, _mediaWork, repository, CatalogBackups))
        {
            if (Ask(dialog) != DialogResult.OK || dialog.Plan is not { } shown) { ShowMediaSettings(); return; }
            (plan, incomplete) = (shown, dialog.AcceptIncomplete);
        }
        // HER-142-01: strictly independent gallery backup – never invokes Shell Backup V2 or creates any .rhbackup archive.
        await RunMedia("Záloha galerie", "Zálohuji originály galerie", (token, progress) =>
            MediaBackup.Run(_store, plan, plan.Id, incomplete, progress, token),
            MediaText.Done,
            () => "Záloha galerie byla přerušena a nevznikla. Předchozí zálohy zůstaly beze změny.");
    }

    internal async Task VerifyMediaAsync()
    {
        if (MediaBlocked || _store.MediaBackupFolder is not { } repository) return;
        if (!Confirm("Ověřit úložiště", "Přečíst a ověřit celý obsah úložiště?", ["Heritage přečte všechny záznamy záloh a každý uložený objekt jednou a porovná ho s jeho SHA-256. U velkého úložiště nebo v síti to může trvat dlouho.",
            "Zálohovat do úložiště mezitím nepůjde, s katalogy pracovat můžete."], "Ověření nic neopravuje ani nemaže.", "Ověřit", destructive: false)) return;
        RepositoryCheck? check = null;
        await RunMedia("Ověření úložiště médií", "Ověřuji úložiště", (token, progress) => MediaBackup.Verify(_store, repository, progress, token), done =>
        {
            check = done;
            return done.Healthy ? $"Úložiště je v pořádku: ověřený obsah {MediaText.Size(done.Bytes)}." : "Úložiště má poškozená data. Podrobnosti ukáže nové ověření.";
        }, () => "Ověření bylo přerušeno, stav úložiště zůstal neznámý.");
        if (check is { } found && !found.Healthy) SettingsPage.ShowRunning(MediaSaid, busy: false, error: true);
        if (check != null) Report("Výsledek ověření", MediaText.Check(check));
    }

    /// <summary>A longer result. It never interrupts what the user does meanwhile; the line in the settings says the main thing.</summary>
    private void Report(string title, ReportText text)
    {
        if (IsDisposed || Blocked || _place != Place.Settings) return;
        using var dialog = new MediaReportDialog(_look, title, text);
        Ask(dialog);
    }

    internal async Task RestoreMediaAsync()
    {
        if (MediaBlocked || SettingsPage.Media is not { Look.State: RepositoryState.Ready } status || !await LeaveDraft() || MediaBlocked) return;
        MediaRestorePlan plan;
        bool accept;
        using (var dialog = new MediaRestoreDialog(_look, _store, _mediaWork, status, PickFolder ?? AskTarget, PickArchive ?? AskArchive, CatalogBackups))
        {
            if (Ask(dialog) != DialogResult.OK || dialog.Plan is not { } shown) { ShowMediaSettings(); return; }
            (plan, accept) = (shown, dialog.AcceptUnknownSpace);
        }
        await Restoring((token, progress) => MediaRestore.Run(_store, plan, plan.Id, accept, progress, token), plan.ArchivePath);
    }

    private async Task Restoring(Func<CancellationToken, IProgress<MediaProgress>, MediaRestoreResult> work, string? archive)
    {
        MediaRestoreResult? result = null;
        await RunMedia("Obnova médií", "Obnovuji média", work, done =>
        {
            result = done;
            return $"Obrázky jsou obnovené: {MediaText.Files(done.Files)}, {MediaText.Size(done.Bytes)}." + (!done.StateSaved ? " " + MediaText.RestoreNotNoted : done.Coordinated ? " Teď obnovte katalogy v Nastavení RadimNexusu a po restartu potvrďte Připojit." : "")
                + (done.InexactTimes > 0 ? $" Přesný původní čas nemá: {MediaText.Files(done.InexactTimes)}." : "") + (done.Foreign.Count > 0 ? $" Cizích souborů v cíli: {done.Foreign.Count}." : "");
        }, () => MediaText.RestoreStopped(MediaRestore.Pending(_store)), done => !done.StateSaved);
        if (result != null)
        {
            if (!result.Coordinated && result.StateSaved && result.Targets.Count > 0 && !IsDisposed && !Blocked && _place == Place.Settings)
            {
                using var doneDialog = new MediaReportDialog(_look, "Obnova galerie", MediaText.Done(result, archive), "Ověřit a připojit…", allowed: true);
                if (Ask(doneDialog) == DialogResult.OK)
                    await ConnectStandaloneRestoreAsync(result);
            }
            else
            {
                Report("Obnova galerie", MediaText.Done(result, archive));
            }
        }
    }

    /// <summary>HER-142-01 (req #6): verifies restored files against current catalogue links and connects only when every link matches.</summary>
    internal async Task ConnectStandaloneRestoreAsync(MediaRestoreResult result)
    {
        if (MediaBlocked || IsDisposed) return;
        var targets = result.Targets.ToDictionary(t => t.Root, t => t.Folder, StringComparer.Ordinal);
        MediaConnection? connection = null;
        if (!await RunMedia("Kontrola obnovených médií", "Kontroluji shodu obnovených souborů s katalogy",
                (token, progress) => MediaConnection.CheckStandalone(_store, result.Snapshot, targets, progress, token),
                found => { connection = found; return null; },
                () => "Kontrola byla přerušena, nic se nepřipojilo.") || IsDisposed || Blocked || connection == null) return;
        using (var dialog = new MediaReportDialog(_look, "Připojit obnovená média", MediaText.Connection(connection, standalone: true), "Připojit", connection.Problems.Count == 0))
            if (Ask(dialog) != DialogResult.OK) return;
        if (!await RunMedia("Připojení obnovených médií", "Připojuji složky", (token, _) => { MediaConnection.ConnectStandalone(_store, connection, token); return true; },
                _ => "Katalogy teď používají obnovené složky médií.", () => "Přerušeno, nic se nepřipojilo.") || IsDisposed) return;
        _thumbs?.ClearMemory();
        _gallery.Invalidate();
        if (_place == Place.Settings) ShowSettings();
    }

    /// <summary>Goes on with a restore that did not end, or connects the folders of a coordinated one.</summary>
    internal async Task ContinueRestoreAsync()
    {
        if (MediaBlocked || MediaRestore.Pending(_store) is not { } waiting) return;
        if (waiting.Stage != MediaRestoreStage.Restored) { await Restoring((token, progress) => MediaRestore.Finish(_store, progress, token), waiting.ArchivePath); return; }
        MediaConnection? connection = null;
        if (!await RunMedia("Kontrola obnovených médií", "Kontroluji obnovené soubory", (token, progress) => MediaConnection.Check(_store, progress, token), found => { connection = found; return null; }, () => "Kontrola byla přerušena, nic se nepřipojilo.") || IsDisposed || Blocked) return;
        using (var dialog = new MediaReportDialog(_look, "Připojit obnovená média", MediaText.Connection(connection!), "Připojit", connection!.Problems.Count == 0))
            if (Ask(dialog) != DialogResult.OK) return;
        if (!await RunMedia("Připojení obnovených médií", "Připojuji složky", (token, _) => { MediaConnection.Connect(_store, connection, token); return true; }, _ => "Katalogy teď používají obnovené složky médií.", () => "Přerušeno, nic se nepřipojilo.") || IsDisposed) return;
        _thumbs?.ClearMemory();
        _gallery.Invalidate();
        if (_place == Place.Settings) ShowSettings();
    }

    internal async Task GiveUpRestoreAsync()
    {
        if (MediaBlocked || MediaRestore.Pending(_store) is not { } waiting) return;
        bool restored = waiting.Stage == MediaRestoreStage.Restored;
        if (restored
            ? !Confirm("Nepřipojovat média", "Nechat obnovené obrázky nepřipojené?", ["Obnovené složky zůstanou na disku a žádný katalog je používat nebude. Složku médií můžete kdykoli nastavit u katalogu ručně."], "Nic se nemaže.", "Nepřipojovat", destructive: false)
            : !Confirm("Uklidit obnovu", "Uklidit nedokončenou obnovu médií?", [waiting.Stage == MediaRestoreStage.Publishing
                ? "Soubory, které už jsou na místě, zůstanou. Když některé chybí, přidá se do jejich složky poznámka, že obnova není úplná. Zbytek rozpracovaných dat se smaže."
                : "Smažou se jen rozpracovaná data této obnovy v cílových složkách."], "Zálohy, původní obrázky ani cizí soubory se nezmění.", "Uklidit", destructive: true)) return;
        await RunMedia("Úklid obnovy médií", "Uklízím", (token, progress) =>
        {
            if (restored) { MediaConnection.Dismiss(_store); return new RestoreCleanup([], [], false, true); }
            return MediaRestore.CleanUp(_store, progress, token);
        }, done => restored ? "Obnovené obrázky zůstaly nepřipojené." : MediaText.Done(done), () => "Úklid byl přerušen, můžete ho zopakovat.", done => !done.StateSaved);
    }

    private static string? AskRepository(IWin32Window owner) => AskFolder(owner, "Složka pro zálohy médií: prázdná, nebo s existujícím úložištěm", create: true);
    private static string? AskArchiveFolder(IWin32Window owner) => AskFolder(owner, "Kam uložit katalogovou zálohu? Vznikne tam podsložka „RadimNexus zálohy“.", create: true);
    private static string? AskTarget(IWin32Window owner) => AskFolder(owner, "Nová prázdná složka pro obnovené obrázky", create: true);
    private static string? AskFolder(IWin32Window owner, string title, bool create)
    {
        using var dialog = new FolderBrowserDialog { Description = title, UseDescriptionForTitle = true, ShowNewFolderButton = create, AddToRecent = false };
        return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.SelectedPath : null;
    }

    private static string? AskArchive(IWin32Window owner)
    {
        using var dialog = new OpenFileDialog { Title = "Katalogová záloha RadimNexusu", Filter = "Záloha RadimNexusu (*.rhbackup)|*.rhbackup", CheckFileExists = true, RestoreDirectory = true, AddToRecent = false };
        return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.FileName : null;
    }
}
