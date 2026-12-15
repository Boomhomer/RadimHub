using RadimHub.Controls;
namespace Rozcestnik;

internal sealed class LinkItemDialog : Form
{
    private Color BackgroundColor => UiTheme.For(this).Canvas;
    private Color TextColor => UiTheme.For(this).Text;
    private Color MutedTextColor => UiTheme.For(this).TextMuted;

    private readonly IReadOnlyList<LinkGroup> _groups;
    private readonly LinkItem? _originalItem;
    private readonly bool _isNewItem;
    private readonly TextBox _nameBox = new FluentTextBox();
    private readonly TextBox _pathBox = new FluentTextBox();
    private readonly ComboBox _groupBox = new FluentComboBox();
    private readonly ComboBox _iconTypeBox = new FluentComboBox();
    private readonly FlowLayoutPanel _palettePanel = new();
    private readonly ItemAppearancePreview _preview = new();
    private readonly Label _errorLabel = new();
    private readonly ToolTip _toolTip = new();
    private readonly List<ColorSwatchButton> _swatches = [];

    private string _selectedColorId = ItemColorPalette.DefaultId;

    public LinkItemDialog(
        IReadOnlyList<LinkGroup> groups,
        LinkItem? item = null)
        : this(groups, item, isNewItem: item is null)
    {
    }

    private LinkItemDialog(
        IReadOnlyList<LinkGroup> groups,
        LinkItem? item,
        bool isNewItem)
    {
        ArgumentNullException.ThrowIfNull(groups);

        if (groups.Count == 0)
        {
            throw new ArgumentException(
                "Alespoň jedna skupina je povinná.",
                nameof(groups));
        }

        _groups = groups;
        _originalItem = item;
        _isNewItem = isNewItem;
        BuildInterface();
        FillValues();
    }

    internal static LinkItemDialog CreateForNewItem(
        IReadOnlyList<LinkGroup> groups,
        LinkItem initialItem)
    {
        ArgumentNullException.ThrowIfNull(groups);
        ArgumentNullException.ThrowIfNull(initialItem);
        return new LinkItemDialog(
            groups,
            initialItem,
            isNewItem: true);
    }

    public LinkItem? EditedItem { get; private set; }

    private void BuildInterface()
    {
        Text = _isNewItem
            ? "Přidat položku"
            : "Upravit položku";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(760, 650);
        MinimumSize = new Size(760, 650);
        UiTheme.Bind(this, this, "BackColor", (c, p) => c.BackColor = p.Canvas);
        UiTheme.Bind(this, this, "ForeColor", (c, p) => c.ForeColor = p.Text);
        Font = UiTheme.CreateFont(9.5F);

        var root = UiTheme.Bind(this, new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(30, 24, 30, 22),
            BackColor = BackgroundColor
        }, (c, p) => { c.BackColor = p.Canvas; });

        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 76F));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 56F));

        root.Controls.Add(CreateHeader(), 0, 0);
        root.Controls.Add(CreateContentCard(), 0, 1);
        root.Controls.Add(CreateButtons(), 0, 2);

        Controls.Add(root);

        _nameBox.TextChanged += (_, _) => ClearError();
        _pathBox.TextChanged += (_, _) => { ClearError(); _preview.TargetPath = _pathBox.Text; };
        _groupBox.SelectedIndexChanged += (_, _) => ClearError();
        _iconTypeBox.SelectedIndexChanged += (_, _) =>
        {
            ClearError();
            UpdatePreview();
        };
        Shown += (_, _) =>
        {
            _nameBox.Focus();
            _nameBox.SelectAll();
        };
    }

    private Control CreateContentCard()
    {
        var card = UiTheme.Bind(this, new RoundedPanel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.For(this).Surface,
            BorderColor = UiTheme.For(this).Border,
            BorderWidth = 1,
            CornerRadius = 15,
            Padding = new Padding(20, 16, 20, 16),
            Margin = Padding.Empty
        }, (c, p) => { c.BackColor = p.Surface; c.BorderColor = p.Border; });

        var fields = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 10,
            BackColor = Color.Transparent,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 24F));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 44F));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 28F));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 46F));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 27F));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 44F));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 29F));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 56F));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 98F));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 36F));

        fields.Controls.Add(CreateFieldLabel("Název položky"), 0, 0);
        ConfigureTextBox(_nameBox);
        _nameBox.AccessibleName = "Název položky";
        fields.Controls.Add(UiTheme.Bind(this, new FieldSurface(_nameBox)), 0, 1);

        fields.Controls.Add(
            CreateFieldLabel("Cesta nebo webová adresa"),
            0,
            2);
        fields.Controls.Add(CreatePathRow(), 0, 3);
        fields.Controls.Add(CreateGroupAndIconLabels(), 0, 4);
        fields.Controls.Add(CreateGroupAndIconInputs(), 0, 5);
        fields.Controls.Add(CreateFieldLabel("Barva položky"), 0, 6);
        fields.Controls.Add(CreatePalette(), 0, 7);

        _preview.Dock = DockStyle.Fill;
        _preview.Margin = new Padding(0, 5, 0, 5);
        fields.Controls.Add(_preview, 0, 8);

        _errorLabel.Dock = DockStyle.Fill;
        UiTheme.Bind(this, _errorLabel, "ForeColor", (c, p) => c.ForeColor = p.Danger);
        _errorLabel.Font = UiTheme.CreateFont(8.8F, FontStyle.Bold);
        _errorLabel.TextAlign = ContentAlignment.MiddleLeft;
        _errorLabel.AutoEllipsis = true;
        _errorLabel.Padding = new Padding(2, 4, 2, 0);
        fields.Controls.Add(_errorLabel, 0, 9);

        card.Controls.Add(fields);
        return card;
    }

    private Control CreateHeader()
    {
        var panel = new Panel
        {
            Dock = DockStyle.Fill,
            Margin = Padding.Empty
        };

        var title = UiTheme.Bind(this, new Label
        {
            AutoSize = true,
            Text = _isNewItem
                ? "Nová položka"
                : "Upravit položku",
            ForeColor = TextColor,
            Font = UiTheme.CreateFont(20F, FontStyle.Bold),
            Location = new Point(0, 0)
        }, (c, p) => { c.ForeColor = p.Text; });

        var subtitle = UiTheme.Bind(this, new Label
        {
            AutoSize = true,
            Text = "Zadejte cíl a zvolte vzhled odkazu.",
            ForeColor = MutedTextColor,
            Font = UiTheme.CreateFont(9.3F),
            Location = new Point(2, 40)
        }, (c, p) => { c.ForeColor = p.TextMuted; });

        panel.Controls.Add(title);
        panel.Controls.Add(subtitle);
        return panel;
    }

    private Label CreateFieldLabel(string text)
    {
        return UiTheme.Bind(this, new Label
        {
            Dock = DockStyle.Fill,
            Text = text,
            ForeColor = TextColor,
            Font = UiTheme.CreateFont(9F, FontStyle.Bold),
            TextAlign = ContentAlignment.BottomLeft,
            Margin = Padding.Empty
        }, (c, p) => { c.ForeColor = p.Text; });
    }

    private Control CreatePathRow()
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
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 122F));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 122F));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        ConfigureTextBox(_pathBox);
        _pathBox.AccessibleName = "Cesta nebo webová adresa";
        var pathSurface = UiTheme.Bind(this, new FieldSurface(_pathBox)
        {
            Margin = new Padding(0, 0, 10, 0)
        });

        Button fileButton = CreateSecondaryButton("Vybrat soubor");
        fileButton.Margin = new Padding(0, 0, 8, 0);
        fileButton.Click += (_, _) => BrowseForFile();

        Button folderButton = CreateSecondaryButton("Vybrat složku");
        folderButton.Click += (_, _) => BrowseForFolder();

        layout.Controls.Add(pathSurface, 0, 0);
        layout.Controls.Add(fileButton, 1, 0);
        layout.Controls.Add(folderButton, 2, 0);
        return layout;
    }

    private Control CreateGroupAndIconLabels()
    {
        var layout = CreateTwoColumnLayout();
        layout.Controls.Add(CreateFieldLabel("Skupina"), 0, 0);
        layout.Controls.Add(CreateFieldLabel("Typ ikony"), 1, 0);
        return layout;
    }

    private Control CreateGroupAndIconInputs()
    {
        var layout = CreateTwoColumnLayout();

        ConfigureComboBox(_groupBox);
        _groupBox.AccessibleName = "Skupina";
        _groupBox.Items.AddRange(_groups.Cast<object>().ToArray());
        var groupSurface = UiTheme.Bind(this, new FieldSurface(_groupBox)
        {
            Margin = new Padding(0, 0, 8, 0)
        });

        ConfigureComboBox(_iconTypeBox);
        _iconTypeBox.AccessibleName = "Typ ikony";
        _iconTypeBox.Items.AddRange(["Soubor", "Složka"]);
        var iconSurface = UiTheme.Bind(this, new FieldSurface(_iconTypeBox)
        {
            Margin = new Padding(8, 0, 0, 0)
        });

        layout.Controls.Add(groupSurface, 0, 0);
        layout.Controls.Add(iconSurface, 1, 0);
        return layout;
    }

    private Control CreatePalette()
    {
        _palettePanel.Dock = DockStyle.Fill;
        _palettePanel.FlowDirection = FlowDirection.LeftToRight;
        _palettePanel.WrapContents = false;
        _palettePanel.AutoScroll = false;
        _palettePanel.Margin = Padding.Empty;
        _palettePanel.Padding = new Padding(0, 4, 0, 4);
        _palettePanel.BackColor = Color.Transparent;

        foreach (ItemColorOption option in ItemColorPalette.All)
        {
            var swatch = new ColorSwatchButton(option)
            {
                Width = 55,
                Height = 44,
                Margin = new Padding(0, 0, 9, 0)
            };

            swatch.Click += (_, _) => SelectColor(option.Id);
            _toolTip.SetToolTip(swatch, option.DisplayName);
            _swatches.Add(swatch);
            _palettePanel.Controls.Add(swatch);
        }

        return _palettePanel;
    }

    private Control CreateButtons()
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
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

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
            Text = _isNewItem ? "Přidat" : "Uložit změny",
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

    private TableLayoutPanel CreateTwoColumnLayout()
    {
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };

        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        return layout;
    }

    private Button CreateSecondaryButton(string text)
    {
        var button = new RoundedButton
        {
            Dock = DockStyle.Fill,
            Text = text,
            Margin = Padding.Empty
        };

        UiTheme.StyleSecondaryButton(button, this);
        return button;
    }

    private void ConfigureTextBox(TextBox textBox)
    {
        textBox.Dock = DockStyle.Fill;
        textBox.BorderStyle = BorderStyle.None;
        textBox.Font = UiTheme.CreateFont(10F);
        UiTheme.Bind(this, textBox, "ForeColor", (c, p) => c.ForeColor = p.Text);
        UiTheme.Bind(this, textBox, "BackColor", (c, p) => c.BackColor = p.Surface);
        textBox.Margin = Padding.Empty;
    }

    private void ConfigureComboBox(ComboBox comboBox)
    {
        comboBox.Dock = DockStyle.Fill;
        UiTheme.StyleComboBox(comboBox, this);
        comboBox.Font = UiTheme.CreateFont(9.8F);
    }

    private void FillValues()
    {
        if (_originalItem is null)
        {
            SelectGroup(LinkGroups.GetFallbackGroupId(_groups));
            _iconTypeBox.SelectedIndex = 0;
            SelectColor(ItemColorPalette.DefaultId);
            return;
        }

        _nameBox.Text = _originalItem.Name;
        _pathBox.Text = _originalItem.Path;
        SelectGroup(_originalItem.GroupId);
        _iconTypeBox.SelectedIndex =
            _originalItem.IconType == ItemIconType.Folder ? 1 : 0;
        SelectColor(_originalItem.ColorId);
    }

    private void SelectColor(string colorId)
    {
        _selectedColorId = ItemColorPalette.Get(colorId).Id;

        foreach (ColorSwatchButton swatch in _swatches)
        {
            swatch.IsSelected = swatch.Option.Id == _selectedColorId;
        }

        UpdatePreview();
        ClearError();
    }

    private void UpdatePreview()
    {
        _preview.IconType = SelectedIconType;
        _preview.ColorId = _selectedColorId;
        _preview.TargetPath = _pathBox.Text;
    }

    private ItemIconType SelectedIconType =>
        _iconTypeBox.SelectedIndex == 1
            ? ItemIconType.Folder
            : ItemIconType.File;

    private void Confirm()
    {
        string name = _nameBox.Text.Trim();
        string path = _pathBox.Text.Trim();
        LinkGroup? group = _groupBox.SelectedItem as LinkGroup;

        if (name.Length == 0)
        {
            ShowError("Zadejte název položky.", _nameBox);
            return;
        }

        if (path.Length == 0)
        {
            ShowError(
                "Zadejte cestu, webovou adresu nebo vyberte soubor či složku.",
                _pathBox);
            return;
        }

        if (group is null)
        {
            ShowError(
                "Vyberte skupinu.",
                _groupBox);
            return;
        }

        EditedItem = _isNewItem
            ? LinkItem.Create(
                name,
                path,
                group.Id,
                SelectedIconType,
                _selectedColorId)
            : _originalItem!.CreateEditedCopy(
                name,
                path,
                group.Id,
                SelectedIconType,
                _selectedColorId);

        DialogResult = DialogResult.OK;
        Close();
    }

    private void SelectGroup(string? groupId)
    {
        LinkGroup? group = LinkGroups.FindById(_groups, groupId)
            ?? _groups.FirstOrDefault();
        _groupBox.SelectedItem = group;
    }

    private void BrowseForFile()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Vyberte soubor nebo aplikaci",
            Filter =
                "Všechny soubory (*.*)|*.*|" +
                "Aplikace (*.exe)|*.exe",
            CheckFileExists = true,
            CheckPathExists = true,
            Multiselect = false
        };

        if (File.Exists(_pathBox.Text))
        {
            dialog.InitialDirectory =
                Path.GetDirectoryName(_pathBox.Text);
            dialog.FileName = Path.GetFileName(_pathBox.Text);
        }

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _pathBox.Text = dialog.FileName;
            _iconTypeBox.SelectedIndex = 0;
        }
    }

    private void BrowseForFolder()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Vyberte složku",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = true
        };

        if (Directory.Exists(_pathBox.Text))
        {
            dialog.SelectedPath = _pathBox.Text;
        }

        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _pathBox.Text = dialog.SelectedPath;
            _iconTypeBox.SelectedIndex = 1;
        }
    }

    private void ShowError(string message, Control control)
    {
        _errorLabel.Text = message;
        control.Focus();
    }

    private void ClearError()
    {
        _errorLabel.Text = string.Empty;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _toolTip.Dispose();
        }

        base.Dispose(disposing);
    }
}
