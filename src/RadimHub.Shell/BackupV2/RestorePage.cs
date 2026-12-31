using System.Text;
using RadimHub.Backup;
using RadimHub.Backup.V2;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Controls;
using RadimHub.Mastermind;
using RadimHub.Archivist;
using RadimHub.Modules.Archivist;
using RadimHub.Modules.Cookbook;
using RadimHub.Modules.Memoir.Data;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Restore;
using RadimHub.Shell.UI;

namespace RadimHub.Shell.BackupV2;

internal sealed partial class RestorePage : V2Page
{
    private readonly FluentComboBox _files, _mode, _conflicts, _solutions;
    private readonly FluentTextBox _value;
    private readonly FluentCheckBox[] _components;
    private readonly FluentCheckBox _locked;
    private readonly FluentComboBox? _from;
    private readonly Label? _folderText;
    private readonly HubButton? _folderButton;
    private readonly HubButton _preview, _omit, _resolve;
    private readonly Label _metadata, _details, _message;
    // SET-R06: the host panels of the conflict choices; hiding them leaves no empty space.
    private readonly Control _conflictsRow, _solutionsRow;
    private readonly Dictionary<string, (long Length, DateTime Written, string Copy)> _copies = new(StringComparer.OrdinalIgnoreCase);
    private string? _folder;
    private Task _scan = Task.CompletedTask;
    private int _scanGeneration;
    private bool _filling;
    private readonly Dictionary<ConflictKey, RestoreResolution> _choices = [];
    private readonly System.Windows.Forms.Timer _expiry = new() { Interval = 1000 };
    private readonly List<FileSystemWatcher> _watchers = [];
    private FileStream? _layoutLock;
    private VerifiedBackup? _archive;
    private V2RestorePreview? _plan;
    internal Task Released => _release;
    private Task _release = Task.CompletedTask;
    private int _generation;
    private bool _canOmit;
    private string? FileName => _files.SelectedItem is ArchiveEntry item ? item.File : null;
    /// <summary>The running scan of the chosen folder (production); completed in the synthetic host.</summary>
    internal Task Scanning => _scan;
    private string[] Selection => _components.Where(c => c.Enabled && c.Checked).Select(c => (string)c.Tag!).ToArray();
    private RestoreMode Mode => _mode.SelectedIndex == 0 ? RestoreMode.Merge : RestoreMode.Replace;
    private sealed record Solution(RestoreChoice Choice, string Text)
    {
        public override string ToString() => Text;
    }
    private sealed record Conflict(RestoreConflict Data, string Component)
    {
        public override string ToString() => Caption(Component) + "  ·  " + Data.Description;
    }

    // SET-09: choose where to look, pick an archive (newest first) and it is loaded and fully verified at once. The checks
    // stay the same; only the separate Načíst and Ověřit steps are gone. Nothing is written on selection or preview.
    // SET-R06: three numbered steps on one page; Sloučit and Nahradit are two plain choices (Sloučit by default).
    internal RestorePage(V2Session lab) : base(lab, "Obnova")
    {
        Section("Vybrat zálohu", HubIcon.Folder, "restoreStep1", step: 1);
        if (lab.Live)
        {
            _from = Menu("restoreFrom", "Hledat zálohy", "Datová složka RadimNexusu", "Vlastní složka");
            _folderText = Hint("", "restoreFolderPath");
            _folderButton = Action("restoreFolder", "Vybrat složku…", ChooseFolder);
            var single = Action("importBrowse", "Otevřít jiný soubor…", () =>
            {
                using var dialog = new OpenFileDialog { Filter = "Záloha V2 (*.rhbackup)|*.rhbackup", DefaultExt = "rhbackup" };
                if (dialog.ShowDialog(this) == DialogResult.OK) _ = Open(dialog.FileName);
            });
            Actions(_folderButton, single);
            _folder = lab.RememberedFolder("restore");
            if (_folder is not null) _from.SelectedIndex = 1;
            _from.SelectedIndexChanged += (_, _) =>
            {
                if (_from.SelectedIndex == 1 && _folder is null) ChooseFolder();
                else Reload();
            };
        }
        _files = Menu("archives", lab.Live ? "Záloha" : "Zdroj v testovací složce archives");
        if (lab.Live)
        {
            Tip(_files, "Po výběru se záloha načte a ověří. Soubor mimo datovou složku se nejprve zkopíruje jako ověřená kopie; " +
                "obnova čte jen ji.");
            Hint("Záloha se po výběru sama ověří. Ověření integrity nepotvrzuje původ dat.");
        }
        else Hint("Pouze archivy této relace. Ověření integrity nepotvrzuje původ dat.");
        _metadata = Note("", "metadata");
        Section("Co a jak obnovit", HubIcon.Restore, "restoreStep2", step: 2);
        _components = lab.Engine.Registry.DefaultSelection.Select(id =>
        {
            var item = Option("restore" + id, Caption(id));
            item.Tag = id;
            item.Enabled = false;
            item.CheckedChanged += (_, _) => InvalidateSelection();
            return item;
        }).ToArray();
        LinkMemoir(_components);
        if (lab.Live)
        {
            // The combo stays the one source of the mode (hidden); the two choices only set it.
            _mode = Choice("mode", "Způsob obnovy");
            _mode.Items.AddRange(["Sloučit s místními daty", "Nahradit místní data"]);
            _mode.SelectedIndex = 0;
            var merge = new FluentRadioButton { Name = "modeMerge", Text = "Sloučit s místními daty (doporučeno)  ·  místní položky zůstanou, " +
                "konflikty vyřešíte v náhledu", AutoSize = true, Checked = true, AccessibleName = "Sloučit s místními daty" };
            var replace = new FluentRadioButton { Name = "modeReplace", Text = "Nahradit místní data  ·  položky, které v záloze " +
                "nejsou, se odstraní", AutoSize = true, AccessibleName = "Nahradit místní data" };
            var modes = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.TopDown,
                WrapContents = false, Margin = new(0, 6, 0, 2), Name = "restoreModes" };
            var hidden = new Panel { Size = _mode.Size, Visible = false, Margin = Padding.Empty };
            hidden.Controls.Add(_mode);
            modes.Controls.AddRange([merge, replace, hidden]);
            Add(modes);
            var replaceWarning = Info("", "replaceWarning", warning: true);
            void Pick(object? sender, EventArgs e)
            {
                if (sender is RadioButton { Checked: true } radio) _mode.SelectedIndex = radio == merge ? 0 : 1;
            }
            merge.CheckedChanged += Pick;
            replace.CheckedChanged += Pick;
            _mode.SelectedIndexChanged += (_, _) =>
            {
                merge.Checked = _mode.SelectedIndex == 0;
                replace.Checked = _mode.SelectedIndex == 1;
                replaceWarning.Text = _mode.SelectedIndex == 1 ? "Nahrazení může odstranit místní položky, které v záloze nejsou. " +
                    "Před obnovou se vytvoří body návratu." : "";
            };
            Hint("Otevřené editory dotčených modulů se během obnovy zmrazí; po dokončení se RadimNexus restartuje.");
        }
        else
        {
            _mode = Menu("mode", "Způsob obnovy", "Sloučit s místními daty", "Nahradit místní data");
            Hint("Sloučení zachová místní položky a nabídne řešení konfliktů. Nahrazení může odstranit položky chybějící v archivu. " +
                "Cílový testovací profil nemá otevřené editory.");
        }
        // Fixture control of the synthetic test host only: a real lock or unreadable layout takes the same CAL-R09 path.
        _locked = Option("locked", "Simulovat zámek cílového rozložení Calendaru");
        _locked.Visible = lab is V2Context { Grant.Fixtures: true };
        Section("Náhled a potvrzení", HubIcon.Shield, "restoreStep3", step: 3);
        _preview = Action("preview", "Připravit náhled", async () => await Preview(false));
        _preview.Primary = true;
        _omit = Action("omit", "Připravit nový plán bez nastavení rozložení", async () => await Preview(true));
        Actions(_preview, _omit);
        _message = Note("", "restoreStatus");
        _details = Note("", "plan");
        _conflicts = Choice("conflicts", "Nevyřešený konflikt");
        _conflictsRow = Add(_conflicts);
        _solutions = Choice("solution", "Řešení konfliktu");
        _solutionsRow = Add(_solutions);
        _value = new FluentTextBox { Name = "decision", AccessibleName = "Nový název nebo identifikátor odkazu" };
        Add(_value);
        _resolve = Button("resolve", "Použít řešení a přepočítat plán", async () => await Resolve());
        _files.SelectedIndexChanged += (_, _) => { if (!_filling) ClearArchive(); };
        // A choice by the user loads and verifies at once; a programmatic selection waits for Verify (tests, reload).
        _files.SelectionChangeCommitted += (_, _) => { if (lab.Live) _ = Choose(); };
        _mode.SelectedIndexChanged += (_, _) => InvalidateSelection();
        _locked.CheckedChanged += (_, _) => LockChanged();
        _conflicts.SelectedIndexChanged += (_, _) => Solutions();
        _solutions.SelectedIndexChanged += (_, _) =>
            _value.Visible = (_solutions.SelectedItem as Solution)?.Choice is RestoreChoice.RenameIncoming or RestoreChoice.RetargetReference ||
                (_solutions.SelectedItem as Solution)?.Choice == RestoreChoice.RemapItemPath && Context.RemapTarget == null;
        _expiry.Tick += (_, _) =>
        {
            if (_plan == null || Context.Work.Busy) return;
            try { _plan.RequireConfirmation(_plan.ConfirmationHash); }
            catch (Exception) { Drop("Platnost náhledu skončila. Připravte nový."); }
        };
        InitApply();
        EndSection();
        Reload();
        // Production: the Settings tab shows the current archives each time it opens, unless work is in progress there.
        if (lab.Live)
            VisibleChanged += (_, _) => { if (Visible && !Context.Work.Busy && _plan == null && _archive == null) Reload(); };
    }

    partial void InitApply();
    partial void EnableApply(bool enabled);

    /// <summary>
    /// Lists the archives: production scans the chosen folder off the UI thread (manifest only, newest first, invalid ones
    /// marked); the synthetic host lists its session archives at once. A later reload makes an earlier scan stale.
    /// </summary>
    internal void Reload()
    {
        int scan = ++_scanGeneration;
        if (Context is not V2Live live)
        {
            Fill(Context.Published.Select(ArchiveList.Read)
                .OrderByDescending(e => e.Valid).ThenByDescending(e => e.Created ?? DateTimeOffset.MinValue)
                .ThenByDescending(e => e.File, StringComparer.OrdinalIgnoreCase).ToArray());
            return;
        }
        bool custom = _from?.SelectedIndex == 1 && _folder is not null;
        string[] folders = custom ? [_folder!, Path.Combine(_folder!, V2Live.FolderName)] : [live.Archives];
        if (_folderText is not null) _folderText.Text = "Složka  •  " + (custom ? _folder : live.Archives);
        if (_folderButton is not null) _folderButton.Visible = _from?.SelectedIndex == 1;
        Fill([]);
        _metadata.Text = "Hledám zálohy…";
        _scan = ScanAsync();

        async Task ScanAsync()
        {
            ArchiveEntry[] found;
            try { found = await Task.Run(() => ArchiveList.Scan(folders, default)); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException) { found = []; }
            if (IsDisposed || scan != _scanGeneration) return;
            Fill(found);
        }
    }

    private void Fill(ArchiveEntry[] entries)
    {
        _filling = true;
        try
        {
            _files.Items.Clear();
            _files.Items.AddRange(entries);
            // Production waits for the user's choice (newest first), so nothing is copied or verified unasked.
            if (_files.Items.Count != 0) _files.SelectedIndex = Context.Live ? -1 : 0;
        }
        finally { _filling = false; }
        ClearArchive();
    }

    private void ChooseFolder()
    {
        using var dialog = new FolderBrowserDialog { Description = "Složka se zálohami RadimNexusu", UseDescriptionForTitle = true,
            InitialDirectory = _folder ?? "" };
        if (dialog.ShowDialog(this) == DialogResult.OK) ChooseFolder(dialog.SelectedPath);
        else if (_folder is null && _from is not null) _from.SelectedIndex = 0;
    }

    /// <summary>Looks for archives in a custom folder (also the test entry) and remembers it.</summary>
    internal void ChooseFolder(string folder)
    {
        _folder = folder;
        Context.RememberFolder("restore", folder);
        if (_from is not null && _from.SelectedIndex != 1) _from.SelectedIndex = 1;
        else Reload();
    }

    private void ClearArchive()
    {
        _archive = null;
        _locked.Checked = false;
        foreach (var box in _components) { box.Checked = false; box.Enabled = false; }
        _metadata.Text = _files.SelectedItem is ArchiveEntry { Valid: false } ? "Soubor není platná záloha V2 nebo je poškozený. " + V1Unsupported
            : FileName != null ? (Context.Live ? "Záloha se ověří po výběru ze seznamu." : "Soubor dosud není ověřený.")
            : Context.Live && _files.Items.Count > 0 ? "Vyberte zálohu ze seznamu (nejnovější nahoře). Po výběru se načte a ověří."
            : Context.Live ? "Ve vybrané složce není žádná záloha. Vytvořte ruční zálohu, vyberte jinou složku nebo otevřete soubor."
            : "Nejprve vytvořte ruční zálohu.";
        InvalidateSelection();
    }

    private void InvalidateSelection()
    {
        _choices.Clear();
        _canOmit = false;
        Drop(_archive == null ? "" : ReplaceOnly is { } replaceOnly
            ? $"Pro obnovu {replaceOnly} zvolte Nahradit místní data."
            : "Výběr vyžaduje nový náhled.");
    }

    /// <summary>The selected components that replace their data as a whole, while merging is chosen; null when nothing is in the way.</summary>
    private string? ReplaceOnly => Mode != RestoreMode.Merge ? null
        : new[] { (MastermindModule.Id, "Mastermindu"), (ArchivistModule.Id, "Heritage"), (CookbookModule.Id, "Cookbooku"),
            (MemoirMediaTransfer.ComponentId, "obrázků a souborů Memoiru") }
            .Where(module => Selection.Contains(module.Item1)).Select(module => module.Item2).ToArray() switch
        {
            [] => null,
            [var one] => one,
            [.. var first, var last] => string.Join(", ", first) + " a " + last
        };

    private void Drop(string reason)
    {
        ++_generation;
        _expiry.Stop();
        foreach (var watcher in _watchers) watcher.Dispose();
        _watchers.Clear();
        if (_plan is { } old)
        {
            _plan = null;
            _release = old.DisposeAsync().AsTask();
        }
        EnableApply(false);
        _message.Text = reason;
        _details.Text = "";
        _preview.Enabled = _archive != null && Selection.Length > 0 && ReplaceOnly == null;
        _omit.Visible = _canOmit && Selection.Contains(BackupComponentIds.Kalendar);
        _conflicts.Items.Clear();
        _solutions.Items.Clear();
        _conflicts.Visible = _solutions.Visible = _value.Visible = _resolve.Visible = false;
        _conflictsRow.Visible = _solutionsRow.Visible = false;
    }

    private void LockChanged()
    {
        InvalidateSelection();
        _layoutLock?.Dispose();
        _layoutLock = null;
        if (!_locked.Checked || Context is not V2Context { Grant.Fixtures: true } lab) return;
        try
        {
            lab.Check();
            _layoutLock = File.Open(lab.Layout, FileMode.Open, FileAccess.Read, FileShare.None);
        }
        catch (Exception) { _locked.Checked = false; _message.Text = "Simulaci nelze spustit."; }
    }

    /// <summary>
    /// Loads and verifies the selected archive. A file outside the private archives (production) is first published there as
    /// a verified copy, as before; a repeated choice of an unchanged file reuses its copy from this session.
    /// </summary>
    internal async Task Verify()
    {
        if (Context.Work.Busy || FileName is not string file) return;
        ClearArchive();
        int generation = _generation;
        try
        {
            await _release;
            if (generation != _generation) return;
            if (Context is V2Live live && !Inside(live.Archives, file))
            {
                _metadata.Text = "Načítám zálohu…";
                if (await CopyAsync(file) is not { } copy)
                    return;
                if (generation != _generation || IsDisposed) return;
                file = copy;
            }
            _metadata.Text = "Ověřuji zálohu…";
            var archive = await Context.Work.Run("Ověřuji obsah", ct => Context.Verify(file, ct));
            if (generation != _generation || IsDisposed) return;
            if (archive.FormatVersion != 2) { Reveal(_metadata, V1Unsupported); return; }
            _archive = archive;
            _verifiedFile = file;
            long size = new FileInfo(file).Length;
            _metadata.Text = $"Ověřený obsah V2  •  {(archive.IsIncomplete ? "neúplný" : "bez upozornění")}\n" +
                $"Vytvořeno  •  {archive.CreatedUtc.ToLocalTime():d. M. yyyy  HH:mm}  •  {(archive.Kind == BackupKind.Manual ? "ruční" : "automatická")} záloha" +
                (archive.Scope is { Length: > 0 } scope ? $"  •  rozsah {scope}" : "") + $"\nVelikost  •  {ShellStorageUsage.Format(size)}  •  formát V{archive.FormatVersion}\n" +
                Times(archive.CreatedUtc) + "\n" +
                Summary(archive) + string.Concat(archive.Components.Where(c => c.Status != BackupComponentStatus.Supported)
                    .Select(c => "\n" + Caption(c.Id) + " nelze obnovit v této verzi."));
            foreach (var item in _components)
                item.Checked = item.Enabled = archive.Components.Any(c => c.Id == (string)item.Tag! && c.Status == BackupComponentStatus.Supported);
            InvalidateSelection();
        }
        catch (Exception error) { if (!IsDisposed && generation == _generation) Reveal(_metadata, Error(error)); }
    }

    private string? _verifiedFile;
    private Task _verifying = Task.CompletedTask;

    // The user's choice: a quick change of mind waits for the running check, then verifies only the last choice.
    private async Task Choose()
    {
        string? file = FileName;
        try { await _verifying; } catch (Exception) { }
        if (IsDisposed || file is null || FileName != file || _archive != null) return;
        _verifying = Verify();
        await _verifying;
    }

    /// <summary>The archive in the private folder that the current plan reads (the copy of an external file).</summary>
    private string? SourceFile => _archive is null ? null : _verifiedFile;

    private static bool Inside(string folder, string file) => string.Equals(Path.GetDirectoryName(Path.GetFullPath(file)),
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)), StringComparison.OrdinalIgnoreCase);

    /// <summary>Production: one file chosen outside the list (also the test entry); it is listed, loaded and verified.</summary>
    internal async Task Open(string file)
    {
        if (Context.Work.Busy || Context.Work.Blocked || string.IsNullOrWhiteSpace(file)) return;
        var entry = await Task.Run(() => ArchiveList.Read(file.Trim()));
        if (IsDisposed) return;
        ++_scanGeneration;
        Fill([entry]);
        _filling = true;
        try { _files.SelectedIndex = 0; }
        finally { _filling = false; }
        await Verify();
    }

    // Publishes a verified private copy of an external file (the existing protective import); null after a refusal.
    private async Task<string?> CopyAsync(string source)
    {
        var info = new FileInfo(source);
        if (info.Exists && _copies.TryGetValue(source, out var known) && known.Length == info.Length &&
            known.Written == info.LastWriteTimeUtc && File.Exists(known.Copy))
            return known.Copy;
        var result = await Context.Work.Run("Načítám zálohu V2", ct => Context.ImportAsync(source, ct),
            r => new WorkResult(r.State switch
            {
                V2PublicationState.Verified => WorkState.Completed,
                V2PublicationState.Cancelled => WorkState.Canceled,
                _ => WorkState.Failed
            }, ImportText(r)));
        if (IsDisposed) return null;
        if (result is not { State: V2PublicationState.Verified, Receipt.FileName: { } name } || Context is not V2Live live)
        {
            Reveal(_metadata, ImportText(result));
            return null;
        }
        string copy = Path.Combine(live.Archives, name);
        if (info.Exists) _copies[source] = (info.Length, info.LastWriteTimeUtc, copy);
        return copy;
    }

    /// <summary>SPB-V2-CLEANUP: the global V1 archive (JSON) is no longer supported; the file itself stays untouched.</summary>
    internal const string V1Unsupported = "Starší zálohy formátu V1 (JSON) již nejsou podporovány a nelze je obnovit; soubor " +
        "zůstane beze změny. Vytvořte novou zálohu na záložce Ruční záloha.";

    internal static string ImportText(V2PublicationResult result) => result.State switch
    {
        V2PublicationState.Verified => $"Záloha načtena jako ověřená kopie {result.Receipt?.FileName}.",
        V2PublicationState.Cancelled => "Načítání bylo zrušeno. Kopie nevznikla.",
        V2PublicationState.Conflict => "Soubor se stejným názvem již ve složce záloh V2 existuje. Nebyl přepsán.",
        V2PublicationState.Failed or V2PublicationState.NotPerformed => "Soubor nelze načíst jako zálohu V2. Musí jít o archiv " +
            ".rhbackup na místním disku nebo na výměnném médiu NTFS, ne o síťové umístění ani médium FAT/exFAT. " + V1Unsupported,
        _ => "Výsledek načtení je nejistý. Ve složce záloh V2 mohly zůstat pracovní soubory. Nic se neobnovilo."
    };

    /// <summary>
    /// Manifest time, the time of this check and the evidence Sequence are separate facts and are never merged; a value
    /// that is not proven reads "nedoloženo". A manual archive has no Sequence. Only Sequence orders managed backups.
    /// </summary>
    internal static string Times(DateTimeOffset? manifestUtc, DateTimeOffset? checkedUtc = null, long? sequence = null) =>
        $"Čas manifestu  •  {Utc(manifestUtc)}\n" +
        $"Ověřeno touto kontrolou  •  {Utc(checkedUtc ?? DateTimeOffset.UtcNow)}\n" +
        $"Pořadí v evidenci  •  {(sequence is long n ? n.ToString(System.Globalization.CultureInfo.InvariantCulture) : "nedoloženo")}";

    internal static string Utc(DateTimeOffset? time) =>
        time is { } t ? t.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss 'UTC'", System.Globalization.CultureInfo.InvariantCulture) : "nedoloženo";

    internal static string Error(Exception e) => e switch
    {
        OperationCanceledException => "Operace byla zrušena.",
        BackupReadException { Issue: BackupReadIssue.UnknownFormat } => "Nerozpoznaný formát souboru.",
        ManagedBusyException => "Probíhá jiná práce se zálohami. Počkejte na její dokončení a akci opakujte.",
        BackupReadException { Issue: BackupReadIssue.Unsupported } => "Tato verze není podporována.",
        BackupReadException => "Archiv je neplatný nebo poškozený.",
        RestorePlanChangedException => "Zdroj nebo cíl se změnil. Znovu ověřte archiv.",
        RestoreEditorsRefusedException refused => refused.Message,
        PendingRenameException unfinished => unfinished.Message,
        _ => "Operaci nelze dokončit. Ověřte dostupnost dat, prostor a stav zotavení."
    };

    internal async Task Preview(bool omit)
    {
        if (Context.Work.Busy || !_preview.Enabled || SourceFile is not string file || (omit && !_canOmit)) return;
        var ids = Selection;
        var mode = Mode;
        var choices = _choices.Values.ToArray();
        Drop("Připravuji náhled…");
        int generation = _generation;
        try
        {
            await _release;
            if (generation != _generation) return;
            // Drafts the open editors can save are saved now, while writing is allowed, so the plan sees them (as V1).
            if (await Context.PrepareAsync(ids) is { } unsaved)
            {
                if (generation == _generation && !IsDisposed) Reveal(_message, "Náhled nelze připravit. " + unsaved);
                return;
            }
            if (generation != _generation) return;
            var plan = await Context.Work.Run("Připravuji náhled", ct => Context.Preview(file, ids, mode, omit, choices, ct));
            if (generation != _generation || IsDisposed) { await plan.DisposeAsync(); return; }
            _plan = plan;
            ShowPlan(plan);
            Watch(plan);
            _expiry.Start();
        }
        catch (Exception e)
        {
            if (generation != _generation || IsDisposed) return;
            _choices.Clear();
            _canOmit = !omit && ids.Contains(BackupComponentIds.Kalendar) && CalendarTransfer.IsLayoutUnavailable(e);
            Drop(_canOmit ? "Cílové rozložení nelze přečíst. Původní plán byl odmítnut. Můžete ponechat rozložení beze změny. Výsledek bude neúplný." : Error(e));
            Reveal(_message, _message.Text);
        }
    }

    private void Watch(V2RestorePreview plan)
    {
        foreach (var dir in Context.Watched)
        {
            var watcher = new FileSystemWatcher(dir) { IncludeSubdirectories = true, SynchronizingObject = this,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Security };
            _watchers.Add(watcher);
            void Changed(object sender, FileSystemEventArgs args)
            {
                if (IsDisposed || _plan != plan || Context.Work.Busy) return;
                _choices.Clear();
                Drop("Vstupy se změnily. Připravte nový náhled.");
            }
            watcher.Changed += Changed;
            watcher.Deleted += Changed;
            watcher.Created += Changed;
            watcher.Renamed += Changed;
            watcher.Error += (_, _) => { if (!IsDisposed && _plan == plan && !Context.Work.Busy) Drop("Znovu ověřte vstupy."); };
            watcher.EnableRaisingEvents = true;
        }
    }

    private void ShowPlan(V2RestorePreview plan)
    {
        var summary = new StringBuilder();
        summary.AppendLine($"{Path.GetFileName(plan.SourcePath)}  •  {(Mode == RestoreMode.Merge ? "Sloučení" : "Nahrazení")}  •  {(plan.Incomplete ? "neúplný plán" : "bez upozornění")}");
        foreach (var warning in plan.Warnings) summary.AppendLine(Warn(new(warning.ComponentId, warning.Code, warning.TargetId)));
        if (plan.Omitted.Count > 0) summary.AppendLine("Na vaši volbu se nedostupné rozložení nezmění. Obnovují se pouze data Calendaru bez rozložení a ostatní vybrané komponenty.");
        var memory = plan.LegacyProjection.Preview;
        var sections = memory.Select(p => (p.ComponentId, p.Changes, p.Conflicts))
            .Concat(plan.Disk.Select(p => (p.Target.ComponentId, p.Changes, p.Conflicts)));
        foreach (var group in sections.GroupBy(p => p.ComponentId))
        {
            var changes = group.SelectMany(p => p.Changes).ToArray();
            int Count(RestoreChangeKind kind) => changes.Count(c => c.Kind == kind);
            summary.AppendLine(Caption(group.Key) + (changes.Length == 0 ? "  •  žádné vykázané změny" :
                $"  •  přidat {Count(RestoreChangeKind.Added)}, změnit {Count(RestoreChangeKind.Changed)}, odstranit {Count(RestoreChangeKind.Removed)}, zachovat {Count(RestoreChangeKind.Preserved)}"));
            foreach (var conflict in group.SelectMany(p => p.Conflicts)) _conflicts.Items.Add(new Conflict(conflict, group.Key));
        }
        foreach (var choice in plan.Choices)
            summary.AppendLine("Zvolené řešení  •  " + ChoiceText(choice.Choice));
        foreach (var conflict in _conflicts.Items.Cast<Conflict>()) summary.AppendLine(conflict.ToString());
        foreach (var cap in plan.Capacity)
            summary.AppendLine($"{(Context.Live ? "Svazek" : "Testovací svazek")}  •  navíc {cap.Additional:N0} B, rezerva {cap.Reserve:N0} B, volno {cap.Free:N0} B");
        if (plan.UnknownCapacity.Count > 0) summary.AppendLine("Část nároků na místo nelze předem zjistit.");
        bool conflicts = _conflicts.Items.Count > 0;
        if (conflicts) summary.AppendLine("Konflikty vyžadují řešení. Po každé volbě vznikne jiný plán.");
        _conflicts.Visible = _solutions.Visible = _resolve.Visible = conflicts;
        _conflictsRow.Visible = _solutionsRow.Visible = conflicts;
        if (conflicts) _conflicts.SelectedIndex = 0;
        _message.Text = "Náhled platí nejvýše 30 minut. Příprava a převzetí mají vlastní limit 2 hodin.";
        Reveal(_details, summary.ToString().Trim());
        var unavailable = plan.LegacyProjection.Steps.Where(s => s.Target is not
            (DocumentRestoreTarget or IReadOnlyPreviewCapacity { LivePath: not null } or IRestoreCapacity))
            .Select(s => Caption(s.Target.ComponentId)).Distinct().ToArray();
        if (unavailable.Length > 0)
            Reveal(_details, _details.Text + "\nPouze náhled. Nelze ověřit umístění pro " + string.Join(", ", unavailable) +
                ". Pro obnovu zrušte jejich výběr a vytvořte nový náhled." +
                (plan.SelectedComponents.Contains(BackupComponentIds.ImageConverter) ? "\nPrism lze obnovit jen samostatně a nahrazením celé sady ze zálohy formátu v3 nad zřízenou knihovnou." : ""));
        if (plan.Disk.Any(s => s.Target is PrismProjection.Part))
            Reveal(_details, _details.Text + "\nPrism  •  jedna obnova čtyř částí: podklady, jejich seznam, profily a pracovní plocha. " +
                "Knihovna a otevřené editory zůstanou po celou dobu obnovy zmrazené.");
        EnableApply(!conflicts && unavailable.Length == 0);
    }

    private string ChoiceText(RestoreChoice choice) => choice switch
    {
        RestoreChoice.KeepLocal => "Ponechat místní",
        RestoreChoice.UseIncoming => "Použít importované",
        RestoreChoice.CopyIncoming => "Vytvořit kopii poznámky",
        RestoreChoice.RenameIncoming => "Přejmenovat importované",
        RestoreChoice.RetargetReference => "Změnit cíl odkazu podle ID",
        RestoreChoice.RemapItemPath => Context.RemapTarget == null ? "Přemapovat cestu položky na zadanou složku" : "Přesměrovat do testovací složky",
        _ => throw new InvalidDataException()
    };

    private void Solutions()
    {
        _solutions.Items.Clear();
        _value.Text = "";
        if (_conflicts.SelectedItem is not Conflict conflict) return;
        void Offer(RestoreChoice choice) => _solutions.Items.Add(new Solution(choice, ChoiceText(choice)));
        switch (conflict.Data.Key.Kind)
        {
            case RestoreConflictKind.Identity:
                Offer(RestoreChoice.KeepLocal);
                Offer(RestoreChoice.UseIncoming);
                if (conflict.Component == BackupComponentIds.Kalendar) Offer(RestoreChoice.CopyIncoming);
                break;
            case RestoreConflictKind.Name:
                if (Mode == RestoreMode.Merge) Offer(RestoreChoice.KeepLocal);
                Offer(RestoreChoice.RenameIncoming);
                break;
            case RestoreConflictKind.Reference: Offer(RestoreChoice.RetargetReference); break;
            case RestoreConflictKind.Path: Offer(RestoreChoice.RemapItemPath); break;
        }
        _solutions.SelectedIndex = 0;
    }

    internal async Task Resolve()
    {
        if (_conflicts.SelectedItem is not Conflict conflict || _solutions.SelectedItem is not Solution solution || _plan == null) return;
        var key = conflict.Data.Key;
        var value = _value.Text.Trim();
        string? remap = Context.RemapTarget ?? (Path.IsPathFullyQualified(value) ? value : null);
        if ((solution.Choice == RestoreChoice.RenameIncoming && value.Length == 0) ||
            (solution.Choice == RestoreChoice.RetargetReference && !Guid.TryParse(value, out _)) ||
            (solution.Choice == RestoreChoice.RemapItemPath && remap == null))
        { _message.Text = "Zadejte platný název nebo identifikátor."; return; }
        _choices[key] = solution.Choice switch
        {
            RestoreChoice.CopyIncoming => new(key, solution.Choice, Id: Guid.NewGuid()),
            RestoreChoice.RenameIncoming => new(key, solution.Choice, Name: value),
            RestoreChoice.RetargetReference => new(key, solution.Choice, Id: Guid.Parse(value)),
            RestoreChoice.RemapItemPath => new(key, solution.Choice, Path: new(remap!)),
            _ => new(key, solution.Choice)
        };
        await Preview(_plan.Omitted.Count > 0);
    }

    internal override void LeavePage() => ClearArchive();

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            Drop("");
            _expiry.Dispose();
            _layoutLock?.Dispose();
            _release.GetAwaiter().GetResult();
        }
        base.Dispose(disposing);
    }
}
