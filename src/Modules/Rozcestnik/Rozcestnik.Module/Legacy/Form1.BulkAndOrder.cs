using System.Drawing;

namespace Rozcestnik;

public partial class Form1
{
    private const string ItemDragFormat = "RadimHub.Pathfinder.ItemOrder";
    private const string GroupDragFormat = "RadimHub.Pathfinder.GroupOrder";
    private readonly HashSet<string> _bulkSelectedIds = new(StringComparer.OrdinalIgnoreCase);
    private string? _bulkAnchorId;
    private string? _groupDragId;
    private Control? _groupDropTarget;

    private bool CanReorderItems => _sortMode == LinkSortMode.Manual &&
        _selectedGroupId != LinkGroups.AllId && !ShowingRecent &&
        string.IsNullOrWhiteSpace(_searchBox.Text);

    /// <summary>
    /// RH-021: shows the availability of a card's target. A cached result is applied at once; otherwise one background
    /// check starts. A result that arrives after a refresh, an edit or removal of the item or closing is ignored.
    /// </summary>
    private async void RequestAvailability(ItemCard card)
    {
        string path = card.Item.Path.Trim();
        int epoch = _availabilityEpoch;
        if (_availabilityProvider.TryGetCached(path, out PathAvailability cached))
        {
            card.SetAvailability(cached);
            return;
        }
        PathAvailability state;
        try { state = await _availabilityProvider.GetAsync(path, _folderMetadataToken); }
        catch (OperationCanceledException) { return; }
        catch (ObjectDisposedException) { return; }
        if (epoch != _availabilityEpoch || IsDisposed || card.IsDisposed || _folderMetadataToken.IsCancellationRequested ||
            !card.Item.HasLocation || card.Item.Path.Trim() != path) return;
        card.SetAvailability(state);
    }

    /// <summary>Manual refresh: forgets every result and checks again, displayed cards first.</summary>
    internal void RefreshAvailability()
    {
        if (_folderMetadataToken.IsCancellationRequested) return;
        _availabilityEpoch++;
        _availabilityProvider.Invalidate();
        foreach (ItemCard card in _displayedItemControls.Concat(_itemControlCache.Values).Distinct().ToArray())
        {
            if (card.IsDisposed || !card.Item.HasLocation) continue;
            card.SetAvailability(PathAvailability.Unchecked);
            RequestAvailability(card);
        }
    }

    private void ClearBulkSelection()
    {
        if (_bulkSelectedIds.Count == 0) return;
        _bulkSelectedIds.Clear();
        _bulkAnchorId = null;
        UpdateBulkButton();
        UpdateItemCardStates();
    }

    private void UpdateBulkButton()
    {
        _bulkButton.Text = _bulkSelectedIds.Count == 0 ? "Vybrat" : $"Vybráno: {_bulkSelectedIds.Count}";
        _bulkButton.AccessibleName = _bulkSelectedIds.Count == 0 ? "Vybrat položky" :
            $"Hromadné akce, vybráno {_bulkSelectedIds.Count} položek";
    }

    private void HandleItemClick(LinkItem item) => HandleItemClick(item, Control.ModifierKeys);

    internal void HandleItemClick(LinkItem item, Keys modifiers)
    {
        // Ctrl přepíná, Shift vybírá rozsah ve viditelném pořadí. Při aktivním výběru běžné kliknutí také přepíná,
        // aby se během hromadné práce nespouštěly cíle; Escape nebo Zrušit výběr vrací běžné otevírání.
        int index = _displayedItems.FindIndex(candidate => candidate.Id == item.Id);
        if (index < 0) return;
        if ((modifiers & Keys.Shift) != 0)
        {
            int start = _bulkAnchorId is null ? -1 : _displayedItems.FindIndex(candidate => candidate.Id == _bulkAnchorId);
            if (start < 0) { start = index; _bulkAnchorId = item.Id; }
            if ((modifiers & Keys.Control) == 0) _bulkSelectedIds.Clear();
            for (int i = Math.Min(start, index); i <= Math.Max(start, index); i++)
                _bulkSelectedIds.Add(_displayedItems[i].Id);
        }
        else if ((modifiers & Keys.Control) != 0 || _bulkSelectedIds.Count > 0)
        {
            if (!_bulkSelectedIds.Add(item.Id)) _bulkSelectedIds.Remove(item.Id);
            _bulkAnchorId = item.Id;
        }
        else
        {
            OpenItem(item);
            return;
        }
        UpdateBulkButton();
        UpdateItemCardStates();
    }

    private void ShowBulkMenu()
    {
        var menu = new ContextMenuStrip();
        UiTheme.StyleContextMenu(menu, this);
        if (_bulkSelectedIds.Count == 0)
        {
            menu.Items.Add("Vybrat vše v aktuálním pohledu", null, (_, _) =>
            {
                foreach (LinkItem item in _displayedItems) _bulkSelectedIds.Add(item.Id);
                _bulkAnchorId = _displayedItems.Count > 0 ? _displayedItems[0].Id : null;
                UpdateBulkButton();
                UpdateItemCardStates();
            }).Enabled = _displayedItems.Count > 0;
        }
        else
        {
            var move = new ToolStripMenuItem("Přesunout do skupiny");
            foreach (LinkGroup group in _appData.Groups)
            {
                string destination = group.Id;
                move.DropDownItems.Add(group.Name, null, (_, _) => BulkMove(destination));
            }
            menu.Items.Add(move);
            menu.Items.Add("Přidat do oblíbených", null, (_, _) => BulkFavorite(true));
            menu.Items.Add("Odebrat z oblíbených", null, (_, _) => BulkFavorite(false));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Odstranit z Pathfinderu…", null, (_, _) => BulkDelete());
            menu.Items.Add("Zrušit výběr", null, (_, _) => ClearBulkSelection());
        }
        ShowContextMenu(menu, _bulkButton);
    }

    private LinkItem[] SelectedItems() => Items.Where(item => _bulkSelectedIds.Contains(item.Id)).ToArray();

    private void BulkMove(string destination)
    {
        LinkItem[] selected = SelectedItems();
        var old = selected.Select(item => (item, item.GroupId)).ToArray();
        foreach (LinkItem item in selected) item.GroupId = destination;
        if (!TrySaveData())
        {
            foreach (var (item, groupId) in old) item.GroupId = groupId;
            return;
        }
        ClearBulkSelection();
        DisplayItems();
    }

    private void BulkFavorite(bool favorite)
    {
        LinkItem[] selected = SelectedItems();
        var old = selected.Select(item => (item, item.Favorite)).ToArray();
        foreach (LinkItem item in selected) item.Favorite = favorite;
        if (!TrySaveData())
        {
            foreach (var (item, value) in old) item.Favorite = value;
            return;
        }
        ClearBulkSelection();
        DisplayItems();
    }

    internal Func<int, DialogResult>? BulkDeletePrompt;

    private void BulkDelete()
    {
        LinkItem[] selected = SelectedItems();
        if (selected.Length == 0) return;
        DialogResult answer = BulkDeletePrompt?.Invoke(selected.Length) ?? MessageBox.Show(this,
            $"Odstranit {CountForDelete(selected.Length)} z Pathfinderu? Soubory a složky na disku zůstanou zachovány.",
            "Odstranit položky", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer != DialogResult.Yes) return;
        LinkItem[] previous = Items.ToArray();
        Items.RemoveAll(item => _bulkSelectedIds.Contains(item.Id));
        if (!TrySaveData())
        {
            Items.Clear();
            Items.AddRange(previous);
            return;
        }
        ClearBulkSelection();
        DisplayItems();
    }

    private static string CountForDelete(int count) => count switch
    {
        1 => "1 položku",
        >= 2 and <= 4 => $"{count} položky",
        _ => $"{count} položek"
    };

    private void ConfigureItemDrag(ItemCard card, LinkItem item)
    {
        card.DragRequested += (_, _) =>
        {
            if (!CanReorderItems) return;
            var data = new DataObject();
            data.SetData(ItemDragFormat, item.Id);
            card.DoDragDrop(data, DragDropEffects.Move);
        };
        card.AllowDrop = true;
        card.DragOver += (_, e) =>
        {
            string? source = e.Data?.GetData(ItemDragFormat) as string;
            bool valid = CanReorderItems && source is not null && source != item.Id &&
                Items.Any(candidate => candidate.Id == source && candidate.GroupId == item.GroupId);
            e.Effect = valid ? DragDropEffects.Move : DragDropEffects.None;
            Point point = card.PointToClient(new Point(e.X, e.Y));
            // Více karet v řádku: cíl vlevo/vpravo, jeden sloupec: nad/pod.
            bool row = card.Parent is { } parent && card.Width * 2 <= parent.ClientSize.Width;
            card.DropEdge = !valid ? 0 : row ? (point.X < card.Width / 2 ? -2 : 2) : (point.Y < card.Height / 2 ? -1 : 1);
        };
        card.DragLeave += (_, _) => card.DropEdge = 0;
        card.DragDrop += (_, e) =>
        {
            int edge = card.DropEdge;
            card.DropEdge = 0;
            string? source = e.Data?.GetData(ItemDragFormat) as string;
            if (!CanReorderItems || source is null || edge == 0) return;
            ReorderItem(source, item.Id, edge > 0);
        };
    }

    internal bool ReorderItem(string sourceId, string targetId, bool after)
    {
        if (!CanReorderItems) return false;
        LinkItem? moving = Items.FirstOrDefault(candidate => candidate.Id == sourceId);
        LinkItem? targetItem = Items.FirstOrDefault(candidate => candidate.Id == targetId);
        if (moving is null || targetItem is null || moving == targetItem || moving.GroupId != targetItem.GroupId ||
            moving.GroupId != _selectedGroupId) return false;
        int original = Items.IndexOf(moving);
        Items.RemoveAt(original);
        Items.Insert(Items.IndexOf(targetItem) + (after ? 1 : 0), moving);
        if (!TrySaveData())
        {
            Items.Remove(moving);
            Items.Insert(original, moving);
            return false;
        }
        DisplayItems(reuseItemControls: true);
        return true;
    }

    private void ConfigureGroupDrag(Button button, string groupId)
    {
        if (groupId == LinkGroups.AllId || groupId == LinkGroups.RecentId) return;
        Point start = Point.Empty;
        bool after = false;
        button.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) start = e.Location; };
        button.MouseMove += (_, e) =>
        {
            if (e.Button != MouseButtons.Left || _groupDragId is not null ||
                (Math.Abs(e.X - start.X) < SystemInformation.DragSize.Width / 2 &&
                 Math.Abs(e.Y - start.Y) < SystemInformation.DragSize.Height / 2)) return;
            _groupDragId = groupId;
            var data = new DataObject();
            data.SetData(GroupDragFormat, groupId);
            button.DoDragDrop(data, DragDropEffects.Move);
            _groupDragId = null;
        };
        button.AllowDrop = true;
        button.DragOver += (_, e) =>
        {
            string? source = e.Data?.GetData(GroupDragFormat) as string;
            bool valid = source is not null && source != groupId;
            e.Effect = valid ? DragDropEffects.Move : DragDropEffects.None;
            if (valid)
            {
                bool lower = button.PointToClient(new Point(e.X, e.Y)).Y >= button.Height / 2;
                if (_groupDropTarget != button || after != lower)
                {
                    _groupDropTarget?.Invalidate();
                    _groupDropTarget = button;
                    after = lower;
                    button.Invalidate();
                }
            }
        };
        button.Paint += (_, e) =>
        {
            if (_groupDropTarget == button)
            {
                using var pen = new Pen(UiTheme.For(this).Accent, 3);
                int y = after ? button.Height - 2 : 2;
                e.Graphics.DrawLine(pen, 4, y, button.Width - 4, y);
            }
        };
        button.DragLeave += (_, _) => { if (_groupDropTarget == button) { _groupDropTarget = null; button.Invalidate(); } };
        button.DragDrop += (_, e) =>
        {
            _groupDropTarget = null;
            button.Invalidate();
            string? source = e.Data?.GetData(GroupDragFormat) as string;
            if (source is not null) ReorderGroup(source, groupId, after);
        };
    }

    internal bool ReorderGroup(string sourceId, string targetId, bool after = false)
    {
        LinkGroup? moving = _appData.Groups.FirstOrDefault(group => group.Id == sourceId);
        LinkGroup? target = _appData.Groups.FirstOrDefault(group => group.Id == targetId);
        if (moving is null || target is null || moving == target) return false;
        int original = _appData.Groups.IndexOf(moving);
        _appData.Groups.RemoveAt(original);
        _appData.Groups.Insert(_appData.Groups.IndexOf(target) + (after ? 1 : 0), moving);
        if (!TrySaveData())
        {
            _appData.Groups.Remove(moving);
            _appData.Groups.Insert(original, moving);
            return false;
        }
        RebuildGroupButtons();
        return true;
    }
}
