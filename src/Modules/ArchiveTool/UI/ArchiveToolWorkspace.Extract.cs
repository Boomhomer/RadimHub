using RadimHub.ArchiveProcessing;
using RadimHub.Controls;
using RadimHub.Modules.ArchiveTool.Data;

namespace RadimHub.Modules.ArchiveTool.UI;

internal sealed partial class ArchiveToolWorkspace
{
    private readonly List<string> _extractInputs = [];
    private readonly Dictionary<string, int> _extractCodePages = new(StringComparer.OrdinalIgnoreCase);
    private ProfileBar<ExtractProfile> _extractProfiles = null!;
    private readonly ArchiveTable _extractTable = new("SingularityExtractList", "Archivy k rozbalení", false, false,
        new("Archiv", 150, 3), new("Velikost", 100, Right: true, Tone: Tone.Muted), new("Cesta", 110, 4, Tone: Tone.Muted), new("Kódování názvů", 134, State: true))
    {
        PromptTitle = "Přetáhněte sem archivy ZIP",
        PromptNote = "Rozbaluje se vždy do nové prázdné složky na místním disku NTFS. Existující soubory se nepřepisují.",
        More = "Další archivy ZIP sem můžete přetáhnout.",
        PromptButtons = [new("SingularityExtAddFirst", "Přidat archivy…", ArchiveIcons.AddArchives)]
    };
    private readonly IconButton _extAdd = new("SingularityExtAdd", "Přidat", ArchiveIcons.AddArchives) { KeepCaption = true };
    private readonly IconButton _extRemove = new("SingularityExtRemove", "Odebrat", ArchiveIcons.Remove);
    private readonly IconButton _extClear = new("SingularityExtClear", "Vyprázdnit", ArchiveIcons.Clear);

    private readonly ChoicePair _extOutputMode = new("SingularityExtOutputMode", "Cíl", "Nová složka vedle archivu", "Podsložka ve vlastní složce");
    private readonly PathField _extOutput = new("SingularityExtOutputDir", "SingularityExtBrowseDir", "Vlastní složka (NTFS)…");
    private readonly FluentComboBox _extConflict = new() { Name = "SingularityExtConflict", DropDownStyle = ComboBoxStyle.DropDownList };

    private bool _extSyncing;

    private void BuildExtractPage()
    {
        foreach (var c in ConflictChoices) _extConflict.Items.Add(ArchiveNaming.ConflictLabel(c));
        _extConflict.SelectedIndex = 0;

        _extractProfiles = new ProfileBar<ExtractProfile>("SingularityExt", _services.ExtractStore, ReadExtractProfile, ApplyExtractProfile);

        var panel = new SettingsPanel("SingularityExtSettings");
        panel.Add(_extractProfiles, below: 0);
        panel.Section("Cíl");
        panel.Add(_extOutputMode, below: 8);
        panel.Add(_extOutput);
        panel.Add(_extConflict, "Když už složka existuje");
        panel.Hint("Rozbaluje se vždy do nové složky. Existující soubory se nepřepisují.", 44);

        _extractPage = new ArchivePage("SingularityExt", "Rozbalit", _extractTable,
            new("SingularityExtractRun", "Rozbalit archivy", ArchiveIcons.Extract), [_extAdd, _extRemove, _extClear], panel).Finish();

        _extAdd.Click += (_, _) => AddExtractInputs(PickArchives("Vybrat ZIP archivy k rozbalení"));
        _extractTable.PromptButtons[0].Click += (_, _) => AddExtractInputs(PickArchives("Vybrat ZIP archivy k rozbalení"));
        _extractTable.List.SelectedIndexChanged += (_, _) => UpdateActionButtons();
        _extRemove.Click += (_, _) => { RemoveSelected(_extractTable, _extractInputs); RefreshExtractUi(); };
        _extClear.Click += (_, _) => { _extractInputs.Clear(); _extractCodePages.Clear(); RefreshExtractUi(); };
        _extOutput.Pick.Click += (_, _) => BrowseFolderInto(_extOutput.Box);
        _extractPage.Main.Click += (_, _) => _ = RunExtractAsync();
        _extractPage.Card.Open.Click += (_, _) => { if (_extractPage.Card.Content.OpenPath is { } path) OpenInExplorer(path); };
        AcceptDrop(_extractPage, data =>
        {
            var (archives, rejected) = DroppedArchives(data);
            if (archives.Length > 0) AddExtractInputs(archives);
            ShowRejected(_extractPage.Card, rejected);
        });

        EventHandler onChange = (_, _) =>
        {
            if (_extSyncing) return;
            _extOutput.Visible = _extOutput.Enabled = _extOutputMode.SelectedIndex == 1;
            _extractProfiles.NotifyFormChanged();
            RefreshExtractPlanPreview();
        };
        _extOutputMode.SelectedIndexChanged += onChange;
        _extOutput.Box.TextChanged += onChange;
        _extConflict.SelectedIndexChanged += onChange;

        _extOutput.Visible = _extOutput.Enabled = _extOutputMode.SelectedIndex == 1;
    }

    internal ExtractProfile ReadExtractProfile() => new(
        OutputMode: _extOutputMode.SelectedIndex == 1 ? OutputLocationMode.CustomDirectory : OutputLocationMode.NextToInput,
        CustomOutputDirectory: string.IsNullOrWhiteSpace(_extOutput.Box.Text) ? null : _extOutput.Box.Text.Trim(),
        ConflictPolicy: ConflictChoices[Math.Clamp(_extConflict.SelectedIndex, 0, ConflictChoices.Length - 1)]);

    internal void ApplyExtractProfile(ExtractProfile p)
    {
        _extSyncing = true;
        try
        {
            _extOutputMode.SelectedIndex = p.OutputMode == OutputLocationMode.CustomDirectory ? 1 : 0;
            _extOutput.Box.Text = p.CustomOutputDirectory ?? "";
            _extConflict.SelectedIndex = Math.Max(0, Array.IndexOf(ConflictChoices, p.ConflictPolicy));
            _extOutput.Visible = _extOutput.Enabled = p.OutputMode == OutputLocationMode.CustomDirectory;
        }
        finally { _extSyncing = false; }
        RefreshExtractPlanPreview();
    }

    internal void AddExtractInputs(IEnumerable<string> paths)
    {
        AddPaths(_extractInputs, paths);
        RefreshExtractUi();
    }

    private void RefreshExtractUi()
    {
        ShowExtractRows();
        _extractPage.Subtitle = _extractInputs.Count == 0 ? "žádné archivy" : Czech.Archives(_extractInputs.Count);
        UpdateActionButtons();
        RefreshExtractPlanPreview();
    }

    private void ShowExtractRows() => _extractTable.SetRows(_extractInputs.Select(path =>
    {
        bool exists = File.Exists(path);
        string cp = _extractCodePages.TryGetValue(path, out int page) ? $"CP{page}" : "Automaticky";
        return new ListViewItem([Path.GetFileName(path), exists ? ArchiveNaming.FormatBytes(new FileInfo(path).Length) : "—", path, exists ? cp : "Chybí"])
        {
            ToolTipText = path,
            Tag = new RowLook(ArchiveIcons.Archive, State: exists ? Tone.Text : Tone.Error, StateIcon: exists ? null : ArchiveIcons.Failed)
        };
    }));

    private void RefreshExtractPlanPreview()
    {
        if (_extractPage is null) return; // the profile is applied while the page is being built
        _extractPage.Card.Show(ExtractPlanCard());
    }

    private CardContent ExtractPlanCard()
    {
        if (_extractInputs.Count == 0)
            return new(CardState.Idle, "Zatím není co rozbalit", "Přidejte jeden nebo více archivů ZIP tlačítkem nebo přetažením.", ArchiveIcons.Folder);
        var profile = ReadExtractProfile();
        if (profile.OutputMode == OutputLocationMode.CustomDirectory
            && !ArchiveToolServices.IsValidNtfsDirectory(profile.CustomOutputDirectory, out string? why))
            return new(CardState.Blocked, "Do zvoleného cíle nejde rozbalit", why ?? "");

        var lines = new List<CardLine>();
        int allowed = 0;
        foreach (string arch in _extractInputs)
        {
            string parent = profile.OutputMode == OutputLocationMode.CustomDirectory
                ? Path.GetFullPath(profile.CustomOutputDirectory!)
                : Path.GetDirectoryName(arch)!;
            string dest = Path.Combine(parent, Path.GetFileNameWithoutExtension(arch));
            if (ArchiveToolServices.IsValidNtfsDirectory(parent, out string? err))
            {
                allowed++;
                lines.Add(new(_extractInputs.Count == 1 ? dest : $"{Path.GetFileName(arch)} → {dest}", ArchiveIcons.Folder));
            }
            else lines.Add(new($"{Path.GetFileName(arch)}: cíl je zablokovaný. {err}", ArchiveIcons.Attention, Tone.Error));
        }
        string title = $"{Czech.Form(allowed, "Vznikne", "Vzniknou", "Vznikne")} {Czech.Count(allowed, "nová složka", "nové složky", "nových složek")}";
        if (allowed == 0) return new(CardState.Blocked, "Do zvoleného cíle nejde rozbalit") { Lines = lines };
        return lines.Count == 1 ? new(CardState.Plan, title, lines[0].Text, ArchiveIcons.Folder) : new(CardState.Plan, title, "", ArchiveIcons.Folder) { Lines = lines };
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
        }, pair => ClassifyBatchResults(pair.results.Select(x => x.Result).ToArray()), owner: _extractPage);

        if (executed.results == null) return outcomes; // the card already says why
        foreach (var kv in executed.resolvedPages) _extractCodePages[kv.Key] = kv.Value;
        if (executed.resolvedPages.Count > 0) ShowExtractRows();
        outcomes.AddRange(executed.results);

        RenderExtractOutcomes(outcomes);
        return outcomes;
    }

    private void RenderExtractOutcomes(List<(string Archive, Result Result)> outcomes) => _extractPage.Card.Show(ExtractResultCard(outcomes));

    private static CardContent ExtractResultCard(List<(string Archive, Result Result)> outcomes)
    {
        static string Label(Result r) => r.Status switch
        {
            Outcome.Completed => "Dokončeno",
            Outcome.Partial => "Rozbaleno s nedokončeným zotavením",
            _ => ArchiveNaming.OutcomeLabel(r.Status)
        };
        static string Detail(Result r) => Join(" · ",
            r.Status is Outcome.Completed or Outcome.Partial ? $"{Czech.Items(r.Entries)} · {ArchiveNaming.FormatBytes(r.OutputBytes)} · {r.Elapsed.TotalSeconds:0.##} s" : "",
            Reason(r));
        string? open = outcomes.Select(x => x.Result.CreatedPath).FirstOrDefault(p => p is not null);
        if (outcomes.Count == 1)
        {
            var (arch, r) = outcomes[0];
            return new(StateOf(r.Status), $"{Label(r)}: {Path.GetFileName(arch)}", Join("\n", Detail(r), r.Target)) { OpenPath = open };
        }
        Result[] results = [.. outcomes.Select(x => x.Result)];
        return new(BatchState(results), $"Dokončeno {results.Count(r => r.Status == Outcome.Completed)} {Czech.From(results.Length)} archivů", Counts(results))
        {
            OpenPath = open,
            Lines = [.. outcomes.Select(x => ResultLine(x.Result, $"{Label(x.Result)}: {Path.GetFileName(x.Archive)} → {x.Result.Target}", Detail(x.Result)))]
        };
    }
}
