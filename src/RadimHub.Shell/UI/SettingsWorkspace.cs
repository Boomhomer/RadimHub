using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Core;
using RadimHub.Profiles;
using RadimHub.Restore;

namespace RadimHub.Shell.UI;

internal sealed record SettingsProfileData(string Text);
internal sealed record SettingsFamily(string ModuleId, string Name, IProfileLibrary Library)
{
    public override string ToString() => Name;
}

// Backup and restore: the production composition of the Shell (SPB-07E.4) or an isolated test host with synthetic data.
// SPB-V2-CLEANUP: the global V1 backup, schedule and restore pages were removed; Backup V2 is the only global backup.
internal sealed record SettingsAdapters(IReadOnlyList<SettingsFamily> Families, bool Synthetic = true)
{
    /// <summary>The read-only size overview of the Storage page (SPB-09); null in a synthetic host.</summary>
    internal Func<StorageUsage>? StorageUsage { get; init; }

    /// <summary>PLAT-S-D1: read-only Recovery diagnostics over RestoreCoordinator.Diagnose and RecoveryArtifacts.</summary>
    internal Func<RecoveryDiagnosticsSnapshot>? ReadRecoveryDiagnostics { get; init; }

    /// <summary>PLAT-S-D1: safe read-only Recovery diagnostic export (status codes &amp; verified fingerprints only).</summary>
    internal Func<string, RecoveryDiagnosticsSnapshot, string>? ExportRecoveryDiagnostics { get; init; }

    /// <summary>SET-05: the data root shown and opened from Diagnostika a úložiště; null in a synthetic host.</summary>
    internal string? DataRoot { get; init; }

    /// <summary>RH-017: the links of Pathfinder for the command palette, read only; null in a synthetic host.</summary>
    internal Func<RadimHub.Modules.Rozcestnik.RozcestnikPortable>? ReadPathfinder { get; init; }

    /// <summary>
    /// SPB-V2-ACTIVATE-RELEASE: the Backup V2 pages of the production Shell over the work of the Settings workspace; null in a
    /// synthetic host. Only the production composition supplies them.
    /// </summary>
    internal Func<SettingsWork, IReadOnlyList<(string Title, SettingsPage Page)>>? V2Pages { get; init; }

    /// <summary>SET-R01: attaches the work of Settings to Backup V2 when Settings opens; the pages follow lazily.</summary>
    internal Action<SettingsWork>? V2Work { get; init; }
}

/// <summary>
/// Raised when an editor cannot freeze without losing work. The message says that nothing changed and what to resolve;
/// the restore task ends as canceled with the same text.
/// </summary>
internal sealed class RestoreEditorsRefusedException(string guidance)
    : InvalidOperationException("Obnova se nezahájila, data zůstala beze změny. " + guidance);

internal sealed class SettingsWorkspace : UserControl
{
    // Keep the existing automation IDs independent of the menu position. SET-12: flat menu with thematic icons; the
    // SET-B: the profiles are managed in their module (Prism, the only family), the Profily page left. SET-C: Úložiště and
    // Diagnostika are the fourth card of Zálohování a údržba.
    private static readonly (int Id, string Title, HubIcon Icon)[] Sections =
        [(1, "Vzhled", HubIcon.Palette), (0, "Obecné", HubIcon.Window),
         (4, "Zálohování a údržba", HubIcon.Archive), (7, "O aplikaci", HubIcon.Info)];
    internal const int MenuWidth = 236, NarrowMenuWidth = 196;
    private readonly Panel _pages = new() { Dock = DockStyle.Fill };
    private readonly Panel _sidebar = new() { Name = "SettingsMenu", Dock = DockStyle.Fill, AutoScroll = true, Margin = Padding.Empty };
    private readonly TableLayoutPanel _layout = new() { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
    private readonly SettingsTitle _title = new() { Name = "SettingsTitle" };
    private readonly SettingsNavItem[] _navigation;
    private readonly Control[] _content;
    private readonly FluentComboBox _themes = SettingsPage.Choice("SettingsTheme", "Barevný motiv");
    private readonly FluentComboBox _cardStyle, _cardSize;
    private readonly FluentSlider _transparency = new() { Name = "HomeTransparency", AccessibleName = "Průhlednost artworku",
        Minimum = 0, Maximum = 3, SmallChange = 1, LargeChange = 1, TickStyle = TickStyle.None, Width = 200 };
    private readonly Label _transparencyValue = new() { Name = "HomeTransparencyValue", AutoSize = true, UseMnemonic = false };
    private readonly FluentToggle _planned = SettingsPage.Toggle("HomePlanned", "Zobrazit připravované moduly");
    private FluentToggle? _restoreTabs;
    private readonly List<Action<HomeAppearance>> _appearanceRefresh = [];
    private readonly HomeLayoutPicker _layouts = new();
    private readonly Label _layoutState;
    private readonly SettingsWork _work;
    private readonly Label _diagnostics, _runtime;
    private readonly Label? _usage;
    private readonly IReadOnlyList<ModuleInfo> _modules;
    private readonly TaskService _tasks;
    private readonly string? _dataRoot;
    private readonly Func<Control>?[] _lazy;
    private SettingsAbout? _about;
    private Func<StorageUsage>? _measureUsage;
    private Func<RecoveryDiagnosticsSnapshot>? _readRecovery;
    private Func<string, RecoveryDiagnosticsSnapshot, string>? _exportRecovery;
    private RecoveryDiagnosticsSnapshot? _lastRecovery;
    private SettingsInfo? _recoveryInfo;
    private Label? _recoveryDetails, _recoveryGuidance, _recoveryExportResult;
    private HubButton? _exportRecoveryButton;
    private MetricTiles _metrics = null!;
    private StorageBars? _bars;
    private bool _measuring, _measuringRecovery, _syncing;
    private HubTheme _theme;
    private int _section;

    /// <param name="families">The profile families of the modules; SET-B: they are managed in the modules, not here.</param>
    internal SettingsWorkspace(IReadOnlyList<ModuleInfo> modules, TaskService tasks, SettingsAdapters? adapters,
        IReadOnlyList<SettingsFamily> families, Action<HubTheme> changeTheme, Action refreshTaskStatus,
        TraySettings tray, Func<TraySettings, bool> saveTray, LoginStartup? login)
    {
        Name = "SettingsWorkspace";
        AutoScaleDimensions = new(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        _layout.ColumnStyles.Add(new(SizeType.Absolute, MenuWidth));
        _layout.ColumnStyles.Add(new(SizeType.Percent, 100));
        _layout.RowStyles.Add(new(SizeType.Percent, 100));
        var menu = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, Padding = new(10, 6, 10, 12) };
        menu.ColumnStyles.Add(new(SizeType.Percent, 100));
        menu.Controls.Add(_title);
        _navigation = Sections.Select((section, index) =>
        {
            var item = new SettingsNavItem("SettingsSection" + section.Id, section.Title, section.Icon);
            item.Click += (_, _) => SelectSection(index);
            menu.Controls.Add(item);
            return item;
        }).ToArray();
        menu.PreviewKeyDown += (_, e) => { if (e.KeyCode is Keys.Up or Keys.Down) e.IsInputKey = true; };
        for (int i = 0; i < _navigation.Length; i++)
        {
            int current = i;
            _navigation[i].PreviewKeyDown += (_, e) => { if (e.KeyCode is Keys.Up or Keys.Down or Keys.Home or Keys.End) e.IsInputKey = true; };
            _navigation[i].KeyDown += (_, e) =>
            {
                int next = e.KeyCode switch
                {
                    Keys.Up => (current - 1 + _navigation.Length) % _navigation.Length,
                    Keys.Down => (current + 1) % _navigation.Length,
                    Keys.Home => 0,
                    Keys.End => _navigation.Length - 1,
                    _ => -1
                };
                if (next < 0) return;
                _navigation[next].Focus();
                e.Handled = true;
            };
        }
        _sidebar.Controls.Add(menu);
        PanelScroll.Attach(_sidebar);
        _layout.Controls.Add(_sidebar, 0, 0);
        _layout.Controls.Add(_pages, 1, 0);
        Controls.Add(_layout);

        _work = new(tasks);
        var appearance = new SettingsPage(Sections[0].Title);
        // SET-A: themed sections; every option applies and saves at once (no confirmation), like before.
        appearance.Section("Motiv", HubIcon.Palette);
        _themes.Items.AddRange(["Tmavý", "Světlý"]);
        appearance.Row("Barevný motiv", _themes, "Motiv se použije ihned v celé aplikaci.");
        _themes.SelectedIndexChanged += (_, _) =>
        {
            if (!_syncing && _themes.SelectedIndex >= 0 && (HubTheme)_themes.SelectedIndex != _theme) changeTheme((HubTheme)_themes.SelectedIndex);
        };

        // RN-03.1: the home layout; applied without a restart, open tabs and running work stay as they are.
        appearance.Section("Domovská obrazovka", HubIcon.Home);
        appearance.Hint("Rozložení i vzhled se ihned použijí a uloží. Otevřené záložky a rozpracovaná práce zůstanou zachovány.");
        appearance.Add(_layouts);
        _layoutState = appearance.Hint("", "SettingsHomeLayoutState");
        void AppearanceToggle(string key, string caption, Func<HomeAppearance, bool> read,
            Func<HomeAppearance, bool, HomeAppearance> update, string? tip = null)
        {
            var toggle = SettingsPage.Toggle("Home" + key, caption);
            appearance.Row(caption, toggle, tip);
            toggle.CheckedChanged += (_, _) =>
            {
                if (!_syncing && CurrentAppearance?.Invoke() is { } current && read(current) != toggle.Checked)
                    ChangeAppearance?.Invoke(update(current, toggle.Checked));
            };
            _appearanceRefresh.Add(a => toggle.Checked = read(a));
        }
        void AppearanceChoice(string key, string caption, Func<HomeAppearance, int> read,
            Func<HomeAppearance, int, HomeAppearance> update, params string[] labels)
        {
            var choice = SettingsPage.Choice("Home" + key, caption);
            choice.Items.AddRange(labels);
            appearance.Row(caption, choice);
            choice.SelectionChangeCommitted += (_, _) =>
            {
                if (CurrentAppearance?.Invoke() is { } current) ChangeAppearance?.Invoke(update(current, choice.SelectedIndex));
            };
            _appearanceRefresh.Add(a => choice.SelectedIndex = read(a));
        }
        AppearanceToggle("Background", "Tónované pozadí", a => a.Tinted, (a, v) => a with { Tinted = v },
            "Domovská obrazovka použije jemně tónovaný podklad místo výchozího.");

        appearance.Section("Karty modulů", HubIcon.Cards);
        FluentComboBox CardChoice(string name, string caption, params string[] choices)
        {
            var choice = SettingsPage.Choice(name, caption);
            choice.Items.AddRange(choices);
            appearance.Row(caption, choice);
            choice.SelectionChangeCommitted += (_, _) => ApplyCards();
            return choice;
        }
        _cardStyle = CardChoice("HomeCardStyle", "Styl karet", "Classic", "Watermark", "Compact");
        _cardSize = CardChoice("HomeCardSize", "Velikost karet", "Kompaktní", "Standardní", "Velké");
        var transparency = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = Padding.Empty };
        _transparencyValue.Margin = new(6, 10, 0, 0);
        _transparencyValue.MinimumSize = new(44, 0);
        transparency.Controls.AddRange([_transparency, _transparencyValue]);
        appearance.Row("Průhlednost artworku", transparency, "Jak výrazně prosvítá kresba modulu na kartě.");
        _transparency.ValueChanged += (_, _) =>
        {
            _transparencyValue.Text = _transparency.Value * 25 + " %";
            _transparency.AccessibleDescription = _transparencyValue.Text;
            if (!_syncing) ApplyCards();
        };
        appearance.Row("Zobrazit připravované moduly", _planned, "Připravované moduly se zobrazí utlumeně ve svých kategoriích.");
        _planned.CheckedChanged += (_, _) => { if (!_syncing) ApplyCards(); };
        AppearanceToggle("LiveCards", "Živé údaje na kartě Calendar", a => a.LiveCards, (a, v) => a with { LiveCards = v },
            "Karta Calendar ukáže nejbližší poznámku nebo počet dnešních poznámek.");

        appearance.Section("Pracovní přehled", HubIcon.Tasks);
        AppearanceToggle("InfoCenter", "Zobrazit InfoCenter vpravo", a => a.InfoCenter, (a, v) => a with { InfoCenter = v },
            "Šířku upravíte tažením děliče nebo šipkami. V úzkém okně se panel dočasně skryje.");
        AppearanceToggle("Notes", "Připnuté poznámky Memoiru na Domů", a => a.Notes, (a, v) => a with { Notes = v });

        appearance.Section("Hodiny a datum", HubIcon.Clock);
        string[] sizes = ["Malé", "Standardní", "Velké"];
        AppearanceChoice("ClockSize", "Velikost hodin", a => (int)a.ClockSize, (a, i) => a with { ClockSize = (HomeTextSize)i }, sizes);
        AppearanceChoice("ClockFormat", "Formát času", a => a.TwelveHour ? 1 : 0, (a, i) => a with { TwelveHour = i == 1 }, "24 hodin", "12 hodin (AM/PM)");
        AppearanceToggle("Seconds", "Zobrazit sekundy", a => a.Seconds, (a, v) => a with { Seconds = v });
        AppearanceChoice("DateSize", "Velikost data", a => (int)a.DateSize, (a, i) => a with { DateSize = (HomeTextSize)i }, sizes);
        AppearanceToggle("Week", "Zobrazit číslo týdne", a => a.Week, (a, v) => a with { Week = v });
        AppearanceToggle("NameDays", "Zobrazit jmeniny", a => a.NameDays, (a, v) => a with { NameDays = v });
        AppearanceToggle("Holidays", "Zobrazit státní a ostatní svátky", a => a.Holidays, (a, v) => a with { Holidays = v });
        appearance.EndSection();
        _layouts.SelectionChanged += (_, _) => ApplyLayout();

        _modules = modules;
        _tasks = tasks;
        _dataRoot = adapters?.DataRoot;
        var maintenance = Maintenance(adapters, out _diagnostics, out _runtime, out _usage);
        if (adapters is not null)
        {
            _work.Changed += UpdateDiagnostics;
            _work.Changed += refreshTaskStatus;
        }
        // SET-D: O aplikaci with the inner cards Přehled aplikace and Historie změn.
        // SET-R01: Zálohování a údržba and O aplikaci are built when they are first opened; until then the V2 pages do not
        // exist, exactly as before the first opening of Settings (their checks run when a page acts, never here).
        bool synthetic = adapters is { Synthetic: true };
        adapters?.V2Work?.Invoke(_work);
        _lazy = [null, null,
            () => adapters is null ? Unavailable(Sections[2].Title, "Zálohování a obnovení dat modulů zatím nejsou integrované.")
                : new SettingsBackups(adapters, _work, maintenance),
            () => _about = new SettingsAbout(modules, synthetic)];
        _content = [appearance, General(tray, saveTray, login),
            new Panel { Name = "SettingsBackupsHost", Margin = Padding.Empty }, new Panel { Name = "SettingsAboutHost", Margin = Padding.Empty }];
        foreach (var page in _content)
        {
            page.Dock = DockStyle.Fill;
            page.Visible = false;
            _pages.Controls.Add(page);
        }
    }

    private void ApplyCards()
    {
        if (_syncing) return;
        ChangeCards?.Invoke(new((HomeCardStyle)Math.Max(0, _cardStyle.SelectedIndex), (HomeCardSize)Math.Max(0, _cardSize.SelectedIndex),
            _transparency.Value * 25, !_planned.Checked));
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        // SET-12: 236 logical px, narrower in a small window so the form keeps its room.
        int width = LogicalToDeviceUnits(Width < LogicalToDeviceUnits(760) ? NarrowMenuWidth : MenuWidth);
        if (_layout.ColumnStyles.Count > 0 && Math.Abs(_layout.ColumnStyles[0].Width - width) > .5f) _layout.ColumnStyles[0].Width = width;
    }

    private SettingsPage General(TraySettings tray, Func<TraySettings, bool> save, LoginStartup? login)
    {
        var page = new SettingsPage(Sections[1].Title);
        // SET-01: the four options keep their independent meaning, defaults and immediate saving; only the presentation changes.
        FluentToggle Option(string name, string text, bool initial = false, string? tip = null)
        {
            var box = SettingsPage.Toggle(name, text);
            box.Checked = initial;
            page.Row(text, box, tip);
            return box;
        }

        page.Section("Chování okna", HubIcon.Window);
        var minimize = Option("TrayMinimize", "Minimalizovat do systémové oblasti", tray.Minimize,
            "Minimalizované okno zmizí z hlavního panelu a zůstane ikona u hodin.");
        var close = Option("TrayClose", "Při zavření okna skrýt do systémové oblasti", tray.Close,
            "Zavření okna aplikaci neukončí, jen ji skryje.");
        var hidden = Option("TrayHidden", "Spustit skrytě v systémové oblasti", tray.StartHidden,
            "Po spuštění se okno nezobrazí, aplikace čeká v systémové oblasti.");
        void Change(object? sender, EventArgs e)
        {
            if (!save(new(minimize.Checked, close.Checked, hidden.Checked)) && sender is CheckBox box)
                box.Checked = !box.Checked;
        }
        minimize.Click += Change;
        close.Click += Change;
        hidden.Click += Change;
        page.Info("Dvojklikem na ikonu u hodin okno znovu otevřete. Pro ukončení klikněte na ikonu pravým tlačítkem a vyberte Ukončit RadimNexus.",
            "TrayExitInfo");

        page.Section("Záložky", HubIcon.Cards);
        _restoreTabs = Option("SettingsRestoreTabs", "Obnovit otevřené záložky při spuštění", false,
            "Po restartu RadimNexusu znovu otevře moduly, které zůstaly v záložkách při posledním zavření.");
        _restoreTabs.CheckedChanged += (_, _) =>
        {
            if (!_syncing) ChangeRestoreTabs?.Invoke(_restoreTabs.Checked);
        };

        page.Section("Spuštění na tomto počítači", HubIcon.Power);
        var startup = Option("TrayStartup", "Spustit po přihlášení do Windows");
        var status = page.Hint("", "TrayStartupStatus");
        void RefreshStartup(bool apply)
        {
            if (login is null) { startup.Enabled = false; status.Text = "V izolovaném režimu není tato volba dostupná."; return; }
            try
            {
                if (apply) login.Enabled = startup.Checked;
                startup.Checked = login.Enabled;
                startup.Enabled = true;
                status.Text = "Platí jen pro váš účet ve Windows. Tato volba se ze zálohy neobnovuje.";
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException or ArgumentException)
            {
                if (apply) RefreshStartup(false);
                else { startup.Checked = false; startup.Enabled = false; }
                status.Text = "Spuštění po přihlášení nelze " + (apply ? "nastavit. " : "ověřit. ") + error.Message;
            }
        }
        page.EndSection();
        page.VisibleChanged += (_, _) => { if (page.Visible) RefreshStartup(false); };
        startup.Click += (_, _) => RefreshStartup(true);
        return page;
    }

    // SET-05/06: one card for the state of the application and its storage; slow measurements run off the UI thread.
    private SettingsPage Maintenance(SettingsAdapters? adapters, out Label diagnostics, out Label runtime, out Label? usage)
    {
        var page = new SettingsPage("Diagnostika a úložiště") { Name = "SettingsMaintenance" };
        page.Section("Stav aplikace", HubIcon.Pulse);
        diagnostics = page.Note(adapters switch
        {
            null => "Zálohování a zotavení zatím nejsou integrované.",
            { Synthetic: true } => "Testovací zálohování a zotavení jsou připravené.",
            _ => "Zálohování a obnova dat jsou připravené."
        }, "SettingsDiagnostics");
        // SET-R07: small tiles of the existing runtime data; the full text (modules with versions) stays in Podrobnosti.
        _metrics = new MetricTiles { Name = "SettingsMetrics" };
        page.Add(_metrics);
        page.BeginDetails("SettingsRuntimeDetails", "Podrobnosti o běhu");
        runtime = page.Note("", "SettingsRuntime");
        page.EndDetails();
        if (adapters?.ReadRecoveryDiagnostics is { } readRecovery)
        {
            _readRecovery = readRecovery;
            _exportRecovery = adapters.ExportRecoveryDiagnostics;
            page.Section("Stav obnovy (Recovery)", HubIcon.Shield, "SettingsRecoverySection");
            var recoveryStatus = page.Info("Stav obnovy se zjistí po otevření této stránky (pouze čtení).", "SettingsRecoveryStatus");
            _recoveryInfo = (SettingsInfo)recoveryStatus.Parent!;
            _recoveryDetails = page.Note("", "SettingsRecoveryDetailsText");
            _exportRecoveryButton = SettingsPage.Action("SettingsExportRecoveryDiagnostics", "Exportovat diagnostiku…", ExportRecoveryDiagnosticsUi);
            _exportRecoveryButton.MinimumSize = new(196, 34);
            _exportRecoveryButton.Visible = _exportRecovery is not null;
            _exportRecoveryButton.Enabled = false;
            var refreshRecovery = SettingsPage.Action("SettingsRecoveryMeasure", "Ověřit stav obnovy", () => _ = MeasureRecoveryAsync());
            refreshRecovery.MinimumSize = new(164, 34);
            page.Actions(refreshRecovery, _exportRecoveryButton);
            _recoveryExportResult = page.Hint("Diagnostika obnovy je pouze pro čtení: nic neodemyká, nespouští zotavení ani nemaže soubory. Export neobsahuje soukromý obsah dokumentů.", "SettingsRecoveryExportResult");
            page.BeginDetails("SettingsRecoveryGuidanceDetails", "Bezpečný postup při potížích s obnovou");
            _recoveryGuidance = page.Note(ShellRecoveryDiagnostics.CleanGuidance, "SettingsRecoveryGuidance");
            page.EndDetails();
        }
        page.Section("Úložiště", HubIcon.Storage);
        page.Hint(adapters switch
        {
            null => "Přehled úložišť modulů zatím není integrovaný.",
            { Synthetic: true } => "Modulová data, místní zálohy i interní bod návratu používají izolovaná testovací úložiště.",
            _ => "Data modulů, zálohy V2 a interní body návratu jsou v místní datové složce RadimNexusu."
        });
        if (adapters?.DataRoot is { } root) page.Hint("Datová složka  •  " + root, "SettingsDataFolder");
        usage = null;
        if (adapters?.StorageUsage is { } measureUsage)
        {
            _measureUsage = measureUsage;
            _bars = new StorageBars { Name = "SettingsStorageBars" };
            page.Add(_bars);
            usage = page.Note("Velikost se zjistí po otevření této stránky.", "SettingsStorageUsage");
        }
        var refresh = SettingsPage.Action("SettingsStorageMeasure", "Obnovit", () => { UpdateDiagnostics(); _ = MeasureUsageAsync(); _ = MeasureRecoveryAsync(); });
        var open = SettingsPage.Action("SettingsOpenData", "Otevřít datovou složku", OpenDataFolder);
        open.Visible = adapters?.DataRoot is not null;
        var copy = SettingsPage.Action("SettingsCopyDiagnostics", "Kopírovat diagnostiku", CopyDiagnostics);
        page.Actions(refresh, open, copy);
        page.Hint("Kopie diagnostiky neobsahuje vaše jméno ani cestu k profilu Windows.");
        if (usage is not null)
        {
            page.BeginDetails("SettingsCleanupDetails", "Jak bezpečně uvolnit místo");
            page.Note(ShellStorageUsage.Cleanup, "SettingsStorageCleanup");
            page.EndDetails();
        }
        page.EndSection();
        page.VisibleChanged += (_, _) =>
        {
            if (!page.Visible) return;
            UpdateDiagnostics();
            _ = MeasureUsageAsync();
            _ = MeasureRecoveryAsync();
        };
        return page;
    }

    private void OpenDataFolder()
    {
        if (_dataRoot is not { } root || !Directory.Exists(root)) return;
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", "\"" + root + "\"") { UseShellExecute = true }); }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }

    /// <summary>The diagnostics as plain text without the user's name or profile path (SET-06).</summary>
    internal string DiagnosticsText()
    {
        string text = "RadimNexus – diagnostika" + Environment.NewLine + AboutDialog.ComponentDetails + Environment.NewLine +
            _diagnostics.Text + Environment.NewLine + _runtime.Text +
            (_lastRecovery is { } recovery ? Environment.NewLine + recovery.Summary : "") +
            (_usage is { } usage ? Environment.NewLine + usage.Text : "") +
            (_dataRoot is { } root ? Environment.NewLine + "Datová složka: " + root : "");
        return Sanitize(text);
    }

    internal static string Sanitize(string text)
    {
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (profile.Length > 0) text = text.Replace(profile, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        foreach (string name in new[] { Environment.UserName, Environment.MachineName })
            if (name.Length > 2) text = text.Replace(name, "<skryto>", StringComparison.OrdinalIgnoreCase);
        return text;
    }

    private void CopyDiagnostics()
    {
        UpdateDiagnostics();
        try { Clipboard.SetText(DiagnosticsText()); }
        catch (System.Runtime.InteropServices.ExternalException) { }
    }

    private static SettingsPage Unavailable(string title, string text)
    {
        var page = new SettingsPage(title);
        page.Note(text, "SettingsUnavailable");
        return page;
    }

    /// <summary>The home layout shown now; null in hosts without a home (the choice then cannot be applied).</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<HomeLayoutKind>? CurrentLayout { get; init; }
    /// <summary>Applies and saves a home layout through the main window, like the theme.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Action<HomeLayoutKind>? ChangeLayout { get; init; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<HomeCards>? CurrentCards { get; init; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Action<HomeCards>? ChangeCards { get; init; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<HomeAppearance>? CurrentAppearance { get; init; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Action<HomeAppearance>? ChangeAppearance { get; init; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<bool>? CurrentRestoreTabs { get; init; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Action<bool>? ChangeRestoreTabs { get; init; }

    internal void RefreshAppearance()
    {
        HomeAppearance appearance = CurrentAppearance?.Invoke() ?? new();
        bool syncing = _syncing;
        _syncing = true;
        try { foreach (var refresh in _appearanceRefresh) refresh(appearance); }
        finally { _syncing = syncing; }
    }

    internal HomeLayoutPicker LayoutPicker => _layouts;

    private void ApplyLayout()
    {
        if (ChangeLayout is null) return;
        ChangeLayout(_layouts.Selected);
        UpdateLayoutState();
    }

    private void UpdateLayoutState()
    {
        HomeLayoutKind? current = CurrentLayout?.Invoke();
        _layouts.Enabled = ChangeLayout is not null;
        _layoutState.Text = current is HomeLayoutKind kind
            ? "Používáte: " + HomeLayoutCatalog.Of(kind).Name + "."
            : "Rozložení domovské obrazovky v tomto hostiteli nelze změnit.";
    }

    internal void OpenAppearance()
    {
        // Preference callbacks are assigned by MainForm after construction.
        ShowSection(0);
        _navigation[0].Focus();
    }

    internal void OpenSectionById(int sectionId)
    {
        int index = Array.FindIndex(Sections, section => section.Id == sectionId);
        if (index < 0) return;
        ShowSection(index);
        _navigation[index].Focus();
    }
    internal bool IsBusy => _work.Busy;
    internal bool ConfirmDraft() => true;
    internal bool CanLeave() => !_work.Busy && ConfirmDraft();

    private void SelectSection(int index)
    {
        if (index == _section) return;
        ShowSection(index);
    }

    private void ShowSection(int index)
    {
        _section = index;
        // SET-R01: a hidden page is not docked; give it its final size before it shows, so it is laid out once at that width.
        if (!_content[index].Visible) _content[index].Bounds = _pages.DisplayRectangle;
        if (_lazy[index] is { } build)
        {
            _lazy[index] = null;
            var page = build();
            page.Dock = DockStyle.Fill;
            _content[index].Controls.Add(page);
            ApplyTheme(_theme);
        }
        for (int i = 0; i < _content.Length; i++)
        {
            _content[i].Visible = i == index;
            _navigation[i].Primary = i == index;
            _navigation[i].AccessibleDescription = i == index ? "Aktivní sekce" : null;
            _navigation[i].Invalidate();
        }
        if (index == 1 && _restoreTabs is not null)
        {
            _syncing = true;
            try { _restoreTabs.Checked = CurrentRestoreTabs?.Invoke() ?? false; }
            finally { _syncing = false; }
        }
        if (index == 0)
        {
            _syncing = true;
            try
            {
                _themes.SelectedIndex = (int)_theme;
                RefreshAppearance();
                HomeCards cards = CurrentCards?.Invoke() ?? new();
                _cardStyle.SelectedIndex = (int)cards.Style;
                _cardSize.SelectedIndex = (int)cards.Size;
                _transparency.Value = Math.Clamp(cards.Transparency / 25, 0, 3);
                _transparencyValue.Text = _transparency.Value * 25 + " %";
                _planned.Checked = !cards.HidePlanned;
                _layouts.Selected = CurrentLayout?.Invoke() ?? HomeLayoutKind.ClassicGrid;
            }
            finally { _syncing = false; }
            UpdateLayoutState();
        }
    }

    /// <summary>PLAT-S-D1: reads Recovery diagnostics off the UI thread (strictly read-only).</summary>
    internal async Task<RecoveryDiagnosticsSnapshot?> MeasureRecoveryAsync()
    {
        if (_readRecovery is not { } read || _recoveryInfo is null || _measuringRecovery) return _lastRecovery;
        _measuringRecovery = true;
        _recoveryInfo.Warning = false;
        _recoveryInfo.Message.Text = "Čtu stav složky obnovy (pouze čtení)…";
        if (_exportRecoveryButton is not null) _exportRecoveryButton.Enabled = false;
        RecoveryDiagnosticsSnapshot? snapshot = null;
        try
        {
            snapshot = await Task.Run(read);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or System.Security.SecurityException)
        {
            snapshot = null;
        }
        finally { _measuringRecovery = false; }
        if (_recoveryInfo.IsDisposed) return snapshot;
        _lastRecovery = snapshot;
        if (snapshot is null)
        {
            _recoveryInfo.Warning = true;
            _recoveryInfo.Message.Text = "Stav obnovy se nyní nepodařilo přečíst. Zkuste to znovu později.";
            if (_recoveryDetails is not null) _recoveryDetails.Text = "";
            if (_recoveryGuidance is not null) _recoveryGuidance.Text = ShellRecoveryDiagnostics.UnavailableGuidance;
            if (_exportRecoveryButton is not null) _exportRecoveryButton.Enabled = false;
            return null;
        }
        BindRecoverySnapshot(snapshot);
        return snapshot;
    }

    /// <summary>Binds a Recovery snapshot directly into the maintenance view (also used for visual verification).</summary>
    internal void BindRecoverySnapshot(RecoveryDiagnosticsSnapshot snapshot)
    {
        _lastRecovery = snapshot;
        if (_recoveryInfo is null || _recoveryInfo.IsDisposed) return;
        _recoveryInfo.Warning = snapshot.Status != RecoveryStatusKind.Clean;
        _recoveryInfo.Message.Text = $"Stav obnovy (Recovery): {snapshot.StatusLabel}  •  ověřeno {snapshot.CheckedUtc.ToLocalTime():d. M. yyyy HH:mm}";
        if (_recoveryDetails is not null) _recoveryDetails.Text = snapshot.Summary;
        if (_recoveryGuidance is not null) _recoveryGuidance.Text = snapshot.Guidance;
        if (_exportRecoveryButton is not null) _exportRecoveryButton.Enabled = _exportRecovery is not null;
    }

    internal string ExportRecoveryDiagnosticsToFolder(string folder)
    {
        if (_exportRecovery is null) throw new InvalidOperationException("Export diagnostiky obnovy není dostupný.");
        var snapshot = _lastRecovery ?? _readRecovery?.Invoke() ?? throw new InvalidOperationException("Stav obnovy není načten.");
        string exported = _exportRecovery(folder, snapshot);
        if (_recoveryExportResult is { IsDisposed: false })
            _recoveryExportResult.Text = "Diagnostika obnovy uložena: " + exported;
        return exported;
    }

    private void ExportRecoveryDiagnosticsUi()
    {
        if (_exportRecovery is null || _lastRecovery is null) return;
        using var dialog = new FolderBrowserDialog
        {
            Description = "Vyberte složku pro export read-only diagnostiky obnovy",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = true
        };
        if (dialog.ShowDialog(FindForm()) != DialogResult.OK) return;
        try
        {
            ExportRecoveryDiagnosticsToFolder(dialog.SelectedPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException)
        {
            if (_recoveryExportResult is { IsDisposed: false })
                _recoveryExportResult.Text = "Export diagnostiky se nezdařil: " + ex.Message;
        }
    }

    /// <summary>Measures the sizes off the UI thread; a measurement already running is not started again.</summary>
    internal async Task MeasureUsageAsync()
    {
        if (_measureUsage is not { } measure || _usage is not { } label || _measuring) return;
        _measuring = true;
        label.Text = "Zjišťuji velikost…";
        // The last measured bars stay while a new measurement runs, so the page does not jump.
        if (_bars is { Groups.Count: 0 }) _bars.SetState("Zjišťuji velikost…");
        string text;
        StorageUsage? measured = null;
        try { measured = await Task.Run(measure); text = ShellStorageUsage.Describe(measured); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            text = "Velikost se nyní nepodařilo zjistit, obsah složky se právě mění. Zkuste to znovu později.";
        }
        finally { _measuring = false; }
        if (label.IsDisposed) return;
        label.Text = text;
        if (_bars is not { IsDisposed: false } bars) return;
        if (measured is null) bars.SetState("Velikost se nyní nepodařilo zjistit.");
        else
        {
            // Only what was measured in the data folder; no group is invented and no disk capacity is implied.
            var groups = new List<(string, long)>();
            if (measured.Data is { } data) groups.Add(("Data modulů a nastavení", data.Bytes));
            groups.Add(("Zálohy V2", measured.Backups.Bytes));
            groups.Add(("Body návratu", measured.ReturnPoints.Bytes));
            if (measured.MigrationCopies.Count > 0) groups.Add(("Migrační kopie katalogu", measured.MigrationCopies.Bytes));
            if (measured.OtherRecovery.Count > 0) groups.Add(("Evidence obnovy", measured.OtherRecovery.Bytes));
            bars.SetGroups([.. groups]);
        }
    }

    private void UpdateDiagnostics()
    {
        // The text of a finished operation stays in Status; only a running or blocking one is shown as the state.
        _diagnostics.Text = "Zálohování a obnova  •  " + (_work.Busy || _work.Blocked ? _work.Status : "Připraveno");
        using var process = System.Diagnostics.Process.GetCurrentProcess();
        var uptime = DateTime.Now - process.StartTime;
        int running = _tasks.Snapshot.Count(t => t.State == WorkState.Running);
        _metrics.SetItems(("Doba běhu", $"{(int)uptime.TotalHours} h {uptime.Minutes} min"),
            ("Paměť", ShellStorageUsage.Format(process.WorkingSet64)), ("Probíhající úlohy", running.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            ("Moduly", _modules.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        _runtime.Text = $"Spuštěno  •  {(int)uptime.TotalHours} h {uptime.Minutes} min\r\n" +
            $"Paměť  •  {ShellStorageUsage.Format(process.WorkingSet64)} (spravovaná {ShellStorageUsage.Format(GC.GetTotalMemory(false))})\r\n" +
            $"Probíhající úlohy  •  {running}\r\n" +
            $"Moduly  •  {(_modules.Count == 0 ? "žádné" : string.Join(", ", _modules.Select(m => m.Name + " " + m.Version)))}";
    }

    private static IEnumerable<Control> Descendants(Control root)
    {
        foreach (Control child in root.Controls)
        {
            yield return child;
            foreach (Control nested in Descendants(child)) yield return nested;
        }
    }

    internal void ApplyTheme(HubTheme theme)
    {
        _theme = theme;
        if (_section == 0)
        {
            _syncing = true;
            try { _themes.SelectedIndex = (int)theme; }
            finally { _syncing = false; }
        }
        var palette = ShellPalette.For(theme);
        SettingsPage.PaintTree(this, palette);
        // The menu column sits on the raised chrome surface, the pages on the canvas.
        Color menu = SystemInformation.HighContrast ? SystemColors.Window : palette.Chrome;
        SettingsPage.PaintTree(_sidebar, palette, menu);
        // RH-080: the menu and every page scroll on their own; their scroll bars follow the theme.
        PanelScroll.ApplyTheme(_sidebar, palette.IsDark);
        foreach (var scroller in Descendants(this).OfType<ScrollableControl>().Where(PanelScroll.IsAttached))
            PanelScroll.ApplyTheme(scroller, palette.IsDark);
        foreach (var item in _navigation) item.Surface = menu;
        _title.Palette = palette;
        _layouts.Palette = palette;
        _about?.ApplyTheme(palette);
    }
}

internal class SettingsPage : UserControl
{
    /// <summary>SET-01: the widest form column (logical px); wider windows leave the rest of the page empty.</summary>
    internal const int MaxFormWidth = 880, ControlWidth = 300;
    protected readonly TableLayoutPanel Rows = new() { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, Padding = new(26, 18, 26, 18) };
    private readonly Panel _scroll = new() { Dock = DockStyle.Fill, AutoScroll = true, Margin = Padding.Empty, Name = "SettingsPageScroll" };
    private readonly Font _heading = new("Segoe UI", 18, FontStyle.Bold);
    private readonly ToolTip _tips = new() { AutoPopDelay = 15000, InitialDelay = 400 };
    private TableLayoutPanel _target;
    private TableLayoutPanel? _section;
    // SET-R01: while a page is being built nothing is laid out; every added row used to lay the whole page out again (seconds
    // for the backup pages). The layout resumes once, when the page gets its handle: a page on a hidden card is not laid out
    // until it is first shown.
    private List<Control>? _building = [];

    internal SettingsPage(string title)
    {
        _target = Rows;
        Hold(this);
        Hold(Rows);
        Rows.ColumnStyles.Add(new(SizeType.Percent, 100));
        _scroll.Controls.Add(Rows);
        PanelScroll.Attach(_scroll);
        Controls.Add(_scroll);
        var heading = Note(title);
        heading.Name = "SettingsPageTitle";
        heading.Font = _heading;
        heading.Margin = new(0, 0, 3, 14);
        _scroll.Resize += (_, _) => FitWidth();
        Rows.SizeChanged += (_, _) => Fit(Rows);
    }

    private void Hold(Control control)
    {
        if (_building is null) return;
        control.SuspendLayout();
        _building.Add(control);
    }

    /// <summary>Lays the built page out once (SET-R01); later rows are laid out as they come. Called on the first handle.</summary>
    internal void EndBuild()
    {
        if (_building is not { } held) return;
        _building = null;
        for (int i = held.Count - 1; i >= 0; i--) held[i].ResumeLayout(i == 0);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        EndBuild();
        base.OnHandleCreated(e);
    }

    /// <summary>The scrolling surface of the page (RH-080: it scrolls on its own, independent of the menu).</summary>
    internal ScrollableControl Scroller => _scroll;

    private void FitWidth()
    {
        int extra = Math.Max(0, _scroll.ClientSize.Width - LogicalToDeviceUnits(MaxFormWidth));
        var padding = new Padding(0, 0, extra, 0);
        if (_scroll.Padding != padding) _scroll.Padding = padding;
    }

    /// <summary>Starts a themed section; until the next section or <see cref="EndSection"/> rows go into it.</summary>
    internal SettingsCard Section(string title, HubIcon icon, string? name = null, int? step = null)
    {
        var card = new SettingsCard(title, icon) { Name = name ?? "", Step = step };
        Hold(card);
        Hold(card.Body);
        Rows.Controls.Add(card);
        _section = _target = card.Body;
        card.Body.SizeChanged += (_, _) => Fit(card.Body);
        return card;
    }

    internal void EndSection() { _section = null; _target = Rows; }

    /// <summary>Starts a collapsed Podrobnosti block inside the current section; <see cref="EndDetails"/> closes it.</summary>
    internal SettingsDetails BeginDetails(string name, string title = "Podrobnosti")
    {
        var details = new SettingsDetails(title, name);
        Hold(details);
        Hold(details.Body);
        Place(details, span: true);
        _target = details.Body;
        details.Body.SizeChanged += (_, _) => Fit(details.Body);
        details.ExpandedChanged += (_, _) => Fit(details.Body);
        return details;
    }

    internal void EndDetails() => _target = _section ?? Rows;

    private void Place(Control control, bool span)
    {
        var target = _target;
        if (target.ColumnCount == 1) { target.Controls.Add(control); return; }
        target.Controls.Add(control, 0, target.RowCount);
        target.SetColumnSpan(control, 2);
        target.RowCount++;
    }

    /// <summary>Adds a full-width control; returns what was placed (a combo sits in its own host panel: hide that).</summary>
    internal Control Add(Control control)
    {
        control.Dock = DockStyle.Top;
        if (control is ComboBox choice)
        {
            // Keep the native combo inside the row when the outer page scrolls
            // or when a later restore step reveals its controls.
            var row = new Panel { Dock = DockStyle.Top, Height = choice.Height };
            choice.SizeChanged += (_, _) => row.Height = choice.Height;
            row.Controls.Add(choice);
            Place(row, span: true);
            return row;
        }
        Place(control, span: true);
        return control;
    }

    /// <summary>One form row: the caption on the left, the control aligned to the right edge of the section.</summary>
    internal Label Row(string caption, Control control, string? tip = null)
    {
        if (_target.ColumnCount == 1)
        {
            var note = Note(caption);
            Add(control);
            if (tip is not null) Tip(control, tip);
            return note;
        }
        var label = new Label { Text = caption, AutoSize = true, UseMnemonic = false, Anchor = AnchorStyles.Left, Margin = new(0, 6, 16, 6) };
        int row = _target.RowCount;
        _target.Controls.Add(label, 0, row);
        Control host = control;
        if (control is ComboBox or TextBoxBase)
        {
            control.Dock = DockStyle.None;
            control.Width = ControlWidth;
            if (control is ComboBox choice)
            {
                // Same native-combo guard as Add: a fixed-size host panel.
                var panel = new Panel { Size = new(choice.Width, choice.Height), Margin = Padding.Empty };
                choice.SizeChanged += (_, _) => panel.Size = choice.Size;
                choice.Location = Point.Empty;
                panel.Controls.Add(choice);
                host = panel;
            }
        }
        host.Anchor = AnchorStyles.Right;
        host.Margin = new(0, 5, 0, 5);
        _target.Controls.Add(host, 1, row);
        _target.RowCount++;
        if (tip is not null) { Tip(label, tip); Tip(control, tip); }
        if (string.IsNullOrEmpty(control.AccessibleName)) control.AccessibleName = caption;
        return label;
    }

    internal void Tip(Control control, string text) => _tips.SetToolTip(control, text);

    internal int RowCount => Rows.Controls.Count;
    internal Control[] RowsFrom(int first) => Rows.Controls.Cast<Control>().Skip(first).ToArray();

    internal Label Note(string text, string? name = null)
    {
        var label = new Label { Text = text, AutoSize = true, Name = name ?? "", Margin = new(0, 4, 3, 7), UseMnemonic = false };
        Add(label);
        return label;
    }

    /// <summary>A muted explanation; keep it short (SET-01).</summary>
    internal Label Hint(string text, string? name = null)
    {
        var label = new MutedLabel { Text = text, Name = name ?? "", Margin = new(0, 2, 3, 6) };
        Add(label);
        return label;
    }

    /// <summary>A visible info box for information needed to decide; returns its text label (named).</summary>
    internal Label Info(string text, string? name = null, bool warning = false)
    {
        var info = new SettingsInfo(text, warning);
        info.Message.Name = name ?? "";
        info.Name = name is null ? "" : name + "Box";
        Add(info);
        return info.Message;
    }

    internal static HubButton Action(string name, string text, Action run)
    {
        var button = new HubButton { Name = name, Text = text, AccessibleName = text, AutoSize = true,
            MinimumSize = new(90, 34), Padding = new(8, 0, 8, 0) };
        button.Click += (_, _) => run();
        return button;
    }

    internal HubButton Button(string name, string text, Action run)
    {
        var button = Action(name, text, run);
        Actions(button);
        return button;
    }

    internal void Actions(params Control[] controls)
    {
        var row = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = true, Margin = new(0, 3, 0, 6) };
        row.Controls.AddRange(controls);
        Add(row);
    }

    internal FluentTextBox Field(string name, string caption)
    {
        var field = new FluentTextBox { Name = name, AccessibleName = caption };
        if (_target.ColumnCount == 2) Row(caption, field);
        else { Note(caption); Add(field); }
        return field;
    }

    internal static FluentComboBox Choice(string name, string caption) =>
        new() { Name = name, AccessibleName = caption, DropDownStyle = ComboBoxStyle.DropDownList, Width = ControlWidth };

    internal static FluentToggle Toggle(string name, string caption) =>
        new() { Name = name, AccessibleName = caption, AutoSize = true };

    /// <summary>Wraps the full-width labels of a column to its width and row captions to their column.</summary>
    private static void Fit(TableLayoutPanel table)
    {
        if (table.ClientSize.Width <= 0) return;
        int[] widths = table.GetColumnWidths();
        foreach (Control control in table.Controls)
        {
            // A wrapping button row measures its height for the column width, so the card grows with a second row.
            if (control is FlowLayoutPanel { WrapContents: true } flow and not TileGrid && (table.ColumnCount == 1 || table.GetColumnSpan(flow) > 1))
            {
                var limit = new Size(Math.Max(60, table.ClientSize.Width - table.Padding.Horizontal - flow.Margin.Horizontal), 0);
                if (flow.MaximumSize != limit) flow.MaximumSize = limit;
                continue;
            }
            if (control is not Label label) continue;
            bool span = table.ColumnCount == 1 || table.GetColumnSpan(label) > 1;
            int width = (span ? table.ClientSize.Width - table.Padding.Horizontal : widths.Length > 0 ? widths[0] : 0) - label.Margin.Horizontal;
            var size = new Size(Math.Max(30, width), 0);
            if (label.MaximumSize != size) label.MaximumSize = size;
        }
    }

    internal static void PaintTree(Control control, ShellPalette palette, Color? surface = null)
    {
        Color back = surface ?? palette.Canvas;
        if (control is SettingsCard card) { card.Palette = palette; back = SystemInformation.HighContrast ? SystemColors.Window : palette.Chrome; }
        if (control is SettingsInfo info) { info.Palette = palette; back = info.Tint; }
        control.BackColor = control is TextBoxBase or ComboBox or ListBox ? palette.Surface : back;
        control.ForeColor = control is MutedLabel ? palette.Muted : palette.Text;
        if (control is HubButton button) button.Palette = palette;
        else if (control is IAccentControl accent) accent.Accent = palette.Accent;
        foreach (Control child in control.Controls) PaintTree(child, palette, back);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) { _heading.Dispose(); _tips.Dispose(); }
    }
}

internal sealed class SettingsWork(TaskService tasks)
{
    private Guid? _job;
    internal bool Busy => _job.HasValue;
    internal bool Blocked { get; set; }
    internal string Status { get; set; } = "Připraveno";
    internal event Action? Changed;
    internal void Notify() => Changed?.Invoke();

    internal void Cancel()
    {
        if (_job is not Guid job || !tasks.Cancel(job)) return;
        Status = "Čekám na bezpečné ukončení…";
        Notify();
    }

    internal async Task<T> Run<T>(string title, Func<CancellationToken, Task<T>> operation,
        Func<T, WorkResult>? present = null, Action<T>? beforeRelease = null, WorkResult? canceled = null, string owner = "Shell")
    {
        if (Busy) throw new InvalidOperationException("Jiná operace nastavení právě probíhá.");
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Guid job = tasks.StartTracked(owner, title, async (token, _) =>
        {
            try
            {
                T result = await operation(token).ConfigureAwait(false);
                var presentation = present?.Invoke(result) ?? (token.IsCancellationRequested
                    ? new(WorkState.Canceled, "Operace nastavení byla zrušena.") : new(WorkState.Completed, "Dokončeno"));
                completion.SetResult(result);
                return presentation;
            }
            catch (Exception error)
            {
                completion.SetException(error);
                if (error is RestoreEditorsRefusedException) return new(WorkState.Canceled, error.Message);
                if (SettingsXmlApproval.IsRequired(error))
                    return new(WorkState.Failed, "Záloha nevznikla: " + SettingsXmlApproval.Pending);
                if (error is OperationCanceledException && canceled is not null) return canceled;
                if (error is OperationCanceledException && token.IsCancellationRequested) throw new OperationCanceledException(token);
                throw new IOException("Operace nastavení se nezdařila.");
            }
        });
        _job = job;
        Status = title + "…";
        Notify();
        try
        {
            T result;
            try { result = await completion.Task; }
            finally { await tasks.WaitForCompletionAsync(job); }
            beforeRelease?.Invoke(result);
            return result;
        }
        finally
        {
            _job = null;
            Notify();
        }
    }
}
