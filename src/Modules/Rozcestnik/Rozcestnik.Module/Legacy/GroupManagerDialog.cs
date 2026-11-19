using RadimHub.Controls;
namespace Rozcestnik;

internal sealed class GroupManagerDialog : Form
{
    private readonly List<LinkGroup> _groups;
    private readonly IReadOnlyList<LinkItem> _items;
    private readonly Dictionary<string, string> _reassignments =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly ListBox _groupList = new();
    private readonly TextBox _nameBox = new FluentTextBox();
    private readonly GroupIconGallery _iconGallery = new();
    private readonly Label _iconFieldLabel = new();
    private readonly Label _usageLabel = new();
    private readonly Label _errorLabel = new();
    private bool _updatingFields;

    public GroupManagerDialog(
        IReadOnlyList<LinkGroup> groups,
        IReadOnlyList<LinkItem> items)
    {
        ArgumentNullException.ThrowIfNull(groups);
        ArgumentNullException.ThrowIfNull(items);

        if (groups.Count == 0)
        {
            throw new ArgumentException(
                "Alespoň jedna skupina je povinná.",
                nameof(groups));
        }

        _groups = groups.Select(group => group.CreateCopy()).ToList();
        _items = items;
        BuildInterface();
        RefreshGroupList(0);
    }

    public IReadOnlyList<LinkGroup> EditedGroups { get; private set; } = [];

    public IReadOnlyDictionary<string, string> GroupReassignments
    {
        get;
        private set;
    } = new Dictionary<string, string>();

    private void BuildInterface()
    {
        Text = "Správa skupin";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(850, 640);
        MinimumSize = new Size(850, 640);
        UiTheme.Bind(this, this, "BackColor", (c, p) => c.BackColor = p.Canvas);
        UiTheme.Bind(this, this, "ForeColor", (c, p) => c.ForeColor = p.Text);
        Font = UiTheme.CreateFont(9.5F);

        var root = UiTheme.Bind(this, new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(30, 24, 30, 22),
            BackColor = UiTheme.For(this).Canvas
        }, (c, p) => { c.BackColor = p.Canvas; });
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 76F));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 56F));
        root.Controls.Add(CreateHeader(), 0, 0);
        root.Controls.Add(CreateContent(), 0, 1);
        root.Controls.Add(CreateDialogButtons(), 0, 2);
        Controls.Add(root);
    }

    private Control CreateHeader()
    {
        var panel = new Panel
        {
            Dock = DockStyle.Fill,
            Margin = Padding.Empty
        };
        panel.Controls.Add(UiTheme.Bind(this, new Label
        {
            AutoSize = true,
            Text = "Správa skupin",
            ForeColor = UiTheme.For(this).Text,
            Font = UiTheme.CreateFont(20F, FontStyle.Bold),
            Location = new Point(0, 0)
        }, (c, p) => { c.ForeColor = p.Text; }));
        panel.Controls.Add(UiTheme.Bind(this, new Label
        {
            AutoSize = true,
            Text = "Přidávejte, přejmenovávejte a řaďte vlastní skupiny.",
            ForeColor = UiTheme.For(this).TextMuted,
            Font = UiTheme.CreateFont(9.3F),
            Location = new Point(2, 40)
        }, (c, p) => { c.ForeColor = p.TextMuted; }));
        return panel;
    }

    private Control CreateContent()
    {
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            BackColor = Color.Transparent
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 47F));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 53F));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        layout.Controls.Add(CreateGroupListCard(), 0, 0);
        layout.Controls.Add(CreateEditorCard(), 1, 0);
        return layout;
    }

    private Control CreateGroupListCard()
    {
        var card = CreateCard();
        card.Margin = new Padding(0, 0, 8, 0);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            BackColor = Color.Transparent
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 58F));
        layout.Controls.Add(CreateFieldLabel("Pořadí skupin"), 0, 0);

        _groupList.Dock = DockStyle.Fill;
        _groupList.BorderStyle = BorderStyle.None;
        _groupList.IntegralHeight = false;
        _groupList.Font = UiTheme.CreateFont(10F);
        UiTheme.Bind(this, _groupList, "ForeColor", (c, p) => c.ForeColor = p.Text);
        UiTheme.Bind(this, _groupList, "BackColor", (c, p) => c.BackColor = p.Surface);
        _groupList.AccessibleName = "Seznam skupin";
        _groupList.SelectedIndexChanged += (_, _) => LoadSelectedGroup();
        layout.Controls.Add(UiTheme.Bind(this, new FieldSurface(_groupList)), 0, 1);
        layout.Controls.Add(CreateListButtons(), 0, 2);
        card.Controls.Add(layout);
        return card;
    }

    private Control CreateListButtons()
    {
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            RowCount = 1,
            Margin = Padding.Empty,
            Padding = new Padding(0, 9, 0, 0)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42F));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32F));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 13F));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 13F));

        RoundedButton addButton = CreateSmallButton("Přidat");
        addButton.Icon = UiIcon.Plus;
        addButton.IconSize = 14;
        addButton.Margin = new Padding(0, 0, 5, 0);
        addButton.Click += (_, _) => AddGroup();

        RoundedButton deleteButton = CreateSmallButton("Smazat");
        UiTheme.Bind(this, deleteButton, "ForeColor", (c, p) => c.ForeColor = p.Danger);
        deleteButton.Margin = new Padding(5, 0, 5, 0);
        deleteButton.Click += (_, _) => DeleteSelectedGroup();

        RoundedButton upButton = CreateSmallButton("↑");
        upButton.AccessibleName = "Posunout skupinu nahoru";
        upButton.Margin = new Padding(5, 0, 3, 0);
        upButton.Click += (_, _) => MoveSelectedGroup(-1);

        RoundedButton downButton = CreateSmallButton("↓");
        downButton.AccessibleName = "Posunout skupinu dolů";
        downButton.Margin = new Padding(3, 0, 0, 0);
        downButton.Click += (_, _) => MoveSelectedGroup(1);

        layout.Controls.Add(addButton, 0, 0);
        layout.Controls.Add(deleteButton, 1, 0);
        layout.Controls.Add(upButton, 2, 0);
        layout.Controls.Add(downButton, 3, 0);
        return layout;
    }

    private Control CreateEditorCard()
    {
        var card = CreateCard();
        card.Margin = new Padding(8, 0, 0, 0);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 8,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            BackColor = Color.Transparent
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28F));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48F));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 29F));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 202F));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 64F));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 28F));

        _nameBox.Dock = DockStyle.Fill;
        _nameBox.BorderStyle = BorderStyle.None;
        _nameBox.Font = UiTheme.CreateFont(10F);
        UiTheme.Bind(this, _nameBox, "ForeColor", (c, p) => c.ForeColor = p.Text);
        UiTheme.Bind(this, _nameBox, "BackColor", (c, p) => c.BackColor = p.Surface);
        _nameBox.MaxLength = 40;
        _nameBox.AccessibleName = "Název skupiny";
        _nameBox.TextChanged += (_, _) => UpdateSelectedName();

        _iconFieldLabel.Dock = DockStyle.Fill;
        UiTheme.Bind(this, _iconFieldLabel, "ForeColor", (c, p) => c.ForeColor = p.Text);
        _iconFieldLabel.Font = UiTheme.CreateFont(9F, FontStyle.Bold);
        _iconFieldLabel.TextAlign = ContentAlignment.BottomLeft;
        _iconFieldLabel.Margin = Padding.Empty;

        _iconGallery.Dock = DockStyle.Fill;
        _iconGallery.SelectedIconChanged += (_, _) =>
            UpdateSelectedIcon();

        _usageLabel.Dock = DockStyle.Fill;
        UiTheme.Bind(this, _usageLabel, "ForeColor", (c, p) => c.ForeColor = p.TextMuted);
        _usageLabel.Font = UiTheme.CreateFont(9F);
        _usageLabel.TextAlign = ContentAlignment.MiddleLeft;

        var helpPanel = UiTheme.Bind(this, new RoundedPanel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.For(this).AccentSoft,
            BorderColor = Color.Transparent,
            CornerRadius = 11,
            Padding = new Padding(14, 10, 14, 10),
            Margin = Padding.Empty
        }, (c, p) => { c.BackColor = p.AccentSoft; });
        helpPanel.Controls.Add(UiTheme.Bind(this, new Label
        {
            Dock = DockStyle.Fill,
            Text = "Skupina Vše je pevný souhrnný filtr. Ostatní skupiny " +
                   "můžete libovolně pojmenovat a seřadit.",
            ForeColor = UiTheme.For(this).AccentHover,
            Font = UiTheme.CreateFont(9F),
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true
        }, (c, p) => { c.ForeColor = p.AccentHover; }));

        _errorLabel.Dock = DockStyle.Fill;
        UiTheme.Bind(this, _errorLabel, "ForeColor", (c, p) => c.ForeColor = p.Danger);
        _errorLabel.Font = UiTheme.CreateFont(8.7F, FontStyle.Bold);
        _errorLabel.TextAlign = ContentAlignment.MiddleLeft;

        layout.Controls.Add(CreateFieldLabel("Název"), 0, 0);
        layout.Controls.Add(UiTheme.Bind(this, new FieldSurface(_nameBox)), 0, 1);
        layout.Controls.Add(_iconFieldLabel, 0, 2);
        layout.Controls.Add(UiTheme.Bind(this, new FieldSurface(_iconGallery)), 0, 3);
        layout.Controls.Add(_usageLabel, 0, 4);
        layout.Controls.Add(helpPanel, 0, 5);
        layout.Controls.Add(new Panel { Dock = DockStyle.Fill }, 0, 6);
        layout.Controls.Add(_errorLabel, 0, 7);
        card.Controls.Add(layout);
        return card;
    }

    private Control CreateDialogButtons()
    {
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112F));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 128F));

        var cancelButton = new RoundedButton
        {
            Dock = DockStyle.Fill,
            Text = "Zrušit",
            DialogResult = DialogResult.Cancel,
            Margin = new Padding(0, 8, 8, 9)
        };
        UiTheme.StyleSecondaryButton(cancelButton, this);

        var saveButton = new RoundedButton
        {
            Dock = DockStyle.Fill,
            Text = "Uložit",
            Margin = new Padding(8, 8, 0, 9)
        };
        UiTheme.StylePrimaryButton(saveButton, this);
        saveButton.Click += (_, _) => Confirm();

        layout.Controls.Add(cancelButton, 1, 0);
        layout.Controls.Add(saveButton, 2, 0);
        AcceptButton = saveButton;
        CancelButton = cancelButton;
        return layout;
    }

    private RoundedPanel CreateCard()
    {
        return UiTheme.Bind(this, new RoundedPanel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.For(this).Surface,
            BorderColor = UiTheme.For(this).Border,
            BorderWidth = 1,
            CornerRadius = 15,
            Padding = new Padding(18, 14, 18, 16)
        }, (c, p) => { c.BackColor = p.Surface; c.BorderColor = p.Border; });
    }

    private Label CreateFieldLabel(string text)
    {
        return UiTheme.Bind(this, new Label
        {
            Dock = DockStyle.Fill,
            Text = text,
            ForeColor = UiTheme.For(this).Text,
            Font = UiTheme.CreateFont(9F, FontStyle.Bold),
            TextAlign = ContentAlignment.BottomLeft,
            Margin = Padding.Empty
        }, (c, p) => { c.ForeColor = p.Text; });
    }

    private RoundedButton CreateSmallButton(string text)
    {
        var button = new RoundedButton
        {
            Dock = DockStyle.Fill,
            Text = text,
            Margin = Padding.Empty,
            CornerRadius = 9
        };
        UiTheme.StyleSecondaryButton(button, this);
        return button;
    }

    private void RefreshGroupList(int selectedIndex)
    {
        _updatingFields = true;

        try
        {
            _groupList.BeginUpdate();
            _groupList.Items.Clear();
            _groupList.Items.AddRange(_groups.Cast<object>().ToArray());
            _groupList.EndUpdate();
            _groupList.SelectedIndex = Math.Clamp(
                selectedIndex,
                0,
                _groups.Count - 1);
        }
        finally
        {
            _updatingFields = false;
        }

        LoadSelectedGroup();
    }

    private void LoadSelectedGroup()
    {
        if (_updatingFields ||
            _groupList.SelectedItem is not LinkGroup group)
        {
            return;
        }

        _updatingFields = true;

        try
        {
            _nameBox.Text = group.Name;
            _iconGallery.SelectedIcon = group.Icon;
            UpdateIconFieldLabel(group.Icon);
            int itemCount = CountItemsAssignedTo(group.Id);
            _usageLabel.Text = itemCount switch
            {
                0 => "Skupina zatím neobsahuje žádné položky.",
                1 => "Skupina obsahuje 1 položku.",
                >= 2 and <= 4 => $"Skupina obsahuje {itemCount} položky.",
                _ => $"Skupina obsahuje {itemCount} položek."
            };
            _errorLabel.Text = string.Empty;
        }
        finally
        {
            _updatingFields = false;
        }
    }

    private void UpdateSelectedName()
    {
        if (_updatingFields ||
            _groupList.SelectedItem is not LinkGroup group)
        {
            return;
        }

        group.Name = _nameBox.Text;
        int selectedIndex = _groupList.SelectedIndex;
        _groupList.Items[selectedIndex] = group;
        _groupList.SelectedIndex = selectedIndex;
        _errorLabel.Text = string.Empty;
    }

    private void UpdateSelectedIcon()
    {
        if (_updatingFields ||
            _groupList.SelectedItem is not LinkGroup group)
        {
            return;
        }

        group.Icon = _iconGallery.SelectedIcon;
        UpdateIconFieldLabel(group.Icon);
        _errorLabel.Text = string.Empty;
    }

    private void UpdateIconFieldLabel(GroupIconType icon)
    {
        string displayName = GroupIconCatalog.All.First(option =>
            option.Icon == icon).DisplayName;
        _iconFieldLabel.Text = $"Ikona · {displayName}";
    }

    private void AddGroup()
    {
        string name = CreateUniqueName("Nová skupina");
        _groups.Add(LinkGroup.Create(name, GroupIconType.Folder));
        RefreshGroupList(_groups.Count - 1);
        _nameBox.Focus();
        _nameBox.SelectAll();
    }

    private string CreateUniqueName(string baseName)
    {
        string name = baseName;
        int suffix = 2;

        while (_groups.Any(group => group.Name.Equals(
                   name,
                   StringComparison.CurrentCultureIgnoreCase)))
        {
            name = $"{baseName} {suffix++}";
        }

        return name;
    }

    private void MoveSelectedGroup(int offset)
    {
        int currentIndex = _groupList.SelectedIndex;
        int targetIndex = currentIndex + offset;

        if (currentIndex < 0 ||
            targetIndex < 0 ||
            targetIndex >= _groups.Count)
        {
            return;
        }

        (_groups[currentIndex], _groups[targetIndex]) =
            (_groups[targetIndex], _groups[currentIndex]);
        RefreshGroupList(targetIndex);
    }

    private void DeleteSelectedGroup()
    {
        if (_groupList.SelectedItem is not LinkGroup group)
        {
            return;
        }

        if (_groups.Count == 1)
        {
            MessageBox.Show(
                this,
                "Aplikace musí obsahovat alespoň jednu vlastní skupinu.",
                "Skupinu nelze odstranit",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        int itemCount = CountItemsAssignedTo(group.Id);
        string? replacementGroupId = null;

        if (itemCount > 0)
        {
            List<LinkGroup> targets = _groups
                .Where(candidate => candidate.Id != group.Id)
                .ToList();
            using var dialog = new GroupReassignmentDialog(
                group.Name,
                itemCount,
                targets);

            if (UiTheme.Follow(dialog, this).ShowDialog(this) != DialogResult.OK)
            {
                return;
            }

            replacementGroupId = dialog.SelectedGroupId;
        }
        else
        {
            DialogResult result = MessageBox.Show(
                this,
                $"Opravdu odstranit skupinu „{group.Name}“?",
                "Odstranit skupinu",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);

            if (result != DialogResult.Yes)
            {
                return;
            }
        }

        if (replacementGroupId is not null)
        {
            _reassignments[group.Id] = replacementGroupId;

            foreach (string sourceId in _reassignments
                         .Where(pair => pair.Value.Equals(
                             group.Id,
                             StringComparison.OrdinalIgnoreCase))
                         .Select(pair => pair.Key)
                         .ToList())
            {
                _reassignments[sourceId] = replacementGroupId;
            }
        }

        int removedIndex = _groupList.SelectedIndex;
        _groups.RemoveAt(removedIndex);
        RefreshGroupList(Math.Min(removedIndex, _groups.Count - 1));
    }

    private int CountItemsAssignedTo(string groupId)
    {
        return _items.Count(item => ResolveGroupId(item.GroupId).Equals(
            groupId,
            StringComparison.OrdinalIgnoreCase));
    }

    private string ResolveGroupId(string groupId)
    {
        string currentId = groupId;
        var visitedIds = new HashSet<string>(
            StringComparer.OrdinalIgnoreCase);

        while (visitedIds.Add(currentId) &&
               _reassignments.TryGetValue(currentId, out string? targetId))
        {
            currentId = targetId;
        }

        return currentId;
    }

    private void Confirm()
    {
        foreach (LinkGroup group in _groups)
        {
            group.Name = group.Name.Trim();

            if (group.Name.Length == 0)
            {
                ShowValidationError(
                    group.Id,
                    "Každá skupina musí mít název.");
                return;
            }
        }

        LinkGroup? duplicateGroup = _groups
            .GroupBy(
                group => group.Name,
                StringComparer.CurrentCultureIgnoreCase)
            .FirstOrDefault(group => group.Count() > 1)
            ?.First();

        if (duplicateGroup is not null)
        {
            ShowValidationError(
                duplicateGroup.Id,
                "Názvy skupin musí být jedinečné.");
            return;
        }

        EditedGroups = _groups
            .Select(group => group.CreateCopy())
            .ToList();
        GroupReassignments = new Dictionary<string, string>(
            _reassignments,
            StringComparer.OrdinalIgnoreCase);
        DialogResult = DialogResult.OK;
        Close();
    }

    private void ShowValidationError(string groupId, string message)
    {
        int index = _groups.FindIndex(group => group.Id == groupId);
        RefreshGroupList(Math.Max(0, index));
        _errorLabel.Text = message;
        _nameBox.Focus();
    }
}

internal sealed class GroupReassignmentDialog : Form
{
    private readonly IReadOnlyList<LinkGroup> _targetGroups;
    private readonly ComboBox _groupBox = new FluentComboBox();

    public GroupReassignmentDialog(
        string deletedGroupName,
        int itemCount,
        IReadOnlyList<LinkGroup> targetGroups)
    {
        ArgumentNullException.ThrowIfNull(targetGroups);

        if (targetGroups.Count == 0)
        {
            throw new ArgumentException(
                "Cílová skupina je povinná.",
                nameof(targetGroups));
        }

        _targetGroups = targetGroups;
        Text = "Přesunout položky";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(520, 260);
        UiTheme.Bind(this, this, "BackColor", (c, p) => c.BackColor = p.Canvas);
        UiTheme.Bind(this, this, "ForeColor", (c, p) => c.ForeColor = p.Text);
        Font = UiTheme.CreateFont(9.5F);
        BuildInterface(deletedGroupName, itemCount);
    }

    public string SelectedGroupId { get; private set; } = string.Empty;

    private void BuildInterface(string deletedGroupName, int itemCount)
    {
        var root = UiTheme.Bind(this, new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(28, 22, 28, 20),
            BackColor = UiTheme.For(this).Canvas
        }, (c, p) => { c.BackColor = p.Canvas; });
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 62F));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 54F));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        root.Controls.Add(UiTheme.Bind(this, new Label
        {
            Dock = DockStyle.Fill,
            Text = "Kam přesunout položky?",
            ForeColor = UiTheme.For(this).Text,
            Font = UiTheme.CreateFont(16F, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft
        }, (c, p) => { c.ForeColor = p.Text; }), 0, 0);
        root.Controls.Add(UiTheme.Bind(this, new Label
        {
            Dock = DockStyle.Fill,
            Text = $"Skupina „{deletedGroupName}“ obsahuje " +
                   GetItemCountText(itemCount) +
                   ". Před odstraněním vyberte cílovou skupinu.",
            ForeColor = UiTheme.For(this).TextMuted,
            Font = UiTheme.CreateFont(9.2F),
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true
        }, (c, p) => { c.ForeColor = p.TextMuted; }), 0, 1);

        _groupBox.Dock = DockStyle.Fill;
        _groupBox.Items.AddRange(_targetGroups.Cast<object>().ToArray());
        _groupBox.SelectedIndex = 0;
        UiTheme.StyleComboBox(_groupBox, this);
        _groupBox.Font = UiTheme.CreateFont(9.8F);
        root.Controls.Add(UiTheme.Bind(this, new FieldSurface(_groupBox)), 0, 2);
        root.Controls.Add(CreateButtons(), 0, 3);
        Controls.Add(root);
    }

    private Control CreateButtons()
    {
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            Margin = Padding.Empty,
            Padding = new Padding(0, 8, 0, 0)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 108F));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 122F));

        var cancelButton = new RoundedButton
        {
            Dock = DockStyle.Fill,
            Text = "Zrušit",
            DialogResult = DialogResult.Cancel,
            Margin = new Padding(0, 0, 7, 0)
        };
        UiTheme.StyleSecondaryButton(cancelButton, this);

        var confirmButton = new RoundedButton
        {
            Dock = DockStyle.Fill,
            Text = "Přesunout",
            Margin = new Padding(7, 0, 0, 0)
        };
        UiTheme.StylePrimaryButton(confirmButton, this);
        confirmButton.Click += (_, _) => Confirm();

        layout.Controls.Add(cancelButton, 1, 0);
        layout.Controls.Add(confirmButton, 2, 0);
        AcceptButton = confirmButton;
        CancelButton = cancelButton;
        return layout;
    }

    private void Confirm()
    {
        SelectedGroupId =
            (_groupBox.SelectedItem as LinkGroup)?.Id
            ?? _targetGroups[0].Id;
        DialogResult = DialogResult.OK;
        Close();
    }

    private static string GetItemCountText(int count)
    {
        return count switch
        {
            1 => "1 položku",
            >= 2 and <= 4 => $"{count} položky",
            _ => $"{count} položek"
        };
    }
}
