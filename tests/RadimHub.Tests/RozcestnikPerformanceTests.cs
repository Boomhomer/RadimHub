using System.Diagnostics;
using System.Reflection;
using Rozcestnik;

/// <summary>
/// Měření vykreslování Rozcestníku s velkým počtem smyšlených položek.
/// Spouští se samostatně: --rozcestnik-perf. Vyžaduje interaktivní relaci Windows.
/// </summary>
internal static class RozcestnikPerformanceTests
{
    public static void Register(Action<string, Action> run)
    {
        Application.EnableVisualStyles();
        foreach (string view in new[] { "condensed", "list", "tiles" })
        foreach (int count in new[] { 85, 300 })
            run($"Perf: Rozcestník {view} with {count} items", () => Measure(count, view));
    }

    /// <summary>
    /// Snímky jednotlivých karet ve všech pohledech, motivech a stavech pro porovnání vzhledu
    /// před změnou a po ní (--rozcestnik-cards &lt;složka&gt;). Schránka se po testu obnoví.
    /// </summary>
    public static void CaptureCards(string directory)
    {
        Directory.CreateDirectory(directory);
        string root = Path.Combine(Path.GetTempPath(), "Rozcestnik-cards-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        IDataObject? clipboard = null;
        try { clipboard = Clipboard.GetDataObject(); } catch (System.Runtime.InteropServices.ExternalException) { }
        try
        {
            var store = new LinkStore(Path.Combine(root, "links.json"));
            StoreLoadResult result = store.LoadOrCreate();
            AppData data = result.Data!;
            data.Groups = [LinkGroup.Create("Práce", GroupIconType.Work, "a"), LinkGroup.Create("Osobní projekty a archiv", GroupIconType.Personal, "b")];
            data.Links = [
                LinkItem.Create("Projektová složka", Path.Combine(root, "slozka"), "a", ItemIconType.Folder, "blue"),
                LinkItem.Create("Velmi dlouhý název smyšlené položky, který se do karty nevejde celý", @"C:\Smyšlená\cesta\k\souboru\se\spoustou\podsložek\dokument.txt", "b", ItemIconType.File, "orange"),
                LinkItem.Create("Krátký", "https://example.invalid/a", "a", ItemIconType.File, "green")];
            data.Links.ForEach(item => item.Favorite = true);
            data.Normalize();
            if (!store.TrySave(data, out _)) throw new InvalidOperationException("Seed save failed");
            var provider = new FolderMetadataProvider((_, _) => new FolderMetadata(3, 5, 123456, true, false), TimeProvider.System, _ => false);
            using var window = new Form { ClientSize = new Size(1220, 780), ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(40, 40) };
            var form = new Form1(store, result, provider, systemIntegration: false) { Dock = DockStyle.Fill };
            window.Controls.Add(form);
            window.Show();
            Application.DoEvents();
            MethodInfo apply = typeof(Form1).GetMethod("ApplyItemCardState", BindingFlags.Instance | BindingFlags.NonPublic)!;
            MethodInfo update = typeof(Form1).GetMethod("UpdateItemCardStates", BindingFlags.Instance | BindingFlags.NonPublic)!;
            MethodInfo copy = typeof(Form1).GetMethod("CopyItemPath", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var hovered = Field<HashSet<string>>(form, "_hoveredItemIds");
            foreach (var theme in new[] { RadimHub.Contracts.HubTheme.Dark, RadimHub.Contracts.HubTheme.Light })
            foreach (string view in new[] { "_gridViewButton", "_listViewButton", "_condensedViewButton" })
            {
                form.ApplyTheme(theme);
                Field<Button>(form, view).PerformClick();
                DrainRender(form);
                var watch = Stopwatch.StartNew();
                while (watch.Elapsed < TimeSpan.FromSeconds(2)) { Application.DoEvents(); Thread.Sleep(5); }
                var cards = Field<System.Collections.IList>(form, "_displayedItemControls").Cast<Control>().ToArray();
                var items = Field<System.Collections.IList>(form, "_displayedItems").Cast<LinkItem>().ToArray();
                string prefix = $"{view.Trim('_').Replace("ViewButton", "")}-{theme.ToString().ToLowerInvariant()}";
                void Save(string state)
                {
                    for (int i = 0; i < cards.Length; i++)
                    {
                        Control card = cards[i];
                        card.Refresh();
                        using var bitmap = new Bitmap(card.Width, card.Height);
                        card.DrawToBitmap(bitmap, new Rectangle(Point.Empty, card.Size));
                        bitmap.Save(Path.Combine(directory, $"{prefix}-{i}-{state}.png"), System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
                Save("normal");
                for (int i = 0; i < cards.Length; i++)
                {
                    hovered.Add(items[i].Id);
                    apply.Invoke(form, [cards[i], items[i], true]);
                }
                Save("hover");
                for (int i = 0; i < cards.Length; i++)
                {
                    hovered.Remove(items[i].Id);
                    apply.Invoke(form, [cards[i], items[i], false]);
                }
                typeof(Form1).GetField("_isKeyboardSelectionVisible", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(form, true);
                typeof(Form1).GetField("_selectedItemIndex", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(form, 1);
                update.Invoke(form, null);
                Save("selected");
                typeof(Form1).GetField("_isKeyboardSelectionVisible", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(form, false);
                update.Invoke(form, null);
                foreach (Control card in cards) HoverCopyButton(card, true);
                Save("buttonhover");
                foreach (Control card in cards) HoverCopyButton(card, false);
                foreach (LinkItem item in items) copy.Invoke(form, [item]);
                Save("copied");
                watch.Restart();
                while (watch.Elapsed < TimeSpan.FromSeconds(1.6)) { Application.DoEvents(); Thread.Sleep(5); }
            }
            window.Close();
            provider.Dispose();
        }
        finally
        {
            try { if (clipboard is not null) Clipboard.SetDataObject(clipboard, true); else Clipboard.Clear(); }
            catch (System.Runtime.InteropServices.ExternalException) { }
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>Najetí na tlačítko Kopírovat: u starých karet podřízené tlačítko, u nových oblast karty.</summary>
    private static void HoverCopyButton(Control card, bool hover)
    {
        Control? button = Descendants(card).FirstOrDefault(c => c.Name == "CopyLinkButton");
        if (button is not null)
        {
            typeof(Control).GetMethod(hover ? "OnMouseEnter" : "OnMouseLeave", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(button, [EventArgs.Empty]);
            return;
        }
        MethodInfo? hot = card.GetType().GetMethod("HoverPartForTest", BindingFlags.Instance | BindingFlags.NonPublic);
        hot?.Invoke(card, [hover ? "copy" : null]);
    }

    private static T Field<T>(object target, string name) =>
        (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(target)!;

    private static IEnumerable<Control> Descendants(Control root) =>
        root.Controls.Cast<Control>().SelectMany(child => new[] { child }.Concat(Descendants(child)));

    private static double Time(Action action)
    {
        var watch = Stopwatch.StartNew();
        action();
        return watch.Elapsed.TotalMilliseconds;
    }

    /// <summary>Čeká, až se dokončí dávkové vykreslování, a vrací nejdelší jednotlivé zablokování UI.</summary>
    private static (double Total, double LongestBlock) DrainRender(Form1 form)
    {
        var timer = Field<System.Windows.Forms.Timer>(form, "_itemRenderTimer");
        var watch = Stopwatch.StartNew();
        double longest = 0;
        while (timer.Enabled)
        {
            if (watch.Elapsed > TimeSpan.FromSeconds(60)) throw new TimeoutException("Rendering did not finish");
            var step = Stopwatch.StartNew();
            Application.DoEvents();
            longest = Math.Max(longest, step.Elapsed.TotalMilliseconds);
            Thread.Sleep(1);
        }
        Application.DoEvents();
        return (watch.Elapsed.TotalMilliseconds, longest);
    }

    private static void Measure(int count, string view)
    {
        string directory = Path.Combine(Path.GetTempPath(), "Rozcestnik-perf-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var store = new LinkStore(Path.Combine(directory, "links.json"));
            StoreLoadResult result = store.LoadOrCreate();
            AppData data = result.Data!;
            data.Groups = [LinkGroup.Create("Práce", GroupIconType.Work, "a"), LinkGroup.Create("Osobní", GroupIconType.Personal, "b")];
            string[] colors = ["blue", "green", "orange", "purple", "red"];
            data.Links = Enumerable.Range(0, count).Select(index => LinkItem.Create(
                $"Smyšlená položka {index:000}",
                index % 5 != 0 ? Path.Combine(directory, "slozka-" + index) : $"https://example.invalid/odkaz/{index}",
                index % 2 == 0 ? "a" : "b",
                index % 5 != 0 ? ItemIconType.Folder : ItemIconType.File,
                colors[index % colors.Length])).ToList();
            ItemViewMode mode = view switch { "condensed" => ItemViewMode.Condensed, "list" => ItemViewMode.List, _ => ItemViewMode.Tiles };
            foreach (string id in new[] { LinkGroups.AllId, "a", "b" }) data.Settings.GetGroupView(id).ViewMode = mode;
            data.Links.ForEach(item => item.Favorite = true);
            data.Normalize();
            if (!store.TrySave(data, out _)) throw new InvalidOperationException("Seed save failed");

            var provider = new FolderMetadataProvider((_, _) => new FolderMetadata(3, 5, 123, true, false), TimeProvider.System, _ => false);
            using var window = new Form { ClientSize = new Size(1220, 780), ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(40, 40) };
            Form1? form = null;
            double open = Time(() =>
            {
                form = new Form1(store, result, provider, systemIntegration: false) { Dock = DockStyle.Fill };
                window.Controls.Add(form);
                window.Show();
                Application.DoEvents();
            });
            // Jednotlivé dávky ručně: délka dávky podle počtu už vykreslených karet.
            var renderTimer = Field<System.Windows.Forms.Timer>(form!, "_itemRenderTimer");
            MethodInfo next = typeof(Form1).GetMethod("RenderNextItems", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var batches = new List<(int Before, double Ms)>();
            var fillWatch = Stopwatch.StartNew();
            while (renderTimer.Enabled)
            {
                renderTimer.Stop();
                int before = Field<System.Collections.IList>(form!, "_displayedItemControls").Count;
                batches.Add((before, Time(() => next.Invoke(form, null))));
            }
            double fill = fillWatch.Elapsed.TotalMilliseconds, fillBlock = batches.Count == 0 ? 0 : batches.Max(b => b.Ms);
            if (batches.Count > 0)
                Console.WriteLine("  batches (rendered before -> ms): " + string.Join(", ",
                    new[] { 0, batches.Count / 4, batches.Count / 2, 3 * batches.Count / 4, batches.Count - 1 }.Distinct()
                        .Select(i => $"{batches[i].Before}->{batches[i].Ms:0}")));
            MethodInfo create = typeof(Form1).GetMethod("CreateItemCard", BindingFlags.Instance | BindingFlags.NonPublic)!;
            ItemCardLayout layout = mode switch { ItemViewMode.Condensed => ItemCardLayout.Condensed, ItemViewMode.List => ItemCardLayout.List, _ => ItemCardLayout.Tile };
            LinkItem sample = data.Links[1];
            Console.WriteLine($"  [{view}]");
            var loose = new List<Control>();
            double createTiles = Time(() => { for (int i = 0; i < 50; i++) loose.Add((Control)create.Invoke(form, [sample, 300, layout])!); });
            var host = new FlowLayoutPanel { Size = new Size(1000, 600), AutoScroll = true };
            window.Controls.Add(host); host.SendToBack();
            double addTiles = Time(() => { host.SuspendLayout(); host.Controls.AddRange(loose.ToArray()); host.ResumeLayout(true); host.CreateControl(); foreach (Control c in loose) c.CreateControl(); });
            double hideTiles = Time(() => { host.SuspendLayout(); foreach (Control c in loose) c.Visible = false; host.ResumeLayout(true); });
            double showTiles = Time(() => { host.SuspendLayout(); foreach (Control c in loose) c.Visible = true; host.ResumeLayout(true); });
            double disposeTiles = Time(() => { host.SuspendLayout(); for (int i = loose.Count - 1; i >= 0; i--) loose[i].Dispose(); host.ResumeLayout(true); });
            window.Controls.Remove(host); host.Dispose();
            Console.WriteLine($"  50 cards: create {createTiles:0} ms, add+handles {addTiles:0} ms, hide {hideTiles:0} ms, show {showTiles:0} ms, dispose {disposeTiles:0} ms");
            var tiles = Field<FlowLayoutPanel>(form!, "_tilesPanel");
            int cards = tiles.Controls.Count;
            int controls = Descendants(tiles).Count();
            double paint = Time(() => tiles.Refresh());
            double scroll = Time(() =>
            {
                tiles.AutoScrollPosition = new Point(0, tiles.DisplayRectangle.Height / 2);
                tiles.Refresh();
            });
            tiles.AutoScrollPosition = Point.Empty;

            var search = Field<TextBox>(form!, "_searchBox");
            double searchTime = Time(() => { search.Text = "položka 1"; Application.DoEvents(); });
            double searchClear = Time(() => { search.Text = ""; Application.DoEvents(); });
            var (searchFill, _) = DrainRender(form!);

            Button group = Descendants(form!).OfType<Button>().First(button => button.Tag as string == "a");
            double groupTime = Time(() => { group.PerformClick(); Application.DoEvents(); });
            var (groupFill, groupBlock) = DrainRender(form!);

            string other = mode == ItemViewMode.List ? "_gridViewButton" : "_listViewButton";
            string back = mode switch { ItemViewMode.Condensed => "_condensedViewButton", ItemViewMode.List => "_listViewButton", _ => "_gridViewButton" };
            double viewTime = Time(() => { Field<Button>(form!, other).PerformClick(); Application.DoEvents(); });
            var (viewFill, viewBlock) = DrainRender(form!);
            Field<Button>(form!, back).PerformClick();
            DrainRender(form!);

            double resize = Time(() => { window.ClientSize = new Size(900, 700); Application.DoEvents(); });
            double resizeBack = Time(() => { window.ClientSize = new Size(1220, 780); Application.DoEvents(); });

            Console.WriteLine($"  {count} items: open {open:0} ms, all rendered after {fill:0} ms (longest UI block {fillBlock:0} ms), " +
                $"{cards} cards / {controls} controls ({(double)controls / Math.Max(1, cards):0.0} per card)");
            Console.WriteLine($"    full repaint {paint:0} ms, scroll+repaint {scroll:0} ms, search {searchTime:0} ms, clear {searchClear:0} ms (+{searchFill:0} ms batches)");
            Console.WriteLine($"    group switch {groupTime:0} ms (+{groupFill:0} ms batches, block {groupBlock:0} ms), " +
                $"other view {viewTime:0} ms (+{viewFill:0} ms, block {viewBlock:0} ms), resize {resize:0}/{resizeBack:0} ms");
            window.Close();
            provider.Dispose();
            // Hrubá pojistka proti návratu pomalého vykreslování; cílové hodnoty jsou v docs/ROZCESTNIK_VYKON.md.
            if (count <= 100 && (fill > 1000 || fillBlock > 250))
                throw new InvalidOperationException($"Rendering regressed: {fill:0} ms, longest block {fillBlock:0} ms");
        }
        finally { Directory.Delete(directory, recursive: true); }
    }
}
