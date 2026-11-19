using RadimHub.Controls;
namespace Rozcestnik;

internal sealed class BulkLinkImportDialog : Form
{
    private readonly IReadOnlyList<DroppedLinkCandidate> _candidates;
    private readonly IReadOnlyList<LinkGroup> _groups;
    private readonly ComboBox _groupBox = new FluentComboBox();
    private readonly FlowLayoutPanel _palettePanel = new();
    private readonly List<ColorSwatchButton> _swatches = [];
    private readonly ToolTip _toolTip = new();
    private string _selectedColorId = ItemColorPalette.DefaultId;

    public BulkLinkImportDialog(
        IReadOnlyList<DroppedLinkCandidate> candidates,
        IReadOnlyList<LinkGroup> groups,
        string initialGroupId)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(groups);

        if (candidates.Count == 0)
        {
            throw new ArgumentException(
                "Seznam přidávaných položek nesmí být prázdný.",
                nameof(candidates));
        }

        if (groups.Count == 0)
        {
            throw new ArgumentException(
                "Alespoň jedna skupina je povinná.",
                nameof(groups));
        }

        _candidates = candidates;
        _groups = groups;
        SelectedGroupId = LinkGroups.FindById(
                groups,
                initialGroupId)?.Id
            ?? LinkGroups.GetFallbackGroupId(groups);
        BuildInterface();
        FillValues();
    }

    public string SelectedGroupId { get; private set; }

    public string SelectedColorId { get; private set; } =
        ItemColorPalette.DefaultId;

    private void BuildInterface()
    {
        Text = "Přidat více položek";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(720, 570);
        MinimumSize = new Size(720, 570);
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
        root.Controls.Add(CreateContentCard(), 0, 1);
        root.Controls.Add(CreateButtons(), 0, 2);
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
            Text = $"Přidat {_candidates.Count} položek",
            ForeColor = UiTheme.For(this).Text,
            Font = UiTheme.CreateFont(20F, FontStyle.Bold),
            Location = new Point(0, 0)
        }, (c, p) => { c.ForeColor = p.Text; }));
        panel.Controls.Add(UiTheme.Bind(this, new Label
        {
            AutoSize = true,
            Text = "Zvolte společnou skupinu a barvu přetažených položek.",
            ForeColor = UiTheme.For(this).TextMuted,
            Font = UiTheme.CreateFont(9.3F),
            Location = new Point(2, 40)
        }, (c, p) => { c.ForeColor = p.TextMuted; }));

        return panel;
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
            RowCount = 6,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            BackColor = Color.Transparent
        };

        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 24F));
        fields.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 48F));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 58F));

        fields.Controls.Add(CreateFieldLabel("Položky"), 0, 0);
        fields.Controls.Add(CreateItemsList(), 0, 1);
        fields.Controls.Add(CreateFieldLabel("Skupina"), 0, 2);
        fields.Controls.Add(CreateGroupField(), 0, 3);
        fields.Controls.Add(CreateFieldLabel("Barva"), 0, 4);
        fields.Controls.Add(CreatePalette(), 0, 5);
        card.Controls.Add(fields);
        return card;
    }

    private Control CreateItemsList()
    {
        var list = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            HeaderStyle = ColumnHeaderStyle.Nonclickable,
            FullRowSelect = true,
            MultiSelect = false,
            HideSelection = false,
            BorderStyle = BorderStyle.None,
            Font = UiTheme.CreateFont(9F),
            AccessibleName = "Přidávané položky"
        };

        list.Columns.Add("Typ", 72);
        list.Columns.Add("Název", 170);
        list.Columns.Add("Cesta", 350);

        foreach (DroppedLinkCandidate candidate in _candidates)
        {
            var item = new ListViewItem(
                candidate.IconType == ItemIconType.Folder
                    ? "Složka"
                    : "Soubor");
            item.SubItems.Add(candidate.Name);
            item.SubItems.Add(candidate.Path);
            list.Items.Add(item);
        }

        return UiTheme.Bind(this, new FieldSurface(list));
    }

    private Control CreateGroupField()
    {
        _groupBox.Dock = DockStyle.Fill;
        _groupBox.Items.AddRange(_groups.Cast<object>().ToArray());
        _groupBox.AccessibleName = "Skupina přidávaných položek";
        UiTheme.StyleComboBox(_groupBox, this);
        _groupBox.Font = UiTheme.CreateFont(9.8F);
        _groupBox.Margin = Padding.Empty;
        return UiTheme.Bind(this, new FieldSurface(_groupBox));
    }

    private Control CreatePalette()
    {
        _palettePanel.Dock = DockStyle.Fill;
        _palettePanel.FlowDirection = FlowDirection.LeftToRight;
        _palettePanel.WrapContents = false;
        _palettePanel.AutoScroll = false;
        _palettePanel.Margin = Padding.Empty;
        _palettePanel.Padding = new Padding(0, 5, 0, 5);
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

        var cancelButton = new RoundedButton
        {
            Dock = DockStyle.Fill,
            Text = "Zrušit",
            DialogResult = DialogResult.Cancel,
            Margin = new Padding(0, 8, 8, 9)
        };
        UiTheme.StyleSecondaryButton(cancelButton, this);

        var addButton = new RoundedButton
        {
            Dock = DockStyle.Fill,
            Text = "Přidat vše",
            Margin = new Padding(8, 8, 0, 9)
        };
        UiTheme.StylePrimaryButton(addButton, this);
        addButton.Click += (_, _) => Confirm();

        layout.Controls.Add(cancelButton, 1, 0);
        layout.Controls.Add(addButton, 2, 0);
        AcceptButton = addButton;
        CancelButton = cancelButton;
        return layout;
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

    private void FillValues()
    {
        _groupBox.SelectedItem =
            LinkGroups.FindById(_groups, SelectedGroupId)
            ?? _groups[0];
        SelectColor(ItemColorPalette.DefaultId);
    }

    private void SelectColor(string colorId)
    {
        _selectedColorId = ItemColorPalette.Get(colorId).Id;

        foreach (ColorSwatchButton swatch in _swatches)
        {
            swatch.IsSelected = swatch.Option.Id == _selectedColorId;
        }
    }

    private void Confirm()
    {
        SelectedGroupId =
            (_groupBox.SelectedItem as LinkGroup)?.Id
            ?? LinkGroups.GetFallbackGroupId(_groups);
        SelectedColorId = _selectedColorId;
        DialogResult = DialogResult.OK;
        Close();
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
