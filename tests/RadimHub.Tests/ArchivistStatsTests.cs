using System.Diagnostics;
using System.Globalization;
using System.Text;
using RadimHub.Archivist;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Modules.Archivist.UI;

/// <summary>AR-05C: statistics page, 1:1 gallery drill-downs, unsaved draft protection, themes/layout and 3k/10k performance.</summary>
internal static partial class ArchivistTests
{
    private static void ClickStat(Control root, string name)
    {
        var control = All(root).FirstOrDefault(c => c.Name == name && c.Visible)
            ?? throw new InvalidOperationException($"Stat control '{name}' not found or not visible.");
        typeof(Control).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(control, [EventArgs.Empty]);
        Application.DoEvents();
    }

    private static void StatsNavigationAndDrillDowns()
    {
        using var env = new Env();
        using var session = new Session(env, size: new(1280, 860));
        var view = session.View;

        // 1. Empty catalog
        var asked = Answers(session, On<NameDialog>(d => { Find<TextBox>(d, "ArchivistNameBox").Text = "Prázdný"; Press(d, "ArchivistNameOk"); }));
        session.Await(view.CreateNew()); asked();
        Find<ModuleNavigationItem>(view, "ArchivistNavStats").PerformClick();
        Pump(() => view.Shown == ArchivistWorkspace.Place.Stats);
        Check(view.StatsPage.Visible && view.StatsPage.CurrentStats?.TotalRecords == 0, "empty stats page visible");

        // 2. Populated synthetic catalog
        string richFile = Path.Combine(env.Root, "rich-stats.json");
        File.WriteAllText(richFile, """
        {
          "version": "1.7.0",
          "postcards": [
            { "id": "P000001", "documentType": "postcard", "title": "Kostel", "city": "Brno", "germanName": "Brünn", "country": "Česko", "year": "1912", "category": "pre1945", "isPosted": true, "sentDate": "1913-05-01", "tags": ["Kostel", "Náměstí"], "location": { "latitude": 49.19, "longitude": 16.61, "label": "Zelný trh" } },
            { "id": "P000002", "documentType": "postcard", "title": "Hrad", "city": "Brno", "germanName": "Brünn", "country": "Česko", "year": "1930", "category": "pre1945", "isPosted": false, "tags": ["Kostel", "Náměstí", "Hrad"] },
            { "id": "P000003", "documentType": "photograph", "title": "Nádraží", "city": "Praha", "country": "Česko", "year": "1955", "category": "communist", "isPosted": true, "sentDate": "1956", "tags": ["Nádraží"], "wishlist": true, "location": { "label": "Hlavní nádraží" } },
            { "id": "P000004", "documentType": "letter", "title": "Dopis", "country": "Rakousko", "year": "cca 1920", "category": "", "tags": [] },
            { "id": "P000005", "documentType": "invoice", "title": "Faktura", "city": "Olomouc", "country": "", "year": "1912", "category": "other", "tags": ["Kostel", "Faktura"], "location": { "latitude": 49.59, "longitude": 17.25 } }
          ],
          "tagStyles": {
            "Kostel": { "color": "#336699", "icon": "⛪" },
            "Nepoužitý": { "color": "#aa0000", "icon": "★" }
          }
        }
        """, Encoding.UTF8);

        session.Import(richFile, "StatistikyTest");
        Find<ModuleNavigationItem>(view, "ArchivistNavStats").PerformClick();
        Pump(() => view.Shown == ArchivistWorkspace.Place.Stats && view.StatsPage.CurrentStats?.TotalRecords == 5);
        var stats = view.StatsPage.CurrentStats!;

        void VerifyDrill(string controlName, int expectedCount, string expectedChipFragment)
        {
            if (view.Shown != ArchivistWorkspace.Place.Stats)
            {
                Find<ModuleNavigationItem>(view, "ArchivistNavStats").PerformClick();
                Pump(() => view.Shown == ArchivistWorkspace.Place.Stats);
            }
            ClickStat(view.StatsPage, controlName);
            Pump(() => view.Shown == ArchivistWorkspace.Place.Catalog && !view.Searching);
            Check(view.Selection.Results.Count == expectedCount, $"{controlName}: expected {expectedCount} gallery results, got {view.Selection.Results.Count}");
            var chips = Find<ChipBar>(view, "ArchivistChips");
            Check(chips.Visible, $"{controlName}: active filter chips must be visible");
            string chipText = string.Join(" | ", chips.Texts);
            Check(chipText.Contains(expectedChipFragment, StringComparison.OrdinalIgnoreCase), $"{controlName}: expected chip containing '{expectedChipFragment}', got '{chipText}'");

            // Standard removal of filter restores all 5 records
            Press(chips, "ArchivistResetFilters");
            Pump(() => !view.Searching && view.Selection.Results.Count == 5);
            Check(!chips.Visible, $"{controlName}: chips hidden after reset");
        }

        // KPI & Quality & Geography drill-downs
        VerifyDrill("StatKpi_Wishlist", stats.WishlistCount, "wishlist");
        VerifyDrill("StatKpi_Incomplete", stats.IncompleteCount, "města nebo země");
        VerifyDrill("StatRow_WithGps", stats.WithGps, "S polohou GPS");
        VerifyDrill("StatRow_WithoutGps", stats.WithoutGps, "Bez polohy GPS");
        VerifyDrill("StatRow_WithGermanName", stats.WithGermanName, "S německým názvem");
        VerifyDrill("StatRow_WithoutGermanName", stats.WithoutGermanName, "Bez německého názvu");
        VerifyDrill("StatRow_WithoutTags", stats.WithoutTags, "Bez štítků");
        VerifyDrill("StatRow_WithoutCity", stats.WithoutCity, "Bez města");
        VerifyDrill("StatRow_WithoutLocationLabel", stats.WithoutLocationLabel, "Bez popisu místa");
        VerifyDrill("StatRow_WithoutCategory", stats.WithoutCategory, "Období: Neuvedeno");
        VerifyDrill("StatRow_City_brno", 2, "Město: Brno");
        VerifyDrill("StatRow_SingleCity", stats.SingleRecordCitiesCount, "Města s 1 záznamem");

        // History tabs: Období -> Type & Category
        Find<ModuleNavigationItem>(view, "ArchivistNavStats").PerformClick();
        Pump(() => view.Shown == ArchivistWorkspace.Place.Stats);
        VerifyDrill("StatRow_Category_pre1945", 2, "Období: Do roku 1945");
        VerifyDrill("StatRow_Type_postcard", 2, "Typ: Pohlednice");

        // History tabs: Roky -> Period & Year
        Find<ModuleNavigationItem>(view, "ArchivistNavStats").PerformClick();
        Pump(() => view.Shown == ArchivistWorkspace.Place.Stats);
        Press(view.StatsPage, "ArchivistStatsHistoryRoky");
        VerifyDrill("StatRow_Period_Before1918", stats.PeriodBefore1918, "před 1918");

        Find<ModuleNavigationItem>(view, "ArchivistNavStats").PerformClick();
        Pump(() => view.Shown == ArchivistWorkspace.Place.Stats);
        Press(view.StatsPage, "ArchivistStatsHistoryRoky");
        VerifyDrill("StatRow_Year_1912", 2, "Rok: 1912");

        // History tabs: Pošta
        Find<ModuleNavigationItem>(view, "ArchivistNavStats").PerformClick();
        Pump(() => view.Shown == ArchivistWorkspace.Place.Stats);
        Press(view.StatsPage, "ArchivistStatsHistoryPosta");
        Check(All(view.StatsPage).Any(c => c.Name == "StatRow_SentYear_1913" && c.Visible), "sent year 1913 visible");

        // Tags tabs: Analytika -> Top tag & Pair & Lonely tag
        VerifyDrill("StatRow_Tag_kostel", 3, "Štítek: Kostel");
        VerifyDrill("StatRow_TagPair_kostel_náměstí", 2, "Kostel");
        VerifyDrill("StatRow_LonelyTag_hrad", 1, "Štítek: Hrad");

        // Tags tabs: Knihovna definic
        Find<ModuleNavigationItem>(view, "ArchivistNavStats").PerformClick();
        Pump(() => view.Shown == ArchivistWorkspace.Place.Stats);
        Press(view.StatsPage, "ArchivistStatsTagsKnihovna");
        Check(All(view.StatsPage).OfType<Label>().Any(l => l.Text.Contains("Nepoužitý", StringComparison.Ordinal)), "unused tag definition shown");

        // Live update after adding a new record
        view.Navigate(ArchivistWorkspace.Place.Catalog);
        session.Await(view.StartNew());
        Find<TextBox>(view.Editor, "ArchivistEdit.title").Text = "Nový";
        Find<TextBox>(view.Editor, "ArchivistEdit.city").Text = "Plzeň";
        Find<TextBox>(view.Editor, "ArchivistEdit.country").Text = "Česko";
        session.Await(view.SaveDraft());
        Find<ModuleNavigationItem>(view, "ArchivistNavStats").PerformClick();
        Pump(() => view.Shown == ArchivistWorkspace.Place.Stats);
        Check(view.StatsPage.CurrentStats!.TotalRecords == 6 && view.StatsPage.CurrentStats.TotalCities == 4, "stats updated after add");

        // Switching back to empty catalog resets stats
        session.Await(view.Open("Prázdný"));
        Find<ModuleNavigationItem>(view, "ArchivistNavStats").PerformClick();
        Pump(() => view.Shown == ArchivistWorkspace.Place.Stats);
        Check(view.StatsPage.CurrentStats!.TotalRecords == 0, "stats updated after switching catalog");
    }

    private static void StatsUnsavedDraftProtection()
    {
        using var env = new Env();
        using var session = new Session(env, size: new(1280, 860));
        session.Import(env.Copy("typical.json"), "DraftGuard");
        var view = session.View;

        // Start editing and make draft dirty
        view.Pick("P000001");
        view.StartEdit();
        Find<TextBox>(view.Editor, "ArchivistEdit.title").Text = "Neuložená změna";
        Application.DoEvents();
        Check(view.Editing && view.Editor.IsDirty, "draft is dirty");

        // 1. Attempt to navigate to Stats -> Cancel keeps draft & stays on Catalog
        var asked = Answers(session, On<UnsavedDialog>(d => Press(d, "ArchivistUnsavedStay")));
        var t1 = view.NavigateGuarded(ArchivistWorkspace.Place.Stats);
        session.Await(t1);
        asked();
        Check(!t1.Result && view.Shown == ArchivistWorkspace.Place.Catalog && view.Editing && view.Editor.IsDirty, "cancel keeps draft on nav to stats");

        // 2. Attempt drill-down while dirty -> Cancel keeps draft
        asked = Answers(session, On<UnsavedDialog>(d => Press(d, "ArchivistUnsavedStay")));
        var t2 = view.DrillDownFromStats(q => q with { Wanted = true });
        session.Await(t2);
        asked();
        Check(!t2.Result && view.Editing && view.Editor.IsDirty, "cancel keeps draft on drill-down");

        // 3. Discard draft -> proceeds cleanly to Stats
        asked = Answers(session, On<UnsavedDialog>(d => Press(d, "ArchivistUnsavedDiscard")));
        var t3 = view.NavigateGuarded(ArchivistWorkspace.Place.Stats);
        session.Await(t3);
        asked();
        Check(t3.Result && !view.Editing && view.Shown == ArchivistWorkspace.Place.Stats, "discard allows navigation to stats");
    }

    private static void StatsLayoutAndScreenshots()
    {
        using var env = new Env();
        using var session = new Session(env, size: new(1280, 860));
        session.Import(env.Copy("typical.json"), "VzhledStatistik");
        var view = session.View;
        Find<ModuleNavigationItem>(view, "ArchivistNavStats").PerformClick();
        Pump(() => view.Shown == ArchivistWorkspace.Place.Stats);

        foreach (Size size in (Size[])[new(1280, 860), new(840, 600)])
        {
            foreach (HubTheme theme in (HubTheme[])[HubTheme.Dark, HubTheme.Light])
            {
                session.Shell.SetTheme(theme);
                session.Shell.Size = size;
                Application.DoEvents();

                Check(view.StatsPage.Visible && view.StatsPage.ClientSize.Width > 200 && view.StatsPage.ClientSize.Height > 200, $"stats visible at {size} {theme}");
                Check(!view.StatsPage.HorizontalScroll.Visible && (GetWindowLong(view.StatsPage.Handle, -16) & 0x00100000) == 0, $"a horizontal scroll bar of a page that fits at {size} {theme}"); // AR-08D
                foreach (Control c in All(view.StatsPage))
                {
                    if (!c.Visible) continue;
                    Check(c.Width > 0 && c.Height > 0 && c.Left >= 0 && c.Top >= 0, $"invalid control bounds {c.Name} {c.Bounds} at {size} {theme}");
                }

                if (_screenshots != null)
                {
                    string suffix = $"{size.Width}x{size.Height}-{theme.ToString().ToLowerInvariant()}";
                    view.StatsPage.ActiveHistoryTab = StatsView.HistoryTab.Periods;
                    view.StatsPage.ActiveTagsTab = StatsView.TagsTab.Analytics;
                    Application.DoEvents();
                    Capture(session.Shell, $"ar05c-stats-{suffix}");

                    if (size.Width == 1280)
                    {
                        view.StatsPage.ActiveHistoryTab = StatsView.HistoryTab.Years;
                        view.StatsPage.ActiveTagsTab = StatsView.TagsTab.Library;
                        Application.DoEvents();
                        Capture(session.Shell, $"ar05c-stats-years-lib-{theme.ToString().ToLowerInvariant()}");
                    }
                }
            }
        }
    }

    private static void StatsPerformance3kAnd10k()
    {
        foreach (int count in (int[])[3000, 10000])
        {
            using var env = new Env();
            string file = Path.Combine(env.Root, $"synth-{count}.json");
            WriteSyntheticCatalog(file, count);

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            long memBefore = GC.GetTotalMemory(true);

            using var session = new Session(env, size: new(1280, 860));
            session.Import(file, $"Perf{count}");
            var view = session.View;

            // 1. First open of Statistics
            var swOpen = Stopwatch.StartNew();
            Find<ModuleNavigationItem>(view, "ArchivistNavStats").PerformClick();
            Pump(() => view.Shown == ArchivistWorkspace.Place.Stats && view.StatsPage.CurrentStats?.TotalRecords == count);
            swOpen.Stop();

            // 2. Drill-down click to Gallery
            var swDrill = Stopwatch.StartNew();
            ClickStat(view.StatsPage, "StatRow_WithGps");
            Pump(() => view.Shown == ArchivistWorkspace.Place.Catalog && !view.Searching);
            swDrill.Stop();
            Check(view.Selection.Results.Count == view.StatsPage.CurrentStats!.WithGps, $"perf {count}: 1:1 GPS drill-down mismatch");

            // 3. Refresh after editing one record
            view.StartEdit();
            Find<TextBox>(view.Editor, "ArchivistEdit.title").Text = "Upraveno " + count;
            session.Await(view.SaveDraft());
            var swRefresh = Stopwatch.StartNew();
            Find<ModuleNavigationItem>(view, "ArchivistNavStats").PerformClick();
            Pump(() => view.Shown == ArchivistWorkspace.Place.Stats && view.StatsPage.CurrentStats?.TotalRecords == count);
            swRefresh.Stop();

            long memAfter = GC.GetTotalMemory(false);
            long wsMb = Process.GetCurrentProcess().WorkingSet64 / (1024 * 1024);
            long deltaMb = Math.Max(0, (memAfter - memBefore) / (1024 * 1024));

            Console.WriteLine($"  PERF AR-05C ({count:N0} records): firstOpen={swOpen.ElapsedMilliseconds}ms, refresh={swRefresh.ElapsedMilliseconds}ms, drillDown={swDrill.ElapsedMilliseconds}ms, managedDelta~{deltaMb}MB, workingSet={wsMb}MB");
            Check(swOpen.ElapsedMilliseconds < 2500, $"first open too slow for {count}: {swOpen.ElapsedMilliseconds}ms");
            Check(swRefresh.ElapsedMilliseconds < 2500, $"refresh too slow for {count}: {swRefresh.ElapsedMilliseconds}ms");
            Check(swDrill.ElapsedMilliseconds < 2500, $"drill-down too slow for {count}: {swDrill.ElapsedMilliseconds}ms");
        }

        // High-tag stress scenario (RV-01): 500 records with 100 tags each (exercises Strategy B bitset branch-and-bound in UI)
        {
            using var env = new Env();
            string file = Path.Combine(env.Root, "synth-tagstress.json");
            WriteHighTagStressCatalog(file, 500, 100);

            using var session = new Session(env, size: new(1280, 860));
            session.Import(file, "PerfTagStress");
            var view = session.View;

            var swOpen = Stopwatch.StartNew();
            Find<ModuleNavigationItem>(view, "ArchivistNavStats").PerformClick();
            Pump(() => view.Shown == ArchivistWorkspace.Place.Stats && view.StatsPage.CurrentStats?.TotalRecords == 500);
            swOpen.Stop();

            var stats = view.StatsPage.CurrentStats!;
            Check(!stats.TagPairsUnavailable && stats.TopTagPairs.Count == 5, "tag stress produced exact TOP 5");
            var top = stats.TopTagPairs[0];

            var swDrill = Stopwatch.StartNew();
            ClickStat(view.StatsPage, $"StatRow_TagPair_{top.FirstKey}_{top.SecondKey}");
            Pump(() => view.Shown == ArchivistWorkspace.Place.Catalog && !view.Searching);
            swDrill.Stop();
            Check(view.Selection.Results.Count == top.Count, $"tag stress 1:1 pair drill-down mismatch: expected {top.Count}, got {view.Selection.Results.Count}");

            Console.WriteLine($"  PERF AR-05C (500 records x 100 tags): firstOpen={swOpen.ElapsedMilliseconds}ms, pairDrillDown={swDrill.ElapsedMilliseconds}ms, topPair={top.FirstLabel}+{top.SecondLabel} ({top.Count})");
            Check(swOpen.ElapsedMilliseconds < 2500, $"tag stress first open too slow: {swOpen.ElapsedMilliseconds}ms");
        }
    }

    private static void WriteHighTagStressCatalog(string path, int records, int tagsPerRecord)
    {
        using var sw = new StreamWriter(path, false, new UTF8Encoding(false));
        sw.Write("{\"version\":\"1.7.0\",\"postcards\":[");
        for (int i = 0; i < records; i++)
        {
            if (i > 0) sw.Write(',');
            sw.Write($"{{\"id\":\"T{i + 1:D5}\",\"documentType\":\"postcard\",\"title\":\"Stres {i + 1}\",\"city\":\"Brno\",\"country\":\"Česko\",\"year\":\"1920\",\"tags\":[");
            for (int t = 0; t < tagsPerRecord - 2; t++)
            {
                if (t > 0) sw.Write(',');
                // Mix of frequent tags and record-varying tags
                int tagId = (t < 70) ? t : (t + (i % 40));
                sw.Write($"\"Tag{tagId:D3}\"");
            }
            // Two late tags beyond index 64 present on all records
            sw.Write(",\"ZaverA\",\"ZaverB\"]}");
        }
        sw.Write("]}");
    }

    private static void WriteSyntheticCatalog(string path, int count)
    {
        string[] cities = ["Brno", "Praha", "Olomouc", "Plzeň", "Ostrava", "Liberec", "Hradec Králové", "České Budějovice", "Znojmo", "Mikulov", ""];
        string[] countries = ["Česko", "Rakousko", "Německo", "Slovensko", ""];
        string[] types = ["postcard", "photograph", "correspondenceCard", "letter", "invoice"];
        string[] cats = ["pre1945", "communist", "post1989", "other", ""];
        string[] tagPool = ["Kostel", "Náměstí", "Hrad", "Nádraží", "Most", "Radnice", "Zámek", "Škola", "Divadlo", "Park", "Ulice", "Řeka"];

        using var sw = new StreamWriter(path, false, new UTF8Encoding(false));
        sw.Write("{\"version\":\"1.7.0\",\"postcards\":[");
        for (int i = 0; i < count; i++)
        {
            if (i > 0) sw.Write(',');
            string city = i % 97 == 0 ? $"Obec{i}" : cities[i % cities.Length];
            string country = countries[i % countries.Length];
            string type = types[i % types.Length];
            string cat = cats[i % cats.Length];
            string year = i % 7 == 0 ? "" : (1895 + (i % 105)).ToString(CultureInfo.InvariantCulture);
            string de = i % 3 == 0 ? "Deutsch" + (i % 10) : "";
            string posted = i % 3 == 0 ? "true" : i % 3 == 1 ? "false" : "null";
            string sent = i % 3 == 0 && year.Length == 4 ? $"\"{year}-06-15\"" : "null";
            string wish = i % 15 == 0 ? "true" : "false";
            string t1 = tagPool[i % tagPool.Length];
            string t2 = tagPool[(i * 3 + 1) % tagPool.Length];
            string tagsJson = i % 8 == 0 ? "[]" : i % 4 == 0 ? $"[\"{t1}\"]" : $"[\"{t1}\",\"{t2}\"]";
            string locJson = i % 2 == 0
                ? $"{{\"latitude\":49.{(i % 90):D2},\"longitude\":16.{(i % 90):D2},\"label\":\"Lokalita {i % 40}\"}}"
                : i % 5 == 0 ? "{\"label\":\"Bez GPS\"}" : "null";

            sw.Write($"{{\"id\":\"P{i + 1:D6}\",\"documentType\":\"{type}\",\"title\":\"Pohled {i + 1}\",\"city\":\"{city}\",\"germanName\":\"{de}\",\"country\":\"{country}\",\"year\":\"{year}\",\"category\":\"{cat}\",\"isPosted\":{posted},\"sentDate\":{sent},\"wishlist\":{wish},\"tags\":{tagsJson},\"location\":{locJson}}}");
        }
        sw.Write("],\"tagStyles\":{\"Kostel\":{\"color\":\"#336699\",\"icon\":\"⛪\"},\"Nepoužitý\":{\"color\":\"#993333\",\"icon\":\"★\"}}}");
    }
}
