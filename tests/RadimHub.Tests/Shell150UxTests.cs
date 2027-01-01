using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Core;
using RadimHub.Modules.Kalendar;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Modules.Memoir;
using RadimHub.Modules.Memoir.Data;
using RadimHub.Modules.Memoir.UI;
using RadimHub.Modules.PdfConverter;
using RadimHub.Modules.PdfConverter.Data;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Shell;
using RadimHub.Shell.UI;

internal static class Shell150UxTests
{
    [DllImport("user32.dll")]
    private static extern bool PrintWindow(nint handle, nint hdc, uint flags);

    internal static void Register(Action<string, Action> run, string? screenshots)
    {
        run("Shell 1.5.0: Command Palette — statické akce, lokální vyhledávání napříč moduly a skok na stránku Memoiru",
            () => CommandPaletteEndToEnd(screenshots));
        run("Shell 1.5.0: Přepínač motivu v hlavičce a volitelné obnovení záložek při spuštění",
            () => HeaderThemeAndRestoreTabs(screenshots));
        run("Shell 1.5.0: Klikací InfoCenter (Otevřít zálohy + záznamy Calendaru)",
            () => ClickableInfoCenter(screenshots));
        run("Shell 1.5.0: Rychlá poznámka a checklist přímo z Domů (MemoirHomeBoard)",
            () => HomeQuickNotes(screenshots));
        run("Shell 1.5.0: Aktuální popisy Scribe a kompatibilita settings.json",
            ScribeDescriptionsAndSettingsCompat);
    }

    private static void CommandPaletteEndToEnd(string? screenshots)
    {
        using var temp = new TempDir();
        string dataRoot = temp.Root;

        // 1) Seed local data across all 6 searchable modules in standard HubPaths.ModuleDirectory layout
        var memoirPageId = Guid.NewGuid();
        var memoirDoc = new MemoirDocument
        {
            Notebooks =
            [
                new MemoirNotebook
                {
                    Name = "Poznámky",
                    Pages =
                    [
                        new MemoirPage
                        {
                            Id = Guid.NewGuid(),
                            Title = "Projekt Alfa",
                            Mode = PageMode.Page,
                            Modified = DateTimeOffset.Now,
                            Notes = [new MemoirNote { Kind = RadimHub.Modules.Memoir.Data.NoteKind.Text, Text = "Úvodní poznámka", X = 20, Y = 20, Width = 260, Height = 120 }]
                        },
                        new MemoirPage
                        {
                            Id = memoirPageId,
                            Title = "Nákup na víkend",
                            Mode = PageMode.Page,
                            Modified = DateTimeOffset.Now,
                            Notes = [new MemoirNote { Kind = RadimHub.Modules.Memoir.Data.NoteKind.Text, Text = "Koupit čerstvé pečivo a zrnkovou kávu", X = 20, Y = 20, Width = 260, Height = 120 }]
                        }
                    ]
                }
            ]
        };
        string memoirDir = Path.Combine(dataRoot, "Modules", "Memoir");
        Directory.CreateDirectory(memoirDir);
        File.WriteAllBytes(Path.Combine(memoirDir, MemoirStore.FileName), memoirDoc.ToJson());

        string calDir = Path.Combine(dataRoot, "Modules", "Kalendar");
        Directory.CreateDirectory(calDir);
        DateOnly tomorrow = DateOnly.FromDateTime(DateTime.Today.AddDays(1));
        var calDoc = CalendarDocument.Create(
            [new CalendarNote(Guid.NewGuid(), 1, "Zubař preventivní kontrola", tomorrow, tomorrow, RadimHub.Modules.Kalendar.Data.NoteKind.Lekar)],
            nextSequence: 2);
        var calStore = new CalendarStore(calDir);
        calStore.Load();
        Check(calStore.Save(calDoc, out string? calErr), "Calendar seed save failed: " + calErr);

        string mmDir = Path.Combine(dataRoot, "Modules", "Mastermind");
        Directory.CreateDirectory(mmDir);
        File.WriteAllText(Path.Combine(mmDir, "library.json"),
            """{"maps":[{"id":"m1","title":"Strategie 2027","group":"Plány","trashed":false}]}""");

        string herDir = Path.Combine(dataRoot, "Modules", "Archivist");
        Directory.CreateDirectory(herDir);
        File.WriteAllText(Path.Combine(herDir, "catalog.json"),
            """{"records":[{"id":"r1","title":"Pradědeček Josef","location":{"label":"Brno"}}]}""");

        string pfDir = Path.Combine(dataRoot, "Modules", "Rozcestnik");
        Directory.CreateDirectory(pfDir);
        File.WriteAllText(Path.Combine(pfDir, "rozcestnik.json"),
            """{"links":[{"name":"Dokumentace API","path":"https://example.invalid/docs"}]}""");

        string cbDir = Path.Combine(dataRoot, "Modules", "Cookbook", "managed", "library");
        Directory.CreateDirectory(cbDir);
        using (var conn = new SqliteConnection($"Data Source={Path.Combine(cbDir, "cookbook.db")}"))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "CREATE TABLE Recipes (Id TEXT, Title TEXT, Description TEXT); INSERT INTO Recipes VALUES ('rec1', 'Domácí svíčková', 'Klasická omáčka s knedlíkem');";
            cmd.ExecuteNonQuery();
        }
        SqliteConnection.ClearAllPools();

        // 2) Verify read-only local search across all 6 stores (including diacritic-insensitive queries)
        var allIds = new HashSet<string>(["Memoir", "Kalendar", "Mastermind", "Archivist", "Rozcestnik", "Cookbook"], StringComparer.Ordinal);
        List<PaletteEntry> hitsMemoir = CommandPaletteSearch.SearchLocalContent(dataRoot, allIds.Contains, _ => { }, _ => { }, "pecivo", CancellationToken.None);
        Check(hitsMemoir.Any(h => h.Category == "Memoir" && h.Title == "Nákup na víkend"), "Memoir local search failed");

        List<PaletteEntry> hitsCal = CommandPaletteSearch.SearchLocalContent(dataRoot, allIds.Contains, _ => { }, _ => { }, "zubar", CancellationToken.None);
        Check(hitsCal.Any(h => h.Category == "Calendar" && h.Title.Contains("Zubař")), "Calendar local search failed");

        List<PaletteEntry> hitsMm = CommandPaletteSearch.SearchLocalContent(dataRoot, allIds.Contains, _ => { }, _ => { }, "strategie", CancellationToken.None);
        Check(hitsMm.Any(h => h.Category == "Mastermind" && h.Title == "Strategie 2027"), "Mastermind local search failed");

        List<PaletteEntry> hitsHer = CommandPaletteSearch.SearchLocalContent(dataRoot, allIds.Contains, _ => { }, _ => { }, "pradedecek", CancellationToken.None);
        Check(hitsHer.Any(h => h.Category == "Heritage" && h.Title == "Pradědeček Josef"), "Heritage local search failed");

        List<PaletteEntry> hitsPf = CommandPaletteSearch.SearchLocalContent(dataRoot, allIds.Contains, _ => { }, _ => { }, "dokumentace", CancellationToken.None);
        Check(hitsPf.Any(h => h.Category == "Pathfinder" && h.Title == "Dokumentace API"), "Pathfinder local search failed");

        List<PaletteEntry> hitsCb = CommandPaletteSearch.SearchLocalContent(dataRoot, allIds.Contains, _ => { }, _ => { }, "svickova", CancellationToken.None);
        Check(hitsCb.Any(h => h.Category == "Cookbook" && h.Title == "Domácí svíčková"), "Cookbook local search failed");

        // 3) Live Shell integration: palette opens, switches theme, and jumps directly to found Memoir page
        using var tasks = new TaskService();
        using var memoir = new MemoirModule(null, (_, _) => false);
        using var kalendar = new KalendarModule();
        using var rozcestnik = new RozcestnikModule(Path.Combine(pfDir, "rozcestnik.json"));
        using var host = new ModuleHost([memoir, kalendar, rozcestnik], new HubPaths(dataRoot), tasks);
        var adapters = new SettingsAdapters([], Synthetic: true) { DataRoot = dataRoot };
        using var form = new MainForm(host, tasks, new ShellSettingsStore(dataRoot), adapters, homeNotes: new HomeNotes(memoir, memoirDir));
        form.Bounds = new Rectangle(40, 40, 1280, 860);
        form.Show();
        Pump();

        using (var paletteDark = form.CreateCommandPalette())
        {
            paletteDark.PositionOver(form);
            paletteDark.Show(form);
            paletteDark.SetQueryForTest("nakup", waitLocal: true);
            Pump();
            Check(paletteDark.ShownEntries.Any(e => e.Category == "Memoir" && e.Title == "Nákup na víkend"),
                "Palette dialog did not list Memoir hit");
            Capture(paletteDark, screenshots, "shell150-palette-dark.png");
            paletteDark.ConfirmSelection();
            Check(paletteDark.SelectedEntry is { Category: "Memoir", Title: "Nákup na víkend" },
                "ConfirmSelection did not pick top Memoir hit");
            paletteDark.SelectedEntry!.Run();
            Pump();
        }
        Check(form.ActiveModuleId == "Memoir", "Palette did not open Memoir");
        Check(memoir.Workspace?.CurrentPage?.Id == memoirPageId,
            "Palette did not jump to the exact Memoir page");

        // Theme switch action via palette + Light screenshot
        using (var paletteTheme = form.CreateCommandPalette())
        {
            paletteTheme.PositionOver(form);
            paletteTheme.Show(form);
            paletteTheme.SetQueryForTest("svetly", waitLocal: false);
            Pump();
            Check(paletteTheme.ShownEntries.FirstOrDefault()?.Id == "shell:theme",
                "Theme switch action did not rank first for 'svetly'");
            paletteTheme.ConfirmSelection();
            paletteTheme.SelectedEntry!.Run();
            Pump();
        }
        Check(new ShellSettingsStore(dataRoot).Load().Settings.Theme == HubTheme.Light,
            "Theme switch from Command Palette did not persist Light theme");

        using (var paletteLight = form.CreateCommandPalette())
        {
            paletteLight.PositionOver(form);
            paletteLight.Show(form);
            Pump();
            Capture(paletteLight, screenshots, "shell150-palette-light.png");
            paletteLight.SetQueryForTest("cal", waitLocal: true);
            Pump();
            Capture(paletteLight, screenshots, "shell150-palette-light-cal.png");
            paletteLight.Close();
        }

        form.Close();
        Pump(() => form.IsDisposed);
        SqliteConnection.ClearAllPools();
    }

    private static void HeaderThemeAndRestoreTabs(string? screenshots)
    {
        using var temp = new TempDir();
        string dataRoot = temp.Root;
        string pfFile = Path.Combine(dataRoot, "Modules", "Rozcestnik", "rozcestnik.json");

        // Session 1: test Header ShellTheme button + SettingsRestoreTabs toggle + persist open tabs
        {
            using var tasks = new TaskService();
            using var rozcestnik = new RozcestnikModule(pfFile);
            using var kalendar = new KalendarModule();
            using var host = new ModuleHost([rozcestnik, kalendar], new HubPaths(dataRoot), tasks);
            using var form = new MainForm(host, tasks, new ShellSettingsStore(dataRoot));
            form.Bounds = new Rectangle(40, 40, 1280, 860);
            form.Show();
            Pump();

            HubHeader header = Descendants(form).OfType<HubHeader>().Single();
            Check(header.SearchButton.Name == "ShellSearch", "Search button name mismatch");
            Check(header.ThemeButton.Name == "ShellTheme", "Theme button name mismatch");
            Check(header.ThemeButton.Icon == HubIcon.Sun, "Dark theme should show Sun icon to switch to Light");

            header.ThemeButton.PerformClick();
            Pump();
            Check(header.ThemeButton.Icon == HubIcon.Moon, "Light theme should show Moon icon to switch to Dark");
            Check(new ShellSettingsStore(dataRoot).Load().Settings.Theme == HubTheme.Light, "ShellTheme did not persist Light");

            header.ThemeButton.PerformClick();
            Pump();
            Check(header.ThemeButton.Icon == HubIcon.Sun, "Second click did not switch back to Dark");

            // Open Settings -> Obecné -> verify SettingsRestoreTabs default is false, then enable it
            form.ShowSettingsSection(0);
            Pump();
            FluentToggle restoreToggle = Descendants(form).OfType<FluentToggle>().Single(t => t.Name == "SettingsRestoreTabs");
            Check(!restoreToggle.Checked, "RestoreTabs must default to false");
            restoreToggle.Checked = true;
            Pump();
            Capture(form, screenshots, "shell150-settings-general-dark.png");

            // Open two modules and close Shell
            form.OpenModule("Rozcestnik");
            form.OpenModule("Kalendar");
            Pump();
            form.Close();
            Pump(() => form.IsDisposed);

            ShellSettings saved = new ShellSettingsStore(dataRoot).Load().Settings;
            Check(saved.RestoreTabs, "RestoreTabs was not saved");
            Check(saved.LastTabs is ["Rozcestnik", "Kalendar"],
                "LastTabs did not record open modules in order: " + string.Join(",", saved.LastTabs ?? []));
        }

        // Session 2: verify tabs are restored on startup, then disable RestoreTabs
        {
            using var tasks = new TaskService();
            using var rozcestnik = new RozcestnikModule(pfFile);
            using var kalendar = new KalendarModule();
            using var host = new ModuleHost([rozcestnik, kalendar], new HubPaths(dataRoot), tasks);
            using var form = new MainForm(host, tasks, new ShellSettingsStore(dataRoot));
            form.Bounds = new Rectangle(40, 40, 1280, 860);
            form.Show();
            Pump(() => form.ActiveModuleId == "Kalendar");

            HubHeader header = Descendants(form).OfType<HubHeader>().Single();
            Check(header.TabOrder.SequenceEqual(["Rozcestnik", "Kalendar"]),
                "Restored tabs do not match saved order: " + string.Join(",", header.TabOrder));
            Check(form.ActiveModuleId == "Kalendar", "Last restored tab should be active");

            form.ShowSettingsSection(0);
            Pump();
            FluentToggle restoreToggle = Descendants(form).OfType<FluentToggle>().Single(t => t.Name == "SettingsRestoreTabs");
            Check(restoreToggle.Checked, "RestoreTabs toggle did not reflect persisted true state");
            restoreToggle.Checked = false;
            Pump();
            form.Close();
            Pump(() => form.IsDisposed);

            ShellSettings cleared = new ShellSettingsStore(dataRoot).Load().Settings;
            Check(!cleared.RestoreTabs && cleared.LastTabs is null,
                "Disabling RestoreTabs should clear LastTabs on save");
        }

        // Session 3: verify startup stays on Home when RestoreTabs is off
        {
            using var tasks = new TaskService();
            using var rozcestnik = new RozcestnikModule(pfFile);
            using var kalendar = new KalendarModule();
            using var host = new ModuleHost([rozcestnik, kalendar], new HubPaths(dataRoot), tasks);
            using var form = new MainForm(host, tasks, new ShellSettingsStore(dataRoot));
            form.Show();
            Pump();
            Check(form.ActiveModuleId is null, "Shell should open on Home when RestoreTabs is false");
            form.Close();
            Pump(() => form.IsDisposed);
        }
    }

    private static void ClickableInfoCenter(string? screenshots)
    {
        using var temp = new TempDir();
        string dataRoot = temp.Root;
        DateOnly today = DateOnly.FromDateTime(DateTime.Today);
        var calDoc = CalendarDocument.Create(
        [
            new CalendarNote(Guid.NewGuid(), 1, "Porada s týmem", today, today, RadimHub.Modules.Kalendar.Data.NoteKind.HomeOffice),
            new CalendarNote(Guid.NewGuid(), 2, "Odeslat podklady", today.AddDays(1), today.AddDays(1), RadimHub.Modules.Kalendar.Data.NoteKind.Jine)
        ], nextSequence: 3);
        var sources = new HomeSources(
            calendar: () => calDoc,
            backups: () => new BackupReading("v pořádku · vše aktuální", DateTimeOffset.Now.AddHours(-2)))
        { Synthetic = true };

        using var tasks = new TaskService();
        using var kalendar = new KalendarModule();
        using var memoir = new MemoirModule(null, (_, _) => false);
        using var host = new ModuleHost([kalendar, memoir], new HubPaths(dataRoot), tasks);
        string memoirDir = Path.Combine(dataRoot, "Modules", "Memoir");
        var adapters = new SettingsAdapters([], Synthetic: true) { DataRoot = dataRoot };
        using var form = new MainForm(host, tasks, new ShellSettingsStore(dataRoot), adapters,
            homeSources: sources, homeNotes: new HomeNotes(memoir, memoirDir));
        form.Bounds = new Rectangle(40, 40, 1280, 860);
        form.HomeAppearance = form.HomeAppearance with { InfoCenter = true };
        form.Show();

        HomeDashboard info = Descendants(form).OfType<HomeDashboard>().Single(d => d.Name == "InfoCenter");
        Pump(() => info.BackupsLink is { Visible: true } && info.AccessibleDescription!.Contains("Porada s týmem"));
        info.Refresh();
        Pump();

        Check(info.BackupsLink is { Name: "InfoBackups", Visible: true }, "InfoBackups button missing or hidden");
        Check(info.CalendarEntryBounds.Count >= 2, $"Expected >=2 clickable calendar entries, got {info.CalendarEntryBounds.Count}");

        // Click "Otevřít zálohy" -> opens Settings directly on Zálohování a údržba (section 4)
        info.BackupsLink!.PerformClick();
        Pump();
        Check(form.ActiveView == HubHeader.SettingsId, "InfoBackups did not open Settings");
        HubButton backupsNav = Descendants(form).OfType<HubButton>().Single(b => b.Name == "SettingsSection4");
        Check(backupsNav.Primary, "InfoBackups did not navigate directly to Zálohování a údržba (section 4)");

        // Return to Home and click directly on the first Calendar entry line
        form.ShowHome();
        Pump();
        info.Refresh();
        Pump();
        RectangleF entryRect = info.CalendarEntryBounds[0];
        float scale = info.DeviceDpi / 96f;
        int clickX = (int)Math.Round((entryRect.X + entryRect.Width * 0.5f) * scale);
        int clickY = (int)Math.Round((entryRect.Y + entryRect.Height * 0.5f) * scale);
        InvokeMouseClick(info, clickX, clickY);
        Pump();
        Check(form.ActiveModuleId == "Kalendar", "Clicking Calendar entry in InfoCenter did not open Calendar");

        form.Close();
        Pump(() => form.IsDisposed);
    }

    private static void HomeQuickNotes(string? screenshots)
    {
        using var temp = new TempDir();
        string dataRoot = temp.Root;
        string memoirDir = Path.Combine(dataRoot, "Modules", "Memoir");

        DateOnly today = DateOnly.FromDateTime(DateTime.Today);
        var calDoc = CalendarDocument.Create(
        [
            new CalendarNote(Guid.NewGuid(), 1, "Kontrola záloh a úkolů", today, today, RadimHub.Modules.Kalendar.Data.NoteKind.HomeOffice),
            new CalendarNote(Guid.NewGuid(), 2, "Plánování minihry Sudoku", today.AddDays(2), today.AddDays(2), RadimHub.Modules.Kalendar.Data.NoteKind.Jine)
        ], nextSequence: 3);
        var sources = new HomeSources(
            calendar: () => calDoc,
            backups: () => new BackupReading("v pořádku · vše aktuální", DateTimeOffset.Now.AddHours(-1)))
        { Synthetic = true };

        using var tasks = new TaskService();
        using var memoir = new MemoirModule(null, (_, _) => false);
        using var kalendar = new KalendarModule();
        using var scribe = new ScribeModule(new ScribeServices(Path.Combine(dataRoot, "Modules", "PdfConverter"), null));
        using var rozcestnik = new RozcestnikModule(Path.Combine(dataRoot, "Modules", "Rozcestnik", "rozcestnik.json"));
        using var host = new ModuleHost([scribe, rozcestnik, kalendar, memoir], new HubPaths(dataRoot), tasks);
        var adapters = new SettingsAdapters([], Synthetic: true) { DataRoot = dataRoot };
        using var form = new MainForm(host, tasks, new ShellSettingsStore(dataRoot), adapters,
            homeSources: sources, homeNotes: new HomeNotes(memoir, memoirDir));
        form.Bounds = new Rectangle(40, 40, 1280, 860);
        form.HomeAppearance = form.HomeAppearance with { InfoCenter = true, Notes = true };
        form.Show();
        Pump();

        MemoirHomeBoard board = Descendants(form).OfType<MemoirHomeBoard>().Single();
        FluentButton addText = Descendants(board).OfType<FluentButton>().Single(b => b.Name == "HomeNotesAddText");
        FluentButton addCheck = Descendants(board).OfType<FluentButton>().Single(b => b.Name == "HomeNotesAddChecklist");
        Check(addText.Visible && addText.Enabled, "HomeNotesAddText missing or disabled");
        Check(addCheck.Visible && addCheck.Enabled, "HomeNotesAddChecklist missing or disabled");

        // Create a quick text note on empty Memoir
        addText.PerformClick();
        Pump();
        Check(board.Blocks.Count == 1, $"Expected 1 pinned block after + Poznámka, got {board.Blocks.Count}");
        Check(board.Blocks[0].Note.Kind == RadimHub.Modules.Memoir.Data.NoteKind.Text && board.Blocks[0].Note.Pinned,
            "Quick text note was not created as pinned text");
        board.Blocks[0].Editor!.Text = "Rychlá poznámka z Domů";
        board.Blocks[0].Commit();

        // Create a quick checklist
        addCheck.PerformClick();
        Pump();
        Check(board.Blocks.Count == 2, $"Expected 2 pinned blocks after + Checklist, got {board.Blocks.Count}");
        Check(board.Blocks[1].Note.Kind == RadimHub.Modules.Memoir.Data.NoteKind.Checklist && board.Blocks[1].Note.Items is { Count: 1 },
            "Quick checklist was not created with initial item");

        // Capture full Home screenshots (Dark 1280x860, Light 1280x860, Dark 840x600)
        HomeDashboard info = Descendants(form).OfType<HomeDashboard>().Single(d => d.Name == "InfoCenter");
        Pump(() => info.BackupsLink is { Visible: true } && info.AccessibleDescription!.Contains("Kontrola záloh"));
        Capture(form, screenshots, "shell150-home-dark-1280.png");

        form.SetTheme(HubTheme.Light);
        Pump();
        Capture(form, screenshots, "shell150-home-light-1280.png");

        form.SetTheme(HubTheme.Dark);
        form.Size = new Size(840, 600);
        Pump();
        Capture(form, screenshots, "shell150-home-dark-840.png");

        // Open Memoir tab and verify the created notebook/page and both notes appear there
        form.OpenModule("Memoir");
        Pump();
        Check(memoir.Workspace?.CurrentNotebook?.Name == "Rychlé poznámky", "Memoir did not show created Rychlé poznámky notebook");
        Check(memoir.Workspace?.CurrentPage?.Notes.Count == 2, "Memoir page did not contain both quick notes");

        // Close Shell and verify memoir.json on disk is valid and persisted both pinned notes
        form.Close();
        Pump(() => form.IsDisposed);

        string memoirFile = Path.Combine(memoirDir, MemoirStore.FileName);
        Check(File.Exists(memoirFile), "memoir.json was not written after closing Shell");
        MemoirDocument persisted = MemoirDocument.FromJson(File.ReadAllBytes(memoirFile));
        Check(persisted.PinnedNotes().Count() == 2, "Persisted memoir.json does not contain 2 pinned notes");
    }

    private static void ScribeDescriptionsAndSettingsCompat()
    {
        using var temp = new TempDir();
        using var scribe = new ScribeModule(new ScribeServices(temp.Root, null));
        Check(scribe.Info.Description.Contains("zmenšení") && scribe.Info.Description.Contains("text"),
            "ScribeModule description was not refreshed: " + scribe.Info.Description);
        SystemComponent pdfComp = ChangelogCatalog.Components().Single(c => c.Name == "PdfProcessing");
        Check(pdfComp.Description.Contains("zmenšení") && pdfComp.Description.Contains("text"),
            "PdfProcessing component description was not refreshed: " + pdfComp.Description);

        // Verify default ShellSettings omits RestoreTabs and LastTabs (SchemaVersion stays 1)
        var store = new ShellSettingsStore(temp.Root);
        store.Load();
        Check(store.Save(new ShellSettings(), out string? err), "Default settings save failed: " + err);
        string raw = File.ReadAllText(Path.Combine(temp.Root, ShellSettingsStore.FileName));
        using var doc = JsonDocument.Parse(raw);
        Check(doc.RootElement.GetProperty("schemaVersion").GetInt32() == 1, "SchemaVersion must remain 1");
        Check(!doc.RootElement.TryGetProperty("restoreTabs", out _), "Default settings should omit restoreTabs");
        Check(!doc.RootElement.TryGetProperty("lastTabs", out _), "Default settings should omit lastTabs");
    }

    private static void InvokeMouseClick(Control control, int x, int y)
    {
        var method = typeof(Control).GetMethod("OnMouseClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        method.Invoke(control, [new MouseEventArgs(MouseButtons.Left, 1, x, y, 0)]);
    }

    private static void Capture(Form form, string? folder, string fileName)
    {
        if (string.IsNullOrWhiteSpace(folder)) return;
        Directory.CreateDirectory(folder);
        form.Refresh();
        Pump();
        using var bmp = new Bitmap(Math.Max(1, form.Width), Math.Max(1, form.Height), PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            nint hdc = g.GetHdc();
            try { PrintWindow(form.Handle, hdc, 2); }
            finally { g.ReleaseHdc(hdc); }
        }
        bmp.Save(Path.Combine(folder, fileName), ImageFormat.Png);
    }

    private static void Pump(Func<bool>? until = null, int timeoutMs = 4000)
    {
        var sw = Stopwatch.StartNew();
        do
        {
            Application.DoEvents();
            if (until is null || until()) return;
            Thread.Sleep(15);
        } while (sw.ElapsedMilliseconds < timeoutMs);
    }

    private static IEnumerable<Control> Descendants(Control root)
    {
        foreach (Control child in root.Controls)
        {
            yield return child;
            foreach (Control grand in Descendants(child)) yield return grand;
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private sealed class TempDir : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "RadimHub-shell150-" + Guid.NewGuid().ToString("N"));
        public TempDir() => Directory.CreateDirectory(Root);
        public void Dispose()
        {
            try { if (Directory.Exists(Root)) Directory.Delete(Root, recursive: true); } catch { }
        }
    }
}
