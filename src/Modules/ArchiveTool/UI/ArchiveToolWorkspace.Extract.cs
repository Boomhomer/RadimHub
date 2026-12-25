using RadimHub.ArchiveProcessing;
using RadimHub.Controls;
using RadimHub.Modules.ArchiveTool.Data;

namespace RadimHub.Modules.ArchiveTool.UI;

internal sealed partial class ArchiveToolWorkspace
{
    private readonly List<string> _extractInputs = [];
    private readonly Dictionary<string, int> _extractCodePages = new(StringComparer.OrdinalIgnoreCase);
    private ProfileBar<ExtractProfile> _extractProfiles = null!;
    private readonly ListView _extractList = new() { Name = "SingularityExtractList", Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, AllowDrop = true };
    private readonly FluentButton _extAdd = new() { Name = "SingularityExtAdd", Text = "Přidat archivy…", Size = new(132, 32) };
    private readonly FluentButton _extRemove = new() { Name = "SingularityExtRemove", Text = "Odebrat", Size = new(86, 32) };
    private readonly FluentButton _extClear = new() { Name = "SingularityExtClear", Text = "Vyčistit", Size = new(84, 32) };

    private readonly FluentComboBox _extOutputMode = new() { Name = "SingularityExtOutputMode", DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
    private readonly FluentTextBox _extOutputDir = new() { Name = "SingularityExtOutputDir", Width = 240, PlaceholderText = "Rodičovská složka pro nové podsložky (NTFS)…" };
    private readonly FluentButton _extBrowseDir = new() { Name = "SingularityExtBrowseDir", Text = "Vybrat…", Size = new(82, 30) };
    private readonly FluentComboBox _extConflict = new() { Name = "SingularityExtConflict", DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
    private readonly FluentButton _extractRun = new() { Name = "SingularityExtractRun", Text = "Rozbalit archivy", Primary = true, Size = new(144, 34), Enabled = false };
    private readonly FluentButton _extOpenResult = new() { Name = "SingularityExtOpenResult", Text = "Otevřít složku", Size = new(122, 34), Visible = false };
    private readonly TextBox _extPlanAndResult = new() { Name = "SingularityExtPlan", Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.FixedSingle };

    private bool _extSyncing;
    private string? _lastExtractOutput;

    private void BuildExtractPage()
    {
        _extOutputMode.Items.AddRange(["Nová složka vedle archivu", "Podsložka ve vlastní složce"]);
        _extOutputMode.SelectedIndex = 0;
        foreach (var c in ConflictChoices) _extConflict.Items.Add(ArchiveNaming.ConflictLabel(c));
        _extConflict.SelectedIndex = 0;

        _extractProfiles = new ProfileBar<ExtractProfile>("SingularityExt", _services.ExtractStore, ReadExtractProfile, ApplyExtractProfile);

        _extractList.Columns.Add("Archiv", 200);
        _extractList.Columns.Add("Velikost", 100);
        _extractList.Columns.Add("Cesta", 360);
        _extractList.Columns.Add("Stav", 160);

        var tools = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Margin = Padding.Empty, Padding = new(0, 0, 0, 4) };
        tools.Controls.AddRange([_extAdd, _extRemove, _extClear, _extractRun, _extOpenResult]);

        var opts = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Margin = Padding.Empty, Padding = new(0, 2, 0, 4) };
        opts.Controls.AddRange([
            MakeLabel("Cíl:"), _extOutputMode, _extOutputDir, _extBrowseDir,
            MakeLabel("Kolize:"), _extConflict
        ]);

        var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
        split.RowStyles.Add(new(SizeType.Percent, 55));
        split.RowStyles.Add(new(SizeType.Percent, 45));
        split.Controls.Add(_extractList, 0, 0);
        split.Controls.Add(_extPlanAndResult, 0, 1);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Margin = Padding.Empty };
        layout.ColumnStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.Percent, 100));
        layout.Controls.Add(_extractProfiles, 0, 0);
        layout.Controls.Add(tools, 0, 1);
        layout.Controls.Add(opts, 0, 2);
        layout.Controls.Add(split, 0, 3);
        _extractPage.Controls.Add(layout);

        _extAdd.Click += (_, _) => AddExtractArchivesDialog();
        _extRemove.Click += (_, _) => RemoveSelectedExtractInputs();
        _extClear.Click += (_, _) => { _extractInputs.Clear(); _extractCodePages.Clear(); RefreshExtractUi(); };
        _extBrowseDir.Click += (_, _) => BrowseFolderInto(_extOutputDir);
        _extractRun.Click += (_, _) => _ = RunExtractAsync();
        _extOpenResult.Click += (_, _) => { if (_lastExtractOutput != null) OpenInExplorer(_lastExtractOutput); };

        _extractList.DragEnter += (_, e) => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
        _extractList.DragDrop += (_, e) =>
        {
            var (accepted, rejected) = ArchiveNaming.FilterDrop(e.Data);
            AddExtractInputs(accepted.Where(File.Exists));
            if (rejected.Count > 0)
                _extPlanAndResult.Text = "Odmítnuté položky přetažení:\r\n" + string.Join("\r\n", rejected) + "\r\n\r\n" + _extPlanAndResult.Text;
        };

        EventHandler onChange = (_, _) =>
        {
            if (_extSyncing) return;
            bool custom = _extOutputMode.SelectedIndex == 1;
            _extOutputDir.Visible = _extBrowseDir.Visible = custom;
            _extOutputDir.Enabled = _extBrowseDir.Enabled = custom;
            _extractProfiles.NotifyFormChanged();
            RefreshExtractPlanPreview();
        };
        _extOutputMode.SelectedIndexChanged += onChange;
        _extOutputDir.TextChanged += onChange;
        _extConflict.SelectedIndexChanged += onChange;

        _extOutputDir.Visible = _extBrowseDir.Visible = false;
        _extOutputDir.Enabled = _extBrowseDir.Enabled = false;
        RefreshExtractUi();
    }

    internal ExtractProfile ReadExtractProfile() => new(
        OutputMode: _extOutputMode.SelectedIndex == 1 ? OutputLocationMode.CustomDirectory : OutputLocationMode.NextToInput,
        CustomOutputDirectory: string.IsNullOrWhiteSpace(_extOutputDir.Text) ? null : _extOutputDir.Text.Trim(),
        ConflictPolicy: ConflictChoices[Math.Clamp(_extConflict.SelectedIndex, 0, ConflictChoices.Length - 1)]);

    internal void ApplyExtractProfile(ExtractProfile p)
    {
        _extSyncing = true;
        try
        {
            _extOutputMode.SelectedIndex = p.OutputMode == OutputLocationMode.CustomDirectory ? 1 : 0;
            _extOutputDir.Text = p.CustomOutputDirectory ?? "";
            _extConflict.SelectedIndex = Math.Max(0, Array.IndexOf(ConflictChoices, p.ConflictPolicy));
            bool custom = p.OutputMode == OutputLocationMode.CustomDirectory;
            _extOutputDir.Visible = _extBrowseDir.Visible = custom;
            _extOutputDir.Enabled = _extBrowseDir.Enabled = custom;
        }
        finally { _extSyncing = false; }
        RefreshExtractPlanPreview();
    }

    internal void AddExtractInputs(IEnumerable<string> paths)
    {
        foreach (string p in paths)
        {
            string full = Path.GetFullPath(p);
            if (!_extractInputs.Any(x => x.Equals(full, StringComparison.OrdinalIgnoreCase)))
                _extractInputs.Add(full);
        }
        RefreshExtractUi();
    }

    private void AddExtractArchivesDialog()
    {
        using var dlg = new OpenFileDialog { Title = "Vybrat ZIP archivy k rozbalení", Filter = "ZIP archivy (*.zip)|*.zip|Všechny soubory (*.*)|*.*", Multiselect = true, CheckFileExists = true };
        if (dlg.ShowDialog(FindForm()) == DialogResult.OK) AddExtractInputs(dlg.FileNames);
    }

    private void RemoveSelectedExtractInputs()
    {
        foreach (int idx in _extractList.SelectedIndices.Cast<int>().OrderByDescending(i => i))
            if (idx >= 0 && idx < _extractInputs.Count) _extractInputs.RemoveAt(idx);
        RefreshExtractUi();
    }

    private void RefreshExtractUi()
    {
        _extractList.BeginUpdate();
        try
        {
            _extractList.Items.Clear();
            foreach (string path in _extractInputs)
            {
                bool exists = File.Exists(path);
                string size = exists ? ArchiveNaming.FormatBytes(new FileInfo(path).Length) : "—";
                string cp = _extractCodePages.TryGetValue(path, out int page) ? $"CP{page}" : "Automaticky";
                _extractList.Items.Add(new ListViewItem([Path.GetFileName(path), size, path, exists ? cp : "Chybí"]));
            }
        }
        finally { _extractList.EndUpdate(); }
        UpdateActionButtons();
        RefreshExtractPlanPreview();
    }

    private void RefreshExtractPlanPreview()
    {
        if (_extractInputs.Count == 0)
        {
            _extPlanAndResult.Text = "Přidejte jeden nebo více ZIP archivů. Rozbalení vždy vytváří novou prázdnou cílovou složku na místním disku NTFS bez přepisování existujících souborů.";
            return;
        }
        var profile = ReadExtractProfile();
        var sb = new System.Text.StringBuilder();
        if (profile.OutputMode == OutputLocationMode.CustomDirectory
            && !ArchiveToolServices.IsValidNtfsDirectory(profile.CustomOutputDirectory, out string? why))
        {
            sb.AppendLine("CÍL BLOKOVÁN:").AppendLine("  • " + why);
            _extPlanAndResult.Text = sb.ToString();
            return;
        }
        sb.AppendLine($"Plán cílových složek ({_extractInputs.Count}):");
        foreach (string arch in _extractInputs)
        {
            string parent = profile.OutputMode == OutputLocationMode.CustomDirectory
                ? Path.GetFullPath(profile.CustomOutputDirectory!)
                : Path.GetDirectoryName(arch)!;
            string dest = Path.Combine(parent, Path.GetFileNameWithoutExtension(arch));
            bool ok = ArchiveToolServices.IsValidNtfsDirectory(parent, out string? err);
            sb.AppendLine(ok ? $"  • {Path.GetFileName(arch)} → {dest}" : $"  ! {Path.GetFileName(arch)} → BLOKOVÁNO: {err}");
        }
        _extPlanAndResult.Text = sb.ToString();
    }

    internal async Task<List<(string Archive, Result Result)>> RunExtractAsync()
    {
        var outcomes = new List<(string Archive, Result Result)>();
        if (_running || _extractInputs.Count == 0) return outcomes;
        var profile = ReadExtractProfile();
        var archiveSnapshots = _extractInputs.ToArray();

        if (profile.OutputMode == OutputLocationMode.CustomDirectory
            && !ArchiveToolServices.IsValidNtfsDirectory(profile.CustomOutputDirectory, out string? why))
        {
            foreach (string arch in archiveSnapshots)
                outcomes.Add((arch, new(Outcome.Rejected, profile.CustomOutputDirectory ?? arch, 0, 0, 0, TimeSpan.Zero, Problem.Unsupported, why)));
            RenderExtractOutcomes(outcomes);
            return outcomes;
        }

        _extOpenResult.Visible = false;
        _lastExtractOutput = null;

        string? customParent = profile.OutputMode == OutputLocationMode.CustomDirectory
            ? Path.GetFullPath(profile.CustomOutputDirectory!)
            : null;
        var cachedCodePages = new Dictionary<string, int>(_extractCodePages, StringComparer.OrdinalIgnoreCase);

        var executed = await RunJobAsync("Rozbalení ZIP archivů", 0, (ct, report) =>
        {
            var results = new List<(string Archive, Result Result)>(archiveSnapshots.Length);
            var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var resolvedPages = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < archiveSnapshots.Length; i++)
            {
                string arch = archiveSnapshots[i];
                string defaultTarget = customParent != null
                    ? Path.Combine(customParent, Path.GetFileNameWithoutExtension(arch))
                    : Path.Combine(Path.GetDirectoryName(arch) ?? "", Path.GetFileNameWithoutExtension(arch));

                if (ct.IsCancellationRequested)
                {
                    results.Add((arch, new(Outcome.Cancelled, defaultTarget, 0, 0, 0, TimeSpan.Zero, Problem.Cancelled,
                        "Neprovedeno (dávka byla zrušena před zahájením tohoto archivu).")));
                    continue;
                }

                report(Phase.Inspect, 0, i, $"Příprava {i + 1}/{archiveSnapshots.Length}: {Path.GetFileName(arch)}");
                ZipSession? session = null;
                try
                {
                    PrepareDelayHook?.Invoke(arch, ct);
                    ct.ThrowIfCancellationRequested();

                    int? cp = cachedCodePages.TryGetValue(arch, out int prev) ? prev : null;
                    try
                    {
                        session = ZipSession.Open(arch, codePage: cp, token: ct);
                    }
                    catch (ArchiveError ex) when (ex.Reason == Problem.EncodingRequired && cp == null)
                    {
                        int? picked = AskCodePageOnUiThread(arch, ct);
                        if (ct.IsCancellationRequested)
                        {
                            results.Add((arch, new(Outcome.Cancelled, defaultTarget, 0, 0, 0, TimeSpan.Zero, Problem.Cancelled,
                                "Zrušeno během výběru kódové stránky.")));
                            continue;
                        }
                        if (picked == null)
                        {
                            results.Add((arch, new(Outcome.Rejected, defaultTarget, 0, 0, 0, TimeSpan.Zero, Problem.EncodingRequired,
                                "Uživatel nepotvrdil kódovou stránku.")));
                            continue;
                        }
                        cp = picked;
                        resolvedPages[arch] = picked.Value;
                        session = ZipSession.Open(arch, codePage: cp, token: ct);
                    }

                    ct.ThrowIfCancellationRequested();
                    var plan = Extraction.Plan(session, customParent == null ? null : defaultTarget, null, profile.ConflictPolicy, reserved);

                    // Guard against extracting into a directory that contains another archive in the same batch
                    string normTarget = Path.GetFullPath(plan.Target).TrimEnd('\\') + "\\";
                    if (archiveSnapshots.Any(other => Path.GetFullPath(other).StartsWith(normTarget, StringComparison.OrdinalIgnoreCase)))
                    {
                        results.Add((arch, new(Outcome.Rejected, plan.Target, 0, 0, 0, TimeSpan.Zero, Problem.Conflict,
                            "Cílová složka koliduje se zdrojovým archivem v dávce.")));
                        continue;
                    }

                    if (plan.Skip)
                    {
                        results.Add((arch, new(Outcome.Skipped, plan.Target, 0, 0, 0, TimeSpan.Zero, Problem.Conflict,
                            "Cílová složka již existuje nebo koliduje v dávce (přeskočeno).")));
                        continue;
                    }

                    var res = plan.RunWithRecovery(_recovery, u => report(u.Phase, u.Bytes, u.Entries, $"Archiv {i + 1}/{archiveSnapshots.Length}"), ct);
                    results.Add((arch, res));
                }
                catch (OperationCanceledException)
                {
                    results.Add((arch, new(Outcome.Cancelled, defaultTarget, 0, 0, 0, TimeSpan.Zero, Problem.Cancelled,
                        "Zrušeno uživatelem během přípravy nebo rozbalování.")));
                }
                catch (ArchiveError ex)
                {
                    results.Add((arch, new(Outcome.Rejected, defaultTarget, 0, 0, 0, TimeSpan.Zero, ex.Reason, ex.Message)));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidDataException)
                {
                    results.Add((arch, new(Outcome.Failed, defaultTarget, 0, 0, 0, TimeSpan.Zero, Problem.Io, ex.Message)));
                }
                finally
                {
                    session?.Dispose();
                }
            }

            return (results, resolvedPages);
        }, pair => ClassifyBatchResults(pair.results.Select(x => x.Result).ToArray()));

        if (executed.results != null)
        {
            foreach (var kv in executed.resolvedPages) _extractCodePages[kv.Key] = kv.Value;
            outcomes.AddRange(executed.results);
        }

        RenderExtractOutcomes(outcomes);
        return outcomes;
    }

    private void RenderExtractOutcomes(List<(string Archive, Result Result)> outcomes)
    {
        int completed = outcomes.Count(x => x.Result.Status == Outcome.Completed);
        int partial = outcomes.Count(x => x.Result.Status == Outcome.Partial);
        int skipped = outcomes.Count(x => x.Result.Status == Outcome.Skipped);
        int rejected = outcomes.Count(x => x.Result.Status == Outcome.Rejected);
        int failed = outcomes.Count(x => x.Result.Status == Outcome.Failed);
        int cancelled = outcomes.Count(x => x.Result.Status == Outcome.Cancelled);

        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"Souhrn dávky ({outcomes.Count} vstupů): dokončeno {completed}, částečně {partial}, přeskočeno {skipped}, odmítnuto {rejected}, selhalo {failed}, zrušeno/neprovedeno {cancelled}");
        foreach (var (arch, r) in outcomes)
        {
            string label = r.Status == Outcome.Completed
                ? "Publikováno a dokončeno"
                : r.Status == Outcome.Partial
                    ? "Publikováno s nedokončeným zotavením"
                    : ArchiveNaming.OutcomeLabel(r.Status);
            sb.AppendLine($"  • {label} | {Path.GetFileName(arch)} → {r.Target}");
            if (r.Status is Outcome.Completed or Outcome.Partial)
            {
                _lastExtractOutput ??= r.CreatedPath;
                sb.AppendLine($"    Položek: {r.Entries:N0} | Rozbaleno: {ArchiveNaming.FormatBytes(r.OutputBytes)} | Čas: {r.Elapsed.TotalSeconds:0.##} s");
            }
            if (r.Reason != null || !string.IsNullOrEmpty(r.Detail))
                sb.AppendLine($"    Důvod: {ArchiveNaming.ProblemLabel(r.Reason)} {r.Detail}".TrimEnd());
        }
        _extPlanAndResult.Text = sb.ToString();
        _extOpenResult.Visible = _lastExtractOutput != null;
        _jobStatus.Text = $"Rozbalení dokončeno: {completed}/{outcomes.Count} dokončeno"
            + (partial > 0 ? $", {partial} částečně" : "")
            + (cancelled > 0 ? $", {cancelled} zrušeno" : "")
            + ".";
    }

    private void ThemeExtractPage()
    {
        _extractPage.BackColor = _tokens.Canvas;
        _extractProfiles.ApplyTheme(_tokens, _accent);
        _extractList.BackColor = _tokens.Raised; _extractList.ForeColor = _tokens.Text;
        _extPlanAndResult.BackColor = _tokens.Raised; _extPlanAndResult.ForeColor = _tokens.Text;
        foreach (var c in (FluentComboBox[])[_extOutputMode, _extConflict])
        { c.BackColor = _tokens.Raised; c.ForeColor = _tokens.Text; c.Accent = _accent; }
        _extOutputDir.BackColor = _tokens.Raised; _extOutputDir.ForeColor = _tokens.Text; _extOutputDir.Accent = _accent;
        foreach (var b in (FluentButton[])[_extAdd, _extRemove, _extClear, _extBrowseDir, _extractRun, _extOpenResult])
            b.ApplyTheme(_tokens, _accent);
    }
}
