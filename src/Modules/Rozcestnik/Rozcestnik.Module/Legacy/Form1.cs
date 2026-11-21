using RadimHub.Controls;
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Rozcestnik;

public partial class Form1 : UserControl
{
    private static readonly TimeSpan FolderMetadataUiBatchDelay =
        TimeSpan.FromMilliseconds(100);
    private const int FolderMetadataUiBatchSize = 24;

    private Color _backgroundColor => UiTheme.For(this).Canvas;
    private Color _sidebarColor => UiTheme.For(this).Sidebar;
    private Color _accentColor => UiTheme.For(this).Accent;
    private Color _textColor => UiTheme.For(this).Text;
    private Color _mutedTextColor => UiTheme.For(this).TextMuted;

    private readonly BufferedFlowLayoutPanel _tilesPanel = new();
    private readonly FlowLayoutPanel _groupsPanel = new();
    private readonly TextBox _searchBox = new FluentTextBox();
    private readonly RoundedButton _gridViewButton = new();
    private readonly RoundedButton _listViewButton = new();
    private readonly RoundedButton _condensedViewButton = new();
    private readonly RoundedButton _sortButton = new();
    private readonly Label _versionLabel = new();
    private readonly PillLabel _itemCountLabel = new();
    private readonly ToolTip _toolTip = new();
    private readonly System.Windows.Forms.Timer _copyFeedbackTimer = new()
    {
        Interval = 150
    };
    private readonly Dictionary<RoundedButton, long> _copyFeedbackDeadlines = [];
    public event EventHandler? ActivationRequested;
    private Form? _hostWindow;
    protected override void OnParentChanged(EventArgs e)
    {
        base.OnParentChanged(e);
        if (_hostWindow is not null) _hostWindow.Resize -= HostWindowResized;
        _hostWindow = FindForm();
        if (_hostWindow is not null) _hostWindow.Resize += HostWindowResized;
    }
    private void HostWindowResized(object? sender, EventArgs e)
    {
        if (_systemIntegration && Visible && _hostWindow?.WindowState == FormWindowState.Minimized)
            _hostWindow.Hide();
    }
    private readonly FolderMetadataProvider _folderMetadataProvider;
    private readonly bool _systemIntegration;
    internal Task StopMetadataAsync()
    {
        _folderMetadataCancellation.Cancel();
        _folderMetadataGenerationCancellation.Cancel();
        _folderMetadataProvider.Dispose();
        return _folderMetadataProvider.DisposalCompletion;
    }

    private readonly CancellationTokenSource _folderMetadataCancellation = new();
    private readonly CancellationToken _folderMetadataToken;
    private CancellationTokenSource _folderMetadataGenerationCancellation = new();
    private readonly List<FolderMetadataBinding> _folderMetadataBindings = [];
    private readonly ConcurrentQueue<FolderMetadataUpdate>
        _pendingFolderMetadataUpdates = new();
    private readonly Icon _applicationIcon = AppIcon.Create();
    private readonly NotifyIcon _trayIcon = new();
    private readonly ContextMenuStrip _trayMenu = new();
    private const int ItemRenderBatchSize = 12;
    private readonly System.Windows.Forms.Timer _itemRenderTimer = new() { Interval = 16 };
    private int _nextMetadataBinding;
    private readonly List<LinkItem> _displayedItems = [];
    private readonly List<RoundedPanel> _displayedItemControls = [];
    private readonly Dictionary<LinkItem, RoundedPanel> _itemControlCache = [];
    private readonly HashSet<string> _hoveredItemIds =
        new(StringComparer.Ordinal);

    private readonly LinkStore _linkStore;
    private readonly AppData _appData;
    private readonly string? _startupWarning;
    private string _selectedGroupId = LinkGroups.AllId;
    private ItemViewMode? _cachedViewMode;
    private LinkSortMode _sortMode;
    private int _selectedItemIndex = -1;
    private bool _isKeyboardSelectionVisible;
    private bool _hotKeyRegistered;
    private int _displayGeneration;
    private int _folderMetadataFlushScheduled;
    private int _lastTilesPanelClientWidth = -1;
    private Control? _emptyStateControl;

    private List<LinkItem> Items => _appData.Links;
    private ViewPreferences CurrentView => _appData.Settings.GetGroupView(_selectedGroupId);

    public Form1()
        : this(new LinkStore(AppPaths.LinksFilePath))
    {
    }

    internal Form1(LinkStore linkStore, StoreLoadResult? startupResult = null,
        FolderMetadataProvider? folderMetadataProvider = null, bool systemIntegration = true)
    {
        _systemIntegration = systemIntegration;
        _folderMetadataProvider = folderMetadataProvider ?? new FolderMetadataProvider();
        _folderMetadataToken = _folderMetadataCancellation.Token;
        _linkStore = linkStore
            ?? throw new ArgumentNullException(nameof(linkStore));

        StoreLoadResult loadResult = startupResult ?? _linkStore.LoadOrCreate();
        if (!loadResult.CanEdit)
            throw new InvalidOperationException(loadResult.WarningMessage);
        _appData = loadResult.Data!;
        _startupWarning = loadResult.WarningMessage;
        _sortMode = _appData.Settings.SortMode;
        _copyFeedbackTimer.Tick += (_, _) => ResetExpiredCopyFeedback();

        _itemRenderTimer.Tick += (_, _) => RenderNextItems();

        BuildInterface();
        DisplayItems();
        ConfigureFileDrop();

        Load += (_, _) =>
        {
            StartPendingFolderMetadataLoads();
            ShowStartupWarning();
            FocusSearch();
        };
    }

    private void BuildInterface()
    {
        SuspendLayout();

        Text = AppInstance.WindowTitle;
        MinimumSize = new Size(960, 620);
        Size = new Size(1220, 780);
        UiTheme.Bind(this, this, "BackColor", (c, p) => c.BackColor = p.Canvas);
        UiTheme.Bind(this, this, "ForeColor", (c, p) => c.ForeColor = p.Text);
        Font = UiTheme.CreateFont(10F);
        AutoScaleMode = AutoScaleMode.Dpi;
        DoubleBuffered = true;

        var rootLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };

        rootLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 236F));
        rootLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        rootLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        rootLayout.Controls.Add(CreateSidebar(), 0, 0);
        rootLayout.Controls.Add(CreateMainArea(), 1, 0);

        Controls.Add(rootLayout);
        ConfigureTrayIcon();
        ResumeLayout(true);
    }

    internal void ApplyTheme(RadimHub.Contracts.HubTheme theme)
    {
        if (IsDisposed || Disposing) return;
        UiTheme.SetPalette(this, ModulePalette.For(theme));
        UpdateViewButtons();
        foreach (var pair in _itemControlCache)
            if (!pair.Value.IsDisposed)
                ApplyItemCardState(pair.Value, pair.Key, _hoveredItemIds.Contains(pair.Key.Id));
        Invalidate(true);
    }

    private void ConfigureTrayIcon()
    {
        if (!_systemIntegration) return;
        UiTheme.StyleContextMenu(_trayMenu, this);

        ToolStripItem openItem = _trayMenu.Items.Add(
            "Otevřít Rozcestník",
            null,
            (_, _) => ShowLauncher());
        openItem.Padding = new Padding(7, 5, 9, 5);

        _trayMenu.Items.Add(new ToolStripSeparator());

        ToolStripItem exitItem = _trayMenu.Items.Add(
            "Ukončit",
            null,
            (_, _) => ExitApplication());
        exitItem.Padding = new Padding(7, 5, 9, 5);

        _trayIcon.Text = "Rozcestník";
        _trayIcon.Icon = _applicationIcon;
        _trayIcon.ContextMenuStrip = _trayMenu;
        _trayIcon.Visible = true;
        _trayIcon.MouseDoubleClick += (_, eventArgs) =>
        {
            if (eventArgs.Button == MouseButtons.Left)
            {
                ShowLauncher();
            }
        };
    }

    private void ConfigureFileDrop()
    {
        EnableFileDrop(this);
    }

    private void EnableFileDrop(Control control)
    {
        control.AllowDrop = true;
        control.DragEnter -= FileDrop_DragEnter;
        control.DragOver -= FileDrop_DragOver;
        control.DragDrop -= FileDrop_DragDrop;
        control.ControlAdded -= FileDrop_ControlAdded;
        control.DragEnter += FileDrop_DragEnter;
        control.DragOver += FileDrop_DragOver;
        control.DragDrop += FileDrop_DragDrop;
        control.ControlAdded += FileDrop_ControlAdded;

        foreach (Control child in control.Controls)
        {
            EnableFileDrop(child);
        }
    }

    private void FileDrop_ControlAdded(
        object? sender,
        ControlEventArgs eventArgs)
    {
        if (eventArgs.Control is Control control)
        {
            EnableFileDrop(control);
        }
    }

    private void FileDrop_DragEnter(object? sender, DragEventArgs eventArgs)
    {
        SetFileDropEffect(eventArgs);
    }

    private void FileDrop_DragOver(object? sender, DragEventArgs eventArgs)
    {
        SetFileDropEffect(eventArgs);
    }

    private static void SetFileDropEffect(DragEventArgs eventArgs)
    {
        eventArgs.Effect = GetDroppedPaths(eventArgs.Data).Length > 0
            ? DragDropEffects.Copy
            : DragDropEffects.None;
    }

    private void FileDrop_DragDrop(object? sender, DragEventArgs eventArgs)
    {
        string[] paths = GetDroppedPaths(eventArgs.Data);
        eventArgs.Effect = paths.Length > 0
            ? DragDropEffects.Copy
            : DragDropEffects.None;

        if (paths.Length > 0)
        {
            ImportDroppedPaths(paths);
        }
    }

    private static string[] GetDroppedPaths(IDataObject? data)
    {
        return data?.GetDataPresent(DataFormats.FileDrop) == true &&
               data.GetData(DataFormats.FileDrop) is string[] paths
            ? paths
            : [];
    }

    private void ShowLauncher()
    {
        if (IsDisposed || Disposing)
        {
            return;
        }

        ActivationRequested?.Invoke(this, EventArgs.Empty);
        Form? shell = FindForm();
        if (shell is not null)
        {
            shell.Show();
            if (shell.WindowState == FormWindowState.Minimized) shell.WindowState = FormWindowState.Normal;
            shell.Activate();
        }
        HideKeyboardSelection();
        FocusSearch(selectAll: true);
    }

    internal void RequestActivation()
    {
        if (IsDisposed || !IsHandleCreated)
        {
            return;
        }

        try
        {
            if (InvokeRequired)
            {
                Invoke((Action)ShowLauncher);
            }
            else
            {
                ShowLauncher();
            }
        }
        catch (Exception exception) when (
            exception is InvalidOperationException or
            ObjectDisposedException)
        {
            // Okno se mezitím ukončilo.
        }
    }

    private void HideToTray()
    {
        if (!Visible)
        {
            return;
        }

        FindForm()?.Hide();
    }

    private void ExitApplication()
    {
        FindForm()?.Close();
    }

    private Control CreateSidebar()
    {
        var sidebar = UiTheme.Bind(this, new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = _sidebarColor,
            Padding = new Padding(14, 20, 14, 16)
        }, (c, p) => { c.BackColor = p.Sidebar; });

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            BackColor = Color.Transparent
        };

        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 164F));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34F));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50F));

        var logoPanel = UiTheme.Bind(this, new ModuleBrandPanel
        {
            Dock = DockStyle.Fill,
        }, (c, p) => c.ApplyPalette(p));

        var brandLogo = UiTheme.Bind(this, new ModuleBrandMark
        {
            Size = new Size(42, 42),
            Location = new Point(4, 2),
            TabStop = false
        }, (c, p) => c.ApplyPalette(p));

        var logo = new Label
        {
            AutoSize = true,
            Text = "ROZCESTNÍK",
            ForeColor = Color.White,
            Font = UiTheme.CreateFont(13.5F, FontStyle.Bold),
            Location = new Point(57, 3)
        };

        var subtitle = UiTheme.Bind(this, new Label
        {
            AutoSize = true,
            Text = "Vše důležité po ruce",
            ForeColor = UiTheme.For(this).SidebarMuted,
            Font = UiTheme.CreateFont(8.8F),
            Location = new Point(58, 29)
        }, (c, p) => { c.ForeColor = p.SidebarMuted; });

        logoPanel.Controls.Add(brandLogo);
        logoPanel.Controls.Add(logo);
        logoPanel.Controls.Add(subtitle);

        var groupsTitle = UiTheme.Bind(this, new Label
        {
            Dock = DockStyle.Fill,
            Text = "SKUPINY",
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = UiTheme.For(this).SidebarMuted,
            Font = UiTheme.CreateFont(8F, FontStyle.Bold),
            Padding = new Padding(9, 0, 0, 0)
        }, (c, p) => { c.ForeColor = p.SidebarMuted; });

        var groupsHeader = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        groupsHeader.ColumnStyles.Add(
            new ColumnStyle(SizeType.Percent, 100F));
        groupsHeader.ColumnStyles.Add(
            new ColumnStyle(SizeType.Absolute, 34F));

        var manageGroupsButton = UiTheme.Bind(this, new RoundedButton
        {
            Dock = DockStyle.Fill,
            Text = string.Empty,
            Icon = UiIcon.Plus,
            IconSize = 15,
            BackColor = UiTheme.For(this).Sidebar,
            ForeColor = UiTheme.For(this).SidebarMuted,
            FlatStyle = FlatStyle.Flat,
            CornerRadius = 8,
            Margin = new Padding(2, 3, 2, 3),
            AccessibleName = "Spravovat skupiny"
        }, (c, p) => { c.BackColor = p.Sidebar; c.ForeColor = p.SidebarMuted; });
        manageGroupsButton.FlatAppearance.BorderSize = 0;
        UiTheme.Bind(this, manageGroupsButton, "FlatAppearance.MouseOverBackColor", (c, p) => c.FlatAppearance.MouseOverBackColor = p.SidebarHover);
        manageGroupsButton.Click += (_, _) => OpenGroupManager();
        _toolTip.SetToolTip(manageGroupsButton, "Spravovat skupiny");

        groupsHeader.Controls.Add(groupsTitle, 0, 0);
        groupsHeader.Controls.Add(manageGroupsButton, 1, 0);

        _groupsPanel.Dock = DockStyle.Fill;
        _groupsPanel.FlowDirection = FlowDirection.TopDown;
        _groupsPanel.WrapContents = false;
        _groupsPanel.AutoScroll = true;
        _groupsPanel.BackColor = Color.Transparent;
        _groupsPanel.Padding = new Padding(0, 5, 0, 0);
        _groupsPanel.Margin = Padding.Empty;

        RebuildGroupButtons();

        NavigationButton settingsButton = CreateSidebarButton(
            "Nastavení",
            UiIcon.Settings);
        settingsButton.Dock = DockStyle.Fill;
        settingsButton.Margin = Padding.Empty;
        settingsButton.Click += (_, _) => OpenSettings();

        layout.Controls.Add(logoPanel, 0, 0);
        layout.Controls.Add(groupsHeader, 0, 1);
        layout.Controls.Add(_groupsPanel, 0, 2);
        layout.Controls.Add(settingsButton, 0, 3);

        sidebar.Controls.Add(layout);
        return sidebar;
    }

    private void RebuildGroupButtons()
    {
        if (_selectedGroupId != LinkGroups.AllId &&
            LinkGroups.FindById(_appData.Groups, _selectedGroupId) is null)
        {
            _selectedGroupId = LinkGroups.AllId;
        }

        _groupsPanel.SuspendLayout();
        _groupsPanel.Controls.Clear();
        _groupsPanel.Controls.Add(CreateGroupButton(
            LinkGroups.AllId,
            LinkGroups.AllName,
            UiIcon.Home));

        foreach (LinkGroup group in _appData.Groups)
        {
            _groupsPanel.Controls.Add(CreateGroupButton(
                group.Id,
                group.Name,
                GroupIconCatalog.ToUiIcon(group.Icon)));
        }

        _groupsPanel.ResumeLayout(true);
    }

    private Button CreateGroupButton(
        string groupId,
        string groupName,
        UiIcon icon)
    {
        NavigationButton button = CreateSidebarButton(
            groupName,
            icon);
        button.Tag = groupId;
        button.IsSelected = groupId == _selectedGroupId;

        button.Click += GroupButton_Click;
        return button;
    }

    private NavigationButton CreateSidebarButton(
        string text,
        UiIcon icon)
    {
        return UiTheme.Bind(this, new NavigationButton
        {
            Text = text,
            Icon = icon,
            Width = 204,
            Height = 46,
            Margin = new Padding(0, 0, 0, 4),
            AccessibleName = text
        });
    }

    private Control CreateMainArea()
    {
        var mainLayout = UiTheme.Bind(this, new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(32, 24, 32, 22),
            BackColor = _backgroundColor
        }, (c, p) => { c.BackColor = p.Canvas; });

        mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 82F));
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 72F));
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        mainLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24F));

        mainLayout.Controls.Add(CreateHeader(), 0, 0);
        mainLayout.Controls.Add(CreateToolbar(), 0, 1);

        _tilesPanel.Dock = DockStyle.Fill;
        _tilesPanel.AutoScroll = true;
        _tilesPanel.WrapContents = true;
        _tilesPanel.FlowDirection = FlowDirection.LeftToRight;
        _tilesPanel.Padding = new Padding(0, 14, 12, 10);
        _tilesPanel.Margin = Padding.Empty;
        UiTheme.Bind(this, _tilesPanel, "BackColor", (c, p) => c.BackColor = p.Canvas);
        _tilesPanel.Resize += (_, _) =>
        {
            ResizeItems();
            if (_itemRenderTimer.Enabled)
                RenderViewport();
        };

        mainLayout.Controls.Add(_tilesPanel, 0, 2);
        mainLayout.Controls.Add(CreateVersionLabel(), 0, 3);
        return mainLayout;
    }

    private Control CreateVersionLabel()
    {
        _versionLabel.Dock = DockStyle.Fill;
        _versionLabel.Text = "Přehled změn";
        _versionLabel.TextAlign = ContentAlignment.BottomRight;
        UiTheme.Bind(this, _versionLabel, "ForeColor", (c, p) => c.ForeColor = p.TextSubtle);
        _versionLabel.Font = UiTheme.CreateFont(8.3F);
        _versionLabel.Margin = Padding.Empty;
        _versionLabel.Padding = new Padding(0, 0, 2, 0);
        _versionLabel.Cursor = Cursors.Hand;
        _versionLabel.AccessibleName = "Zobrazit přehled změn";
        _versionLabel.Click += (_, _) => OpenChangelog();
        _versionLabel.MouseEnter += (_, _) =>
        {
            UiTheme.Bind(this, _versionLabel, "ForeColor", (c, p) => c.ForeColor = p.Accent);
        };
        _versionLabel.MouseLeave += (_, _) =>
        {
            UiTheme.Bind(this, _versionLabel, "ForeColor", (c, p) => c.ForeColor = p.TextSubtle);
        };
        _toolTip.SetToolTip(
            _versionLabel,
            "Zobrazit přehled změn");

        return _versionLabel;
    }

    private Control CreateHeader()
    {
        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Margin = Padding.Empty
        };

        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 164F));

        var titlePanel = new Panel
        {
            Dock = DockStyle.Fill
        };

        var titleLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        titleLayout.ColumnStyles.Add(
            new ColumnStyle(SizeType.Percent, 100F));
        titleLayout.RowStyles.Add(
            new RowStyle(SizeType.Absolute, 43F));
        titleLayout.RowStyles.Add(
            new RowStyle(SizeType.Percent, 100F));

        var titleRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            BackColor = Color.Transparent
        };

        var title = UiTheme.Bind(this, new Label
        {
            AutoSize = true,
            Text = "Moje odkazy",
            ForeColor = _textColor,
            Font = UiTheme.CreateFont(23F, FontStyle.Bold),
            Margin = Padding.Empty
        }, (c, p) => { c.ForeColor = p.Text; });

        _itemCountLabel.Size = new Size(76, 24);
        _itemCountLabel.Margin = new Padding(10, 7, 0, 0);
        UiTheme.Bind(this, _itemCountLabel, "FillColor", (c, p) => c.FillColor = p.AccentSoft);
        _itemCountLabel.BorderColor = Color.Transparent;
        UiTheme.Bind(this, _itemCountLabel, "ForeColor", (c, p) => c.ForeColor = p.AccentInk);
        _itemCountLabel.Font = UiTheme.CreateFont(8.2F, FontStyle.Bold);
        _itemCountLabel.Text = GetItemCountText(Items.Count);

        var subtitle = UiTheme.Bind(this, new Label
        {
            Dock = DockStyle.Fill,
            Text = "Rychlý přístup k souborům, složkám a aplikacím",
            ForeColor = _mutedTextColor,
            Font = UiTheme.CreateFont(9.5F),
            TextAlign = ContentAlignment.TopLeft,
            Margin = new Padding(2, 0, 0, 0),
            AutoEllipsis = true
        }, (c, p) => { c.ForeColor = p.TextMuted; });

        titleRow.Controls.Add(title);
        titleRow.Controls.Add(_itemCountLabel);
        titleLayout.Controls.Add(titleRow, 0, 0);
        titleLayout.Controls.Add(subtitle, 0, 1);
        titlePanel.Controls.Add(titleLayout);

        var addButton = new RoundedButton
        {
            Anchor = AnchorStyles.Right,
            Size = new Size(164, 42),
            Text = "Přidat položku",
            Icon = UiIcon.Plus,
            IconSize = 17,
            Margin = Padding.Empty,
            TabStop = true,
            AccessibleName = "Přidat položku"
        };

        UiTheme.StylePrimaryButton(addButton, this);
        addButton.Click += AddButton_Click;
        _toolTip.SetToolTip(
            addButton,
            "Položku můžete také přetáhnout do okna.");

        header.Controls.Add(titlePanel, 0, 0);
        header.Controls.Add(addButton, 1, 0);

        return header;
    }

    private Control CreateToolbar()
    {
        var surface = UiTheme.Bind(this, new RoundedPanel
        {
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 6, 0, 8),
            Padding = new Padding(8),
            BackColor = UiTheme.For(this).Surface,
            BorderColor = UiTheme.For(this).Border,
            BorderWidth = 1,
            CornerRadius = 13
        }, (c, p) => { c.BackColor = p.Surface; c.BorderColor = p.Border; });

        var toolbar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            RowCount = 1,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };

        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 136F));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 10F));
        toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 174F));
        toolbar.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        var searchContainer = UiTheme.Bind(this, new RoundedPanel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.For(this).SurfaceMuted,
            BorderColor = Color.Transparent,
            CornerRadius = 9,
            Padding = Padding.Empty,
            Margin = new Padding(0, 0, 10, 0)
        }, (c, p) => { c.BackColor = p.SurfaceMuted; });

        var searchIcon = UiTheme.Bind(this, new SearchIconControl
        {
            ForeColor = _mutedTextColor,
            Size = new Size(24, 24),
            TabStop = false
        }, (c, p) => { c.ForeColor = p.TextMuted; });

        _searchBox.Dock = DockStyle.None;
        _searchBox.BorderStyle = BorderStyle.FixedSingle;
        _searchBox.Font = UiTheme.CreateFont(10.5F);
        UiTheme.Bind(this, _searchBox, "ForeColor", (c, p) => { c.ForeColor = p.Text; ((IAccentControl)c).Accent = p.Accent; });
        UiTheme.Bind(this, _searchBox, "BackColor", (c, p) => c.BackColor = p.SurfaceMuted);
        _searchBox.PlaceholderText = "Hledat podle názvu…";
        _searchBox.Margin = Padding.Empty;
        _searchBox.TextChanged += SearchBox_TextChanged;

        searchContainer.Controls.Add(searchIcon);
        searchContainer.Controls.Add(_searchBox);

        void LayoutSearchControls()
        {
            const int iconLeft = 15;
            const int textLeft = 49;
            const int rightPadding = 14;

            int iconTop = Math.Max(0, (searchContainer.ClientSize.Height - searchIcon.Height) / 2);
            searchIcon.Location = new Point(iconLeft, iconTop);

            int textHeight = Math.Min(searchContainer.ClientSize.Height, _searchBox.LogicalToDeviceUnits(34));
            int textTop = Math.Max(0, (searchContainer.ClientSize.Height - textHeight) / 2);
            int textWidth = Math.Max(
                1,
                searchContainer.ClientSize.Width - textLeft - rightPadding);

            _searchBox.SetBounds(textLeft, textTop, textWidth, textHeight);
        }

        searchContainer.Resize += (_, _) => LayoutSearchControls();
        searchContainer.HandleCreated += (_, _) =>
            BeginInvoke((Action)LayoutSearchControls);

        _sortButton.Dock = DockStyle.Fill;
        _sortButton.Margin = Padding.Empty;
        _sortButton.Padding = Padding.Empty;
        _sortButton.TextAlign = ContentAlignment.MiddleCenter;
        _sortButton.UseCompatibleTextRendering = false;
        _sortButton.AccessibleName = "Změnit řazení";
        _sortButton.Icon = UiIcon.Sort;
        _sortButton.TrailingIcon = UiIcon.ChevronDown;
        _sortButton.IconSize = 16;
        UiTheme.StyleSecondaryButton(_sortButton, this);
        _sortButton.Click += SortButton_Click;
        UpdateSortButton();

        var viewSurface = UiTheme.Bind(this, new RoundedPanel
        {
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            Padding = new Padding(3),
            BackColor = UiTheme.For(this).SurfaceMuted,
            BorderColor = UiTheme.For(this).Border,
            BorderWidth = 1,
            CornerRadius = 10
        }, (c, p) => { c.BackColor = p.SurfaceMuted; c.BorderColor = p.Border; });

        var viewButtons = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            BackColor = Color.Transparent
        };

        viewButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33F));
        viewButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33F));
        viewButtons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.34F));
        viewButtons.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        ConfigureViewButton(_gridViewButton, UiIcon.Grid, "Dlaždice");
        ConfigureViewButton(_listViewButton, UiIcon.List, "Seznam");
        ConfigureViewButton(_condensedViewButton, UiIcon.Condensed, "Condensed – kompaktní seznam");

        _gridViewButton.Margin = new Padding(0, 0, 2, 0);
        _listViewButton.Margin = new Padding(2, 0, 2, 0);
        _condensedViewButton.Margin = new Padding(2, 0, 0, 0);
        _gridViewButton.Click += (_, _) => SetViewMode(ItemViewMode.Tiles);
        _listViewButton.Click += (_, _) => SetViewMode(ItemViewMode.List);
        _condensedViewButton.Click += (_, _) => SetViewMode(ItemViewMode.Condensed);

        viewButtons.Controls.Add(_gridViewButton, 0, 0);
        viewButtons.Controls.Add(_listViewButton, 1, 0);
        viewButtons.Controls.Add(_condensedViewButton, 2, 0);
        viewSurface.Controls.Add(viewButtons);

        _toolTip.SetToolTip(_gridViewButton, "Dlaždice");
        _toolTip.SetToolTip(_listViewButton, "Dlouhé řádky");
        _toolTip.SetToolTip(_condensedViewButton, "Condensed – kompaktní seznam");
        UpdateViewButtons();

        toolbar.Controls.Add(searchContainer, 0, 0);
        toolbar.Controls.Add(viewSurface, 1, 0);
        toolbar.Controls.Add(_sortButton, 3, 0);

        surface.Controls.Add(toolbar);
        return surface;
    }

    private void ConfigureViewButton(
        RoundedButton button,
        UiIcon icon,
        string accessibleName)
    {
        button.Dock = DockStyle.Fill;
        button.Text = string.Empty;
        button.Icon = icon;
        button.IconSize = 18;
        button.AccessibleName = accessibleName;
        UiTheme.Bind(this, button, "BackColor", (c, p) => c.BackColor = p.SurfaceMuted);
        UiTheme.Bind(this, button, "ForeColor", (c, p) => c.ForeColor = p.TextMuted);
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 0;
        UiTheme.Bind(this, button, "FlatAppearance.MouseOverBackColor", (c, p) => c.FlatAppearance.MouseOverBackColor = p.SurfaceHover);
        button.Cursor = Cursors.Hand;
        button.CornerRadius = 8;
        button.Padding = Padding.Empty;
        button.TextAlign = ContentAlignment.MiddleCenter;
        button.TabStop = true;
    }

    private void SetViewMode(ItemViewMode viewMode)
    {
        if (CurrentView.ViewMode == viewMode)
        {
            return;
        }

        ItemViewMode previousMode = CurrentView.ViewMode;
        CurrentView.ViewMode = viewMode;

        if (!TrySaveData())
        {
            CurrentView.ViewMode = previousMode;
        }

        UpdateViewButtons();
        DisplayItems();
    }

    private void UpdateViewButtons()
    {
        SetViewButtonState(_gridViewButton, CurrentView.ViewMode == ItemViewMode.Tiles);
        SetViewButtonState(_listViewButton, CurrentView.ViewMode == ItemViewMode.List);
        SetViewButtonState(_condensedViewButton, CurrentView.ViewMode == ItemViewMode.Condensed);
    }

    private void SetViewButtonState(RoundedButton button, bool selected)
    {
        UiTheme.Bind(this, button, "BackColor", (c, p) => c.BackColor = selected ? p.Accent : p.SurfaceMuted);
        UiTheme.Bind(this, button, "ForeColor", (c, p) => c.ForeColor = selected ? p.AccentText : p.TextMuted);
        UiTheme.Bind(this, button, "FlatAppearance.MouseOverBackColor", (c, p) => c.FlatAppearance.MouseOverBackColor = selected
            ? p.AccentHover
            : p.SurfaceHover);
        UiTheme.Bind(this, button, "FlatAppearance.MouseDownBackColor", (c, p) =>
            c.FlatAppearance.MouseDownBackColor = selected ? p.AccentPressed : p.SurfaceHover);
        button.Invalidate();
    }

    private void SortButton_Click(object? sender, EventArgs e)
    {
        var menu = new ContextMenuStrip
        {
            AutoSize = true
        };
        UiTheme.StyleContextMenu(menu, this);

        AddSortMenuItem(
            menu,
            "Název A–Z",
            LinkSortMode.NameAscending);
        AddSortMenuItem(
            menu,
            "Název Z–A",
            LinkSortMode.NameDescending);
        AddSortMenuItem(
            menu,
            "Skupina A–Z",
            LinkSortMode.GroupAscending);

        ShowContextMenu(menu, _sortButton);
    }

    private void AddSortMenuItem(
        ContextMenuStrip menu,
        string text,
        LinkSortMode sortMode)
    {
        var item = new ToolStripMenuItem(text)
        {
            Checked = _sortMode == sortMode,
            Padding = new Padding(7, 5, 9, 5)
        };

        item.Click += (_, _) => SetSortMode(sortMode);
        menu.Items.Add(item);
    }

    private void SetSortMode(LinkSortMode sortMode)
    {
        if (_sortMode == sortMode)
        {
            return;
        }

        LinkSortMode previousSortMode = _sortMode;
        _sortMode = sortMode;
        _appData.Settings.SortMode = sortMode;

        if (!TrySaveData())
        {
            _sortMode = previousSortMode;
            _appData.Settings.SortMode = previousSortMode;
        }

        UpdateSortButton();
        DisplayItems(reuseItemControls: true);
    }

    private void UpdateSortButton()
    {
        _sortButton.Text = LinkQuery.GetDisplayName(_sortMode);
        _sortButton.Invalidate();
    }

    private void SearchBox_TextChanged(object? sender, EventArgs eventArgs)
    {
        DisplayItems(reuseItemControls: true);

        if (_searchBox.Text.Trim().Length == 0 ||
            _displayedItems.Count == 0)
        {
            return;
        }

        _isKeyboardSelectionVisible = true;
        UpdateItemCardStates();
    }

    private void DisplayItems(bool reuseItemControls = false)
    {
        string? selectedItemId = _selectedItemIndex >= 0 &&
                                 _selectedItemIndex < _displayedItems.Count
            ? _displayedItems[_selectedItemIndex].Id
            : null;

        _isKeyboardSelectionVisible = false;
        _itemRenderTimer.Stop();

        _tilesPanel.SuspendLayout();
        try
        {
            if (!reuseItemControls || _cachedViewMode != CurrentView.ViewMode)
            {
                ResetItemControlCache();
                _cachedViewMode = CurrentView.ViewMode;
            }

            RemoveEmptyState();
            _displayedItems.Clear();
            _displayedItemControls.Clear();
            _hoveredItemIds.Clear();
            ApplyViewLayout();

            string searchText = _searchBox.Text.Trim();

            List<LinkItem> filteredItems = LinkQuery.Apply(
                    Items,
                    _appData.Groups,
                    _selectedGroupId,
                    searchText,
                    _sortMode)
                .ToList();
            _itemCountLabel.Text = GetItemCountText(filteredItems.Count);

            _displayedItems.AddRange(filteredItems);
            _selectedItemIndex = filteredItems.Count == 0
                ? -1
                : Math.Max(
                    0,
                    filteredItems.FindIndex(
                        item => item.Id == selectedItemId));
            if (filteredItems.Count > 0)
                RenderItemsThrough(1);

            int viewportEnd = GetViewportEnd();
            var firstBatch = filteredItems.Take(viewportEnd).ToHashSet();
            foreach (var entry in _itemControlCache)
            {
                if (!firstBatch.Contains(entry.Key))
                    entry.Value.Visible = false;
            }
            RenderViewport();

            if (filteredItems.Count == 0)
            {
                _emptyStateControl = CreateEmptyState();
                _tilesPanel.Controls.Add(_emptyStateControl);
                _tilesPanel.Controls.SetChildIndex(_emptyStateControl, 0);
            }
        }
        finally
        {
            _tilesPanel.ResumeLayout(true);
        }
    }

    private int GetViewportEnd()
    {
        if (_displayedItemControls.Count == 0)
            return 0;

        var card = _displayedItemControls[0];
        int rowHeight = card.Height + card.Margin.Vertical;
        int columnWidth = card.Width + card.Margin.Horizontal;
        int columns = Math.Max(1, (_tilesPanel.ClientSize.Width - _tilesPanel.Padding.Horizontal) / columnWidth);
        int visibleHeight = Math.Max(0, _tilesPanel.ClientSize.Height - _tilesPanel.Padding.Top
            - _tilesPanel.AutoScrollPosition.Y);
        // Include a partially visible row and one spare row for scrolling.
        int rows = (visibleHeight + rowHeight - 1) / rowHeight + 1;
        return Math.Min(_displayedItems.Count, rows * columns);
    }

    private void RenderViewport()
    {
        int end = GetViewportEnd();
        if (_displayedItemControls.Count < end)
        {
            _itemRenderTimer.Stop();
            RenderItemsThrough(end);
        }
        _itemRenderTimer.Enabled = _displayedItemControls.Count < _displayedItems.Count;
    }

    private void RenderNextItems()
    {
        _itemRenderTimer.Stop();
        int end = Math.Min(_displayedItems.Count, _displayedItemControls.Count + ItemRenderBatchSize);
        RenderItemsThrough(end);
        _itemRenderTimer.Enabled = end < _displayedItems.Count;
    }

    private void RenderItemsThrough(int end)
    {
        int width = CalculateCurrentItemWidth();
        _tilesPanel.SuspendLayout();
        try
        {
            for (int index = _displayedItemControls.Count; index < end; index++)
            {
                LinkItem item = _displayedItems[index];
                if (!_itemControlCache.TryGetValue(item, out RoundedPanel? card))
                {
                    card = CurrentView.ViewMode switch
                    {
                        ItemViewMode.List => CreateListRow(item, width),
                        ItemViewMode.Condensed => CreateCondensedRow(item, width),
                        _ => CreateTile(item, width)
                    };
                    _itemControlCache.Add(item, card);
                    _tilesPanel.Controls.Add(card);
                }
                card.Width = width;
                card.Visible = true;
                if (_tilesPanel.Controls[index] != card)
                    _tilesPanel.Controls.SetChildIndex(card, index);
                _displayedItemControls.Add(card);
                ApplyItemCardState(card, item, _hoveredItemIds.Contains(item.Id));
            }
        }
        finally
        {
            _tilesPanel.ResumeLayout(true);
        }
        StartPendingFolderMetadataLoads();
    }

    private void ResetItemControlCache()
    {
        _folderMetadataGenerationCancellation.Cancel();
        _folderMetadataGenerationCancellation.Dispose();
        if (!_folderMetadataToken.IsCancellationRequested)
            _folderMetadataGenerationCancellation = new CancellationTokenSource();
        _displayGeneration++;
        _pendingFolderMetadataUpdates.Clear();
        _folderMetadataBindings.Clear();
        _nextMetadataBinding = 0;

        RoundedPanel[] staleControls =
            _itemControlCache.Values.ToArray();
        _itemControlCache.Clear();
        _tilesPanel.Controls.Clear();

        foreach (RoundedPanel staleControl in staleControls)
        {
            staleControl.Dispose();
        }

        _emptyStateControl?.Dispose();
        _emptyStateControl = null;
    }

    private void RemoveEmptyState()
    {
        if (_emptyStateControl is null)
        {
            return;
        }

        _tilesPanel.Controls.Remove(_emptyStateControl);
        _emptyStateControl.Dispose();
        _emptyStateControl = null;
    }

    private Control CreateEmptyState()
    {
        bool hasSearch = _searchBox.Text.Trim().Length > 0;
        string message = _searchBox.Text.Trim().Length > 0
            ? "Pro zadané hledání nebyly nalezeny žádné položky."
            : _selectedGroupId == LinkGroups.AllId
                ? "Přidejte položku tlačítkem nebo ji přetáhněte do okna."
                : $"Ve skupině {GetGroupName(_selectedGroupId)} " +
                  "zatím nejsou žádné položky.";

        var panel = UiTheme.Bind(this, new RoundedPanel
        {
            Width = CalculateFullContentWidth(),
            Height = 118,
            BackColor = UiTheme.For(this).Surface,
            BorderColor = UiTheme.For(this).Border,
            BorderWidth = 1,
            CornerRadius = 14,
            Margin = new Padding(0, 14, 0, 0),
            Padding = new Padding(22)
        }, (c, p) => { c.BackColor = p.Surface; c.BorderColor = p.Border; });

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 68F));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

        var iconBadge = UiTheme.Bind(this, new RoundedPanel
        {
            Size = new Size(50, 50),
            Anchor = AnchorStyles.Left,
            BackColor = UiTheme.For(this).AccentSoft,
            CornerRadius = 14
        }, (c, p) => { c.BackColor = p.AccentSoft; });
        iconBadge.Controls.Add(UiTheme.Bind(this, new UiIconControl
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(13),
            Icon = hasSearch ? UiIcon.Search : UiIcon.Folder,
            IconColor = UiTheme.For(this).Accent
        }, (c, p) => { c.IconColor = p.Accent; }));

        var textLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };
        textLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 48F));
        textLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 52F));
        textLayout.Controls.Add(UiTheme.Bind(this, new Label
        {
            Dock = DockStyle.Fill,
            Text = hasSearch ? "Žádné výsledky" : "Prázdný rozcestník",
            ForeColor = UiTheme.For(this).Text,
            Font = UiTheme.CreateFont(11F, FontStyle.Bold),
            TextAlign = ContentAlignment.BottomLeft,
            Margin = Padding.Empty
        }, (c, p) => { c.ForeColor = p.Text; }), 0, 0);
        textLayout.Controls.Add(UiTheme.Bind(this, new Label
        {
            Dock = DockStyle.Fill,
            Text = message,
            ForeColor = UiTheme.For(this).TextMuted,
            Font = UiTheme.CreateFont(9F),
            TextAlign = ContentAlignment.TopLeft,
            AutoEllipsis = true,
            Margin = Padding.Empty
        }, (c, p) => { c.ForeColor = p.TextMuted; }), 0, 1);

        layout.Controls.Add(iconBadge, 0, 0);
        layout.Controls.Add(textLayout, 1, 0);
        panel.Controls.Add(layout);
        return panel;
    }

    private void ApplyViewLayout()
    {
        _tilesPanel.FlowDirection = FlowDirection.LeftToRight;
        _tilesPanel.WrapContents = true;
        _tilesPanel.Padding = new Padding(0, 14, 12, 10);
    }

    private int CalculateTileWidth()
    {
        return CalculateItemWidth(
            CurrentView.TileColumnCount,
            minimumItemWidth: 245);
    }

    private int CalculateListRowWidth()
    {
        return CalculateItemWidth(
            CurrentView.ListColumnCount,
            minimumItemWidth: 400);
    }

    private int CalculateCurrentItemWidth() => CurrentView.ViewMode switch
    {
        ItemViewMode.List => CalculateListRowWidth(),
        ItemViewMode.Condensed => CalculateItemWidth(CurrentView.CondensedColumnCount, 340),
        _ => CalculateTileWidth()
    };

    private int CalculateItemWidth(
        int requestedColumns,
        int minimumItemWidth)
    {
        const int itemGap = 14;
        int availableWidth = GetAvailableItemsWidth();
        int normalizedColumns = AppPreferences.NormalizeColumnCount(
            requestedColumns,
            defaultValue: 1);
        int maximumColumnsThatFit = Math.Max(
            1,
            availableWidth / (minimumItemWidth + itemGap));
        int effectiveColumns = Math.Min(
            normalizedColumns,
            maximumColumnsThatFit);

        if (effectiveColumns == 1 &&
            availableWidth <= minimumItemWidth + itemGap)
        {
            return minimumItemWidth;
        }

        return Math.Max(
            minimumItemWidth,
            (availableWidth - itemGap * effectiveColumns) /
            effectiveColumns);
    }

    private int CalculateFullContentWidth()
    {
        return Math.Max(480, GetAvailableItemsWidth());
    }

    private int GetAvailableItemsWidth()
    {
        return Math.Max(
            1,
            _tilesPanel.ClientSize.Width
            - _tilesPanel.Padding.Horizontal
            - SystemInformation.VerticalScrollBarWidth);
    }

    private void ResizeItems()
    {
        int clientWidth = _tilesPanel.ClientSize.Width;

        if (_tilesPanel.Controls.Count == 0 ||
            clientWidth == _lastTilesPanelClientWidth)
        {
            return;
        }

        _lastTilesPanelClientWidth = clientWidth;

        int itemWidth = CalculateCurrentItemWidth();
        int emptyStateWidth = CalculateFullContentWidth();
        bool widthChanged = _tilesPanel.Controls
            .Cast<Control>()
            .Any(control => control.Width != (control.Tag is LinkItem
                ? itemWidth
                : emptyStateWidth));

        if (!widthChanged)
        {
            return;
        }

        _tilesPanel.SuspendLayout();

        foreach (Control control in _tilesPanel.Controls)
        {
            int targetWidth = control.Tag is LinkItem
                ? itemWidth
                : emptyStateWidth;

            if (control.Width != targetWidth)
            {
                control.Width = targetWidth;
            }
        }

        _tilesPanel.ResumeLayout(true);
    }

    private void MoveItemSelection(int offset)
    {
        if (_displayedItems.Count == 0)
        {
            return;
        }

        int nextIndex = !_isKeyboardSelectionVisible ||
                        _selectedItemIndex < 0
            ? offset < 0
                ? _displayedItems.Count - 1
                : 0
            : Math.Clamp(
                _selectedItemIndex + offset,
                0,
                _displayedItems.Count - 1);

        if (nextIndex == _selectedItemIndex &&
            _isKeyboardSelectionVisible)
        {
            return;
        }

        if (nextIndex >= _displayedItemControls.Count)
            RenderItemsThrough(nextIndex + 1);

        _selectedItemIndex = nextIndex;
        _isKeyboardSelectionVisible = true;
        UpdateItemCardStates();
        _tilesPanel.ScrollControlIntoView(
            _displayedItemControls[_selectedItemIndex]);
    }

    private void OpenSelectedItem()
    {
        if (!_isKeyboardSelectionVisible ||
            _selectedItemIndex < 0 ||
            _selectedItemIndex >= _displayedItems.Count)
        {
            return;
        }

        LinkItem item = _displayedItems[_selectedItemIndex];
        HideKeyboardSelection();
        OpenItem(item);
    }

    private void HideKeyboardSelection()
    {
        if (!_isKeyboardSelectionVisible)
        {
            return;
        }

        _isKeyboardSelectionVisible = false;
        UpdateItemCardStates();
    }

    private void FocusSearch(bool selectAll = false)
    {
        if (!_searchBox.CanFocus)
        {
            return;
        }

        _searchBox.Focus();

        if (selectAll)
        {
            _searchBox.SelectAll();
        }
        else
        {
            _searchBox.SelectionStart = _searchBox.TextLength;
            _searchBox.SelectionLength = 0;
        }
    }

    private RoundedPanel CreateTile(LinkItem item, int tileWidth)
    {
        ItemColorScheme scheme =
            ItemColorPalette.GetScheme(item.ColorId);
        bool showFolderMetadata = item.IconType == ItemIconType.Folder;

        var tile = UiTheme.Bind(this, new RoundedPanel
        {
            Width = tileWidth,
            Height = 164,
            BackColor = UiTheme.For(this).Surface,
            GradientColor = UiTheme.For(this).Surface,
            CornerRadius = 15,
            BorderColor = UiTheme.For(this).BorderStrong,
            BorderWidth = 1,
            ShadowDepth = 2,
            ShadowColor = UiTheme.For(this).CardShadow,
            AccentColor = scheme.BaseColor,
            AccentWidth = 4,
            Margin = new Padding(0, 0, 14, 14),
            Padding = new Padding(21, 15, 15, 16),
            Cursor = Cursors.Hand,
            Tag = item
        }, (c, p) => { c.BackColor = p.Surface; c.GradientColor = p.Surface; c.BorderColor = p.BorderStrong; c.ShadowColor = p.CardShadow; });

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = showFolderMetadata ? 5 : 4,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };

        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        layout.RowStyles.Add(new RowStyle(
            SizeType.Absolute,
            showFolderMetadata ? 43F : 48F));
        layout.RowStyles.Add(new RowStyle(
            SizeType.Absolute,
            showFolderMetadata ? 27F : 32F));
        layout.RowStyles.Add(new RowStyle(
            SizeType.Absolute,
            showFolderMetadata ? 18F : 24F));

        if (showFolderMetadata)
        {
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 19F));
        }

        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        var topRow = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = Padding.Empty
        };

        topRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        topRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 36F));
        topRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 34F));

        var tileIcon = new ItemIconControl
        {
            Width = 43,
            Height = 43,
            IconType = item.IconType,
            ColorId = item.ColorId,
            Margin = Padding.Empty,
            Anchor = AnchorStyles.Top | AnchorStyles.Left
        };

        var menuButton = UiTheme.Bind(this, new RoundedButton
        {
            Dock = DockStyle.Top,
            Height = 32,
            Text = string.Empty,
            Icon = UiIcon.More,
            IconSize = 18,
            BackColor = UiTheme.For(this).Surface,
            ForeColor = _mutedTextColor,
            FlatStyle = FlatStyle.Flat,
            Cursor = Cursors.Hand,
            Tag = item,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            CornerRadius = 8,
            AccessibleName = $"Nabídka položky {item.Name}"
        }, (c, p) => { c.BackColor = p.Surface; c.ForeColor = p.TextMuted; });

        menuButton.FlatAppearance.BorderSize = 0;
        UiTheme.Bind(this, menuButton, "FlatAppearance.MouseOverBackColor", (c, p) => c.FlatAppearance.MouseOverBackColor = p.SurfaceHover);
        menuButton.Click += TileMenuButton_Click;

        var name = UiTheme.Bind(this, new Label
        {
            Dock = DockStyle.Fill,
            Text = item.Name,
            ForeColor = _textColor,
            Font = UiTheme.CreateFont(11.5F, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            Cursor = Cursors.Hand,
            Margin = Padding.Empty
        }, (c, p) => { c.ForeColor = p.Text; });

        var path = UiTheme.Bind(this, new Label
        {
            Dock = DockStyle.Fill,
            Text = ShortenPath(item.Path),
            ForeColor = _mutedTextColor,
            Font = UiTheme.CreateFont(8.8F),
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            Cursor = Cursors.Hand,
            Margin = Padding.Empty
        }, (c, p) => { c.ForeColor = p.TextMuted; });

        if (item.Path.Length > 38)
        {
            _toolTip.SetToolTip(path, item.Path);
        }

        Label? folderMetadata = showFolderMetadata
            ? CreateFolderMetadataLabel(item, alignRight: false)
            : null;

        var group = UiTheme.Bind(this, new GroupIndicator
        {
            Size = new Size(108, 23),
            Text = GetGroupName(item.GroupId),
            AccentColor = scheme.BaseColor,
            ForeColor = UiTheme.For(this).TextMuted,
            Font = UiTheme.CreateFont(8.2F),
            Anchor = AnchorStyles.Left | AnchorStyles.Bottom,
            Cursor = Cursors.Hand,
            Margin = new Padding(0, 3, 0, 0)
        }, (c, p) => { c.ForeColor = p.TextMuted; });

        var copyButton = CreateCopyButton(item);
        copyButton.Dock = DockStyle.Top;
        topRow.Controls.Add(tileIcon, 0, 0);
        topRow.Controls.Add(copyButton, 1, 0);
        topRow.Controls.Add(menuButton, 2, 0);

        layout.Controls.Add(topRow, 0, 0);
        layout.Controls.Add(name, 0, 1);
        layout.Controls.Add(path, 0, 2);

        if (folderMetadata is not null)
        {
            layout.Controls.Add(folderMetadata, 0, 3);
            layout.Controls.Add(group, 0, 4);
        }
        else
        {
            layout.Controls.Add(group, 0, 3);
        }

        tile.Controls.Add(layout);
        RegisterItemText(tile, item, path, group, folderMetadata);
        AddTileHoverEffect(tile, item);

        AttachOpenEvent(tile, item);
        return tile;
    }

    private RoundedPanel CreateListRow(LinkItem item, int rowWidth)
    {
        ItemColorScheme scheme =
            ItemColorPalette.GetScheme(item.ColorId);
        bool showFolderMetadata = item.IconType == ItemIconType.Folder;

        var row = UiTheme.Bind(this, new RoundedPanel
        {
            Width = rowWidth,
            Height = 96,
            BackColor = UiTheme.For(this).Surface,
            GradientColor = UiTheme.For(this).Surface,
            CornerRadius = 13,
            BorderColor = UiTheme.For(this).BorderStrong,
            BorderWidth = 1,
            ShadowDepth = 2,
            ShadowColor = UiTheme.For(this).CardShadow,
            AccentColor = scheme.BaseColor,
            AccentWidth = 4,
            Margin = new Padding(0, 0, 14, 11),
            Padding = new Padding(20, 9, 11, 11),
            Cursor = Cursors.Hand,
            Tag = item
        }, (c, p) => { c.BackColor = p.Surface; c.GradientColor = p.Surface; c.BorderColor = p.BorderStrong; c.ShadowColor = p.CardShadow; });

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            RowCount = 1,
            BackColor = Color.Transparent,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };

        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 56F));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 36F));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 36F));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        var rowIcon = new ItemIconControl
        {
            Width = 42,
            Height = 42,
            IconType = item.IconType,
            ColorId = item.ColorId,
            Margin = Padding.Empty,
            Anchor = AnchorStyles.Left
        };

        var details = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = Color.Transparent,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };

        details.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        details.RowStyles.Add(new RowStyle(SizeType.Absolute, 26F));
        details.RowStyles.Add(new RowStyle(SizeType.Absolute, 26F));
        details.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

        var name = UiTheme.Bind(this, new Label
        {
            Dock = DockStyle.Fill,
            Text = item.Name,
            ForeColor = _textColor,
            Font = UiTheme.CreateFont(10.8F, FontStyle.Bold),
            TextAlign = ContentAlignment.BottomLeft,
            AutoEllipsis = true,
            Cursor = Cursors.Hand,
            Margin = Padding.Empty
        }, (c, p) => { c.ForeColor = p.Text; });

        var path = UiTheme.Bind(this, new Label
        {
            Dock = DockStyle.Fill,
            Text = item.Path,
            ForeColor = _mutedTextColor,
            Font = UiTheme.CreateFont(8.8F),
            TextAlign = ContentAlignment.TopLeft,
            AutoEllipsis = true,
            Cursor = Cursors.Hand,
            Margin = Padding.Empty
        }, (c, p) => { c.ForeColor = p.TextMuted; });

        _toolTip.SetToolTip(path, item.Path);

        var group = UiTheme.Bind(this, new GroupIndicator
        {
            Dock = DockStyle.Fill,
            Text = GetGroupName(item.GroupId),
            AccentColor = scheme.BaseColor,
            ForeColor = UiTheme.For(this).TextMuted,
            Font = UiTheme.CreateFont(8F),
            Cursor = Cursors.Hand,
            Margin = Padding.Empty
        }, (c, p) => { c.ForeColor = p.TextMuted; });

        Label? folderMetadata = showFolderMetadata ? CreateFolderMetadataLabel(item, alignRight: true) : null;
        details.Controls.Add(name, 0, 0);

        if (showFolderMetadata)
        {
            var contextRow = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                BackColor = Color.Transparent,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            contextRow.ColumnStyles.Add(
                new ColumnStyle(SizeType.Absolute, 116F));
            contextRow.ColumnStyles.Add(
                new ColumnStyle(SizeType.Percent, 100F));
            contextRow.Controls.Add(group, 0, 0);
            contextRow.Controls.Add(
                folderMetadata!,
                1,
                0);
            details.Controls.Add(contextRow, 0, 1);
        }
        else
        {
            details.Controls.Add(group, 0, 1);
        }

        details.Controls.Add(path, 0, 2);

        var menuButton = UiTheme.Bind(this, new RoundedButton
        {
            Size = new Size(32, 32),
            Anchor = AnchorStyles.None,
            Text = string.Empty,
            Icon = UiIcon.More,
            IconSize = 18,
            BackColor = UiTheme.For(this).Surface,
            ForeColor = _mutedTextColor,
            FlatStyle = FlatStyle.Flat,
            Cursor = Cursors.Hand,
            Tag = item,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            CornerRadius = 8,
            AccessibleName = $"Nabídka položky {item.Name}"
        }, (c, p) => { c.BackColor = p.Surface; c.ForeColor = p.TextMuted; });

        menuButton.FlatAppearance.BorderSize = 0;
        UiTheme.Bind(this, menuButton, "FlatAppearance.MouseOverBackColor", (c, p) => c.FlatAppearance.MouseOverBackColor = p.SurfaceHover);
        menuButton.Click += TileMenuButton_Click;

        layout.Controls.Add(rowIcon, 0, 0);
        layout.Controls.Add(details, 1, 0);
        layout.Controls.Add(CreateCopyButton(item), 2, 0);
        layout.Controls.Add(menuButton, 3, 0);

        row.Controls.Add(layout);
        RegisterItemText(row, item, path, group, folderMetadata);
        AddTileHoverEffect(row, item);
        AttachOpenEvent(row, item);
        return row;
    }

    private RoundedPanel CreateCondensedRow(LinkItem item, int rowWidth)
    {
        ItemColorScheme scheme = ItemColorPalette.GetScheme(item.ColorId);
        var row = UiTheme.Bind(this, new RoundedPanel
        {
            Width = rowWidth, Height = 40,
            BackColor = UiTheme.For(this).Surface, GradientColor = UiTheme.For(this).Surface,
            CornerRadius = 8, BorderColor = UiTheme.For(this).BorderStrong, BorderWidth = 1,
            AccentColor = scheme.BaseColor, AccentWidth = 3,
            Margin = new Padding(0, 0, 14, 5), Padding = new Padding(11, 3, 7, 3),
            Cursor = Cursors.Hand, Tag = item
        }, (c, p) => { c.BackColor = p.Surface; c.GradientColor = p.Surface; c.BorderColor = p.BorderStrong; });
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 5, RowCount = 1,
            BackColor = Color.Transparent, Margin = Padding.Empty, Padding = Padding.Empty
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 32F));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 88F));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 32F));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 32F));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
        var icon = new ItemIconControl
        {
            Size = new Size(24, 24), IconType = item.IconType, ColorId = item.ColorId,
            Anchor = AnchorStyles.Left, Margin = Padding.Empty
        };
        var name = UiTheme.Bind(this, new Label
        {
            Dock = DockStyle.Fill, Text = item.Name, AutoEllipsis = true,
            ForeColor = _textColor, Font = UiTheme.CreateFont(9.5F, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(0, 0, 6, 0)
        }, (c, p) => { c.ForeColor = p.Text; });
        _toolTip.SetToolTip(name, item.Path);
        _toolTip.SetToolTip(icon, item.Path);
        if (item.IconType == ItemIconType.Folder)
        {
            _toolTip.SetToolTip(name, item.Path + "\n" + FolderMetadataFormatter.LoadingText);
            _folderMetadataBindings.Add(new FolderMetadataBinding(
                name, item.Path, _displayGeneration, tooltipOnly: true));
        }
        var group = UiTheme.Bind(this, new GroupIndicator
        {
            Dock = DockStyle.Fill, Text = GetGroupName(item.GroupId),
            AccentColor = scheme.BaseColor, ForeColor = _mutedTextColor,
            Font = UiTheme.CreateFont(8F), Margin = new Padding(0, 0, 4, 0)
        }, (c, p) => { c.ForeColor = p.TextMuted; });
        _toolTip.SetToolTip(group, GetGroupName(item.GroupId));
        var copyButton = CreateCopyButton(item);
        copyButton.Size = new Size(28, 28);
        var menuButton = UiTheme.Bind(this, new RoundedButton
        {
            Size = new Size(28, 28), Anchor = AnchorStyles.None,
            Icon = UiIcon.More, IconSize = 18, BackColor = UiTheme.For(this).Surface,
            ForeColor = _mutedTextColor, FlatStyle = FlatStyle.Flat,
            Cursor = Cursors.Hand, Tag = item, Margin = Padding.Empty,
            Padding = Padding.Empty, CornerRadius = 6,
            AccessibleName = $"Nabídka položky {item.Name}"
        }, (c, p) => { c.BackColor = p.Surface; c.ForeColor = p.TextMuted; });
        menuButton.FlatAppearance.BorderSize = 0;
        UiTheme.Bind(this, menuButton, "FlatAppearance.MouseOverBackColor", (c, p) => c.FlatAppearance.MouseOverBackColor = p.SurfaceHover);
        menuButton.Click += TileMenuButton_Click;
        layout.Controls.Add(icon, 0, 0);
        layout.Controls.Add(name, 1, 0);
        layout.Controls.Add(group, 2, 0);
        layout.Controls.Add(copyButton, 3, 0);
        layout.Controls.Add(menuButton, 4, 0);
        row.Controls.Add(layout);
        RegisterItemText(row, item, group);
        AddTileHoverEffect(row, item);
        AttachOpenEvent(row, item);
        return row;
    }

    private RoundedButton CreateCopyButton(LinkItem item)
    {
        var button = UiTheme.Bind(this, new RoundedButton
        {
            Name = "CopyLinkButton",
            Size = new Size(32, 32),
            Anchor = AnchorStyles.None,
            Text = string.Empty,
            Icon = UiIcon.Copy,
            IconSize = 18,
            BackColor = UiTheme.For(this).Surface,
            ForeColor = _mutedTextColor,
            FlatStyle = FlatStyle.Flat,
            Cursor = Cursors.Hand,
            Tag = item,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            CornerRadius = 8,
            AccessibleName = $"Kopírovat cestu položky {item.Name}"
        }, (c, p) => { c.BackColor = p.Surface; c.ForeColor = p.TextMuted; });
        button.FlatAppearance.BorderSize = 0;
        UiTheme.Bind(this, button, "FlatAppearance.MouseOverBackColor", (c, p) => c.FlatAppearance.MouseOverBackColor = p.SurfaceHover);
        _toolTip.SetToolTip(button, "Kopírovat cestu (Ctrl+C)");
        button.Click += (_, _) => CopyItemPath(item);
        return button;
    }

    private void CopyItemPath(LinkItem item)
    {
        try
        {
            Clipboard.SetText(item.Path);
        }
        catch (ExternalException)
        {
            MessageBox.Show(this,
                "Cestu se nepodařilo zkopírovat. Schránku právě používá jiná aplikace. Zkuste to znovu.",
                "Kopírování do schránky", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (_itemControlCache.TryGetValue(item, out RoundedPanel? card) &&
            card.Controls.Find("CopyLinkButton", true).FirstOrDefault()
                is RoundedButton button && !button.IsDisposed)
        {
            button.Icon = UiIcon.Check;
            UiTheme.Bind(this, button, "ForeColor", (c, p) => c.ForeColor = p.Accent);
            _toolTip.SetToolTip(button, "Zkopírováno");
            if (button.Visible && button.IsHandleCreated)
            {
                _toolTip.Show("Zkopírováno", button, 0, button.Height, 1200);
            }
            _copyFeedbackDeadlines[button] = Environment.TickCount64 + 1400;
            _copyFeedbackTimer.Start();
        }
    }

    private void ResetExpiredCopyFeedback()
    {
        foreach (var entry in _copyFeedbackDeadlines.ToArray())
        {
            if (entry.Key.IsDisposed)
            {
                _copyFeedbackDeadlines.Remove(entry.Key);
            }
            else if (Environment.TickCount64 >= entry.Value)
            {
                entry.Key.Icon = UiIcon.Copy;
                UiTheme.Bind(this, entry.Key, "ForeColor", (c, p) => c.ForeColor = p.TextMuted);
                _toolTip.SetToolTip(entry.Key, "Kopírovat cestu (Ctrl+C)");
                _copyFeedbackDeadlines.Remove(entry.Key);
            }
        }
        if (_copyFeedbackDeadlines.Count == 0)
        {
            _copyFeedbackTimer.Stop();
        }
    }

    private Label CreateFolderMetadataLabel(
        LinkItem item,
        bool alignRight)
    {
        var label = UiTheme.Bind(this, new Label
        {
            Dock = DockStyle.Fill,
            AutoSize = false,
            Text = FolderMetadataFormatter.LoadingText,
            ForeColor = UiTheme.For(this).TextSubtle,
            Font = UiTheme.CreateFont(8F),
            TextAlign = alignRight
                ? ContentAlignment.MiddleRight
                : ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            Cursor = Cursors.Hand,
            Margin = Padding.Empty,
            AccessibleName = $"Metadata složky {item.Name}"
        }, (c, p) => { c.ForeColor = p.TextSubtle; });

        _toolTip.SetToolTip(
            label,
            "Rekurzivně počítám podsložky, soubory a jejich velikost.");
        _folderMetadataBindings.Add(new FolderMetadataBinding(
            label,
            item.Path,
            _displayGeneration));
        return label;
    }

    private void StartPendingFolderMetadataLoads()
    {
        if (!IsHandleCreated ||
            IsDisposed ||
            _folderMetadataToken.IsCancellationRequested)
        {
            return;
        }

        while (_nextMetadataBinding < _folderMetadataBindings.Count)
        {
            FolderMetadataBinding binding = _folderMetadataBindings[_nextMetadataBinding++];
            if (binding.Started ||
                binding.DisplayGeneration != _displayGeneration)
            {
                continue;
            }

            binding.Started = true;
            _ = LoadFolderMetadataAsync(binding, _folderMetadataGenerationCancellation.Token);
        }
    }

    private async Task LoadFolderMetadataAsync(
        FolderMetadataBinding binding,
        CancellationToken requestToken)
    {
        FolderMetadata metadata;

        try
        {
            metadata = await _folderMetadataProvider.GetAsync(
                binding.Path,
                requestToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception exception)
        {
            Debug.WriteLine($"Metadata složky nelze načíst: {exception}");
            metadata = FolderMetadata.Unavailable;
        }

        if (requestToken.IsCancellationRequested || _folderMetadataToken.IsCancellationRequested)
        {
            return;
        }

        QueueFolderMetadataUpdate(binding, metadata);
    }

    private void QueueFolderMetadataUpdate(
        FolderMetadataBinding binding,
        FolderMetadata metadata)
    {
        _pendingFolderMetadataUpdates.Enqueue(
            new FolderMetadataUpdate(binding, metadata));

        if (Interlocked.CompareExchange(
                ref _folderMetadataFlushScheduled,
                1,
                0) == 0)
        {
            _ = FlushFolderMetadataUpdatesAfterDelayAsync();
        }
    }

    private async Task FlushFolderMetadataUpdatesAfterDelayAsync()
    {
        try
        {
            await Task.Delay(
                    FolderMetadataUiBatchDelay,
                    _folderMetadataToken)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            Interlocked.Exchange(ref _folderMetadataFlushScheduled, 0);
            return;
        }

        try
        {
            BeginInvoke((System.Windows.Forms.MethodInvoker)
                FlushPendingFolderMetadataUpdates);
        }
        catch (Exception exception) when (
            exception is InvalidOperationException or
            ObjectDisposedException)
        {
            Interlocked.Exchange(ref _folderMetadataFlushScheduled, 0);
        }
    }

    private void FlushPendingFolderMetadataUpdates()
    {
        int appliedUpdateCount = 0;

        while (appliedUpdateCount < FolderMetadataUiBatchSize &&
               _pendingFolderMetadataUpdates.TryDequeue(
                   out FolderMetadataUpdate? update))
        {
            FolderMetadataBinding binding = update.Binding;

            if (binding.DisplayGeneration != _displayGeneration ||
                binding.Label.IsDisposed ||
                IsDisposed)
            {
                continue;
            }

            string text = FolderMetadataFormatter.Format(update.Metadata);
            Color color = update.Metadata.IsAvailable
                ? UiTheme.For(this).TextMuted
                : UiTheme.For(this).TextSubtle;
            string toolTip = FolderMetadataFormatter.FormatToolTip(
                update.Metadata);

            if (binding.TooltipOnly)
            {
                toolTip = binding.Path + "\n" + toolTip;
            }
            if (!binding.TooltipOnly && binding.Label.Text != text)
            {
                binding.Label.Text = text;
            }

            if (!binding.TooltipOnly && binding.Label.ForeColor != color)
            {
                binding.Label.ForeColor = color;
            }
            UiTheme.RefreshRole(binding.Label, "ItemSecondaryText");

            if (_toolTip.GetToolTip(binding.Label) != toolTip)
            {
                _toolTip.SetToolTip(binding.Label, toolTip);
            }

            appliedUpdateCount++;
        }

        Interlocked.Exchange(ref _folderMetadataFlushScheduled, 0);

        if (!_pendingFolderMetadataUpdates.IsEmpty &&
            !_folderMetadataToken.IsCancellationRequested &&
            Interlocked.CompareExchange(
                ref _folderMetadataFlushScheduled,
                1,
                0) == 0)
        {
            _ = FlushFolderMetadataUpdatesAfterDelayAsync();
        }
    }

    private void AddTileHoverEffect(
        RoundedPanel tile,
        LinkItem item)
    {
        void SetHovered(bool hovered)
        {
            if (hovered)
            {
                _hoveredItemIds.Add(item.Id);
                HideKeyboardSelection();
            }
            else
            {
                _hoveredItemIds.Remove(item.Id);
            }

            ApplyItemCardState(tile, item, hovered);
        }

        void Attach(Control control)
        {
            control.MouseEnter += (_, _) => SetHovered(true);
            control.MouseLeave += (_, _) =>
            {
                Point cursorPosition = tile.PointToClient(Cursor.Position);

                if (!tile.ClientRectangle.Contains(cursorPosition))
                {
                    SetHovered(false);
                }
            };

            foreach (Control child in control.Controls)
            {
                Attach(child);
            }
        }

        Attach(tile);
    }

    private void RegisterItemText(RoundedPanel card, LinkItem item, params Control?[] labels)
    {
        foreach (Control? label in labels)
            if (label is not null)
                UiTheme.Bind(this, label, "ItemSecondaryText", (c, p) =>
                    c.ForeColor = _hoveredItemIds.Contains(item.Id) || IsKeyboardSelectedItem(item) ? p.Text : p.TextMuted);
        UiTheme.Bind(this, card, "ItemSecondaryText", (_, _) =>
        {
            foreach (Control? label in labels)
                if (label is not null) UiTheme.RefreshRole(label, "ItemSecondaryText");
        });
    }

    private void ApplyItemCardState(
        RoundedPanel card,
        LinkItem item,
        bool hovered)
    {
        bool keyboardSelected = IsKeyboardSelectedItem(item);

        card.SetAppearance(
            borderColor: keyboardSelected
                ? UiTheme.For(this).Accent
                : hovered
                    ? UiTheme.For(this).AccentInk
                    : UiTheme.For(this).BorderStrong,
            borderWidth: keyboardSelected ? 2 : 1,
            backColor: keyboardSelected
                ? UiTheme.For(this).AccentSoft
                : hovered
                    ? UiTheme.For(this).SurfaceHover
                    : UiTheme.For(this).Surface,
            gradientColor: keyboardSelected ? UiTheme.For(this).AccentSoft
                : hovered ? UiTheme.For(this).SurfaceHover : UiTheme.For(this).Surface,
            accentWidth: keyboardSelected
                ? 6
                : hovered
                    ? 5
                    : 4,
            shadowColor: keyboardSelected || hovered
                ? UiTheme.For(this).CardShadowHover
                : UiTheme.For(this).CardShadow);
        UiTheme.RefreshRole(card, "ItemSecondaryText");
    }

    private bool IsKeyboardSelectedItem(LinkItem item)
    {
        return _isKeyboardSelectionVisible &&
               _selectedItemIndex >= 0 &&
               _selectedItemIndex < _displayedItems.Count &&
               _displayedItems[_selectedItemIndex].Id == item.Id;
    }

    private void UpdateItemCardStates()
    {
        for (int index = 0;
             index < _displayedItemControls.Count;
             index++)
        {
            ApplyItemCardState(
                _displayedItemControls[index],
                _displayedItems[index],
                _hoveredItemIds.Contains(_displayedItems[index].Id));
        }
    }

    private void AttachOpenEvent(Control control, LinkItem item)
    {
        if (control is not Button)
        {
            control.Click += (_, _) => OpenItem(item);
        }

        foreach (Control child in control.Controls)
        {
            AttachOpenEvent(child, item);
        }
    }

    private void OpenItem(LinkItem item)
    {
        string target = item.Path.Trim();

        try
        {
            if (!LinkTarget.CanAttemptOpen(target))
            {
                MessageBox.Show(
                    this,
                    "Cesta nebo adresa není platná nebo už neexistuje:" +
                    $"\n\n{target}",
                    "Položku nelze otevřít",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);

                return;
            }

            Process.Start(LinkTarget.CreateStartInfo(target));
        }
        catch (Exception exception)
        {
            MessageBox.Show(
                this,
                "Položku se nepodařilo otevřít:" +
                $"\n\n{target}\n\n{exception.Message}",
                "Chyba",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }

    private void GroupButton_Click(object? sender, EventArgs e)
    {
        if (sender is not Button selectedButton ||
            selectedButton.Tag is not string groupId)
        {
            return;
        }

        _selectedGroupId = groupId;

        if (selectedButton.Parent is not null)
        {
            foreach (Control control in selectedButton.Parent.Controls)
            {
                if (control is NavigationButton button)
                {
                    button.IsSelected =
                        ReferenceEquals(button, selectedButton);
                }
            }
        }

        UpdateViewButtons();
        DisplayItems(reuseItemControls: true);
    }

    private void OpenGroupManager()
    {
        using var dialog = new GroupManagerDialog(
            _appData.Groups,
            Items);

        if (UiTheme.Follow(dialog, this).ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        List<LinkGroup> previousGroups = _appData.Groups
            .Select(group => group.CreateCopy())
            .ToList();
        (LinkItem Item, string GroupId)[] previousAssignments = Items
            .Select(item => (item, item.GroupId))
            .ToArray();
        string previousSelectedGroupId = _selectedGroupId;

        _appData.Groups.Clear();
        _appData.Groups.AddRange(dialog.EditedGroups.Select(
            group => group.CreateCopy()));

        foreach (LinkItem item in Items)
        {
            item.GroupId = ResolveGroupReassignment(
                item.GroupId,
                dialog.GroupReassignments);
        }

        if (_selectedGroupId != LinkGroups.AllId &&
            LinkGroups.FindById(_appData.Groups, _selectedGroupId) is null)
        {
            string reassignedGroupId = ResolveGroupReassignment(
                _selectedGroupId,
                dialog.GroupReassignments);
            _selectedGroupId = LinkGroups.FindById(
                    _appData.Groups,
                    reassignedGroupId)?.Id
                ?? LinkGroups.AllId;
        }

        if (!TrySaveData())
        {
            _appData.Groups.Clear();
            _appData.Groups.AddRange(previousGroups);

            foreach ((LinkItem item, string groupId) in previousAssignments)
            {
                item.GroupId = groupId;
            }

            _selectedGroupId = previousSelectedGroupId;
            return;
        }

        // TrySave normalizes a detached candidate. Update live preferences only after success.
        _appData.Settings.NormalizeGroups(_appData.Groups.Select(group => group.Id));
        RebuildGroupButtons();
        UpdateViewButtons();
        DisplayItems();
    }

    private static string ResolveGroupReassignment(
        string groupId,
        IReadOnlyDictionary<string, string> reassignments)
    {
        string currentGroupId = groupId;
        var visitedGroupIds = new HashSet<string>(
            StringComparer.OrdinalIgnoreCase);

        while (visitedGroupIds.Add(currentGroupId) &&
               reassignments.TryGetValue(
                   currentGroupId,
                   out string? targetGroupId))
        {
            currentGroupId = targetGroupId;
        }

        return currentGroupId;
    }

    private void ImportDroppedPaths(string[] paths)
    {
        IReadOnlyList<DroppedLinkCandidate> candidates =
            DroppedLinkImport.CreateCandidates(paths);

        if (candidates.Count == 0)
        {
            MessageBox.Show(
                this,
                "Přetáhnout lze pouze existující soubory a složky.",
                "Položky nelze přidat",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        var existingPaths = new HashSet<string>(
            StringComparer.OrdinalIgnoreCase);

        foreach (LinkItem item in Items)
        {
            if (Path.IsPathFullyQualified(item.Path) &&
                DroppedLinkImport.TryNormalizePath(
                    item.Path,
                    out string normalizedPath))
            {
                existingPaths.Add(normalizedPath);
            }
        }

        List<DroppedLinkCandidate> newCandidates = candidates
            .Where(candidate => !existingPaths.Contains(candidate.Path))
            .ToList();
        int skippedCount = paths.Length - newCandidates.Count;

        if (newCandidates.Count == 0)
        {
            MessageBox.Show(
                this,
                "Všechny přetažené položky už v Rozcestníku jsou.",
                "Žádné nové položky",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        string initialGroupId = LinkGroups.FindById(
                _appData.Groups,
                _selectedGroupId)?.Id
            ?? LinkGroups.GetFallbackGroupId(_appData.Groups);
        bool added;

        if (newCandidates.Count == 1)
        {
            LinkItem initialItem = newCandidates[0].CreateLinkItem(
                initialGroupId,
                ItemColorPalette.DefaultId);
            using LinkItemDialog dialog =
                LinkItemDialog.CreateForNewItem(
                    _appData.Groups,
                    initialItem);

            if (UiTheme.Follow(dialog, this).ShowDialog(this) != DialogResult.OK ||
                dialog.EditedItem is not LinkItem newItem)
            {
                return;
            }

            added = AddNewItems([newItem]);
        }
        else
        {
            using var dialog = new BulkLinkImportDialog(
                newCandidates,
                _appData.Groups,
                initialGroupId);

            if (UiTheme.Follow(dialog, this).ShowDialog(this) != DialogResult.OK)
            {
                return;
            }

            List<LinkItem> newItems = newCandidates
                .Select(candidate => candidate.CreateLinkItem(
                    dialog.SelectedGroupId,
                    dialog.SelectedColorId))
                .ToList();
            added = AddNewItems(newItems);
        }

        if (added && skippedCount > 0)
        {
            MessageBox.Show(
                this,
                $"Přidáno: {newCandidates.Count}. Přeskočeno: " +
                $"{skippedCount} neplatných, duplicitních nebo již " +
                "uložených položek.",
                "Položky přidány",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }
    }

    private void AddButton_Click(object? sender, EventArgs e)
    {
        using var dialog = new LinkItemDialog(_appData.Groups);

        if (UiTheme.Follow(dialog, this).ShowDialog(this) != DialogResult.OK ||
            dialog.EditedItem is not LinkItem newItem)
        {
            return;
        }

        AddNewItems([newItem]);
    }

    private bool AddNewItems(IReadOnlyCollection<LinkItem> newItems)
    {
        if (newItems.Count == 0)
        {
            return false;
        }

        int firstNewItemIndex = Items.Count;
        Items.AddRange(newItems);

        if (!TrySaveData())
        {
            Items.RemoveRange(firstNewItemIndex, newItems.Count);
            return false;
        }

        DisplayItems();
        return true;
    }

    private void TileMenuButton_Click(object? sender, EventArgs e)
    {
        if (sender is not Button button || button.Tag is not LinkItem item)
        {
            return;
        }

        var menu = new ContextMenuStrip
        {
            AutoSize = true
        };
        UiTheme.StyleContextMenu(menu, this);

        ToolStripItem openItem =
            menu.Items.Add("Otevřít", null, (_, _) => OpenItem(item));
        ToolStripItem copyItem =
            menu.Items.Add("Kopírovat cestu", null, (_, _) => CopyItemPath(item));
        ToolStripItem editItem =
            menu.Items.Add("Upravit", null, (_, _) => EditItem(item));

        menu.Items.Add(new ToolStripSeparator());

        ToolStripItem deleteItem =
            menu.Items.Add("Smazat", null, (_, _) => DeleteItem(item));
        openItem.Padding = new Padding(7, 5, 9, 5);
        copyItem.Padding = new Padding(7, 5, 9, 5);
        editItem.Padding = new Padding(7, 5, 9, 5);
        deleteItem.Padding = new Padding(7, 5, 9, 5);
        UiTheme.Bind(this, deleteItem, "ForeColor", (c, p) => c.ForeColor = p.Danger);

        ShowContextMenu(menu, button);
    }

    private void EditItem(LinkItem item)
    {
        int itemIndex = Items.IndexOf(item);
        if (itemIndex < 0)
        {
            return;
        }

        using var dialog = new LinkItemDialog(_appData.Groups, item);

        if (UiTheme.Follow(dialog, this).ShowDialog(this) != DialogResult.OK ||
            dialog.EditedItem is not LinkItem editedItem)
        {
            return;
        }

        Items[itemIndex] = editedItem;

        if (!TrySaveData())
        {
            Items[itemIndex] = item;
            return;
        }

        DisplayItems();
    }

    private void DeleteItem(LinkItem item)
    {
        DialogResult result = MessageBox.Show(
            this,
            $"Opravdu odstranit položku „{item.Name}“?",
            "Odstranit položku",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question);

        if (result != DialogResult.Yes)
        {
            return;
        }

        int itemIndex = Items.IndexOf(item);
        if (itemIndex < 0)
        {
            return;
        }

        Items.RemoveAt(itemIndex);

        if (!TrySaveData())
        {
            Items.Insert(itemIndex, item);
            return;
        }

        DisplayItems();
    }

    private void OpenSettings()
    {
        using var dialog = new SettingsDialog(
            CurrentView.ViewMode,
            _sortMode,
            CurrentView.TileColumnCount,
            CurrentView.ListColumnCount,
            CurrentView.CondensedColumnCount,
            _linkStore.FilePath,
            _selectedGroupId == LinkGroups.AllId ? LinkGroups.AllName : GetGroupName(_selectedGroupId));

        if (UiTheme.Follow(dialog, this).ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        ViewPreferences previousView = CurrentView.CreateCopy();
        LinkSortMode previousSortMode = _sortMode;

        _sortMode = dialog.SelectedSortMode;
        CurrentView.ViewMode = dialog.SelectedViewMode;
        _appData.Settings.SortMode = dialog.SelectedSortMode;
        CurrentView.TileColumnCount =
            dialog.SelectedTileColumnCount;
        CurrentView.ListColumnCount =
            dialog.SelectedListColumnCount;
        CurrentView.CondensedColumnCount = dialog.SelectedCondensedColumnCount;

        if (!TrySaveData())
        {
            _appData.Settings.GroupViews[_selectedGroupId] = previousView;
            _sortMode = previousSortMode;
            _appData.Settings.SortMode = previousSortMode;
        }

        UpdateViewButtons();
        UpdateSortButton();
        DisplayItems();
    }

    private void OpenChangelog()
    {
        if (!ChangelogContent.TryLoad(
                out string content,
                out string errorMessage))
        {
            MessageBox.Show(
                this,
                errorMessage,
                "Co je nového",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            return;
        }

        using var dialog = new ChangelogDialog(content);
        UiTheme.Follow(dialog, this).ShowDialog(this);
    }

    private bool TrySaveData()
    {
        if (_linkStore.TrySave(_appData, out string? errorMessage))
        {
            return true;
        }

        MessageBox.Show(
            this,
            "Změny se nepodařilo uložit do datového souboru:" +
            $"\n\n{_linkStore.FilePath}\n\n{errorMessage}",
            "Chyba ukládání",
            MessageBoxButtons.OK,
            MessageBoxIcon.Error);

        return false;
    }

    private void ShowStartupWarning()
    {
        var warnings = new List<string>();

        if (!string.IsNullOrWhiteSpace(_startupWarning))
        {
            warnings.Add(_startupWarning);
        }

        if (!_hotKeyRegistered && _systemIntegration)
        {
            warnings.Add(
                "Globální klávesovou zkratku Ctrl+Alt+Mezerník " +
                "se nepodařilo zaregistrovat. Pravděpodobně ji " +
                "používá jiná aplikace. Rozcestník lze nadále " +
                "otevírat z oznamovací oblasti.");
        }

        if (warnings.Count == 0)
        {
            return;
        }

        MessageBox.Show(
            this,
            string.Join("\n\n", warnings),
            "Upozornění při spuštění",
            MessageBoxButtons.OK,
            MessageBoxIcon.Warning);
    }

    private static void ShowContextMenu(
        ContextMenuStrip menu,
        Control anchor)
    {
        menu.Closed += (_, _) =>
        {
            if (menu.IsDisposed ||
                anchor.IsDisposed ||
                !anchor.IsHandleCreated)
            {
                return;
            }

            try
            {
                anchor.BeginInvoke((System.Windows.Forms.MethodInvoker)(() =>
                {
                    if (!menu.IsDisposed)
                    {
                        menu.Dispose();
                    }
                }));
            }
            catch (InvalidOperationException)
            {
                // Kotva se mezitím zavřela; její ukončení uvolní prostředky.
            }
        };

        try
        {
            menu.Show(anchor, new Point(0, anchor.Height));
        }
        catch
        {
            menu.Dispose();
            throw;
        }
    }

    private static string ShortenPath(string path)
    {
        if (path.Length <= 38)
        {
            return path;
        }

        return "…" + path[^37..];
    }

    private static string GetApplicationVersion()
    {
        Assembly assembly = typeof(Form1).Assembly;
        string version =
            assembly
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
                ?.InformationalVersion
            ?? Application.ProductVersion;
        int metadataSeparator = version.IndexOf('+');

        return metadataSeparator >= 0
            ? version[..metadataSeparator]
            : version;
    }

    private string GetGroupName(string groupId)
    {
        return LinkGroups.FindById(_appData.Groups, groupId)?.Name
            ?? "Bez skupiny";
    }

    private static string GetItemCountText(int count)
    {
        return count switch
        {
            1 => "1 položka",
            >= 2 and <= 4 => $"{count} položky",
            _ => $"{count} položek"
        };
    }

    protected override bool ProcessCmdKey(
        ref Message message,
        Keys keyData)
    {
        Keys keyCode = keyData & Keys.KeyCode;
        Keys modifiers = keyData & Keys.Modifiers;
        Control? focusedControl = FindFocusedControl(this);

        if (modifiers == Keys.Control && keyCode == Keys.C &&
            focusedControl is not TextBoxBase && focusedControl is not ComboBox)
        {
            LinkItem? selectedItem = (focusedControl as Button)?.Tag as LinkItem;
            if (selectedItem is null && _isKeyboardSelectionVisible &&
                _selectedItemIndex >= 0 && _selectedItemIndex < _displayedItems.Count)
            {
                selectedItem = _displayedItems[_selectedItemIndex];
            }
            if (selectedItem is not null)
            {
                CopyItemPath(selectedItem);
                return true;
            }
        }

        if (modifiers == Keys.Control && keyCode == Keys.F)
        {
            FocusSearch(selectAll: true);
            return true;
        }

        if (modifiers == Keys.None)
        {
            switch (keyCode)
            {
                case Keys.Escape:
                    HideToTray();
                    return true;
                case Keys.Up:
                    MoveItemSelection(-1);
                    return true;
                case Keys.Down:
                    MoveItemSelection(1);
                    return true;
                case Keys.Left when !_searchBox.ContainsFocus:
                    MoveItemSelection(-1);
                    return true;
                case Keys.Right when !_searchBox.ContainsFocus:
                    MoveItemSelection(1);
                    return true;
                case Keys.Enter when FindFocusedControl(this) is not Button:
                    OpenSelectedItem();
                    return true;
            }
        }

        return base.ProcessCmdKey(ref message, keyData);
    }

    protected override void OnKeyPress(KeyPressEventArgs eventArgs)
    {
        if (!_searchBox.ContainsFocus &&
            !char.IsControl(eventArgs.KeyChar) &&
            !char.IsWhiteSpace(eventArgs.KeyChar) &&
            (ModifierKeys & (Keys.Control | Keys.Alt)) == Keys.None)
        {
            FocusSearch();
            _searchBox.SelectedText = eventArgs.KeyChar.ToString();
            eventArgs.Handled = true;
            return;
        }

        base.OnKeyPress(eventArgs);
    }

    protected override bool ProcessKeyPreview(ref Message message)
    {
        if (message.Msg == 0x0102 && Visible && ContainsFocus)
        {
            var key = new KeyPressEventArgs((char)message.WParam);
            OnKeyPress(key);
            if (key.Handled) return true;
        }
        return base.ProcessKeyPreview(ref message);
    }

    protected override void OnHandleCreated(EventArgs eventArgs)
    {
        base.OnHandleCreated(eventArgs);
        _hotKeyRegistered = _systemIntegration && GlobalHotKey.TryRegister(
            Handle,
            GlobalHotKey.Identifier,
            GlobalHotKey.Modifiers.Control |
            GlobalHotKey.Modifiers.Alt |
            GlobalHotKey.Modifiers.NoRepeat,
            Keys.Space);
    }

    protected override void OnHandleDestroyed(EventArgs eventArgs)
    {
        if (_hotKeyRegistered)
        {
            GlobalHotKey.Unregister(Handle, GlobalHotKey.Identifier);
            _hotKeyRegistered = false;
        }

        base.OnHandleDestroyed(eventArgs);
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == GlobalHotKey.MessageId &&
            message.WParam.ToInt32() == GlobalHotKey.Identifier)
        {
            ShowLauncher();
            return;
        }

        base.WndProc(ref message);
    }

    private static Control? FindFocusedControl(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            if (child.Focused)
            {
                return child;
            }

            if (child.ContainsFocus)
            {
                return FindFocusedControl(child) ?? child;
            }
        }

        return parent.Focused ? parent : null;
    }

    private sealed class FolderMetadataBinding
    {
        public FolderMetadataBinding(
            Label label,
            string path,
            int displayGeneration,
            bool tooltipOnly = false)
        {
            Label = label;
            Path = path;
            DisplayGeneration = displayGeneration;
            TooltipOnly = tooltipOnly;
        }

        public Label Label { get; }

        public string Path { get; }

        public int DisplayGeneration { get; }

        public bool Started { get; set; }
        public bool TooltipOnly { get; }
    }

    private sealed record FolderMetadataUpdate(
        FolderMetadataBinding Binding,
        FolderMetadata Metadata);

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            if (_hostWindow is not null) _hostWindow.Resize -= HostWindowResized;
            _itemRenderTimer.Dispose();
            _copyFeedbackTimer.Dispose();
            _copyFeedbackDeadlines.Clear();
            _folderMetadataCancellation.Cancel();
            ResetItemControlCache();
            _folderMetadataProvider.Dispose();
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _trayMenu.Dispose();
            _applicationIcon.Dispose();
            _toolTip.Dispose();
            _folderMetadataCancellation.Dispose();
        }

        base.Dispose(disposing);
    }
}

public class RoundedPanel : Panel
{
    private int _cornerRadius = 12;
    private Color _borderColor = Color.Transparent;
    private int _borderWidth;
    private Color _gradientColor = Color.Empty;
    private Color _shadowColor = Color.Transparent;
    private int _shadowDepth;
    private Color _accentColor = Color.Transparent;
    private int _accentWidth;

    [DefaultValue(12)]
    public int CornerRadius
    {
        get => _cornerRadius;
        set
        {
            int normalizedValue = Math.Max(0, value);

            if (_cornerRadius == normalizedValue)
            {
                return;
            }

            _cornerRadius = normalizedValue;
            Invalidate();
        }
    }

    [DefaultValue(typeof(Color), "Transparent")]
    public Color BorderColor
    {
        get => _borderColor;
        set
        {
            if (_borderColor == value)
            {
                return;
            }

            _borderColor = value;
            Invalidate();
        }
    }

    [DefaultValue(0)]
    public int BorderWidth
    {
        get => _borderWidth;
        set
        {
            int normalizedValue = Math.Max(0, value);

            if (_borderWidth == normalizedValue)
            {
                return;
            }

            _borderWidth = normalizedValue;
            Invalidate();
        }
    }

    [DefaultValue(typeof(Color), "Empty")]
    internal Color GradientColor
    {
        get => _gradientColor;
        set
        {
            if (_gradientColor == value)
            {
                return;
            }

            _gradientColor = value;
            Invalidate();
        }
    }

    [DefaultValue(typeof(Color), "Transparent")]
    internal Color ShadowColor
    {
        get => _shadowColor;
        set
        {
            if (_shadowColor == value)
            {
                return;
            }

            _shadowColor = value;
            Invalidate();
        }
    }

    [DefaultValue(0)]
    internal int ShadowDepth
    {
        get => _shadowDepth;
        set
        {
            int normalizedValue = Math.Max(0, value);

            if (_shadowDepth == normalizedValue)
            {
                return;
            }

            _shadowDepth = normalizedValue;
            Invalidate();
        }
    }

    [DefaultValue(typeof(Color), "Transparent")]
    internal Color AccentColor
    {
        get => _accentColor;
        set
        {
            if (_accentColor == value)
            {
                return;
            }

            _accentColor = value;
            Invalidate();
        }
    }

    [DefaultValue(0)]
    internal int AccentWidth
    {
        get => _accentWidth;
        set
        {
            int normalizedValue = Math.Max(0, value);

            if (_accentWidth == normalizedValue)
            {
                return;
            }

            _accentWidth = normalizedValue;
            Invalidate();
        }
    }

    public RoundedPanel()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);

        DoubleBuffered = true;
        UpdateStyles();
    }

    internal void SetAppearance(
        Color borderColor,
        int borderWidth,
        Color backColor,
        Color gradientColor,
        int accentWidth,
        Color shadowColor)
    {
        int normalizedBorderWidth = Math.Max(0, borderWidth);
        int normalizedAccentWidth = Math.Max(0, accentWidth);
        bool customAppearanceChanged =
            _borderColor != borderColor ||
            _borderWidth != normalizedBorderWidth ||
            _gradientColor != gradientColor ||
            _accentWidth != normalizedAccentWidth ||
            _shadowColor != shadowColor;
        bool backgroundChanged = BackColor != backColor;

        if (!customAppearanceChanged && !backgroundChanged)
        {
            return;
        }

        _borderColor = borderColor;
        _borderWidth = normalizedBorderWidth;
        _gradientColor = gradientColor;
        _accentWidth = normalizedAccentWidth;
        _shadowColor = shadowColor;

        if (backgroundChanged)
        {
            BackColor = backColor;
        }
        else
        {
            Invalidate();
        }
    }

    protected override void OnPaintBackground(PaintEventArgs eventArgs)
    {
        RoundedDrawing.PaintParentBackground(this, eventArgs.Graphics);

        Rectangle bounds = GetSurfaceBounds();
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        eventArgs.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        eventArgs.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;

        if (ShadowDepth > 0 && ShadowColor != Color.Transparent)
        {
            Rectangle shadowBounds = bounds;
            shadowBounds.Offset(1, ShadowDepth);
            using GraphicsPath shadowPath = RoundedDrawing.CreatePath(
                shadowBounds,
                CornerRadius);
            using var shadowBrush = new SolidBrush(ShadowColor);
            eventArgs.Graphics.FillPath(shadowBrush, shadowPath);
        }

        using GraphicsPath path = RoundedDrawing.CreatePath(bounds, CornerRadius);

        if (GradientColor != Color.Empty &&
            GradientColor != BackColor)
        {
            using var brush = new LinearGradientBrush(
                bounds,
                BackColor,
                GradientColor,
                LinearGradientMode.Vertical);
            eventArgs.Graphics.FillPath(brush, path);
        }
        else
        {
            using var brush = new SolidBrush(BackColor);
            eventArgs.Graphics.FillPath(brush, path);
        }

        if (AccentWidth > 0 && AccentColor != Color.Transparent)
        {
            GraphicsState state = eventArgs.Graphics.Save();

            try
            {
                eventArgs.Graphics.SetClip(path);
                using var accentBrush = new SolidBrush(AccentColor);
                eventArgs.Graphics.FillRectangle(
                    accentBrush,
                    bounds.Left,
                    bounds.Top,
                    Math.Min(AccentWidth, bounds.Width),
                    bounds.Height);
            }
            finally
            {
                eventArgs.Graphics.Restore(state);
            }
        }
    }

    protected override void OnPaint(PaintEventArgs eventArgs)
    {
        base.OnPaint(eventArgs);

        if (BorderWidth <= 0 || BorderColor == Color.Transparent)
        {
            return;
        }

        Rectangle bounds = GetSurfaceBounds();
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        eventArgs.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        eventArgs.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;

        using GraphicsPath path = RoundedDrawing.CreatePath(
            bounds,
            Math.Max(1, CornerRadius - 1));
        using var pen = new Pen(BorderColor, BorderWidth)
        {
            Alignment = PenAlignment.Inset
        };
        eventArgs.Graphics.DrawPath(pen, path);
    }

    private Rectangle GetSurfaceBounds()
    {
        Rectangle bounds = RoundedDrawing.GetInnerBounds(ClientRectangle);

        if (ShadowDepth > 0)
        {
            bounds.Width = Math.Max(0, bounds.Width - 1);
            bounds.Height = Math.Max(0, bounds.Height - ShadowDepth);
        }

        return bounds;
    }
}

public class RoundedButton : FluentButton
{
    private int _cornerRadius = 10;
    private Color _borderColor = Color.Transparent;
    private int _buttonBorderWidth;
    private UiIcon _icon;
    private UiIcon _trailingIcon;
    private int _iconSize = 18;
    private int _iconTextSpacing = 7;

    [DefaultValue(10)]
    public int CornerRadius
    {
        get => _cornerRadius;
        set
        {
            _cornerRadius = Math.Max(0, value);
            Invalidate();
        }
    }

    [DefaultValue(typeof(Color), "Transparent")]
    internal Color BorderColor
    {
        get => _borderColor;
        set
        {
            _borderColor = value;
            Invalidate();
        }
    }

    [DefaultValue(0)]
    internal int BorderWidth
    {
        get => _buttonBorderWidth;
        set
        {
            _buttonBorderWidth = Math.Max(0, value);
            Invalidate();
        }
    }

    [DefaultValue(UiIcon.None)]
    internal UiIcon Icon
    {
        get => _icon;
        set
        {
            _icon = value;
            Invalidate();
        }
    }

    [DefaultValue(UiIcon.None)]
    internal UiIcon TrailingIcon
    {
        get => _trailingIcon;
        set
        {
            _trailingIcon = value;
            Invalidate();
        }
    }

    [DefaultValue(18)]
    internal int IconSize
    {
        get => _iconSize;
        set
        {
            _iconSize = Math.Max(10, value);
            Invalidate();
        }
    }

    [DefaultValue(7)]
    internal int IconTextSpacing
    {
        get => _iconTextSpacing;
        set
        {
            _iconTextSpacing = Math.Max(0, value);
            Invalidate();
        }
    }

    public RoundedButton()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
    }

    protected override void OnPaint(PaintEventArgs eventArgs)
    {
        RoundedDrawing.PaintParentBackground(this, eventArgs.Graphics);

        Rectangle bounds = RoundedDrawing.GetInnerBounds(ClientRectangle);
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        Accent = UiTheme.For(this).Accent;
        PaintSurface(eventArgs.Graphics, BackColor, ForeColor);

        Rectangle contentBounds = Rectangle.Inflate(
            bounds,
            -Math.Max(6, Padding.Horizontal / 2),
            0);
        TextFormatFlags flags =
            TextFormatFlags.HorizontalCenter |
            TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine |
            TextFormatFlags.NoPadding;

        Color contentColor = Enabled ? ForeColor : SystemColors.GrayText;
        bool hasText = !string.IsNullOrEmpty(Text);
        bool hasLeadingIcon = Icon != UiIcon.None;
        bool hasTrailingIcon = TrailingIcon != UiIcon.None;

        if (!hasLeadingIcon && !hasTrailingIcon)
        {
            TextRenderer.DrawText(
                eventArgs.Graphics,
                Text,
                Font,
                contentBounds,
                contentColor,
                flags);
        }
        else
        {
            int safeIconSize = Math.Min(IconSize, Math.Max(10, bounds.Height - 12));
            int textWidth = hasText
                ? Math.Min(
                    TextRenderer.MeasureText(
                        Text,
                        Font,
                        new Size(int.MaxValue, bounds.Height),
                        TextFormatFlags.NoPadding |
                        TextFormatFlags.SingleLine).Width,
                    Math.Max(1, contentBounds.Width -
                        (hasLeadingIcon ? safeIconSize + IconTextSpacing : 0) -
                        (hasTrailingIcon ? safeIconSize + IconTextSpacing : 0)))
                : 0;
            int groupWidth = textWidth +
                (hasLeadingIcon ? safeIconSize : 0) +
                (hasTrailingIcon ? safeIconSize : 0) +
                (hasText && hasLeadingIcon ? IconTextSpacing : 0) +
                (hasText && hasTrailingIcon ? IconTextSpacing : 0);
            int left = contentBounds.Left +
                Math.Max(0, (contentBounds.Width - groupWidth) / 2);
            int iconTop = bounds.Top + (bounds.Height - safeIconSize) / 2;

            if (hasLeadingIcon)
            {
                UiIconRenderer.Draw(
                    eventArgs.Graphics,
                    new Rectangle(left, iconTop, safeIconSize, safeIconSize),
                    Icon,
                    contentColor);
                left += safeIconSize + (hasText ? IconTextSpacing : 0);
            }

            if (hasText)
            {
                TextRenderer.DrawText(
                    eventArgs.Graphics,
                    Text,
                    Font,
                    new Rectangle(left, bounds.Top, textWidth, bounds.Height),
                    contentColor,
                    TextFormatFlags.Left |
                    TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine |
                    TextFormatFlags.EndEllipsis |
                    TextFormatFlags.NoPadding);
                left += textWidth +
                    (hasTrailingIcon ? IconTextSpacing : 0);
            }

            if (hasTrailingIcon)
            {
                UiIconRenderer.Draw(
                    eventArgs.Graphics,
                    new Rectangle(left, iconTop, safeIconSize, safeIconSize),
                    TrailingIcon,
                    contentColor);
            }
        }

    }
}

internal static class RoundedDrawing
{
    public static Rectangle GetInnerBounds(Rectangle rectangle)
    {
        rectangle.Width = Math.Max(0, rectangle.Width - 1);
        rectangle.Height = Math.Max(0, rectangle.Height - 1);
        return rectangle;
    }

    public static GraphicsPath CreatePath(Rectangle rectangle, int radius)
    {
        var path = new GraphicsPath();
        int safeRadius = Math.Min(
            Math.Max(0, radius),
            Math.Min(rectangle.Width, rectangle.Height) / 2);
        int diameter = safeRadius * 2;

        if (diameter <= 0)
        {
            path.AddRectangle(rectangle);
            return path;
        }

        var arc = new Rectangle(
            rectangle.Location,
            new Size(diameter, diameter));

        path.AddArc(arc, 180, 90);
        arc.X = rectangle.Right - diameter;
        path.AddArc(arc, 270, 90);
        arc.Y = rectangle.Bottom - diameter;
        path.AddArc(arc, 0, 90);
        arc.X = rectangle.Left;
        path.AddArc(arc, 90, 90);
        path.CloseFigure();

        return path;
    }

    public static void PaintParentBackground(Control control, Graphics graphics)
    {
        Control? parent = control.Parent;
        while (parent is not null && parent.BackColor == Color.Transparent)
        {
            parent = parent.Parent;
        }

        graphics.Clear(parent?.BackColor ?? SystemColors.Control);
    }
}

public sealed class SearchIconControl : Control
{
    public SearchIconControl()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.SupportsTransparentBackColor,
            true);

        BackColor = Color.Transparent;
    }

    protected override void OnPaint(PaintEventArgs eventArgs)
    {
        base.OnPaint(eventArgs);

        eventArgs.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

        const float circleSize = 11F;
        float x = (ClientSize.Width - circleSize) / 2F - 1.5F;
        float y = (ClientSize.Height - circleSize) / 2F - 1.5F;

        using var pen = new Pen(ForeColor, 1.7F)
        {
            StartCap = LineCap.Round,
            EndCap = LineCap.Round
        };

        eventArgs.Graphics.DrawEllipse(pen, x, y, circleSize, circleSize);
        eventArgs.Graphics.DrawLine(
            pen,
            x + circleSize - 1F,
            y + circleSize - 1F,
            x + circleSize + 4F,
            y + circleSize + 4F);
    }
}
