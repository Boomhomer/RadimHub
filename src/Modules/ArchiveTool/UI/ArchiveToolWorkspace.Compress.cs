using System.Collections.Immutable;
using System.IO.Compression;
using RadimHub.ArchiveProcessing;
using RadimHub.Controls;
using RadimHub.Modules.ArchiveTool.Data;

namespace RadimHub.Modules.ArchiveTool.UI;

internal sealed partial class ArchiveToolWorkspace
{
    private readonly List<string> _compressInputs = [];
    private ProfileBar<CompressProfile> _compressProfiles = null!;
    private readonly ArchiveTable _compressTable = new("SingularityCompressList", "Vstupy ke kompresi", false, false,
        new("Název", 150, 3), new("Typ", 84, Drop: 1, Tone: Tone.Muted), new("Velikost", 100, Right: true, Tone: Tone.Muted),
        new("Cesta", 110, 4, Tone: Tone.Muted), new("Stav", 106, State: true))
    {
        PromptTitle = "Přetáhněte sem soubory nebo složky",
        PromptNote = "Výstupem je vždy standardní ZIP/ZIP64 ověřený po zápisu.",
        More = "Další soubory a složky sem můžete přetáhnout.",
        PromptButtons = [new("SingularityCompAddFiles", "Přidat soubory…", ArchiveIcons.AddFiles), new("SingularityCompAddFolder", "Přidat složku…", ArchiveIcons.AddFolder)]
    };
    private readonly IconButton _compAdd = new("SingularityCompAdd", "Přidat", ArchiveIcons.AddFiles) { KeepCaption = true, Menu = new() { ShowImageMargin = false } };
    private readonly IconButton _compRemove = new("SingularityCompRemove", "Odebrat", ArchiveIcons.Remove);
    private readonly IconButton _compClear = new("SingularityCompClear", "Vyprázdnit", ArchiveIcons.Clear);

    private readonly FluentComboBox _compLevel = new() { Name = "SingularityCompLevel", DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ChoicePair _compMode = new("SingularityCompMode", "Počet archivů", "Jeden společný archiv", "Každý vstup zvlášť");
    private readonly FluentToggle _compKeepRoot = new() { Name = "SingularityCompKeepRoot", Text = "Zachovat kořen složky", Checked = true, AutoSize = false, Height = 32 };
    private readonly ChoicePair _compOutputMode = new("SingularityCompOutputMode", "Umístění výstupu", "Vedle vstupu", "Do vlastní složky");
    private readonly PathField _compOutput = new("SingularityCompOutputDir", "SingularityCompBrowseDir", "Vlastní složka (NTFS)…");
    private readonly FluentTextBox _compArchiveName = new() { Name = "SingularityCompArchiveName", PlaceholderText = "Podle vstupu (.zip)" };
    private readonly FluentComboBox _compConflict = new() { Name = "SingularityCompConflict", DropDownStyle = ComboBoxStyle.DropDownList };

    private bool _compSyncing;

    private static readonly CompressionLevel[] CompLevels =
        [CompressionLevel.NoCompression, CompressionLevel.Fastest, CompressionLevel.Optimal, CompressionLevel.SmallestSize];
    private static readonly Conflict[] ConflictChoices = [Conflict.Reject, Conflict.Skip, Conflict.Number];

    private void BuildCompressPage()
    {
        foreach (var l in CompLevels) _compLevel.Items.Add(ArchiveNaming.LevelLabel(l));
        _compLevel.SelectedIndex = 2; // Normální (výchozí)
        foreach (var c in ConflictChoices) _compConflict.Items.Add(ArchiveNaming.ConflictLabel(c));
        _compConflict.SelectedIndex = 0;

        _compressProfiles = new ProfileBar<CompressProfile>("SingularityComp", _services.CompressStore, ReadCompressProfile, ApplyCompressProfile);

        var panel = new SettingsPanel("SingularityCompSettings");
        panel.Add(_compressProfiles, below: 0);
        panel.Section("Komprese");
        panel.Add(_compLevel, "Úroveň");
        panel.Add(_compMode, below: 4);
        panel.Add(_compKeepRoot, below: 0);
        panel.Section("Výstup");
        panel.Add(_compOutputMode, below: 8);
        panel.Add(_compOutput);
        panel.Add(_compArchiveName, "Název archivu");
        panel.Add(_compConflict, "Když už soubor existuje");

        _compAdd.Menu!.Items.Add("Přidat soubory…", null, (_, _) => AddCompressFilesDialog());
        _compAdd.Menu.Items.Add("Přidat složku…", null, (_, _) => AddCompressFolderDialog());
        _compressPage = new ArchivePage("SingularityComp", "Komprimovat", _compressTable,
            new("SingularityCompressRun", "Vytvořit ZIP", ArchiveIcons.Compress), [_compAdd, _compRemove, _compClear], panel).Finish();

        _compressTable.PromptButtons[0].Click += (_, _) => AddCompressFilesDialog();
        _compressTable.PromptButtons[1].Click += (_, _) => AddCompressFolderDialog();
        _compressTable.List.SelectedIndexChanged += (_, _) => UpdateActionButtons();
        _compRemove.Click += (_, _) => { RemoveSelected(_compressTable, _compressInputs); RefreshCompressUi(); };
        _compClear.Click += (_, _) => { _compressInputs.Clear(); RefreshCompressUi(); };
        _compOutput.Pick.Click += (_, _) => BrowseFolderInto(_compOutput.Box);
        _compressPage.Main.Click += (_, _) => _ = RunCompressAsync();
        _compressPage.Card.Open.Click += (_, _) => { if (_compressPage.Card.Content.OpenPath is { } path) OpenInExplorer(path); };
        AcceptDrop(_compressPage, data => HandleCompressDrop(data));

        EventHandler onChange = (_, _) =>
        {
            if (_compSyncing) return;
            UpdateCompressControlVisibility();
            _compressProfiles.NotifyFormChanged();
            RefreshCompressPlanPreview();
        };
        _compLevel.SelectedIndexChanged += onChange;
        _compMode.SelectedIndexChanged += onChange;
        _compKeepRoot.CheckedChanged += onChange;
        _compOutputMode.SelectedIndexChanged += onChange;
        _compOutput.Box.TextChanged += onChange;
        _compArchiveName.TextChanged += (_, _) => { if (!_compSyncing) RefreshCompressPlanPreview(); };
        _compConflict.SelectedIndexChanged += onChange;

        UpdateCompressControlVisibility();
    }

    internal CompressProfile ReadCompressProfile() => new(
        Level: CompLevels[Math.Clamp(_compLevel.SelectedIndex, 0, CompLevels.Length - 1)],
        SeparateArchives: _compMode.SelectedIndex == 1,
        KeepRoot: _compKeepRoot.Checked,
        OutputMode: _compOutputMode.SelectedIndex == 1 ? OutputLocationMode.CustomDirectory : OutputLocationMode.NextToInput,
        CustomOutputDirectory: string.IsNullOrWhiteSpace(_compOutput.Box.Text) ? null : _compOutput.Box.Text.Trim(),
        ConflictPolicy: ConflictChoices[Math.Clamp(_compConflict.SelectedIndex, 0, ConflictChoices.Length - 1)]);

    internal void ApplyCompressProfile(CompressProfile p)
    {
        _compSyncing = true;
        try
        {
            _compLevel.SelectedIndex = Math.Max(0, Array.IndexOf(CompLevels, p.Level));
            _compMode.SelectedIndex = p.SeparateArchives ? 1 : 0;
            _compKeepRoot.Checked = p.KeepRoot;
            _compOutputMode.SelectedIndex = p.OutputMode == OutputLocationMode.CustomDirectory ? 1 : 0;
            _compOutput.Box.Text = p.CustomOutputDirectory ?? "";
            _compConflict.SelectedIndex = Math.Max(0, Array.IndexOf(ConflictChoices, p.ConflictPolicy));
            UpdateCompressControlVisibility();
        }
        finally { _compSyncing = false; }
        RefreshCompressPlanPreview();
    }

    private void UpdateCompressControlVisibility()
    {
        _compOutput.Visible = _compOutput.Enabled = _compOutputMode.SelectedIndex == 1;
        _compArchiveName.Enabled = _compMode.SelectedIndex == 0;
    }

    internal void AddCompressInputs(IEnumerable<string> paths)
    {
        AddPaths(_compressInputs, paths);
        RefreshCompressUi();
    }

    internal (int Added, IReadOnlyList<string> Rejected) HandleCompressDrop(IDataObject? data)
    {
        var (accepted, rejected) = ArchiveNaming.FilterDrop(data);
        if (accepted.Count > 0) AddCompressInputs(accepted);
        ShowRejected(_compressPage.Card, rejected);
        return (accepted.Count, rejected);
    }

    private void AddCompressFilesDialog()
    {
        using var dlg = new OpenFileDialog { Title = "Vybrat soubory ke kompresi", Multiselect = true, CheckFileExists = true };
        if (dlg.ShowDialog(FindForm()) == DialogResult.OK) AddCompressInputs(dlg.FileNames);
    }

    private void AddCompressFolderDialog()
    {
        using var dlg = new FolderBrowserDialog { Description = "Vybrat složku ke kompresi", UseDescriptionForTitle = true };
        if (dlg.ShowDialog(FindForm()) == DialogResult.OK) AddCompressInputs([dlg.SelectedPath]);
    }

    private void RefreshCompressUi()
    {
        _compressTable.SetRows(_compressInputs.Select(path =>
        {
            bool isDir = Directory.Exists(path);
            bool exists = isDir || File.Exists(path);
            long size = !isDir && exists ? new FileInfo(path).Length : -1;
            bool link = exists && File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);
            string status = !exists ? "Chybí" : link ? "Odkaz (odmítnut)" : "Připraveno";
            return new ListViewItem([
                Path.GetFileName(Path.TrimEndingDirectorySeparator(path)),
                isDir ? "Složka" : "Soubor",
                isDir ? "—" : ArchiveNaming.FormatBytes(size),
                path,
                status
            ])
            {
                ToolTipText = $"{path}\n{status}",
                Tag = new RowLook(isDir ? ArchiveIcons.Folder : ArchiveIcons.File, isDir ? Tone.Accent : Tone.Muted,
                    exists && !link ? Tone.Text : Tone.Error, exists && !link ? null : ArchiveIcons.Failed)
            };
        }));
        _compressPage.Subtitle = _compressInputs.Count == 0 ? "žádné vstupy" : Czech.Inputs(_compressInputs.Count);
        UpdateActionButtons();
        RefreshCompressPlanPreview();
    }

    private (List<(string[] Inputs, string OutputPath)> Planned, List<string> Warnings, string? BlockingError) BuildCompressPlanPreview()
    {
        var planned = new List<(string[] Inputs, string OutputPath)>();
        var warnings = new List<string>();
        if (_compressInputs.Count == 0) return (planned, warnings, null);

        var profile = ReadCompressProfile();
        bool separate = profile.SeparateArchives;

        string? commonOutDir = null;
        if (profile.OutputMode == OutputLocationMode.CustomDirectory)
        {
            if (!ArchiveToolServices.IsValidNtfsDirectory(profile.CustomOutputDirectory, out string? why))
                return (planned, warnings, $"Neplatná výstupní složka: {why}");
            commonOutDir = Path.GetFullPath(profile.CustomOutputDirectory!);
        }
        else if (!separate)
        {
            var parents = _compressInputs.Select(p => Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(p))!).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (parents.Length > 1)
                return (planned, warnings, "Vstupy pocházejí z různých složek. Pro společný archiv zvolte „Do vlastní složky“.");
            commonOutDir = parents[0];
            if (!ArchiveToolServices.IsValidNtfsDirectory(commonOutDir, out string? why))
                return (planned, warnings, $"Výstupní umístění nepodporuje zápis: {why}");
        }

        if (!separate)
        {
            string fileName = !string.IsNullOrWhiteSpace(_compArchiveName.Text)
                ? ArchiveNaming.EnsureZipExtension(_compArchiveName.Text)
                : _compressInputs.Count == 1
                    ? ArchiveNaming.ArchiveFileNameForInput(_compressInputs[0])
                    : ArchiveNaming.DefaultCombinedName(DateTime.Now);
            planned.Add((_compressInputs.ToArray(), Path.Combine(commonOutDir!, fileName)));
        }
        else
        {
            var seenTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string input in _compressInputs)
            {
                string dir = commonOutDir ?? Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(input))!;
                if (!ArchiveToolServices.IsValidNtfsDirectory(dir, out string? why))
                    return (planned, warnings, $"Výstupní umístění pro „{Path.GetFileName(input)}“ nepodporuje zápis: {why}");
                string baseName = ArchiveNaming.ArchiveFileNameForInput(input);
                string target = Path.Combine(dir, baseName);
                if (!seenTargets.Add(target))
                {
                    if (profile.ConflictPolicy == Conflict.Reject)
                        return (planned, warnings, $"Kolize výstupů uvnitř dávky: více vstupů má shodný název „{baseName}“. Zvolte jinou politiku kolizí (Přeskočit / Očíslovat) nebo přejmenujte vstup.");
                    if (profile.ConflictPolicy == Conflict.Skip)
                    {
                        warnings.Add($"Kolize v dávce (bude přeskočeno): {input} → {target}");
                        continue;
                    }
                    // Conflict.Number deterministic preview
                    string stem = Path.GetFileNameWithoutExtension(target);
                    int n = 2;
                    string candidate;
                    do { candidate = Path.Combine(dir, $"{stem} ({n++}).zip"); } while (!seenTargets.Add(candidate));
                    warnings.Add($"Kolize v dávce (očíslováno): {Path.GetFileName(input)} → {Path.GetFileName(candidate)}");
                    target = candidate;
                }
                planned.Add(([input], target));
            }
        }
        return (planned, warnings, null);
    }

    private void RefreshCompressPlanPreview()
    {
        if (_compressPage is null) return; // the profile is applied while the page is being built
        _compressPage.Card.Show(CompressPlanCard());
    }

    private CardContent CompressPlanCard()
    {
        if (_compressInputs.Count == 0)
            return new(CardState.Idle, "Zatím není co balit", "Přidejte soubory nebo složky tlačítkem nebo přetažením.", ArchiveIcons.Archive);
        var (planned, warnings, err) = BuildCompressPlanPreview();
        if (err != null) return new(CardState.Blocked, "Archiv zatím nejde vytvořit", err);
        var notes = warnings.Select(w => new CardLine(w, ArchiveIcons.Attention, Tone.Warning));
        if (planned.Count == 1)
            return new(CardState.Plan, "Vznikne 1 archiv", $"{planned[0].OutputPath} · {Czech.FromInputs(planned[0].Inputs.Length)}", ArchiveIcons.Archive) { Lines = [.. notes] };
        return new(CardState.Plan, $"{Czech.Form(planned.Count, "Vznikne", "Vzniknou", "Vznikne")} {Czech.Archives(planned.Count)}", "", ArchiveIcons.Archive)
        {
            Lines = [.. notes, .. planned.Select(p => new CardLine($"{p.OutputPath} · {Czech.FromInputs(p.Inputs.Length)}", ArchiveIcons.Archive))]
        };
    }

    internal async Task<Batch?> RunCompressAsync()
    {
        if (_running || _compressInputs.Count == 0) return null;
        var profile = ReadCompressProfile();
        var (planned, _, err) = BuildCompressPlanPreview();
        if (err != null)
        {
            _compressPage.Card.Show(new(CardState.Blocked, "Nelze spustit", err));
            return null;
        }

        // Build & execute each planned archive off UI thread, attributing errors and skips per planned item (AT-C-RV-04).
        var batch = await RunJobAsync("Komprese ZIP", 0, (ct, report) =>
        {
            var results = ImmutableArray.CreateBuilder<Result>(planned.Count);
            for (int i = 0; i < planned.Count; i++)
            {
                var (ins, outPath) = planned[i];
                if (ct.IsCancellationRequested)
                {
                    results.Add(new(Outcome.Cancelled, outPath, 0, 0, 0, TimeSpan.Zero, Problem.Cancelled,
                        "Neprovedeno (dávka zrušena před zahájením)."));
                    continue;
                }
                try
                {
                    PrepareDelayHook?.Invoke(outPath, ct);
                    ct.ThrowIfCancellationRequested();
                    var created = Creation.Plan(ins, outPath, keepRoot: profile.KeepRoot, separate: false,
                        level: profile.Level, conflict: profile.ConflictPolicy, token: ct);
                    foreach (var job in created)
                    {
                        var r = ct.IsCancellationRequested
                            ? new Result(Outcome.Cancelled, job.Target, 0, 0, 0, TimeSpan.Zero, Problem.Cancelled, "Zrušeno uživatelem.")
                            : job.Run(u => report(u.Phase, u.Bytes, u.Entries, $"Úloha {i + 1}/{planned.Count}"), ct);
                        results.Add(r);
                    }
                }
                catch (OperationCanceledException)
                {
                    results.Add(new(Outcome.Cancelled, outPath, 0, 0, 0, TimeSpan.Zero, Problem.Cancelled, "Zrušeno uživatelem."));
                }
                catch (ArchiveError ex)
                {
                    results.Add(new(Outcome.Rejected, outPath, 0, 0, 0, TimeSpan.Zero, ex.Reason, ex.Message));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
                {
                    results.Add(new(Outcome.Failed, outPath, 0, 0, 0, TimeSpan.Zero, Problem.Io, ex.Message));
                }
            }
            var arr = results.ToImmutable();
            var states = arr.Select(r => r.Status).Distinct().ToArray();
            var status = states.Length switch { 0 => Outcome.Skipped, 1 => states[0], _ => Outcome.Partial };
            return new Batch(status, arr);
        }, batch => ClassifyBatchResults(batch.Jobs), owner: _compressPage);

        if (batch == null) return null;
        _compressPage.Card.Show(CompressResultCard(batch));
        return batch;
    }

    private static CardContent CompressResultCard(Batch batch)
    {
        static string Numbers(Result r) => $"{Czech.Items(r.Entries)} · {ArchiveNaming.FormatBytes(r.InputBytes)} → {ArchiveNaming.FormatBytes(r.OutputBytes)}"
            + $" · úspora {ArchiveNaming.FormatSavings(r.InputBytes, r.OutputBytes)} · {r.Elapsed.TotalSeconds:0.##} s";
        string? open = batch.Jobs.FirstOrDefault(r => r.Status == Outcome.Completed)?.CreatedPath;
        if (batch.Jobs.Length == 1)
        {
            var r = batch.Jobs[0];
            string detail = r.Status == Outcome.Completed ? Numbers(r) : Reason(r);
            return new(StateOf(r.Status), $"{ArchiveNaming.OutcomeLabel(r.Status)}: {Path.GetFileName(r.Target)}", Join("\n", detail, r.Target)) { OpenPath = open };
        }
        int done = batch.Jobs.Count(r => r.Status == Outcome.Completed);
        return new(BatchState(batch.Jobs), $"Dokončeno {done} {Czech.From(batch.Jobs.Length)} archivů", Counts([.. batch.Jobs]))
        {
            OpenPath = open,
            Lines = [.. batch.Jobs.Select(r => ResultLine(r, $"{ArchiveNaming.OutcomeLabel(r.Status)}: {r.Target}",
                r.Status == Outcome.Completed ? Numbers(r) : Reason(r)))]
        };
    }

    // ---- Results on the card, shared by compression and extraction --------------------------------------------------

    private static string Join(string separator, params string[] parts) => string.Join(separator, parts.Where(p => p.Length > 0));
    private static readonly string SystemCancelText = new OperationCanceledException().Message; // English, and the label says it already
    private static string Reason(Result r) => Join(" ", ArchiveNaming.ProblemLabel(r.Reason) is { Length: > 0 } label ? label + "." : "",
        r.Reason == Problem.Cancelled && r.Detail == SystemCancelText ? "" : r.Detail ?? "");

    private static CardState StateOf(Outcome outcome) => outcome switch
    {
        Outcome.Completed => CardState.Done,
        Outcome.Partial or Outcome.Skipped => CardState.Partial,
        Outcome.Cancelled => CardState.Cancelled,
        _ => CardState.Failed
    };

    private static CardState BatchState(IReadOnlyList<Result> results)
    {
        var states = results.Select(r => StateOf(r.Status)).Distinct().ToArray();
        return states.Length == 1 ? states[0] : CardState.Partial;
    }

    /// <summary>Counts of the results that are not completed; every kind that occurred is named.</summary>
    private static string Counts(IReadOnlyList<Result> results)
    {
        string Part(Outcome outcome, string name) => results.Count(r => r.Status == outcome) is > 0 and var n ? $"{name} {n}" : "";
        return Join(" · ", Part(Outcome.Partial, "částečně"), Part(Outcome.Skipped, "přeskočeno"), Part(Outcome.Rejected, "odmítnuto"),
            Part(Outcome.Failed, "selhalo"), Part(Outcome.Cancelled, "zrušeno"));
    }

    private static CardLine ResultLine(Result r, string text, string detail)
    {
        (string icon, Tone tone) = StateOf(r.Status) switch
        {
            CardState.Done => (ArchiveIcons.Done, Tone.Done),
            CardState.Partial => (ArchiveIcons.Partial, Tone.Warning),
            CardState.Cancelled => (ArchiveIcons.Cancelled, Tone.Muted),
            _ => (ArchiveIcons.Failed, Tone.Error)
        };
        return new(Join(" · ", text, detail), icon, tone);
    }

    private void BrowseFolderInto(FluentTextBox target)
    {
        using var dlg = new FolderBrowserDialog { Description = "Vyberte lokální NTFS složku", UseDescriptionForTitle = true };
        if (dlg.ShowDialog(FindForm()) == DialogResult.OK) target.Text = dlg.SelectedPath;
    }
}
