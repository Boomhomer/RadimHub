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

    /// <summary>
    /// SPB-V2-ACTIVATE-RELEASE: the Backup V2 pages of the production Shell over the work of the Settings workspace; null in a
    /// synthetic host. Only the production composition supplies them.
    /// </summary>
    internal Func<SettingsWork, IReadOnlyList<(string Title, SettingsPage Page)>>? V2Pages { get; init; }
}

/// <summary>
/// Raised when an editor cannot freeze without losing work. The message says that nothing changed and what to resolve;
/// the restore task ends as canceled with the same text.
/// </summary>
internal sealed class RestoreEditorsRefusedException(string guidance)
    : InvalidOperationException("Obnova se nezahájila, data zůstala beze změny. " + guidance);

internal sealed class SettingsWorkspace : UserControl
{
    // Keep the existing automation IDs independent of the menu position.
    private static readonly (int Id, string Title)[] Sections =
        [(1, "Vzhled"), (0, "Obecné"), (3, "Profily"), (4, "Zálohování"), (5, "Úložiště"), (6, "Diagnostika"), (7, "O aplikaci")];
    private readonly Panel _pages = new() { Dock = DockStyle.Fill };
    private readonly HubButton[] _navigation;
    private readonly Control[] _content;
    private readonly FluentComboBox _themes = SettingsPage.Choice("SettingsTheme", "Barevný motiv");
    private readonly FluentComboBox _cardStyle, _cardSize, _transparency, _planned;
    private readonly List<(ComboBox Choice, Func<HomeAppearance, int> Read)> _appearanceChoices = [];
    private readonly HomeLayoutPicker _layouts = new();
    private readonly Label _layoutState;
    private readonly SettingsProfiles? _profiles;
    private readonly SettingsWork _work;
    private readonly Label _diagnostics;
    private readonly Label? _usage;
    private readonly Func<StorageUsage>? _measureUsage;
    private bool _measuring;
    private HubTheme _theme;
    private int _section;

    /// <param name="families">Production profile families; a test host adds its own through <paramref name="adapters"/>.</param>
    internal SettingsWorkspace(IReadOnlyList<ModuleInfo> modules, TaskService tasks, SettingsAdapters? adapters,
        IReadOnlyList<SettingsFamily> families, Action<HubTheme> changeTheme, Action refreshTaskStatus,
        TraySettings tray, Func<TraySettings, bool> saveTray, LoginStartup? login)
    {
        Name = "SettingsWorkspace";
        AutoScaleDimensions = new(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        layout.ColumnStyles.Add(new(SizeType.Absolute, 182));
        layout.ColumnStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.Percent, 100));
        var sidebar = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Margin = Padding.Empty };
        var menu = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, Padding = new(12) };
        menu.ColumnStyles.Add(new(SizeType.Percent, 100));
        _navigation = Sections.Select((section, index) =>
        {
            var button = SettingsPage.Action("SettingsSection" + section.Id, section.Title, () => SelectSection(index));
            button.Dock = DockStyle.Top;
            button.Height = 34;
            button.Margin = new(0, 0, 0, 5);
            menu.Controls.Add(button);
            return button;
        }).ToArray();
        menu.PreviewKeyDown += (_, e) => { if (e.KeyCode is Keys.Up or Keys.Down) e.IsInputKey = true; };
        for (int i = 0; i < _navigation.Length; i++)
        {
            int current = i;
            _navigation[i].PreviewKeyDown += (_, e) => { if (e.KeyCode is Keys.Up or Keys.Down) e.IsInputKey = true; };
            _navigation[i].KeyDown += (_, e) =>
            {
                if (e.KeyCode is not (Keys.Up or Keys.Down)) return;
                int next = (current + (e.KeyCode == Keys.Up ? -1 : 1) + _navigation.Length) % _navigation.Length;
                _navigation[next].Focus();
                e.Handled = true;
            };
        }
        sidebar.Controls.Add(menu);
        layout.Controls.Add(sidebar, 0, 0);
        layout.Controls.Add(_pages, 1, 0);
        Controls.Add(layout);

        _work = new(tasks);
        var appearance = new SettingsPage(Sections[0].Title);
        appearance.Note("Barevný motiv");
        _themes.Items.AddRange(["Tmavý", "Světlý"]);
        appearance.Add(_themes);
        appearance.Button("SettingsApplyTheme", "Použít motiv", () => changeTheme((HubTheme)_themes.SelectedIndex));
        // RN-03.1: the home layout; applied without a restart, open tabs and running work stay as they are.
        var layoutHeading = appearance.Note("Domovská obrazovka", "SettingsHomeLayoutHeading");
        layoutHeading.Margin = new(3, 18, 3, 4);
        appearance.Note("Rozložení i vzhled karet se ihned použijí a uloží. Otevřené záložky a rozpracovaná práce zůstanou zachovány.");
        appearance.Add(_layouts);
        _layoutState = appearance.Note("", "SettingsHomeLayoutState");
        FluentComboBox CardChoice(string name, string caption, params string[] choices)
        {
            appearance.Note(caption);
            var choice = SettingsPage.Choice(name, caption);
            choice.Items.AddRange(choices);
            appearance.Add(choice);
            return choice;
        }
        _cardStyle = CardChoice("HomeCardStyle", "Styl karet", "Classic", "Watermark", "Compact");
        _cardSize = CardChoice("HomeCardSize", "Velikost karet", "Kompaktní", "Standardní", "Velké");
        _transparency = CardChoice("HomeTransparency", "Průhlednost artworku", "0 %", "25 %", "50 %", "75 %");
        _planned = CardChoice("HomePlanned", "Připravujeme", "Zobrazit v kategoriích", "Skrýt");
        foreach (var choice in new[] { _cardStyle, _cardSize, _transparency, _planned })
            choice.SelectionChangeCommitted += (_, _) => ChangeCards?.Invoke(new(
                (HomeCardStyle)_cardStyle.SelectedIndex, (HomeCardSize)_cardSize.SelectedIndex,
                _transparency.SelectedIndex * 25, _planned.SelectedIndex == 1));
        void Option(string key, string caption, Func<HomeAppearance, int> read,
            Func<HomeAppearance, int, HomeAppearance> update, params string[] labels)
        {
            var choice = CardChoice("Home" + key, caption, labels);
            choice.SelectionChangeCommitted += (_, _) =>
            {
                if (CurrentAppearance?.Invoke() is { } current)
                    ChangeAppearance?.Invoke(update(current, choice.SelectedIndex));
            };
            _appearanceChoices.Add((choice, read));
        }
        void Toggle(string key, string caption, Func<HomeAppearance, bool> read, Func<HomeAppearance, bool, HomeAppearance> update) =>
            Option(key, caption, a => read(a) ? 1 : 0, (a, i) => update(a, i == 1), "Ne", "Ano");
        Toggle("InfoCenter", "Zobrazit InfoCenter vpravo", a => a.InfoCenter, (a, v) => a with { InfoCenter = v });
        appearance.Note("Šířku upravíte tažením děliče nebo šipkami. V úzkém okně se panel dočasně skryje.");
        Toggle("LiveCards", "Živé údaje na kartě Calendar", a => a.LiveCards, (a, v) => a with { LiveCards = v });
        Toggle("Notes", "Připnuté poznámky Memoiru na Domů", a => a.Notes, (a, v) => a with { Notes = v });
        Option("Background", "Pozadí Domů", a => a.Tinted ? 1 : 0, (a, i) => a with { Tinted = i == 1 }, "Výchozí", "Tónované");
        string[] sizes = ["Malé", "Standardní", "Velké"];
        Option("ClockSize", "Velikost hodin", a => (int)a.ClockSize, (a, i) => a with { ClockSize = (HomeTextSize)i }, sizes);
        Option("ClockFormat", "Formát času", a => a.TwelveHour ? 1 : 0, (a, i) => a with { TwelveHour = i == 1 }, "24 hodin", "12 hodin (AM/PM)");
        Toggle("Seconds", "Zobrazit sekundy", a => a.Seconds, (a, v) => a with { Seconds = v });
        Option("DateSize", "Velikost data", a => (int)a.DateSize, (a, i) => a with { DateSize = (HomeTextSize)i }, sizes);
        Toggle("Week", "Zobrazit číslo týdne", a => a.Week, (a, v) => a with { Week = v });
        Toggle("NameDays", "Zobrazit jmeniny", a => a.NameDays, (a, v) => a with { NameDays = v });
        Toggle("Holidays", "Zobrazit státní a ostatní svátky", a => a.Holidays, (a, v) => a with { Holidays = v });
        _layouts.SelectionChanged += (_, _) => ApplyLayout();

        IReadOnlyList<SettingsFamily> allFamilies = [.. families, .. adapters?.Families ?? []];
        if (allFamilies.Count > 0) _profiles = new(modules, allFamilies, _work);
        var storage = new SettingsPage(Sections[4].Title);
        storage.Note("Shell · místní nastavení");
        storage.Note(adapters switch
        {
            null => "Přehled úložišť modulů zatím není integrovaný.",
            { Synthetic: true } => "Modulová data, místní zálohy i interní bod návratu používají izolovaná testovací úložiště.",
            _ => "Data modulů, zálohy V2 a interní body návratu jsou v místní datové složce RadimNexusu."
        });
        if (adapters?.StorageUsage is { } measureUsage)
        {
            _measureUsage = measureUsage;
            storage.Note("Velikost ochranných kopií a záloh V2");
            _usage = storage.Note("Velikost se zjistí po otevření této stránky.", "SettingsStorageUsage");
            storage.Button("SettingsStorageMeasure", "Zjistit velikost znovu", () => _ = MeasureUsageAsync());
            storage.Note(ShellStorageUsage.Cleanup, "SettingsStorageCleanup");
        }
        var diagnostics = new SettingsPage(Sections[5].Title);
        _diagnostics = diagnostics.Note(adapters switch
        {
            null => "Zálohování a zotavení zatím nejsou integrované.",
            { Synthetic: true } => "Testovací zálohování a zotavení jsou připravené.",
            _ => "Zálohování a obnova dat jsou připravené."
        }, "SettingsDiagnostics");
        if (adapters is not null)
        {
            _work.Changed += UpdateDiagnostics;
            _work.Changed += refreshTaskStatus;
        }
        var about = new SettingsPage(Sections[6].Title);
        about.Note(AboutDialog.ComponentDetails, "SettingsAboutVersions");
        if (adapters is { Synthetic: true }) about.Note("Izolovaný testovací host používá syntetická data.");
        if (modules.Count > 0)
        {
            about.Note("Nainstalované moduly").Margin = new(3, 16, 3, 7);
            foreach (var module in modules)
                about.Note($"{module.Name}  ·  {module.Version}\r\n{module.Description}", "SettingsModule" + module.Id);
        }
        _content = [appearance, General(tray, saveTray, login),
            (SettingsPage?)_profiles ?? Unavailable(Sections[2].Title, "Správa pracovních profilů modulů zatím není integrovaná."),
            adapters is null ? Unavailable(Sections[3].Title, "Zálohování a obnovení dat modulů zatím nejsou integrované.")
                : new SettingsBackups(adapters, _work),
            storage, diagnostics, about];
        foreach (var page in _content)
        {
            page.Dock = DockStyle.Fill;
            page.Visible = false;
            _pages.Controls.Add(page);
        }
    }

    private static SettingsPage General(TraySettings tray, Func<TraySettings, bool> save, LoginStartup? login)
    {
        var page = new SettingsPage(Sections[1].Title);
        FluentCheckBox Option(string name, string text, bool initial = false)
        {
            var box = new FluentCheckBox { Name = name, Text = text, AutoSize = true, Checked = initial };
            page.Add(box);
            return box;
        }

        page.Note("Chování okna");
        var minimize = Option("TrayMinimize", "Minimalizovat do systémové oblasti", tray.Minimize);
        var close = Option("TrayClose", "Při zavření okna skrýt do systémové oblasti", tray.Close);
        var hidden = Option("TrayHidden", "Spustit skrytě v systémové oblasti", tray.StartHidden);
        void Change(object? sender, EventArgs e)
        {
            if (!save(new(minimize.Checked, close.Checked, hidden.Checked)) && sender is CheckBox box)
                box.Checked = !box.Checked;
        }
        minimize.Click += Change;
        close.Click += Change;
        hidden.Click += Change;
        page.Note("Dvojklikem na ikonu u hodin okno znovu otevřete. Pro ukončení klikněte na ikonu pravým tlačítkem a vyberte Ukončit RadimNexus.");

        page.Note("Spuštění na tomto počítači").Margin = new(3, 18, 3, 7);
        var startup = Option("TrayStartup", "Spustit po přihlášení do Windows");
        var status = page.Note("", "TrayStartupStatus");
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
        page.VisibleChanged += (_, _) => { if (page.Visible) RefreshStartup(false); };
        startup.Click += (_, _) => RefreshStartup(true);
        return page;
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

    internal void RefreshAppearance()
    {
        HomeAppearance appearance = CurrentAppearance?.Invoke() ?? new();
        foreach (var (choice, read) in _appearanceChoices) choice.SelectedIndex = read(appearance);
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
    internal bool ConfirmDraft() => _profiles?.ConfirmDraft() ?? true;
    internal bool CanLeave() => !_work.Busy && ConfirmDraft();

    private void SelectSection(int index)
    {
        if (index == _section || (_section == 2 && !ConfirmDraft())) return;
        ShowSection(index);
    }

    private void ShowSection(int index)
    {
        _section = index;
        for (int i = 0; i < _content.Length; i++)
        {
            _content[i].Visible = i == index;
            _navigation[i].Primary = i == index;
            _navigation[i].Invalidate();
        }
        if (index == 0)
        {
            _themes.SelectedIndex = (int)_theme;
            RefreshAppearance();
            HomeCards cards = CurrentCards?.Invoke() ?? new();
            _cardStyle.SelectedIndex = (int)cards.Style;
            _cardSize.SelectedIndex = (int)cards.Size;
            _transparency.SelectedIndex = cards.Transparency / 25;
            _planned.SelectedIndex = cards.HidePlanned ? 1 : 0;
            _layouts.Selected = CurrentLayout?.Invoke() ?? HomeLayoutKind.ClassicGrid;
            UpdateLayoutState();
        }
        if (index == 5 && _profiles is not null) UpdateDiagnostics();
        if (index == 4) _ = MeasureUsageAsync();
    }

    /// <summary>Measures the sizes off the UI thread; a measurement already running is not started again.</summary>
    internal async Task MeasureUsageAsync()
    {
        if (_measureUsage is not { } measure || _usage is not { } label || _measuring) return;
        _measuring = true;
        label.Text = "Zjišťuji velikost…";
        string text;
        try { text = ShellStorageUsage.Describe(await Task.Run(measure)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            text = "Velikost se nyní nepodařilo zjistit, obsah složky se právě mění. Zkuste to znovu později.";
        }
        finally { _measuring = false; }
        if (!label.IsDisposed) label.Text = text;
    }

    private void UpdateDiagnostics() => _diagnostics.Text = _work.Status;

    internal void ApplyTheme(HubTheme theme)
    {
        _theme = theme;
        if (_section == 0) _themes.SelectedIndex = (int)theme;
        SettingsPage.PaintTree(this, ShellPalette.For(theme));
        _layouts.Palette = ShellPalette.For(theme);
    }
}

internal class SettingsPage : UserControl
{
    protected readonly TableLayoutPanel Rows = new() { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, Padding = new(22, 16, 22, 16) };
    private readonly Font _heading = new("Segoe UI", 18, FontStyle.Bold);
    internal SettingsPage(string title)
    {
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Margin = Padding.Empty };
        Rows.ColumnStyles.Add(new(SizeType.Percent, 100));
        scroll.Controls.Add(Rows);
        Controls.Add(scroll);
        var heading = Note(title);
        heading.Font = _heading;
        heading.Margin = new(3, 0, 3, 12);
        Rows.SizeChanged += (_, _) =>
        {
            foreach (Label label in Rows.Controls.OfType<Label>())
                label.MaximumSize = new(Math.Max(30, Rows.ClientSize.Width - Rows.Padding.Horizontal - 12), 0);
        };
    }

    internal void Add(Control control)
    {
        control.Dock = DockStyle.Top;
        if (control is ComboBox choice)
        {
            // Keep the native combo inside the row when the outer page scrolls
            // or when a later restore step reveals its controls.
            var row = new Panel { Dock = DockStyle.Top, Height = choice.Height };
            choice.SizeChanged += (_, _) => row.Height = choice.Height;
            row.Controls.Add(choice);
            Rows.Controls.Add(row);
        }
        else Rows.Controls.Add(control);
    }

    internal int RowCount => Rows.Controls.Count;
    internal Control[] RowsFrom(int first) => Rows.Controls.Cast<Control>().Skip(first).ToArray();

    internal Label Note(string text, string? name = null)
    {
        var label = new Label { Text = text, AutoSize = true, Name = name ?? "", Margin = new(3, 4, 3, 7) };
        Add(label);
        return label;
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
        Note(caption);
        var field = new FluentTextBox { Name = name, AccessibleName = caption };
        Add(field);
        return field;
    }

    internal static FluentComboBox Choice(string name, string caption) =>
        new() { Name = name, AccessibleName = caption, DropDownStyle = ComboBoxStyle.DropDownList };

    internal static void PaintTree(Control control, ShellPalette palette)
    {
        control.BackColor = control is TextBoxBase or ComboBox or ListBox ? palette.Surface : palette.Canvas;
        control.ForeColor = palette.Text;
        if (control is HubButton button) button.Palette = palette;
        else if (control is IAccentControl accent) accent.Accent = palette.Accent;
        foreach (Control child in control.Controls) PaintTree(child, palette);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) _heading.Dispose();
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
