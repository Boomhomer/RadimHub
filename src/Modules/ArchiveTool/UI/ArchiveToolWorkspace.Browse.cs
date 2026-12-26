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
        DateTime? ModifiedUtc);

    private BrowseArchiveSnapshot? _browseSessionInfo;
    private string _browseFolder = "";
    private List<BrowseRow> _browseRows = [];
    private int _browseSortColumn;
    private bool _browseSortDesc;

    private const string NotVerified = "Obsah archivu zatím není ověřený.";
    /// <summary>The last known fact about the open archive, kept while the selection changes.</summary>
    private string _browseFact = NotVerified;
    private readonly Dictionary<string, TreeNode> _browseNodes = new(StringComparer.Ordinal);

    private readonly IconButton _browseReveal = new("SingularityBrowseReveal", "Otevřít umístění", ArchiveIcons.OpenFolder);
    private readonly IconButton _browseOpenBtn = new("SingularityBrowseOpen", "Otevřít archiv…", ArchiveIcons.AddArchives) { KeepCaption = true };
    private IconButton _browsePrompt => _browseTable.PromptButtons[0];
    private readonly IconButton _browseVerify = new("SingularityBrowseVerify", "Ověřit archiv", ArchiveIcons.Verify);
    private readonly IconButton _browseExtractAll = new("SingularityBrowseExtractAll", "Rozbalit vše…", ArchiveIcons.Extract);
    private readonly ArchiveTree _browseTree = new() { Name = "SingularityBrowseTree" };
    private readonly BrowseBar _browseBar = new();
    private FluentTextBox _browseSearch => _browseBar.Search;
    private readonly ArchiveTable _browseTable = new("SingularityBrowseList", "Obsah archivu", true, false,
        new("Název", 140, 4), new("Typ", 104, Drop: 3, Tone: Tone.Muted), new("Velikost", 94, Right: true, Tone: Tone.Muted),
        new("Komprimovaná", 122, Drop: 2, Right: true, Tone: Tone.Muted), new("Změněno", 138, Drop: 4, Tone: Tone.Muted), new("Cesta", 110, 3, Drop: 1, Tone: Tone.Muted))
    {
        PromptTitle = "Přetáhněte sem archiv ZIP",
        PromptNote = "Obsah se jen zobrazí, nic se nerozbaluje.",
        PromptButtons = [new("SingularityBrowseOpenFirst", "Otevřít archiv…", ArchiveIcons.AddArchives)]
    };

    internal int BrowseVisibleRowCount => _browseRows.Count;
    internal bool BrowseStale { get; private set; }

    private void BuildBrowsePage()
    {
        _browsePage = new ArchivePage("SingularityBrowse", "Prohlížet", _browseTable,
            new("SingularityBrowseExtractSel", "Rozbalit vybrané…", ArchiveIcons.Extract), [_browseReveal, _browseOpenBtn], null)
        { More = [_browseVerify, _browseExtractAll], Bar = _browseBar, Tree = _browseTree }.Finish();

        _browseOpenBtn.Click += (_, _) => OpenBrowseDialog();
        _browsePrompt.Click += (_, _) => OpenBrowseDialog();
        _browseBar.Up.Click += (_, _) => NavigateBrowseUp();
        _browseSearch.TextChanged += (_, _) => RefreshBrowseRows();
        _browseTree.AfterSelect += (_, e) => { if (e.Node?.Tag is string folder && folder != _browseFolder) { _browseFolder = folder; RefreshBrowseRows(); } };
        var list = _browseTable.List;
        list.RetrieveVirtualItem += (_, e) => e.Item = CreateBrowseListItem(e.ItemIndex);
        list.SelectedIndexChanged += (_, _) => BrowseSelectionChanged();
        list.VirtualItemsSelectionRangeChanged += (_, _) => BrowseSelectionChanged();
        _browseTable.HeaderClicked += column =>
        {
            if (_browseSortColumn == column) _browseSortDesc = !_browseSortDesc;
            else { _browseSortColumn = column; _browseSortDesc = false; }
            RefreshBrowseRows();
        };
        list.ItemActivate += (_, _) =>
        {
            if (list.SelectedIndices.Count != 1) return;
            int idx = list.SelectedIndices[0];
            if (idx >= 0 && idx < _browseRows.Count && _browseRows[idx].Directory) OpenBrowseFolder(_browseRows[idx].FullPath);
            // Never launch or temporarily extract files from inside an archive!
        };
        AcceptDrop(_browsePage, data =>
        {
            var (archives, rejected) = DroppedArchives(data);
            if (archives.Length > 0) _ = OpenArchiveInBrowserAsync(archives[0]);
            else ShowRejected(_browsePage.Card, rejected);
        });

        _browseExtractAll.Click += (_, _) => _ = ExtractFromBrowseAsync(selectedOnly: false);
        _browsePage.Main.Click += (_, _) => _ = ExtractFromBrowseAsync(selectedOnly: true);
        _browseVerify.Click += (_, _) => _ = VerifyFromBrowseAsync();
        _browseReveal.Click += (_, _) => { if (_browseSessionInfo != null) OpenInExplorer(_browseSessionInfo.Path); };
    }

    private void BrowseSelectionChanged()
    {
        if (_browseSessionInfo is null || _running) return;
        ShowBrowseCard();
        UpdateActionButtons();
    }

    /// <summary>What is selected and what is known about the archive.</summary>
    private void ShowBrowseCard()
    {
        if (_browseSessionInfo is not { } info)
        {
            _browsePage.Card.Show(new(CardState.Idle, "Žádný otevřený archiv", "Prohlížení obsah nemění a nic nerozbaluje.", ArchiveIcons.Browse));
            return;
        }
        int selected = _browseTable.List.SelectedIndices.Count;
        string title = selected == 0 ? "Nic není vybrané" : $"{Czech.Form(selected, "Vybrána", "Vybrány", "Vybráno")} {Czech.Items(selected)}";
        _browsePage.Card.Show(new(BrowseStale ? CardState.Blocked : CardState.Plan, title, _browseFact, ArchiveIcons.File)
        { Tip = $"{info.Path}\nProhlížení seznamu neověřuje integritu obsahu; pro ověření použijte Ověřit archiv." });
    }

    private async void OpenBrowseDialog()
    {
        if (_running || PickArchives("Otevřít ZIP archiv k prohlížení", many: false) is not [var file]) return;
        bool opened = await OpenArchiveInBrowserAsync(file);
        // The used button was disabled for a while and lost the focus; the opened list is the next step.
        if (!IsDisposed && _page == PageKind.Browse) ((Control)(opened && _browseTable.Count > 0 ? _browseTable.List : _browseOpenBtn)).Focus();
    }

    /// <summary>
    /// Opens an archive off the UI thread through ITaskService to read its immutable metadata snapshot and immediately
    /// closes the file handle so the archive stays unlocked while browsing (AT-C-RV-03).
    /// </summary>
    internal async Task<bool> OpenArchiveInBrowserAsync(string archivePath, int? explicitCodePage = null)
    {
        if (_running) return false;
        string full = Path.GetFullPath(archivePath);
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
        }, owner: _browsePage);

        if (IsDisposed) return false;
        if (loaded.Snapshot is { } snap)
        {
            _browseSessionInfo = snap;
            BrowseStale = false;
            _browseFact = NotVerified;
            _browseFolder = "";
            _browseSearch.Text = "";
            BuildBrowseTree(snap.Entries);
            RefreshBrowseRows();
            return true;
        }

        _browseSessionInfo = null;
        BrowseStale = false;
        _browseTree.Nodes.Clear();
        _browseNodes.Clear();
        RefreshBrowseRows();
        if (loaded.Error is { } error)
            _browsePage.Card.Show(new(error.Contains("zruš", StringComparison.OrdinalIgnoreCase) ? CardState.Cancelled : CardState.Failed, $"Archiv „{Path.GetFileName(full)}“ není otevřený", error));
        return false;
    }

    /// <summary>Verifies that the browsed archive has not changed on disk since its metadata snapshot was read.</summary>
    internal bool VerifyBrowseArchiveFresh()
    {
        if (_browseSessionInfo is not { } info) return false;
        if (!File.Exists(info.Path))
        {
            BrowseStale = true;
            ShowBrowseProblem("Seznam je zastaralý", $"Archiv „{Path.GetFileName(info.Path)}“ byl odstraněn nebo přesunut. Otevřete jej znovu.");
            return false;
        }
        var fi = new FileInfo(info.Path);
        if (fi.Length != info.FileLength || fi.LastWriteTimeUtc != info.LastWriteTimeUtc)
        {
            BrowseStale = true;
            ShowBrowseProblem("Seznam je zastaralý", $"Archiv „{Path.GetFileName(info.Path)}“ se na disku změnil. Pro bezpečnou operaci jej otevřete znovu.");
            return false;
        }
        BrowseStale = false;
        return true;
    }

    private void ShowBrowseProblem(string title, string detail)
    {
        if (BrowseStale) _browseFact = detail;
        _browsePage.Card.Show(new(CardState.Blocked, title, detail));
    }

    private void BuildBrowseTree(ImmutableArray<Member> entries)
    {
        _browseTree.BeginUpdate();
        try
        {
            _browseTree.Nodes.Clear();
            _browseNodes.Clear();
            var rootNode = new TreeNode(Path.GetFileName(_browseSessionInfo!.Path)) { Tag = "" };
            var map = _browseNodes;
            map[""] = rootNode;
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
        OpenBrowseFolder(slash >= 0 ? _browseFolder[..slash] : "");
    }

    /// <summary>Goes to a folder of the archive; the tree follows. A search looks through the whole archive, so it ends.</summary>
    internal void OpenBrowseFolder(string folder)
    {
        _browseFolder = folder;
        if (_browseSearch.TextLength > 0) _browseSearch.Text = ""; // refreshes the rows as well
        if (_browseNodes.TryGetValue(folder, out var node)) { node.EnsureVisible(); _browseTree.SelectedNode = node; }
        RefreshBrowseRows();
    }

    internal void RefreshBrowseRows()
    {
        _browseTable.List.SelectedIndices.Clear();
        _browseRows.Clear();
        _browsePage.Loaded = _browseSessionInfo is not null;
        if (_browseSessionInfo is not { } info)
        {
            _browseTable.SetVirtualCount(0);
            _browsePage.Subtitle = "";
            ShowBrowseCard();
            UpdateActionButtons();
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
                _browseRows.Add(new(e.Id, leaf, e.Name, e.Directory, e.Directory ? null : e.Size, e.Directory ? null : e.Packed, e.ModifiedUtc));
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
                        _browseRows.Add(new(explicitDir?.Id, childDirName, childDirFull, true, null, null, explicitDir?.ModifiedUtc));
                    }
                }
                else
                {
                    if (e.Directory && !seenImplicitDirs.Add(e.Name)) continue;
                    _browseRows.Add(new(e.Id, rel, e.Name, e.Directory, e.Directory ? null : e.Size, e.Directory ? null : e.Packed, e.ModifiedUtc));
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

        _browseTable.SetVirtualCount(_browseRows.Count);
        _browseTable.ShowSort(_browseSortColumn, _browseSortDesc);
        _browseBar.Up.Enabled = !string.IsNullOrEmpty(_browseFolder);
        string cpInfo = info.CodePage is { } cp ? $" · CP{cp}" : "";
        string where = filter.Length > 0 ? "celý archiv" : _browseFolder.Replace("/", " › ");
        _browseBar.Path = $"{Path.GetFileName(info.Path)}{(where.Length > 0 ? " › " + where : "")} · zobrazeno {_browseRows.Count:N0} {Czech.From(info.Entries.Length)} položek{cpInfo}";
        _browsePage.Subtitle = info.Path;
        ShowBrowseCard();
        UpdateActionButtons();
    }

    private ListViewItem CreateBrowseListItem(int index)
    {
        if (index < 0 || index >= _browseRows.Count) return new ListViewItem(["", "", "", "", "", ""]);
        var r = _browseRows[index];
        string type = ArchiveNaming.EntryTypeFromName(r.Name, r.Directory), size = r.Size is { } s ? ArchiveNaming.FormatBytes(s) : "—",
            packed = r.Packed is { } p ? ArchiveNaming.FormatBytes(p) : "—", changed = r.ModifiedUtc is { } dt ? dt.ToLocalTime().ToString("g") : "—";
        return new ListViewItem([r.Name, type, size, packed, changed, r.FullPath])
        {
            // A narrow window hides some columns, the tip has all of them.
            ToolTipText = r.Directory ? r.FullPath : $"{r.FullPath}\n{type} · {size} · komprimovaná {packed} · změněno {changed}",
            Tag = new RowLook(r.Directory ? ArchiveIcons.Folder : ArchiveIcons.File, r.Directory ? Tone.Accent : Tone.Muted)
        };
    }

    internal async Task<Result?> ExtractFromBrowseAsync(bool selectedOnly, string? targetDirectory = null)
    {
        if (_running || _browseSessionInfo is not { } info) return null;
        if (!VerifyBrowseArchiveFresh()) return null;

        int[]? ids = null;
        if (selectedOnly)
        {
            var picked = new HashSet<int>();
            foreach (int idx in _browseTable.List.SelectedIndices)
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
            _browsePage.Card.Show(new(CardState.Blocked, "Sem nejde rozbalit", why ?? ""));
            return null;
        }

        string target = Path.Combine(destParent, Path.GetFileNameWithoutExtension(info.Path));
        var res = await RunJobAsync(selectedOnly ? "Výběrové rozbalení ZIP" : "Rozbalení ZIP", 0, (ct, report) =>
        {
            using var session = ZipSession.Open(info.Path, codePage: info.CodePage, token: ct);
            var plan = Extraction.Plan(session, target, ids, Conflict.Number);
            return plan.RunWithRecovery(_recovery, u => report(u.Phase, u.Bytes, u.Entries, null), ct);
        }, ClassifySingleResult, owner: _browsePage);

        if (res != null)
        {
            string note = selectedOnly ? " Výběrové rozbalení neověřuje zbytek archivu." : "";
            _browsePage.Card.Show(new(StateOf(res.Status), $"{ArchiveNaming.OutcomeLabel(res.Status)}: {Path.GetFileName(res.Target)}",
                Join("\n", $"{Czech.Items(res.Entries)} · {ArchiveNaming.FormatBytes(res.OutputBytes)}{(note.Length > 0 ? "." + note : "")}", Reason(res), res.Target)));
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
        }, owner: _browsePage);

        if (verified != null)
        {
            _browseFact = $"Ověřeno: {Czech.Items(verified.Entries)}, {ArchiveNaming.FormatBytes(verified.Bytes)}. CRC32 a rozbalené délky sedí; nejde o kryptografickou autenticitu.";
            _browsePage.Card.Show(new(CardState.Done, "Archiv je ověřený", _browseFact));
        }
        return verified;
    }

    private void ThemeBrowsePage()
    {
        _browseBar.ApplyTheme(_look);
        _browseTree.ApplyTheme(_look);
    }
}

/// <summary>The row above the opened archive: up, where the list is and the search.</summary>
internal sealed class BrowseBar : Control
{
    private ArchiveLook _look = new(true);
    private readonly ToolTip _tips = new();
    public IconButton Up { get; } = new("SingularityBrowseUp", "O složku výš", ArchiveIcons.Up, iconOnly: true) { TabIndex = 0, Enabled = false };
    public FluentTextBox Search { get; } = new() { Name = "SingularityBrowseSearch", PlaceholderText = "Hledat v archivu…", AccessibleName = "Hledat v archivu", TabIndex = 1 };

    public BrowseBar()
    {
        Name = "SingularityBrowseBreadcrumb";
        DoubleBuffered = true;
        ResizeRedraw = true;
        SetStyle(ControlStyles.Selectable, false);
        Controls.AddRange([Up, Search]);
        _tips.SetToolTip(Up, Up.Caption);
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public string Path { get; set { field = value; AccessibleName = value; _tips.SetToolTip(this, value); Invalidate(); } } = "";

    public void ApplyTheme(ArchiveLook look)
    {
        _look = look;
        BackColor = look.Tokens.Canvas;
        ForeColor = look.Tokens.Text;
        look.Apply(Up);
        look.Apply(Search);
        Invalidate(true);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (Search is null) return;
        Up.SetBounds(0, 0, Height, Height);
        int width = Math.Min(LogicalToDeviceUnits(240), Width / 3);
        Search.SetBounds(Width - width, 0, width, Height);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        int left = Up.Right + LogicalToDeviceUnits(10);
        TextRenderer.DrawText(e.Graphics, Path, Font, new Rectangle(left, 0, Math.Max(1, Search.Left - left - LogicalToDeviceUnits(12)), Height), _look.Tokens.Muted,
            TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
    }

    protected override void Dispose(bool disposing) { if (disposing) _tips.Dispose(); base.Dispose(disposing); }
}

/// <summary>The folders of the archive in the colours of the module; in high contrast the system draws them.</summary>
internal sealed class ArchiveTree : Panel
{
    private readonly TreeView _tree = new() { AccessibleName = "Složky archivu", BorderStyle = BorderStyle.None, HideSelection = false, ShowLines = false, FullRowSelect = true, ShowNodeToolTips = true, DrawMode = TreeViewDrawMode.OwnerDrawAll };
    private ArchiveLook _look = new(true);

    public ArchiveTree()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        Controls.Add(_tree);
        _tree.DrawNode += Draw;
        _tree.HandleCreated += (_, _) => _look.ScrollBars(_tree);
        _tree.GotFocus += (_, _) => _tree.Invalidate();
        _tree.LostFocus += (_, _) => _tree.Invalidate();
    }

    public TreeNodeCollection Nodes => _tree.Nodes;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public TreeNode? SelectedNode { get => _tree.SelectedNode; set => _tree.SelectedNode = value; }
    public event TreeViewEventHandler? AfterSelect { add => _tree.AfterSelect += value; remove => _tree.AfterSelect -= value; }
    public void BeginUpdate() => _tree.BeginUpdate();
    public void EndUpdate() => _tree.EndUpdate();

    public void ApplyTheme(ArchiveLook look)
    {
        _look = look;
        BackColor = _tree.BackColor = look.Tokens.Canvas;
        ForeColor = _tree.ForeColor = look.Tokens.Text;
        look.ScrollBars(_tree);
        Invalidate(true);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        int pad = LogicalToDeviceUnits(6);
        _tree.ItemHeight = LogicalToDeviceUnits(32);
        _tree.Indent = LogicalToDeviceUnits(18);
        _tree.SetBounds(1, pad, Math.Max(1, Width - 2), Math.Max(1, Height - 2 * pad));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(_look.Tokens.Border);
        e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }

    private void Draw(object? sender, DrawTreeNodeEventArgs e)
    {
        if (e.Bounds.Height == 0 || e.Node is not { } node) return;
        if (ArchiveLook.Contrast) { e.DrawDefault = true; return; }
        var g = e.Graphics;
        bool selected = node.IsSelected;
        Color fill = selected ? _tree.Focused ? ArchiveLook.Mix(_look.Tokens.Canvas, _look.Accent, 20) : _look.Tokens.Raised : _look.Tokens.Canvas;
        var row = new Rectangle(0, e.Bounds.Y, _tree.ClientSize.Width, e.Bounds.Height);
        using (var brush = new SolidBrush(fill)) g.FillRectangle(brush, row);
        // The native expander sits left of the text; the drawn one takes its place, so a click still hits it.
        int text = node.Bounds.X, size = LogicalToDeviceUnits(16), arrow = LogicalToDeviceUnits(11), middle = row.Y + row.Height / 2;
        if (node.Nodes.Count > 0)
        {
            var state = g.Save();
            g.TranslateTransform(text - LogicalToDeviceUnits(9), middle);
            if (!node.IsExpanded) g.RotateTransform(-90);
            ArchiveIcons.Draw(g, ArchiveIcons.Chevron, new RectangleF(-arrow / 2f, -arrow / 2f, arrow, arrow), _look.Tokens.Muted, fill);
            g.Restore(state);
        }
        ArchiveIcons.Draw(g, node.Level == 0 ? ArchiveIcons.Archive : ArchiveIcons.Folder, new RectangleF(text, middle - size / 2f, size, size), _look.Of(Tone.Accent), fill);
        int left = text + size + LogicalToDeviceUnits(8);
        TextRenderer.DrawText(g, node.Text, Font, new Rectangle(left, row.Y, Math.Max(1, row.Right - left - LogicalToDeviceUnits(4)), row.Height), _look.Tokens.Text,
            TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);
        if (selected && _tree.Focused) using (var bar = new SolidBrush(_look.Accent)) g.FillRectangle(bar, 0, row.Y, LogicalToDeviceUnits(3), row.Height);
    }
}
