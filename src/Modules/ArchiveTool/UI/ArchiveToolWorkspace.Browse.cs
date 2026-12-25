using System.Collections.Immutable;
using RadimHub.ArchiveProcessing;
using RadimHub.Controls;
using RadimHub.Modules.ArchiveTool.Data;

namespace RadimHub.Modules.ArchiveTool.UI;

internal sealed partial class ArchiveToolWorkspace
{
    private sealed record BrowseArchiveSnapshot(
        string Path,
        int? CodePage,
        long FileLength,
        DateTime LastWriteTimeUtc,
        ImmutableArray<Member> Entries);

    private sealed record BrowseRow(
        int? MemberId,
        string Name,
        string FullPath,
        bool Directory,
        long? Size,
        long? Packed,
        DateTime? ModifiedUtc,
        string Status);

    private BrowseArchiveSnapshot? _browseSessionInfo;
    private string _browseFolder = "";
    private List<BrowseRow> _browseRows = [];
    private int _browseSortColumn;
    private bool _browseSortDesc;

    private readonly FluentButton _browseOpenBtn = new() { Name = "SingularityBrowseOpen", Text = "Otevřít archiv…", Primary = true, Size = new(134, 32) };
    private readonly FluentButton _browseUpBtn = new() { Name = "SingularityBrowseUp", Text = "↑ Nahoru", Size = new(86, 32), Enabled = false };
    private readonly FluentTextBox _browseSearch = new() { Name = "SingularityBrowseSearch", Width = 200, PlaceholderText = "Hledat v archivu…" };
    private readonly FluentButton _browseExtractAll = new() { Name = "SingularityBrowseExtractAll", Text = "Rozbalit vše…", Size = new(118, 32), Enabled = false };
    private readonly FluentButton _browseExtractSel = new() { Name = "SingularityBrowseExtractSel", Text = "Rozbalit vybrané…", Size = new(146, 32), Enabled = false };
    private readonly FluentButton _browseVerify = new() { Name = "SingularityBrowseVerify", Text = "Ověřit archiv", Size = new(116, 32), Enabled = false };
    private readonly FluentButton _browseReveal = new() { Name = "SingularityBrowseReveal", Text = "Otevřít umístění", Size = new(132, 32), Enabled = false };
    private readonly Label _browseBreadcrumb = new() { Name = "SingularityBrowseBreadcrumb", Text = "Žádný otevřený archiv.", AutoSize = true, UseMnemonic = false, Dock = DockStyle.Top, Padding = new(0, 4, 0, 6) };
    private readonly TreeView _browseTree = new() { Name = "SingularityBrowseTree", Dock = DockStyle.Fill, HideSelection = false, BorderStyle = BorderStyle.FixedSingle };
    private readonly ListView _browseList = new() { Name = "SingularityBrowseList", Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = true, VirtualMode = true, AllowDrop = true };
    private readonly Label _browseFooter = new() { Name = "SingularityBrowseFooter", Text = "Prohlížení seznamu neověřuje integritu obsahu; pro ověření použijte Ověřit archiv.", AutoSize = true, UseMnemonic = false, Dock = DockStyle.Bottom, Padding = new(0, 6, 0, 0) };

    internal int BrowseVisibleRowCount => _browseRows.Count;
    internal bool BrowseStale { get; private set; }

    private void BuildBrowsePage()
    {
        var tools = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Padding = new(0, 0, 0, 6) };
        tools.Controls.AddRange([_browseOpenBtn, _browseUpBtn, _browseSearch, _browseExtractAll, _browseExtractSel, _browseVerify, _browseReveal]);

        _browseList.Columns.Add("Název", 220);
        _browseList.Columns.Add("Typ", 95);
        _browseList.Columns.Add("Velikost", 95);
        _browseList.Columns.Add("Komprimovaná", 105);
        _browseList.Columns.Add("Datum změny", 135);
        _browseList.Columns.Add("Cesta", 240);
        _browseList.Columns.Add("Stav", 100);

        var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        split.ColumnStyles.Add(new(SizeType.Absolute, 210));
        split.ColumnStyles.Add(new(SizeType.Percent, 100));
        split.Controls.Add(_browseTree, 0, 0);
        split.Controls.Add(_browseList, 1, 0);

        _browsePage.Controls.Add(split);
        _browsePage.Controls.Add(_browseBreadcrumb);
        _browsePage.Controls.Add(tools);
        _browsePage.Controls.Add(_browseFooter);

        _browseOpenBtn.Click += (_, _) => OpenBrowseDialog();
        _browseUpBtn.Click += (_, _) => NavigateBrowseUp();
        _browseSearch.TextChanged += (_, _) => RefreshBrowseRows();
        _browseTree.AfterSelect += (_, e) => { if (e.Node?.Tag is string folder) { _browseFolder = folder; RefreshBrowseRows(); } };
        _browseList.RetrieveVirtualItem += (_, e) => e.Item = CreateBrowseListItem(e.ItemIndex);
        _browseList.SelectedIndexChanged += (_, _) => UpdateActionButtons();
        _browseList.ColumnClick += (_, e) =>
        {
            if (_browseSortColumn == e.Column) _browseSortDesc = !_browseSortDesc;
            else { _browseSortColumn = e.Column; _browseSortDesc = false; }
            RefreshBrowseRows();
        };
        _browseList.DoubleClick += (_, _) =>
        {
            if (_browseList.SelectedIndices.Count != 1) return;
            int idx = _browseList.SelectedIndices[0];
            if (idx >= 0 && idx < _browseRows.Count && _browseRows[idx].Directory)
            {
                _browseFolder = _browseRows[idx].FullPath;
                RefreshBrowseRows();
            }
            // Never launch or temporarily extract files from inside an archive!
        };
        _browseList.DragEnter += (_, e) => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
        _browseList.DragDrop += (_, e) =>
        {
            var (accepted, _) = ArchiveNaming.FilterDrop(e.Data);
            if (accepted.FirstOrDefault(File.Exists) is { } file) _ = OpenArchiveInBrowserAsync(file);
        };

        _browseExtractAll.Click += (_, _) => _ = ExtractFromBrowseAsync(selectedOnly: false);
        _browseExtractSel.Click += (_, _) => _ = ExtractFromBrowseAsync(selectedOnly: true);
        _browseVerify.Click += (_, _) => _ = VerifyFromBrowseAsync();
        _browseReveal.Click += (_, _) => { if (_browseSessionInfo != null) OpenInExplorer(_browseSessionInfo.Path); };
    }

    private void OpenBrowseDialog()
    {
        if (_running) return;
        using var dlg = new OpenFileDialog { Title = "Otevřít ZIP archiv k prohlížení", Filter = "ZIP archivy (*.zip)|*.zip|Všechny soubory (*.*)|*.*", CheckFileExists = true };
        if (dlg.ShowDialog(FindForm()) == DialogResult.OK) _ = OpenArchiveInBrowserAsync(dlg.FileName);
    }

    /// <summary>
    /// Opens an archive off the UI thread through ITaskService to read its immutable metadata snapshot and immediately
    /// closes the file handle so the archive stays unlocked while browsing (AT-C-RV-03).
    /// </summary>
    internal async Task<bool> OpenArchiveInBrowserAsync(string archivePath, int? explicitCodePage = null)
    {
        if (_running) return false;
        string full = Path.GetFullPath(archivePath);
        _browseBreadcrumb.Text = $"Načítám archiv „{Path.GetFileName(full)}“…";

        var loaded = await RunJobAsync($"Otevření archivu {Path.GetFileName(full)}", 0, (ct, report) =>
        {
            int? cp = explicitCodePage;
            try
            {
                PrepareDelayHook?.Invoke(full, ct);
                ct.ThrowIfCancellationRequested();
                report(Phase.Inspect, 0, 0, Path.GetFileName(full));
                ImmutableArray<Member> entries;
                try
                {
                    using var session = ZipSession.Open(full, codePage: cp, token: ct);
                    entries = session.Entries;
                }
                catch (ArchiveError ex) when (ex.Reason == Problem.EncodingRequired && cp == null)
                {
                    cp = AskCodePageOnUiThread(full, ct);
                    if (ct.IsCancellationRequested)
                        return (Snapshot: (BrowseArchiveSnapshot?)null, Error: (string?)"Otevření bylo zrušeno.");
                    if (cp == null)
                        return (Snapshot: (BrowseArchiveSnapshot?)null, Error: (string?)"Otevření zrušeno: nebyla potvrzena kódová stránka.");
                    using var session = ZipSession.Open(full, codePage: cp, token: ct);
                    entries = session.Entries;
                }

                var fi = new FileInfo(full);
                return (Snapshot: (BrowseArchiveSnapshot?)new BrowseArchiveSnapshot(full, cp, fi.Length, fi.LastWriteTimeUtc, entries), Error: (string?)null);
            }
            catch (OperationCanceledException)
            {
                return (Snapshot: (BrowseArchiveSnapshot?)null, Error: (string?)"Otevření archivu bylo zrušeno.");
            }
            catch (Exception ex)
            {
                return (Snapshot: (BrowseArchiveSnapshot?)null, Error: (string?)$"Nelze otevřít archiv: {ex.Message}");
            }
        });

        if (IsDisposed) return false;
        if (loaded.Snapshot is { } snap)
        {
            _browseSessionInfo = snap;
            BrowseStale = false;
            _browseFolder = "";
            _browseSearch.Text = "";
            BuildBrowseTree(snap.Entries);
            RefreshBrowseRows();
            _browseReveal.Enabled = true;
            UpdateActionButtons();
            return true;
        }

        _browseSessionInfo = null;
        _browseRows.Clear();
        _browseList.VirtualListSize = 0;
        _browseTree.Nodes.Clear();
        _browseBreadcrumb.Text = loaded.Error ?? "Nelze otevřít archiv.";
        _browseReveal.Enabled = false;
        UpdateActionButtons();
        return false;
    }

    /// <summary>Verifies that the browsed archive has not changed on disk since its metadata snapshot was read.</summary>
    internal bool VerifyBrowseArchiveFresh()
    {
        if (_browseSessionInfo is not { } info) return false;
        if (!File.Exists(info.Path))
        {
            BrowseStale = true;
            _browseBreadcrumb.Text = $"ZASTARALÝ SEZNAM: Archiv „{Path.GetFileName(info.Path)}“ byl odstraněn nebo přesunut. Otevřete jej znovu.";
            return false;
        }
        var fi = new FileInfo(info.Path);
        if (fi.Length != info.FileLength || fi.LastWriteTimeUtc != info.LastWriteTimeUtc)
        {
            BrowseStale = true;
            _browseBreadcrumb.Text = $"ZASTARALÝ SEZNAM: Archiv „{Path.GetFileName(info.Path)}“ se na disku změnil. Pro bezpečnou operaci jej otevřete znovu.";
            return false;
        }
        BrowseStale = false;
        return true;
    }

    private void BuildBrowseTree(ImmutableArray<Member> entries)
    {
        _browseTree.BeginUpdate();
        try
        {
            _browseTree.Nodes.Clear();
            var rootNode = new TreeNode(Path.GetFileName(_browseSessionInfo!.Path)) { Tag = "" };
            var map = new Dictionary<string, TreeNode>(StringComparer.Ordinal) { [""] = rootNode };
            foreach (var e in entries)
            {
                string dirPath = e.Directory ? e.Name : (e.Name.LastIndexOf('/') is int p && p >= 0 ? e.Name[..p] : "");
                if (string.IsNullOrEmpty(dirPath) || map.ContainsKey(dirPath)) continue;
                string[] parts = dirPath.Split('/');
                string cur = "";
                TreeNode parent = rootNode;
                foreach (string part in parts)
                {
                    cur = cur.Length == 0 ? part : cur + "/" + part;
                    if (!map.TryGetValue(cur, out var node))
                    {
                        node = new TreeNode(part) { Tag = cur };
                        parent.Nodes.Add(node);
                        map[cur] = node;
                    }
                    parent = node;
                }
            }
            _browseTree.Nodes.Add(rootNode);
            rootNode.Expand();
            _browseTree.SelectedNode = rootNode;
        }
        finally { _browseTree.EndUpdate(); }
    }

    private void NavigateBrowseUp()
    {
        if (string.IsNullOrEmpty(_browseFolder)) return;
        int slash = _browseFolder.LastIndexOf('/');
        _browseFolder = slash >= 0 ? _browseFolder[..slash] : "";
        RefreshBrowseRows();
    }

    internal void RefreshBrowseRows()
    {
        _browseRows.Clear();
        if (_browseSessionInfo is not { } info)
        {
            _browseList.VirtualListSize = 0;
            _browseUpBtn.Enabled = false;
            return;
        }

        string filter = _browseSearch.Text.Trim();
        var seenImplicitDirs = new HashSet<string>(StringComparer.Ordinal);
        string prefix = _browseFolder.Length == 0 ? "" : _browseFolder + "/";

        if (filter.Length > 0)
        {
            foreach (var e in info.Entries)
            {
                if (!e.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
                string leaf = e.Name.LastIndexOf('/') is int p && p >= 0 ? e.Name[(p + 1)..] : e.Name;
                _browseRows.Add(new(e.Id, leaf, e.Name, e.Directory, e.Directory ? null : e.Size, e.Directory ? null : e.Packed, e.ModifiedUtc, "Neověřeno"));
            }
        }
        else
        {
            foreach (var e in info.Entries)
            {
                if (prefix.Length > 0 && !e.Name.StartsWith(prefix, StringComparison.Ordinal)) continue;
                string rel = e.Name[prefix.Length..];
                int slash = rel.IndexOf('/');
                if (slash >= 0)
                {
                    string childDirName = rel[..slash];
                    string childDirFull = prefix + childDirName;
                    if (seenImplicitDirs.Add(childDirFull))
                    {
                        var explicitDir = info.Entries.FirstOrDefault(x => x.Directory && x.Name == childDirFull);
                        _browseRows.Add(new(explicitDir?.Id, childDirName, childDirFull, true, null, null, explicitDir?.ModifiedUtc, "Neověřeno"));
                    }
                }
                else
                {
                    if (e.Directory && !seenImplicitDirs.Add(e.Name)) continue;
                    _browseRows.Add(new(e.Id, rel, e.Name, e.Directory, e.Directory ? null : e.Size, e.Directory ? null : e.Packed, e.ModifiedUtc, "Neověřeno"));
                }
            }
        }

        // Sort (directories first, then selected column)
        _browseRows.Sort((a, b) =>
        {
            int dirCmp = b.Directory.CompareTo(a.Directory);
            if (dirCmp != 0) return dirCmp;
            int cmp = _browseSortColumn switch
            {
                1 => string.Compare(ArchiveNaming.EntryTypeFromName(a.Name, a.Directory), ArchiveNaming.EntryTypeFromName(b.Name, b.Directory), StringComparison.CurrentCultureIgnoreCase),
                2 => (a.Size ?? -1).CompareTo(b.Size ?? -1),
                3 => (a.Packed ?? -1).CompareTo(b.Packed ?? -1),
                4 => Nullable.Compare(a.ModifiedUtc, b.ModifiedUtc),
                5 => string.Compare(a.FullPath, b.FullPath, StringComparison.OrdinalIgnoreCase),
                _ => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase)
            };
            return _browseSortDesc ? -cmp : cmp;
        });

        _browseList.VirtualListSize = _browseRows.Count;
        _browseList.Invalidate();
        _browseUpBtn.Enabled = !string.IsNullOrEmpty(_browseFolder);
        string cpInfo = info.CodePage is { } cp ? $" · CP{cp}" : "";
        _browseBreadcrumb.Text = $"{Path.GetFileName(info.Path)} / {(_browseFolder.Length == 0 ? "(kořen)" : _browseFolder)} · Zobrazeno {_browseRows.Count:N0} z {info.Entries.Length:N0} položek{cpInfo}";
        UpdateActionButtons();
    }

    private ListViewItem CreateBrowseListItem(int index)
    {
        if (index < 0 || index >= _browseRows.Count) return new ListViewItem(["", "", "", "", "", "", ""]);
        var r = _browseRows[index];
        return new ListViewItem([
            r.Name,
            ArchiveNaming.EntryTypeFromName(r.Name, r.Directory),
            r.Size is { } s ? ArchiveNaming.FormatBytes(s) : "—",
            r.Packed is { } p ? ArchiveNaming.FormatBytes(p) : "—",
            r.ModifiedUtc is { } dt ? dt.ToLocalTime().ToString("g") : "—",
            r.FullPath,
            r.Status
        ]);
    }

    internal async Task<Result?> ExtractFromBrowseAsync(bool selectedOnly, string? targetDirectory = null)
    {
        if (_running || _browseSessionInfo is not { } info) return null;
        if (!VerifyBrowseArchiveFresh()) return null;

        int[]? ids = null;
        if (selectedOnly)
        {
            var picked = new HashSet<int>();
            foreach (int idx in _browseList.SelectedIndices)
            {
                if (idx < 0 || idx >= _browseRows.Count) continue;
                var row = _browseRows[idx];
                if (row.MemberId is { } mid) picked.Add(mid);
                else if (row.Directory)
                {
                    string pref = row.FullPath + "/";
                    foreach (var m in info.Entries)
                        if (m.Name.StartsWith(pref, StringComparison.Ordinal)) picked.Add(m.Id);
                }
            }
            if (picked.Count == 0) return null;
            ids = [.. picked];
        }

        string destParent = targetDirectory ?? Path.GetDirectoryName(info.Path)!;
        if (targetDirectory == null)
        {
            using var dlg = new FolderBrowserDialog { Description = "Vyberte rodičovskou složku pro novou rozbalenou složku (NTFS)", SelectedPath = destParent, UseDescriptionForTitle = true };
            if (dlg.ShowDialog(FindForm()) != DialogResult.OK) return null;
            destParent = dlg.SelectedPath;
        }
        if (!ArchiveToolServices.IsValidNtfsDirectory(destParent, out string? why))
        {
            _browseFooter.Text = $"Nelze rozbalit: {why}";
            return null;
        }

        string target = Path.Combine(destParent, Path.GetFileNameWithoutExtension(info.Path));
        var res = await RunJobAsync(selectedOnly ? "Výběrové rozbalení ZIP" : "Rozbalení ZIP", 0, (ct, report) =>
        {
            using var session = ZipSession.Open(info.Path, codePage: info.CodePage, token: ct);
            var plan = Extraction.Plan(session, target, ids, Conflict.Number);
            return plan.RunWithRecovery(_recovery, u => report(u.Phase, u.Bytes, u.Entries, null), ct);
        }, ClassifySingleResult);

        if (res != null)
        {
            string note = selectedOnly ? " (výběrové rozbalení neověřuje zbytek archivu)" : "";
            _browseFooter.Text = $"{ArchiveNaming.OutcomeLabel(res.Status)}: {res.Target} · {res.Entries:N0} pol. · {ArchiveNaming.FormatBytes(res.OutputBytes)}{note}";
        }
        return res;
    }

    internal async Task<Verified?> VerifyFromBrowseAsync()
    {
        if (_running || _browseSessionInfo is not { } info) return null;
        if (!VerifyBrowseArchiveFresh()) return null;

        var verified = await RunJobAsync("Ověření archivu", info.Entries.Sum(e => e.Size), (ct, report) =>
        {
            using var session = ZipSession.Open(info.Path, codePage: info.CodePage, token: ct);
            return session.Verify(u => report(u.Phase, u.Bytes, u.Entries, null), ct);
        });

        if (verified != null)
            _browseFooter.Text = $"Ověřeno: {verified.Entries:N0} položek, {ArchiveNaming.FormatBytes(verified.Bytes)} (CRC32 a rozbalené délky sedí; nejedná se o kryptografickou autenticitu).";
        return verified;
    }

    private void ThemeBrowsePage()
    {
        _browsePage.BackColor = _tokens.Canvas;
        _browseBreadcrumb.ForeColor = _tokens.Text;
        _browseFooter.ForeColor = _tokens.Muted;
        _browseTree.BackColor = _tokens.Raised; _browseTree.ForeColor = _tokens.Text;
        _browseList.BackColor = _tokens.Raised; _browseList.ForeColor = _tokens.Text;
        _browseSearch.BackColor = _tokens.Raised; _browseSearch.ForeColor = _tokens.Text; _browseSearch.Accent = _accent;
        foreach (var b in (FluentButton[])[_browseOpenBtn, _browseUpBtn, _browseExtractAll, _browseExtractSel, _browseVerify, _browseReveal])
            b.ApplyTheme(_tokens, _accent);
    }
}
