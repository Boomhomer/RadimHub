using RadimHub.Controls;

namespace RadimHub.Mastermind;

internal sealed partial class Workspace
{
    private Guid? focusedBranchId;
    private MapFilter activeFilter = new();
    private MapFilterResult? activeFilterResult;
    private bool filterBarVisible;
    private bool outlineMode;
    private bool syncingFilterUi;
    private readonly NavigationHistory navHistory = new();
    private Guid? hoveredLinkNode;

    private OutlineView outlineView = null!;
    private Panel branchBanner = null!;
    private Label branchBannerLabel = null!;
    private FluentButton branchBannerExitBtn = null!;

    private Panel filterBar = null!;
    private FluentTextBox filterTextBox = null!;
    private FluentComboBox filterStatusCombo = null!;
    private FluentComboBox filterTagCombo = null!;
    private FluentComboBox filterPriorityCombo = null!;
    private FluentComboBox filterDoneCombo = null!;
    private CheckBox filterHideCheck = null!;
    private Label filterCountLabel = null!;
    private FluentButton filterClearBtn = null!;

    private ToolActionButton navBackButton = null!;
    private ToolActionButton outlineButton = null!;
    private ToolActionButton filterButton = null!;

    internal bool OutlineModeActive => outlineMode;
    internal Guid? FocusedBranchId => focusedBranchId;
    internal MapFilter ActiveFilter => activeFilter;
    internal bool CanNavigateBack => navHistory.CanGoBack;
    internal OutlineView OutlineControlForTest => outlineView;

    private void BuildLargeMapUi()
    {
        // 1. Live Outline View (replaces canvas in centerHost when toggled)
        outlineView = new OutlineView { Dock = DockStyle.Fill, Visible = false };
        outlineView.SelectionChanged += id =>
        {
            if (selected.Count == 1 && Primary == id) return;
            SelectNodes(id);
        };
        outlineView.NodeRenamed += (id, text) =>
        {
            Apply(Document.Change([id], n => n with { Text = text }));
        };
        outlineView.RenameTooLong += () =>
        {
            notice = $"Text delší než {OutlineView.MaxLabelLength} znaků uprav na mapě";
            UpdateStatus();
        };
        outlineView.AddChildRequested += parentId =>
        {
            var next = Document.Add(parentId, default, out var added);
            if (Apply(next))
            {
                SelectNodes(added);
                outlineView.SelectNode(added);
                outlineView.BeginEditSelected();
            }
        };
        outlineView.AddSiblingRequested += nodeId =>
        {
            var node = Document.Nodes.FirstOrDefault(n => n.Id == nodeId);
            Guid targetParent = node == null || node.Id == ViewRoot || node.ParentId == null
                ? ViewRoot
                : node.ParentId.Value;
            var next = Document.Add(targetParent, default, out var added);
            if (Apply(next))
            {
                SelectNodes(added);
                outlineView.SelectNode(added);
                outlineView.BeginEditSelected();
            }
        };
        outlineView.DeleteRequested += nodeId =>
        {
            if (nodeId == Document.RootId) return;
            if (focusedBranchId == nodeId) focusedBranchId = null;
            Apply(Document.Delete([nodeId]));
        };
        outlineView.ReorderRequested += (nodeId, delta) =>
        {
            var next = Document.ReorderSibling(nodeId, delta);
            if (!ReferenceEquals(next, Document))
            {
                Apply(next);
                outlineView.SelectNode(nodeId);
            }
        };
        outlineView.UndoRequested += () => Travel(false);
        outlineView.RedoRequested += () => Travel(true);
        outlineView.CloseOutlineRequested += () => ToggleOutlineMode(false);

        // 2. Focus Branch Banner (top of centerHost when focusedBranchId != null)
        branchBanner = new Panel { Dock = DockStyle.Top, Height = 36, Visible = false, Padding = new(12, 4, 10, 4) };
        branchBanner.Paint += (_, e) =>
        {
            var t = ControlTokens.For(darkTheme);
            using var pen = new Pen(t.Border);
            e.Graphics.DrawLine(pen, 0, branchBanner.Height - 1, branchBanner.Width, branchBanner.Height - 1);
        };
        branchBannerLabel = new Label
        {
            Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold), AutoEllipsis = true
        };
        branchBannerExitBtn = new FluentButton
        {
            Text = "Zobrazit celou mapu (Esc)", AutoSize = true, Height = 26, Dock = DockStyle.Right
        };
        branchBannerExitBtn.Click += (_, _) => FocusBranch(null);
        branchBanner.Controls.AddRange([branchBannerLabel, branchBannerExitBtn]);

        // 3. Filter Bar (compact non-blocking bar above canvas, wraps cleanly on narrow windows)
        filterBar = new Panel { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Visible = false, Padding = new(10, 5, 10, 5) };
        filterBar.Paint += (_, e) =>
        {
            var t = ControlTokens.For(darkTheme);
            using var pen = new Pen(t.Border);
            e.Graphics.DrawLine(pen, 0, filterBar.Height - 1, filterBar.Width, filterBar.Height - 1);
        };
        var filterFlow = new WrapRow { Dock = DockStyle.Top, Margin = new(0) };
        filterBar.SizeChanged += (_, _) => filterFlow.MaximumSize = new Size(Math.Max(120, filterBar.ClientSize.Width - filterBar.Padding.Horizontal), 0);
        filterTextBox = new FluentTextBox
        {
            Width = 136, Height = 28, PlaceholderText = "Filtrovat text…", AccessibleName = "Filtr textu", Margin = new(0, 2, 6, 2)
        };
        filterStatusCombo = new FluentComboBox
        {
            Width = 112, Height = 28, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Filtr stavu", Margin = new(0, 2, 6, 2)
        };
        filterTagCombo = new FluentComboBox
        {
            Width = 108, Height = 28, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Filtr štítku", Margin = new(0, 2, 6, 2)
        };
        filterPriorityCombo = new FluentComboBox
        {
            Width = 84, Height = 28, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Filtr priority", Margin = new(0, 2, 6, 2)
        };
        filterPriorityCombo.Items.AddRange(["Priorita", "P1", "P2", "P3", "P4", "P5"]);
        filterPriorityCombo.SelectedIndex = 0;

        filterDoneCombo = new FluentComboBox
        {
            Width = 104, Height = 28, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Filtr splnění", Margin = new(0, 2, 8, 2)
        };
        filterDoneCombo.Items.AddRange(["Úkol: vše", "Hotovo", "Nedokončeno"]);
        filterDoneCombo.SelectedIndex = 0;

        filterHideCheck = new CheckBox
        {
            Text = "Skrýt ostatní", AutoSize = true, Margin = new(0, 6, 8, 2), AccessibleName = "Skrýt neodpovídající témata"
        };
        filterCountLabel = new Label
        {
            AutoSize = true, TextAlign = ContentAlignment.MiddleLeft, Margin = new(2, 7, 8, 2),
            Font = new Font("Segoe UI", 8.5f)
        };
        filterClearBtn = new FluentButton { Text = "Zrušit filtr", AutoSize = true, Height = 26, Margin = new(0, 2, 4, 2) };
        var filterCloseBtn = new ToolActionButton(UiIcon.Close, "", "Zavřít filtr") { Height = 26, Margin = new(2, 2, 0, 2) };
        tips.SetToolTip(filterCloseBtn, "Zavřít lištu filtru (Esc)");

        filterTextBox.TextChanged += (_, _) => OnFilterControlsChanged();
        filterStatusCombo.SelectionChangeCommitted += (_, _) => OnFilterControlsChanged();
        filterTagCombo.SelectionChangeCommitted += (_, _) => OnFilterControlsChanged();
        filterPriorityCombo.SelectionChangeCommitted += (_, _) => OnFilterControlsChanged();
        filterDoneCombo.SelectionChangeCommitted += (_, _) => OnFilterControlsChanged();
        filterHideCheck.CheckedChanged += (_, _) => OnFilterControlsChanged();
        filterClearBtn.Click += (_, _) => ClearFilter();
        filterCloseBtn.Click += (_, _) => ToggleFilterBar(false);

        filterFlow.Controls.AddRange([
            filterTextBox, filterStatusCombo, filterTagCombo, filterPriorityCombo, filterDoneCombo,
            filterHideCheck, filterCountLabel, filterClearBtn, filterCloseBtn
        ]);
        filterBar.Controls.Add(filterFlow);

        // Add into centerHost in Dock order (Fill first, Top/Bottom after)
        centerHost.Controls.Add(outlineView);
        centerHost.Controls.SetChildIndex(outlineView, 0);
        centerHost.Controls.Add(branchBanner);
        centerHost.Controls.Add(filterBar);
    }

    private void ApplyLargeMapTheme(ControlTokens t, Color accent)
    {
        outlineView?.ApplyTheme(darkTheme, accent);
        if (branchBanner != null)
        {
            branchBanner.BackColor = UiChrome.Blend(t.Panel, accent, darkTheme ? 22 : 12);
            branchBannerLabel.ForeColor = t.Text;
            branchBannerExitBtn.Accent = accent;
            branchBannerExitBtn.BackColor = t.Raised;
            branchBannerExitBtn.ForeColor = t.Text;
        }
        if (filterBar != null)
        {
            filterBar.BackColor = t.Panel;
            foreach (Control c in filterBar.Controls)
                c.BackColor = t.Panel;
            filterTextBox.BackColor = t.Raised;
            filterTextBox.ForeColor = t.Text;
            filterTextBox.Accent = accent;
            foreach (var cb in new[] { filterStatusCombo, filterTagCombo, filterPriorityCombo, filterDoneCombo })
            {
                cb.BackColor = t.Raised;
                cb.ForeColor = t.Text;
                cb.Accent = accent;
            }
            filterHideCheck.ForeColor = t.Text;
            filterCountLabel.ForeColor = t.Muted;
            filterClearBtn.Accent = accent;
            filterClearBtn.BackColor = t.Raised;
            filterClearBtn.ForeColor = t.Text;
        }
    }

    private Map GetProjectedDocument()
    {
        if (focusedBranchId is Guid bid && (bid == Document.RootId || !Document.Nodes.Any(n => n.Id == bid)))
            focusedBranchId = null;

        var effectiveFilter = activeFilter.IsActive ? activeFilter : null;
        return BranchView.Project(Document, focusedBranchId, effectiveFilter, out activeFilterResult);
    }

    /// <summary>The top of what is shown: the focused branch, otherwise the root of the sheet.</summary>
    private Guid ViewRoot => focusedBranchId ?? Document.RootId;

    /// <summary>A topic added outside the focused branch would not be seen, so it goes under the branch instead.</summary>
    private Guid? VisibleParent(Guid? parent) => focusedBranchId is Guid branch
        && (parent is not Guid id || !scene.Boxes.ContainsKey(id)) ? branch : parent;

    /// <summary>What a drag in progress draws: the same branch and filter as the map itself.</summary>
    internal Map ProjectPreview(Map moved) =>
        BranchView.Project(moved, focusedBranchId, activeFilter.IsActive ? activeFilter : null, out _);

    private HashSet<Guid>? GetDimmedNodesForOverlay()
    {
        if (!activeFilter.IsActive || activeFilter.HideNonMatching || activeFilterResult == null)
            return null;
        var dimmed = new HashSet<Guid>();
        foreach (var id in scene.Boxes.Keys)
            if (!activeFilterResult.VisibleWithAncestors.Contains(id))
                dimmed.Add(id);
        return dimmed.Count > 0 ? dimmed : null;
    }

    private void RefreshLargeMapChrome(Map projected)
    {
        if (branchBanner != null)
        {
            bool showBanner = focusedBranchId is Guid bid && Document.Nodes.FirstOrDefault(n => n.Id == bid) != null;
            branchBanner.Visible = showBanner;
            if (showBanner)
            {
                var bNode = Document.Nodes.First(n => n.Id == focusedBranchId!.Value);
                string bName = SingleLine(bNode.Text);
                if (bName.Length > 60) bName = bName[..60] + "…";
                branchBannerLabel.Text = $"Zobrazená větev: {bName}";
            }
        }
        RefreshFilterOptions();
        if (outlineMode && outlineView != null)
        {
            outlineView.Sync(projected, selected.Count > 0 ? Primary : null,
                activeFilter.IsActive ? activeFilterResult?.Matches : null);
        }
    }

    private void RefreshFilterOptions()
    {
        if (filterStatusCombo == null) return;
        syncingFilterUi = true;
        try
        {
            var statuses = Document.Nodes
                .Select(n => n.Status.Trim())
                .Where(s => s.Length > 0)
                .Distinct(StringComparer.CurrentCultureIgnoreCase)
                .Order(StringComparer.CurrentCultureIgnoreCase)
                .ToArray();
            var statusItems = new List<string> { "Stav: vše" };
            statusItems.AddRange(statuses);
            if (!string.IsNullOrWhiteSpace(activeFilter.Status)
                && !statuses.Any(s => s.Equals(activeFilter.Status, StringComparison.CurrentCultureIgnoreCase)))
                statusItems.Add(activeFilter.Status);

            filterStatusCombo.Items.Clear();
            filterStatusCombo.Items.AddRange(statusItems.Cast<object>().ToArray());
            int stIdx = string.IsNullOrWhiteSpace(activeFilter.Status)
                ? 0
                : Math.Max(0, statusItems.FindIndex(s => s.Equals(activeFilter.Status, StringComparison.CurrentCultureIgnoreCase)));
            filterStatusCombo.SelectedIndex = stIdx;

            var tags = Document.Nodes
                .SelectMany(n => n.Tags)
                .Select(t => t.Name.Trim())
                .Where(t => t.Length > 0)
                .Distinct(StringComparer.CurrentCultureIgnoreCase)
                .Order(StringComparer.CurrentCultureIgnoreCase)
                .ToArray();
            var tagItems = new List<string> { "Štítek: vše" };
            tagItems.AddRange(tags);
            if (!string.IsNullOrWhiteSpace(activeFilter.Tag)
                && !tags.Any(t => t.Equals(activeFilter.Tag, StringComparison.CurrentCultureIgnoreCase)))
                tagItems.Add(activeFilter.Tag);

            filterTagCombo.Items.Clear();
            filterTagCombo.Items.AddRange(tagItems.Cast<object>().ToArray());
            int tgIdx = string.IsNullOrWhiteSpace(activeFilter.Tag)
                ? 0
                : Math.Max(0, tagItems.FindIndex(t => t.Equals(activeFilter.Tag, StringComparison.CurrentCultureIgnoreCase)));
            filterTagCombo.SelectedIndex = tgIdx;

            filterPriorityCombo.SelectedIndex = activeFilter.Priority is >= 1 and <= 5 ? activeFilter.Priority.Value : 0;
            filterDoneCombo.SelectedIndex = activeFilter.Done switch { true => 1, false => 2, null => 0 };
            filterHideCheck.Checked = activeFilter.HideNonMatching;
            if (filterTextBox.Text != activeFilter.Text) filterTextBox.Text = activeFilter.Text;

            if (activeFilter.IsActive && activeFilterResult != null)
                filterCountLabel.Text = $"{activeFilterResult.MatchCount} / {Document.Nodes.Length}";
            else
                filterCountLabel.Text = $"{Document.Nodes.Length} témat";
            filterClearBtn.Enabled = activeFilter.IsActive;
        }
        finally { syncingFilterUi = false; }
    }

    private void OnFilterControlsChanged()
    {
        if (syncingFilterUi) return;
        string status = filterStatusCombo.SelectedIndex > 0 ? filterStatusCombo.SelectedItem?.ToString() ?? "" : "";
        string tag = filterTagCombo.SelectedIndex > 0 ? filterTagCombo.SelectedItem?.ToString() ?? "" : "";
        int? prio = filterPriorityCombo.SelectedIndex is >= 1 and <= 5 ? filterPriorityCombo.SelectedIndex : null;
        bool? done = filterDoneCombo.SelectedIndex switch { 1 => true, 2 => false, _ => null };
        SetFilter(new MapFilter(filterTextBox.Text, status, tag, prio, done, filterHideCheck.Checked));
    }

    internal void SetFilter(MapFilter next)
    {
        if (activeFilter == next) return;
        activeFilter = next;
        RefreshMap(fit: next.HideNonMatching);
        SyncToolbarState();
    }

    internal void ClearFilter()
    {
        SetFilter(new MapFilter(HideNonMatching: activeFilter.HideNonMatching));
    }

    internal void ToggleFilterBar(bool? force = null)
    {
        bool next = force ?? !filterBarVisible;
        filterBarVisible = next;
        filterBar.Visible = next;
        if (next)
        {
            RefreshFilterOptions();
            if (IsHandleCreated) filterTextBox.Focus();
        }
        else if (activeFilter.IsActive)
        {
            ClearFilter();
        }
        SyncToolbarState();
    }

    internal void ToggleOutlineMode(bool? force = null)
    {
        Finish();
        CommitInspectorContent();
        bool next = force ?? !outlineMode;
        if (outlineMode == next) return;
        outlineMode = next;
        outlineView.Visible = outlineMode;
        canvas.Visible = !outlineMode;
        if (outlineMode)
        {
            HideFloatingPalette();
            outlineView.Sync(GetProjectedDocument(), selected.Count > 0 ? Primary : null,
                activeFilter.IsActive ? activeFilterResult?.Matches : null);
            outlineView.Focus();
        }
        else
        {
            RefreshMap(fit: false);
            canvas.Focus();
        }
        SyncToolbarState();
    }

    internal void FocusBranch(Guid? branchId)
    {
        Finish();
        CommitInspectorContent();
        if (branchId is Guid bid && (bid == Document.RootId || !Document.Nodes.Any(n => n.Id == bid)))
            branchId = null;
        if (focusedBranchId == branchId) return;
        focusedBranchId = branchId;
        RefreshMap(fit: true);
        if (branchId is Guid target && scene.Boxes.ContainsKey(target))
            SelectNodes(target);
        SyncToolbarState();
    }

    internal void PushNavLocation()
    {
        string label = Document.Nodes.FirstOrDefault(n => n.Id == Primary)?.Text ?? Document.Name;
        navHistory.Push(new NavLocation(Document.DocumentId, source?.Path, Document.SheetId,
            selected.Count > 0 ? Primary : Document.RootId, SingleLine(label)));
        SyncToolbarState();
    }

    internal bool NavigateBack()
    {
        if (navHistory.Pop() is not { } target) return false;
        SyncToolbarState();

        // 1. Najít cílovou relaci (podle DocumentId nebo cesty souboru)
        var session = sessions.FirstOrDefault(s => s.Document.DocumentId == target.DocumentId)
            ?? (target.DocumentPath != null ? FindSession(target.DocumentPath) : null);

        if (session != null)
        {
            if (!ReferenceEquals(session, active)) Activate(session);
        }
        else if (target.DocumentPath != null && File.Exists(target.DocumentPath))
        {
            try
            {
                var loaded = MapFile.Read(target.DocumentPath, out var src);
                if (!OpenSession(loaded.Map, src, false)) return false;
            }
            catch (Exception ex) when (MapFile.Expected(ex))
            {
                Warn($"Předchozí mapu nelze otevřít.\n{ex.Message}");
                return false;
            }
        }

        if (Document.Sheets.Any(s => s.SheetId == target.SheetId))
        {
            if (focusedBranchId != null && target.NodeId is Guid nid && !scene.Boxes.ContainsKey(nid))
                focusedBranchId = null;
            if (target.NodeId is Guid targetNode && Document.Sheets.First(s => s.SheetId == target.SheetId).Nodes.Any(n => n.Id == targetNode))
                FocusTargetNode(target.SheetId, targetNode);
            else
                NavigateSheet(target.SheetId);
        }
        SyncToolbarState();
        return true;
    }

    private bool FollowNodeBadgeLink(Node node, bool externalLink)
    {
        if (!externalLink && node.InternalLink is { } il)
        {
            return NavigateInternalLink(il);
        }
        if (externalLink && node.Link.Length > 0)
        {
            SelectNodes(node.Id);
            OpenLink();
            return true;
        }
        return false;
    }

    internal bool ExtractBranchToNewMap(Guid branchRootId, string? customFileName = null)
    {
        Finish();
        CommitInspectorContent();
        if (branchRootId == Document.RootId || !Document.Nodes.Any(n => n.Id == branchRootId))
        {
            Warn("Vyberte větev (jiné než hlavní kořenové téma), kterou chcete vyčlenit do nové mapy.");
            return false;
        }

        var branchNode = Document.Nodes.Single(n => n.Id == branchRootId);
        string rawTitle = SingleLine(branchNode.Text);
        if (rawTitle.Length == 0) rawTitle = "Nová mapa";

        string fileName;
        if (!string.IsNullOrWhiteSpace(customFileName))
        {
            fileName = customFileName.EndsWith(".mmind", StringComparison.OrdinalIgnoreCase)
                ? customFileName
                : customFileName + ".mmind";
        }
        else
        {
            fileName = MakeSafeManagedFileName(rawTitle);
        }

        try
        {
            using (enterWriter?.Invoke()) managed.EnsureStore();
            string path = Path.Combine(managed.Folder, fileName);
            int suffix = 2;
            string stem = Path.GetFileNameWithoutExtension(fileName);
            while (File.Exists(path) || library.At(managed.Reference(path)) != null)
            {
                string nextName = $"{stem}-{suffix++}.mmind";
                if (nextName.Length > 66) nextName = $"mapa-{Guid.NewGuid():N}"[..20] + ".mmind";
                path = Path.Combine(managed.Folder, nextName);
            }

            string locator = managed.Reference(path);
            BranchExtractor.ExtractToNewMap(Document, branchRootId, locator, out var extracted, out var updatedSource);

            Source nextSource;
            using (enterWriter?.Invoke())
            {
                managed.RequireSavePath(path);
                nextSource = MapFile.Write(path, extracted, expected: null, staging: managed.Parent);
            }

            ChangeLibrary(l =>
            {
                var remembered = l.Remember(locator);
                var entry = remembered.At(locator);
                if (entry != null && rawTitle.Length > 0)
                    remembered = remembered.Change(entry with { Title = rawTitle.Length > 80 ? rawTitle[..80] : rawTitle });
                return remembered;
            }, notify: false);

            // V původní mapě 1 krok Zpět: nahradit potomky větve odkazem na novou mapu
            if (focusedBranchId == branchRootId) focusedBranchId = null;
            if (!Apply(updatedSource)) return false;

            PushNavLocation();
            if (!OpenSession(extracted, nextSource, dirty: false))
                return false;

            notice = $"Větev vyčleněna do nové mapy ({Path.GetFileName(path)})";
            UpdateStatus();
            return true;
        }
        catch (Exception ex) when (MapFile.Expected(ex))
        {
            Warn($"Větev se nepodařilo vyčlenit do nové mapy.\n{ex.Message}");
            return false;
        }
    }

    private static string MakeSafeManagedFileName(string title)
    {
        var sb = new System.Text.StringBuilder(40);
        string normalized = title.Normalize(System.Text.NormalizationForm.FormD);
        foreach (char c in normalized)
        {
            var cat = System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c);
            if (cat == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
            if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))
                sb.Append(char.ToLowerInvariant(c));
            else if (sb.Length > 0 && sb[^1] != '-')
                sb.Append('-');
            if (sb.Length >= 36) break;
        }
        string stem = sb.ToString().Trim('-');
        if (stem.Length == 0 || !char.IsAsciiLetterOrDigit(stem[0]))
            stem = "vetev-" + Guid.NewGuid().ToString("N")[..8];
        return stem + ".mmind";
    }
}
