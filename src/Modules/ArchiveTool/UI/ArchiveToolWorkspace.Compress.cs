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
    private readonly ListView _compressList = new() { Name = "SingularityCompressList", Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, AllowDrop = true };
    private readonly FluentButton _compAddFiles = new() { Name = "SingularityCompAddFiles", Text = "Přidat soubory…", Size = new(132, 32) };
    private readonly FluentButton _compAddFolder = new() { Name = "SingularityCompAddFolder", Text = "Přidat složku…", Size = new(126, 32) };
    private readonly FluentButton _compRemove = new() { Name = "SingularityCompRemove", Text = "Odebrat", Size = new(86, 32) };
    private readonly FluentButton _compClear = new() { Name = "SingularityCompClear", Text = "Vyčistit", Size = new(84, 32) };

    private readonly FluentComboBox _compLevel = new() { Name = "SingularityCompLevel", DropDownStyle = ComboBoxStyle.DropDownList, Width = 128 };
    private readonly FluentComboBox _compMode = new() { Name = "SingularityCompMode", DropDownStyle = ComboBoxStyle.DropDownList, Width = 158 };
    private readonly FluentCheckBox _compKeepRoot = new() { Name = "SingularityCompKeepRoot", Text = "Zachovat kořen složky", Checked = true, AutoSize = true };
    private readonly FluentComboBox _compOutputMode = new() { Name = "SingularityCompOutputMode", DropDownStyle = ComboBoxStyle.DropDownList, Width = 136 };
    private readonly FluentTextBox _compOutputDir = new() { Name = "SingularityCompOutputDir", Width = 180, PlaceholderText = "Vlastní složka (NTFS)…" };
    private readonly FluentButton _compBrowseDir = new() { Name = "SingularityCompBrowseDir", Text = "Vybrat…", Size = new(76, 30) };
    private readonly FluentTextBox _compArchiveName = new() { Name = "SingularityCompArchiveName", Width = 160, PlaceholderText = "Název archivu (.zip)" };
    private readonly FluentComboBox _compConflict = new() { Name = "SingularityCompConflict", DropDownStyle = ComboBoxStyle.DropDownList, Width = 156 };
    private readonly FluentButton _compressRun = new() { Name = "SingularityCompressRun", Text = "Vytvořit ZIP", Primary = true, Size = new(134, 34), Enabled = false };
    private readonly FluentButton _compOpenResult = new() { Name = "SingularityCompOpenResult", Text = "Otevřít složku", Size = new(122, 34), Visible = false };
    private readonly TextBox _compPlanAndResult = new() { Name = "SingularityCompPlan", Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.FixedSingle };

    private bool _compSyncing;
    private string? _lastCompressOutput;

    private static readonly CompressionLevel[] CompLevels =
        [CompressionLevel.NoCompression, CompressionLevel.Fastest, CompressionLevel.Optimal, CompressionLevel.SmallestSize];
    private static readonly Conflict[] ConflictChoices = [Conflict.Reject, Conflict.Skip, Conflict.Number];

    private void BuildCompressPage()
    {
        foreach (var l in CompLevels) _compLevel.Items.Add(ArchiveNaming.LevelLabel(l));
        _compLevel.SelectedIndex = 2; // Normální (výchozí)
        _compMode.Items.AddRange(["Jeden společný archiv", "Samostatný archiv pro vstup"]);
        _compMode.SelectedIndex = 0;
        _compOutputMode.Items.AddRange(["Vedle vstupu", "Vlastní složka"]);
        _compOutputMode.SelectedIndex = 0;
        foreach (var c in ConflictChoices) _compConflict.Items.Add(ArchiveNaming.ConflictLabel(c));
        _compConflict.SelectedIndex = 0;

        _compressProfiles = new ProfileBar<CompressProfile>("SingularityComp", _services.CompressStore, ReadCompressProfile, ApplyCompressProfile);

        _compressList.Columns.Add("Název", 190);
        _compressList.Columns.Add("Typ", 90);
        _compressList.Columns.Add("Velikost", 100);
        _compressList.Columns.Add("Cesta", 320);
        _compressList.Columns.Add("Stav", 120);

        var tools = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Margin = Padding.Empty, Padding = new(0, 0, 0, 4) };
        tools.Controls.AddRange([_compAddFiles, _compAddFolder, _compRemove, _compClear, _compressRun, _compOpenResult]);

        var opts = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Margin = Padding.Empty, Padding = new(0, 2, 0, 4) };
        opts.Controls.AddRange([
            MakeLabel("Úroveň:"), _compLevel,
            MakeLabel("Režim:"), _compMode,
            _compKeepRoot,
            MakeLabel("Výstup:"), _compOutputMode, _compOutputDir, _compBrowseDir,
            MakeLabel("Název:"), _compArchiveName,
            MakeLabel("Kolize:"), _compConflict
        ]);

        var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
        split.RowStyles.Add(new(SizeType.Percent, 58));
        split.RowStyles.Add(new(SizeType.Percent, 42));
        split.Controls.Add(_compressList, 0, 0);
        split.Controls.Add(_compPlanAndResult, 0, 1);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Margin = Padding.Empty };
        layout.ColumnStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.Percent, 100));
        layout.Controls.Add(_compressProfiles, 0, 0);
        layout.Controls.Add(tools, 0, 1);
        layout.Controls.Add(opts, 0, 2);
        layout.Controls.Add(split, 0, 3);
        _compressPage.Controls.Add(layout);

        _compAddFiles.Click += (_, _) => AddCompressFilesDialog();
        _compAddFolder.Click += (_, _) => AddCompressFolderDialog();
        _compRemove.Click += (_, _) => RemoveSelectedCompressInputs();
        _compClear.Click += (_, _) => { _compressInputs.Clear(); RefreshCompressUi(); };
        _compBrowseDir.Click += (_, _) => BrowseFolderInto(_compOutputDir);
        _compressRun.Click += (_, _) => _ = RunCompressAsync();
        _compOpenResult.Click += (_, _) => { if (_lastCompressOutput != null) OpenInExplorer(_lastCompressOutput); };

        _compressList.DragEnter += (_, e) => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
        _compressList.DragDrop += (_, e) => HandleCompressDrop(e.Data);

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
        _compOutputDir.TextChanged += onChange;
        _compArchiveName.TextChanged += (_, _) => { if (!_compSyncing) RefreshCompressPlanPreview(); };
        _compConflict.SelectedIndexChanged += onChange;

        UpdateCompressControlVisibility();
        RefreshCompressUi();
    }

    internal CompressProfile ReadCompressProfile() => new(
        Level: CompLevels[Math.Clamp(_compLevel.SelectedIndex, 0, CompLevels.Length - 1)],
        SeparateArchives: _compMode.SelectedIndex == 1,
        KeepRoot: _compKeepRoot.Checked,
        OutputMode: _compOutputMode.SelectedIndex == 1 ? OutputLocationMode.CustomDirectory : OutputLocationMode.NextToInput,
        CustomOutputDirectory: string.IsNullOrWhiteSpace(_compOutputDir.Text) ? null : _compOutputDir.Text.Trim(),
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
            _compOutputDir.Text = p.CustomOutputDirectory ?? "";
            _compConflict.SelectedIndex = Math.Max(0, Array.IndexOf(ConflictChoices, p.ConflictPolicy));
            UpdateCompressControlVisibility();
        }
        finally { _compSyncing = false; }
        RefreshCompressPlanPreview();
    }

    private void UpdateCompressControlVisibility()
    {
        bool custom = _compOutputMode.SelectedIndex == 1;
        _compOutputDir.Visible = _compBrowseDir.Visible = custom;
        _compOutputDir.Enabled = _compBrowseDir.Enabled = custom;
        _compArchiveName.Enabled = _compMode.SelectedIndex == 0;
    }

    internal void AddCompressInputs(IEnumerable<string> paths)
    {
        foreach (string p in paths)
        {
            string full = Path.GetFullPath(p);
            if (!_compressInputs.Any(x => x.Equals(full, StringComparison.OrdinalIgnoreCase)))
                _compressInputs.Add(full);
        }
        RefreshCompressUi();
    }

    internal (int Added, IReadOnlyList<string> Rejected) HandleCompressDrop(IDataObject? data)
    {
        var (accepted, rejected) = ArchiveNaming.FilterDrop(data);
        if (accepted.Count > 0) AddCompressInputs(accepted);
        if (rejected.Count > 0)
            _compPlanAndResult.Text = "Odmítnuté položky přetažení:\r\n" + string.Join("\r\n", rejected) + "\r\n\r\n" + _compPlanAndResult.Text;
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

    private void RemoveSelectedCompressInputs()
    {
        var selected = _compressList.SelectedIndices.Cast<int>().OrderByDescending(i => i).ToArray();
        foreach (int idx in selected)
            if (idx >= 0 && idx < _compressInputs.Count) _compressInputs.RemoveAt(idx);
        RefreshCompressUi();
    }

    private void RefreshCompressUi()
    {
        _compressList.BeginUpdate();
        try
        {
            _compressList.Items.Clear();
            foreach (string path in _compressInputs)
            {
                bool isDir = Directory.Exists(path);
                bool exists = isDir || File.Exists(path);
                long size = !isDir && exists ? new FileInfo(path).Length : -1;
                string status = !exists ? "Chybí" : (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint) ? "Odkaz (odmítnut)" : "Připraveno");
                _compressList.Items.Add(new ListViewItem([
                    Path.GetFileName(Path.TrimEndingDirectorySeparator(path)),
                    isDir ? "Složka" : "Soubor",
                    isDir ? "—" : ArchiveNaming.FormatBytes(size),
                    path,
                    status
                ]));
            }
        }
        finally { _compressList.EndUpdate(); }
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
                return (planned, warnings, "Vstupy pocházejí z různých složek. Pro společný archiv zvolte „Vlastní složka“.");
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
        if (_compressInputs.Count == 0)
        {
            _compPlanAndResult.Text = "Přidejte soubory nebo složky (tlačítkem nebo přetažením). Výstupem je vždy standardní ZIP/ZIP64 ověřený po zápisu.";
            return;
        }
        var (planned, warnings, err) = BuildCompressPlanPreview();
        var sb = new System.Text.StringBuilder();
        if (err != null)
        {
            sb.AppendLine("PLÁN BLOKOVÁN:").AppendLine("  • " + err);
        }
        else
        {
            sb.AppendLine($"Plán výstupů ({planned.Count}):");
            foreach (var (ins, outPath) in planned)
                sb.AppendLine($"  • {outPath}  ({ins.Length} vstupů)");
            foreach (string w in warnings)
                sb.AppendLine($"  ! {w}");
        }
        _compPlanAndResult.Text = sb.ToString();
    }

    internal async Task<Batch?> RunCompressAsync()
    {
        if (_running || _compressInputs.Count == 0) return null;
        var profile = ReadCompressProfile();
        var (planned, _, err) = BuildCompressPlanPreview();
        if (err != null)
        {
            _compPlanAndResult.Text = "Nelze spustit:\r\n" + err;
            return null;
        }

        _compOpenResult.Visible = false;
        _lastCompressOutput = null;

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
        }, batch => ClassifyBatchResults(batch.Jobs));

        if (batch == null) return null;
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"Výsledek dávky: {ArchiveNaming.OutcomeLabel(batch.Status)}");
        foreach (var r in batch.Jobs)
        {
            sb.AppendLine($"  • {ArchiveNaming.OutcomeLabel(r.Status)} | {r.Target}");
            if (r.Status == Outcome.Completed)
            {
                _lastCompressOutput ??= r.CreatedPath;
                sb.AppendLine($"    Položek: {r.Entries:N0} | Vstup: {ArchiveNaming.FormatBytes(r.InputBytes)} | Výstup: {ArchiveNaming.FormatBytes(r.OutputBytes)} | Úspora: {ArchiveNaming.FormatSavings(r.InputBytes, r.OutputBytes)} | Čas: {r.Elapsed.TotalSeconds:0.##} s");
            }
            else if (r.Reason != null || !string.IsNullOrEmpty(r.Detail))
            {
                sb.AppendLine($"    Důvod: {ArchiveNaming.ProblemLabel(r.Reason)} {r.Detail}".TrimEnd());
            }
        }
        _compPlanAndResult.Text = sb.ToString();
        _compOpenResult.Visible = _lastCompressOutput != null;
        _jobStatus.Text = $"Komprese: {ArchiveNaming.OutcomeLabel(batch.Status)}.";
        return batch;
    }

    private void ThemeCompressPage()
    {
        _compressPage.BackColor = _tokens.Canvas;
        _compressProfiles.ApplyTheme(_tokens, _accent);
        _compressList.BackColor = _tokens.Raised; _compressList.ForeColor = _tokens.Text;
        _compPlanAndResult.BackColor = _tokens.Raised; _compPlanAndResult.ForeColor = _tokens.Text;
        foreach (var c in (FluentComboBox[])[_compLevel, _compMode, _compOutputMode, _compConflict])
        { c.BackColor = _tokens.Raised; c.ForeColor = _tokens.Text; c.Accent = _accent; }
        foreach (var tb in (FluentTextBox[])[_compOutputDir, _compArchiveName])
        { tb.BackColor = _tokens.Raised; tb.ForeColor = _tokens.Text; tb.Accent = _accent; }
        _compKeepRoot.BackColor = _tokens.Canvas; _compKeepRoot.ForeColor = _tokens.Text; _compKeepRoot.Accent = _accent;
        foreach (var b in (FluentButton[])[_compAddFiles, _compAddFolder, _compRemove, _compClear, _compBrowseDir, _compressRun, _compOpenResult])
            b.ApplyTheme(_tokens, _accent);
    }

    private Label MakeLabel(string text) => new() { Text = text, AutoSize = true, UseMnemonic = false, ForeColor = _tokens.Muted, Margin = new Padding(6, 7, 4, 0) };

    private void BrowseFolderInto(FluentTextBox target)
    {
        using var dlg = new FolderBrowserDialog { Description = "Vyberte lokální NTFS složku", UseDescriptionForTitle = true };
        if (dlg.ShowDialog(FindForm()) == DialogResult.OK) target.Text = dlg.SelectedPath;
    }
}
