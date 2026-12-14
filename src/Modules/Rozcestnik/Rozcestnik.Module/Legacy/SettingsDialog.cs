using RadimHub.Controls;
using System.Diagnostics;

namespace Rozcestnik;

internal sealed class SettingsDialog : Form
{
    private Color BackgroundColor => UiTheme.For(this).Canvas;
    private Color TextColor => UiTheme.For(this).Text;
    private Color MutedTextColor => UiTheme.For(this).TextMuted;

    private readonly ComboBox _viewBox = new FluentComboBox();
    private readonly ComboBox _sortBox = new FluentComboBox();
    private readonly ComboBox _tileColumnsBox = new FluentComboBox();
    private readonly ComboBox _listColumnsBox = new FluentComboBox();
    private readonly ComboBox _condensedColumnsBox = new FluentComboBox();
    private readonly string _linksFilePath;
    private readonly string _groupName;

    public SettingsDialog(
        ItemViewMode viewMode,
        LinkSortMode sortMode,
        string linksFilePath)
        : this(
            viewMode,
            sortMode,
            AppPreferences.DefaultTileColumnCount,
            AppPreferences.DefaultListColumnCount,
            AppPreferences.DefaultCondensedColumnCount,
            linksFilePath,
            LinkGroups.AllName)
    {
    }

    public SettingsDialog(
        ItemViewMode viewMode,
        LinkSortMode sortMode,
        int tileColumnCount,
        int listColumnCount,
        int condensedColumnCount,
        string linksFilePath,
        string groupName)
    {
        _linksFilePath = linksFilePath;
        _groupName = groupName;
        SelectedViewMode = viewMode;
        SelectedSortMode = sortMode;
        SelectedTileColumnCount = AppPreferences.NormalizeColumnCount(
            tileColumnCount,
            AppPreferences.DefaultTileColumnCount);
        SelectedListColumnCount = AppPreferences.NormalizeColumnCount(
            listColumnCount,
            AppPreferences.DefaultListColumnCount);
        SelectedCondensedColumnCount = AppPreferences.NormalizeColumnCount(
            condensedColumnCount,
            AppPreferences.DefaultCondensedColumnCount);
        BuildInterface();
        FillValues();
    }

    public ItemViewMode SelectedViewMode { get; private set; }

    public LinkSortMode SelectedSortMode { get; private set; }

    public int SelectedTileColumnCount { get; private set; }

    public int SelectedListColumnCount { get; private set; }
    public int SelectedCondensedColumnCount { get; private set; }

    private void BuildInterface()
    {
        Text = "Nastavení";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(660, 670);
        MinimumSize = new Size(660, 670);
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
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 86F));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 56F));

        root.Controls.Add(CreateHeader(), 0, 0);
        root.Controls.Add(CreateContentCard(), 0, 1);
        root.Controls.Add(CreateButtons(), 0, 2);

        Controls.Add(root);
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
            RowCount = 12,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 25F));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 45F));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 29F));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 45F));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 29F));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 45F));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 29F));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 45F));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 29F));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 45F));
        fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 31F));
        fields.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        ConfigureComboBox(_viewBox);
        _viewBox.Items.AddRange(["Dlaždice", "Dlouhé řádky", "Condensed – kompaktní seznam"]);
        ConfigureComboBox(_sortBox);
        _sortBox.Items.AddRange(
        [
            "Název A–Z",
            "Název Z–A",
            "Skupina A–Z",
            "Ruční pořadí"
        ]);
        ConfigureComboBox(_tileColumnsBox);
        ConfigureComboBox(_listColumnsBox);
        ConfigureComboBox(_condensedColumnsBox);

        for (int count = AppPreferences.MinimumColumnCount;
             count <= AppPreferences.MaximumColumnCount;
             count++)
        {
            string label = GetColumnCountText(count);
            _tileColumnsBox.Items.Add(label);
            _listColumnsBox.Items.Add(label);
            _condensedColumnsBox.Items.Add(label);
        }

        fields.Controls.Add(CreateFieldLabel("Zobrazení této skupiny"), 0, 0);
        fields.Controls.Add(UiTheme.Bind(this, new FieldSurface(_viewBox)), 0, 1);
        fields.Controls.Add(CreateFieldLabel("Řazení – všechny skupiny"), 0, 2);
        fields.Controls.Add(UiTheme.Bind(this, new FieldSurface(_sortBox)), 0, 3);
        fields.Controls.Add(
            CreateFieldLabel("Počet sloupců – dlaždice"),
            0,
            4);
        fields.Controls.Add(UiTheme.Bind(this, new FieldSurface(_tileColumnsBox)), 0, 5);
        fields.Controls.Add(
            CreateFieldLabel("Počet sloupců – dlouhé řádky"),
            0,
            6);
        fields.Controls.Add(UiTheme.Bind(this, new FieldSurface(_listColumnsBox)), 0, 7);
        fields.Controls.Add(CreateFieldLabel("Počet sloupců – Condensed"), 0, 8);
        fields.Controls.Add(UiTheme.Bind(this, new FieldSurface(_condensedColumnsBox)), 0, 9);
        fields.Controls.Add(CreateFieldLabel("Datový soubor"), 0, 10);
        fields.Controls.Add(CreateDataFileRow(), 0, 11);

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
            Text = "Nastavení",
            ForeColor = TextColor,
            Font = UiTheme.CreateFont(20F, FontStyle.Bold),
            Location = new Point(0, 0)
        }, (c, p) => { c.ForeColor = p.Text; });

        var subtitle = UiTheme.Bind(this, new Label
        {
            AutoSize = false,
            Size = new Size(590, 38),
            AutoEllipsis = true,
            Text = $"Zobrazení a sloupce pro skupinu „{_groupName}“.\nKaždá skupina si pamatuje vlastní nastavení.",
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

    private Control CreateDataFileRow()
    {
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };

        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 160F));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        var pathBox = UiTheme.Bind(this, new FluentTextBox
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            Text = _linksFilePath,
            BorderStyle = BorderStyle.None,
            Font = UiTheme.CreateFont(9F),
            ForeColor = MutedTextColor,
            BackColor = UiTheme.For(this).Surface,
            Margin = Padding.Empty
        }, (c, p) => { c.ForeColor = p.TextMuted; c.BackColor = p.Surface; });
        var pathSurface = UiTheme.Bind(this, new FieldSurface(pathBox)
        {
            Margin = new Padding(0, 0, 10, 0)
        });

        var openButton = new RoundedButton
        {
            Dock = DockStyle.Top,
            Height = 40,
            Text = "Otevřít složku dat",
            Icon = UiIcon.Folder,
            IconSize = 16,
            Margin = Padding.Empty
        };
        UiTheme.StyleSecondaryButton(openButton, this);
        openButton.Click += (_, _) => OpenDataDirectory();

        var toolTip = new ToolTip();
        toolTip.SetToolTip(pathBox, _linksFilePath);
        Disposed += (_, _) => toolTip.Dispose();

        layout.Controls.Add(pathSurface, 0, 0);
        layout.Controls.Add(openButton, 1, 0);
        return layout;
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

    private void ConfigureComboBox(ComboBox comboBox)
    {
        comboBox.Dock = DockStyle.Fill;
        UiTheme.StyleComboBox(comboBox, this);
        comboBox.Font = UiTheme.CreateFont(9.8F);
        comboBox.Margin = Padding.Empty;
    }

    private void FillValues()
    {
        _viewBox.SelectedIndex = (int)SelectedViewMode;
        _sortBox.SelectedIndex = SelectedSortMode switch
        {
            LinkSortMode.NameDescending => 1,
            LinkSortMode.GroupAscending => 2,
            LinkSortMode.Manual => 3,
            _ => 0
        };
        _tileColumnsBox.SelectedIndex =
            SelectedTileColumnCount - AppPreferences.MinimumColumnCount;
        _listColumnsBox.SelectedIndex =
            SelectedListColumnCount - AppPreferences.MinimumColumnCount;
        _condensedColumnsBox.SelectedIndex =
            SelectedCondensedColumnCount - AppPreferences.MinimumColumnCount;
    }

    private void Confirm()
    {
        SelectedViewMode = (ItemViewMode)_viewBox.SelectedIndex;
        SelectedSortMode = _sortBox.SelectedIndex switch
        {
            1 => LinkSortMode.NameDescending,
            2 => LinkSortMode.GroupAscending,
            3 => LinkSortMode.Manual,
            _ => LinkSortMode.NameAscending
        };
        SelectedTileColumnCount =
            _tileColumnsBox.SelectedIndex +
            AppPreferences.MinimumColumnCount;
        SelectedListColumnCount =
            _listColumnsBox.SelectedIndex +
            AppPreferences.MinimumColumnCount;
        SelectedCondensedColumnCount =
            _condensedColumnsBox.SelectedIndex + AppPreferences.MinimumColumnCount;

        DialogResult = DialogResult.OK;
        Close();
    }

    private static string GetColumnCountText(int count)
    {
        string suffix = count switch
        {
            1 => "sloupec",
            2 or 3 or 4 => "sloupce",
            _ => "sloupců"
        };

        return $"{count} {suffix}";
    }

    private void OpenDataDirectory()
    {
        try
        {
            string directory = Path.GetDirectoryName(_linksFilePath)
                ?? AppPaths.DataDirectory;
            Directory.CreateDirectory(directory);

            Process.Start(new ProcessStartInfo
            {
                FileName = directory,
                UseShellExecute = true
            });
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                this,
                "Složku s daty se nepodařilo otevřít.\n\n" +
                exception.Message,
                "Chyba",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }
}
