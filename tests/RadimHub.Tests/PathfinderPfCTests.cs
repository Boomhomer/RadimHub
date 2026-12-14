using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;
using System.Security.AccessControl;
using System.Security.Principal;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Core;
using RadimHub.Integration;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Shell;
using Rozcestnik;

internal static partial class RadimNexusTests
{
    private const BindingFlags PfcFlags = BindingFlags.Instance | BindingFlags.NonPublic;

    /// <summary>PF-C / RH-021: checks of real local targets, a real unreachable UNC path and an access error.</summary>
    internal static void PathfinderPfCRealProbe()
    {
        using var temp = new TestDirectory();
        string file = Path.Combine(temp.Root, "Dokument & plán.txt");
        File.WriteAllText(file, "PF-C");
        Check(PathAvailabilityProvider.Probe(file) == PathAvailability.Available, "Existing file");
        Check(PathAvailabilityProvider.Probe(temp.Root) == PathAvailability.Available, "Existing folder");
        Check(PathAvailabilityProvider.Probe(file + ".chybi") == PathAvailability.Missing, "Missing file");
        Check(PathAvailabilityProvider.Probe(Path.Combine(temp.Root, "chybi", "x.txt")) == PathAvailability.Missing, "Missing folder");
        char unused = "QWXYZJKLMNOP".First(letter => !DriveInfo.GetDrives().Any(d => char.ToUpperInvariant(d.Name[0]) == letter));
        Check(PathAvailabilityProvider.Probe(unused + @":\data\x.txt") == PathAvailability.Unavailable, "Absent drive is not missing");

        // A real unreachable server (reserved .invalid name): bounded by the provider timeout, never "missing".
        using (var provider = new PathAvailabilityProvider())
        {
            var watch = Stopwatch.StartNew();
            var state = provider.GetAsync(@"\\radimhub-pfc.invalid\sdileni\x.txt", CancellationToken.None).GetAwaiter().GetResult();
            Console.WriteLine($"  unreachable UNC: {state} after {watch.ElapsedMilliseconds} ms");
            Check(state == PathAvailability.Unavailable && watch.Elapsed < PathAvailabilityProvider.DefaultTimeout + TimeSpan.FromSeconds(2),
                "Unreachable UNC is unavailable within the timeout");
        }

        // Access error: the file and its folder deny reading attributes and listing to the current user.
        string locked = Path.Combine(temp.Root, "zamceno");
        Directory.CreateDirectory(locked);
        string secret = Path.Combine(locked, "tajne.txt");
        File.WriteAllText(secret, "x");
        var user = WindowsIdentity.GetCurrent().User!;
        var deny = new FileSystemAccessRule(user, FileSystemRights.ReadAttributes | FileSystemRights.ReadData | FileSystemRights.ReadExtendedAttributes,
            AccessControlType.Deny);
        var denyList = new FileSystemAccessRule(user, FileSystemRights.ListDirectory | FileSystemRights.ReadAttributes, AccessControlType.Deny);
        var fileInfo = new FileInfo(secret);
        var dirInfo = new DirectoryInfo(locked);
        var fileSecurity = fileInfo.GetAccessControl();
        fileSecurity.AddAccessRule(deny);
        fileInfo.SetAccessControl(fileSecurity);
        var dirSecurity = dirInfo.GetAccessControl();
        dirSecurity.AddAccessRule(denyList);
        dirInfo.SetAccessControl(dirSecurity);
        try
        {
            var state = PathAvailabilityProvider.Probe(secret);
            Console.WriteLine($"  access denied target: {state}");
            Check(state == PathAvailability.Unavailable, "Access error is unavailable, not missing");
        }
        finally
        {
            dirSecurity.RemoveAccessRule(denyList);
            dirInfo.SetAccessControl(dirSecurity);
            fileSecurity.RemoveAccessRule(deny);
            fileInfo.SetAccessControl(fileSecurity);
        }
    }

    /// <summary>PF-C / RH-021: cache, timeout, stalled roots, refresh and disposal with a simulated slow network.</summary>
    internal static void PathfinderPfCProvider()
    {
        var gate = new ManualResetEventSlim(false);
        var calls = new ConcurrentDictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        PathAvailability Fake(string path)
        {
            calls.AddOrUpdate(path, 1, (_, n) => n + 1);
            if (path.StartsWith(@"\\slow", StringComparison.OrdinalIgnoreCase)) gate.Wait();
            return path.EndsWith(".missing", StringComparison.Ordinal) ? PathAvailability.Missing : PathAvailability.Available;
        }
        int Calls(string path) => calls.TryGetValue(path, out int n) ? n : 0;
        PathAvailability Get(PathAvailabilityProvider p, string path) => p.GetAsync(path, CancellationToken.None).GetAwaiter().GetResult();

        var provider = new PathAvailabilityProvider(Fake, TimeProvider.System, TimeSpan.FromMilliseconds(300));
        Check(Get(provider, @"C:\a\b.txt") == PathAvailability.Available && Get(provider, @"C:\a\c.missing") == PathAvailability.Missing, "Fake states");
        Check(Get(provider, @"C:\a\b.txt") == PathAvailability.Available && Calls(@"C:\a\b.txt") == 1 &&
            provider.TryGetCached(@"c:\A\B.TXT", out var cached) && cached == PathAvailability.Available, "Cache without new probe");

        var watch = Stopwatch.StartNew();
        Check(Get(provider, @"\\slow1\share\a.txt") == PathAvailability.Unavailable && watch.ElapsedMilliseconds < 2000 &&
            provider.StalledCount == 1, "Timeout is unavailable and marks the root");
        Check(Get(provider, @"\\slow1\share\b.txt") == PathAvailability.Unavailable && Calls(@"\\slow1\share\b.txt") == 0, "Stalled root starts no new I/O");
        Check(Get(provider, @"\\slow1\share\a.txt") == PathAvailability.Unavailable && Calls(@"\\slow1\share\a.txt") == 1, "Repeated request is cached");
        for (int i = 2; i <= 6; i++) Get(provider, $@"\\slow{i}\share\x.txt");
        Check(provider.StalledCount == PathAvailabilityProvider.MaximumStalled && Calls(@"\\slow6\share\x.txt") == 0 &&
            !provider.TryGetCached(@"\\slow6\share\x.txt", out _), "Blocked operations are bounded; the rest stays unchecked");

        provider.Invalidate();
        Check(Get(provider, @"\\slow1\share\a.txt") == PathAvailability.Unavailable && Calls(@"\\slow1\share\a.txt") == 1, "Refresh does not multiply a blocked check");
        Check(Get(provider, @"C:\a\b.txt") == PathAvailability.Unchecked && Calls(@"C:\a\b.txt") == 1, "At the limit new checks wait as unchecked");
        gate.Set();
        Pump(() => provider.StalledCount == 0);
        provider.Invalidate();
        Check(Get(provider, @"C:\a\b.txt") == PathAvailability.Available && Calls(@"C:\a\b.txt") == 2, "Refresh checks again");
        Check(Get(provider, @"\\slow1\share\a.txt") == PathAvailability.Available && Calls(@"\\slow1\share\a.txt") == 2, "Recovered share is checked again");

        // A result of a check running across a refresh never fills the cache.
        gate.Reset();
        var stale = new PathAvailabilityProvider(Fake, TimeProvider.System, TimeSpan.FromSeconds(5));
        var running = stale.GetAsync(@"\\slow7\share\x.missing", CancellationToken.None);
        Pump(() => Calls(@"\\slow7\share\x.missing") == 1);
        stale.Invalidate();
        gate.Set();
        Check(running.GetAwaiter().GetResult() == PathAvailability.Missing && !stale.TryGetCached(@"\\slow7\share\x.missing", out _), "Stale result not cached");

        // Disposal does not wait for a blocked check.
        gate.Reset();
        var closing = new PathAvailabilityProvider(Fake, TimeProvider.System, TimeSpan.FromSeconds(30));
        var blocked = closing.GetAsync(@"\\slow8\share\x.txt", CancellationToken.None);
        Pump(() => Calls(@"\\slow8\share\x.txt") == 1);
        watch.Restart();
        closing.Dispose();
        Check(watch.ElapsedMilliseconds < 200 && Get(closing, @"C:\a\b.txt") == PathAvailability.Unchecked, "Disposal is immediate");
        gate.Set();
        Check(blocked.Wait(5000), "Abandoned check ends");
        provider.Dispose(); stale.Dispose();
    }

    /// <summary>PF-C / RH-021 in Form1: responsiveness, states on cards, no new checks on repaint, refresh, edits, launch, closing.</summary>
    internal static void PathfinderPfCUi()
    {
        using var context = new UiContext();
        using var temp = new TestDirectory();
        string path = Path.Combine(temp.Root, "links.json");
        var store = new LinkStore(path);
        AppData data = store.LoadOrCreate().Data!;
        data.Groups = [LinkGroup.Create("Síť", GroupIconType.Work), LinkGroup.Create("Jiná", GroupIconType.Home)];
        string net = data.Groups[0].Id;
        string ok = Path.Combine(temp.Root, "ok.xlsx"), missing = Path.Combine(temp.Root, "report.missing"), slow = @"\\slow\share\data.pdf";
        string gated = @"\\gate\share\a.docx", edited = Path.Combine(temp.Root, "nove.txt");
        data.Links = [
            LinkItem.Create("Dostupný", ok, net), LinkItem.Create("Chybějící", missing, net), LinkItem.Create("Pomalý", slow, net),
            LinkItem.Create("Měněný", gated, net), LinkItem.Create("Web", "https://example.invalid/a.pdf", net), LinkItem.Create("Příkaz", "notepad", net)];
        Check(store.TrySave(data, out _), "PF-C seed");
        File.WriteAllText(missing, "Fake probe reports it missing; the file exists for the launch check.");

        var slowGate = new ManualResetEventSlim(false);
        var editGate = new ManualResetEventSlim(false);
        bool gateArmed = false;
        var calls = new ConcurrentDictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        PathAvailability Fake(string target)
        {
            calls.AddOrUpdate(target, 1, (_, n) => n + 1);
            if (target.StartsWith(@"\\slow", StringComparison.OrdinalIgnoreCase)) slowGate.Wait();
            if (target.StartsWith(@"\\gate", StringComparison.OrdinalIgnoreCase)) { if (gateArmed) editGate.Wait(); return PathAvailability.Missing; }
            return target.EndsWith(".missing", StringComparison.Ordinal) ? PathAvailability.Missing : PathAvailability.Available;
        }
        int total() => calls.Values.Sum();
        var provider = new PathAvailabilityProvider(Fake, TimeProvider.System, TimeSpan.FromMilliseconds(600));
        using var host = new Form { Size = new(1100, 750), StartPosition = FormStartPosition.Manual, Location = new(40, 40) };
        var view = new Form1(store, null, new FolderMetadataProvider((_, _) => new FolderMetadata(1, 1, 1, true, false), TimeProvider.System, _ => false),
            systemIntegration: false, availabilityProvider: provider) { Dock = DockStyle.Fill };
        try
        {
            host.Controls.Add(view);
            host.Show(); UiEvents();
            T Field<T>(string name) => (T)typeof(Form1).GetField(name, PfcFlags)!.GetValue(view)!;
            ItemCard Card(string name) => Field<List<ItemCard>>("_displayedItemControls").Single(c => c.Item.Name == name);
            void Group(string id) { Field<Control>("_groupsPanel").Controls.OfType<Button>().Single(b => (string)b.Tag! == id).PerformClick(); UiEvents(); }

            Group(net);
            Pump(() => Card("Dostupný").Availability == PathAvailability.Available && Card("Chybějící").Availability == PathAvailability.Missing);
            Check(Card("Pomalý").Availability == PathAvailability.Unchecked, "Slow target stays unchecked meanwhile");
            Check(!calls.ContainsKey("https://example.invalid/a.pdf") && calls.Keys.All(k => !k.EndsWith("notepad", StringComparison.OrdinalIgnoreCase)),
                "URL and command are not checked as files");

            // Responsiveness while the network check blocks.
            var search = Field<TextBox>("_searchBox");
            double longest = 0;
            foreach (Action action in new Action[]
            {
                () => { search.Text = "Dost"; UiEvents(); }, () => { search.Clear(); UiEvents(); },
                () => typeof(Form1).GetMethod("SetSortMode", PfcFlags)!.Invoke(view, [LinkSortMode.NameDescending]),
                () => Group(data.Groups[1].Id), () => Group(net), () => Field<Control>("_tilesPanel").Refresh()
            })
            {
                var step = Stopwatch.StartNew(); action(); longest = Math.Max(longest, step.Elapsed.TotalMilliseconds);
            }
            Console.WriteLine($"  longest UI action while a check blocks: {longest:0} ms");
            Check(longest < 500, "UI stays responsive");
            Pump(() => Card("Pomalý").Availability == PathAvailability.Unavailable);
            Check(Card("Pomalý").AccessibleName!.Contains("nedostupný") && Card("Chybějící").AccessibleName!.Contains("chybí") &&
                Card("Chybějící").GetToolTip(ItemCardPart.Path)!.StartsWith(ItemCard.MissingToolTip, StringComparison.Ordinal), "State text, not color only");

            // Repaints and redisplay start no new checks.
            int before = total();
            for (int i = 0; i < 5; i++) { Field<Control>("_tilesPanel").Refresh(); typeof(Form1).GetMethod("DisplayItems", PfcFlags)!.Invoke(view, [true]); UiEvents(); }
            Check(total() == before, "Repaint does not check again");

            // The availability state never blocks launching (the existing pre-launch check sees the file).
            int launches = 0;
            view.Launch = _ => launches++;
            view.HandleItemClick(Card("Chybějící").Item, Keys.None);
            Check(launches == 1, "Missing target can still be launched");

            // Manual refresh (F5) checks displayed targets again; the blocked share is not multiplied.
            byte[] original = File.ReadAllBytes(path);
            int okCalls = calls[ok];
            typeof(Form1).GetMethod("ProcessCmdKey", PfcFlags)!.Invoke(view, [new Message(), Keys.F5]);
            Pump(() => calls[ok] == okCalls + 1 && Card("Dostupný").Availability == PathAvailability.Available);
            Check(calls[slow] == 1, "Stalled share not checked again");

            // A target changed while its check runs: the old answer must not reach the card.
            Check(Card("Měněný").Availability == PathAvailability.Missing, "Gated target checked");
            gateArmed = true;
            int gatedCalls = calls[gated];
            view.RefreshAvailability();
            Pump(() => calls[gated] == gatedCalls + 1);
            File.WriteAllText(edited, "x");
            Card("Měněný").Item.Path = edited;
            editGate.Set();
            Thread.Sleep(150); UiEvents(); Thread.Sleep(150); UiEvents();
            Check(Card("Měněný").Availability == PathAvailability.Unchecked, "Old result ignored after the target changed");
            view.RefreshAvailability();
            Pump(() => Card("Měněný").Availability == PathAvailability.Available);
            Check(original.SequenceEqual(File.ReadAllBytes(path)), "Availability never writes links.json");

            // Closing does not wait for the network.
            slowGate.Reset();
            provider.Invalidate();
            typeof(Form1).GetMethod("RefreshAvailability", PfcFlags)!.Invoke(view, null);
            var watch = Stopwatch.StartNew();
            Task stop = view.StopMetadataAsync();
            Check(stop.Wait(2000), "Module shutdown completes");
            Console.WriteLine($"  shutdown with a blocked share: {watch.ElapsedMilliseconds} ms");
            Check(watch.ElapsedMilliseconds < 1000, "Shutdown does not wait for the network");
        }
        finally
        {
            slowGate.Set(); editGate.Set();
            view.Dispose();
        }
    }

    /// <summary>PF-C / RH-053: catalog, compound extensions, case, fallback, priority, cache, no disk, performance.</summary>
    internal static void PathfinderPfCIcons(string? screenshots)
    {
        string[] expected = ["xlsx", "docx", "pdf", "pptx", "csv", "xml", "json", "txt", "accdb", "sql", "zip", "7z", "rar", "exe", "lnk",
            "jpg", "png", "psd", "py", "bas", "html", "md", "bat", "ps1", "tar.gz", "tar.bz2", "tar.xz", "tar.zst"];
        Check(FileTypeIcons.All.Select(i => i.Id).Order().SequenceEqual(expected.Order()), "Catalog matches the roadmap set");
        Check(FileTypeIcons.All.Select(i => i.Label).Distinct().Count() == expected.Length &&
            FileTypeIcons.All.All(i => i.ShortLabel.Length <= 4), "Distinct labels");
        foreach (string ext in expected)
            foreach (string variant in new[] { ext, ext.ToUpperInvariant(), char.ToUpperInvariant(ext[0]) + ext[1..] })
                Check(FileTypeIcons.FromPath($@"C:\Data\Soubor {variant}.{variant}")?.Id == ext &&
                    FileTypeIcons.FromPath($@"\\server\share\x.{variant}")?.Id == ext, "Format " + variant);
        Check(FileTypeIcons.FromPath(@"C:\a\zaloha.TAR.Gz")?.Id == "tar.gz" && FileTypeIcons.FromPath(@"C:\a\z.tar.zst")?.Id == "tar.zst", "Compound first");
        Check(FileTypeIcons.FromPath(@"C:\a\z.gz") is null && FileTypeIcons.FromPath(@"C:\a\.tar.gz")?.Id != "tar.gz", "No compound part alone");
        Check(FileTypeIcons.FromPath(@"C:\a\foto.JPEG")?.Id == "jpg" && FileTypeIcons.FromPath(@"C:\a\x.htm")?.Id == "html", "Aliases");
        foreach (string none in new[] { @"C:\a\x.abc", @"C:\a\bez", @"C:\a.pdf\slozka", "https://example.invalid/a.pdf", @"C:\a\b.rha", "", "  ", @"C:\a\x." })
            Check(FileTypeIcons.FromPath(none) is null || none == @"C:\a.pdf\slozka", "Unknown " + none);
        Check(FileTypeIcons.FromPath(@"C:\a.pdf\slozka") is null, "Folder name extension of a parent ignored");

        // Priority: a folder stays a folder, a known file gets its format, an unknown file the generic icon. No disk access.
        var scheme = ItemColorPalette.GetScheme("blue");
        byte[] Render(ItemIconType type, string target, int size = 48)
        {
            using var bitmap = new Bitmap(size, size);
            using (var g = Graphics.FromImage(bitmap)) { g.Clear(Color.White); ItemIconRenderer.Draw(g, new Rectangle(0, 0, size, size), type, scheme, target); }
            using var stream = new MemoryStream(); bitmap.Save(stream, ImageFormat.Png); return stream.ToArray();
        }
        Check(!Render(ItemIconType.File, @"Q:\neni\a.pdf").SequenceEqual(Render(ItemIconType.File, @"Q:\neni\a.abc")), "Format icon differs from generic");
        Check(!Render(ItemIconType.File, @"Q:\a.pdf").SequenceEqual(Render(ItemIconType.File, @"Q:\a.docx")), "Formats differ");
        Check(Render(ItemIconType.Folder, @"Q:\neni\a.pdf").SequenceEqual(Render(ItemIconType.Folder, @"Q:\neni\x")), "Chosen folder icon wins");
        Check(Render(ItemIconType.File, "https://example.invalid/a.pdf").SequenceEqual(Render(ItemIconType.File, @"Q:\a.abc")), "Web link keeps generic icon");

        // Bounded cache with released bitmaps.
        FileTypeIcons.ClearCache();
        using (var sheet = new Bitmap(10, 10))
        using (var g = Graphics.FromImage(sheet))
            for (int size = 10; size < 160; size++) FileTypeIcons.Draw(g, new RectangleF(0, 0, size, size), FileTypeIcons.All[size % 28], Color.Black, Color.White);
        Check(FileTypeIcons.CachedCount <= 96, "Cache stays bounded");

        // Drawing cost: generic vs format icons (warm cache), 2 000 draws each.
        double Measure(string target)
        {
            using var bitmap = new Bitmap(64, 64);
            using var g = Graphics.FromImage(bitmap);
            for (int i = 0; i < 50; i++) ItemIconRenderer.Draw(g, new Rectangle(0, 0, 48, 48), ItemIconType.File, scheme, target);
            var watch = Stopwatch.StartNew();
            for (int i = 0; i < 2000; i++) ItemIconRenderer.Draw(g, new Rectangle(0, 0, 48, 48), ItemIconType.File, scheme, target);
            return watch.Elapsed.TotalMilliseconds;
        }
        double generic = Measure(@"Q:\a.abc"), format = Measure(@"Q:\a.xlsx");
        Console.WriteLine($"  2000 icon draws: generic {generic:0} ms, format {format:0} ms");
        Check(format <= generic * 2 + 20, "Format icons cost at most about the generic icon");

        if (screenshots is null) return;
        Directory.CreateDirectory(screenshots);
        int[] sizes = [20, 28, 40, 56, 84];
        foreach (bool dark in new[] { false, true })
        {
            int cell = 92;
            using var sheet = new Bitmap(cell * 7 + 10, (cell + 4) * 4 * 1 + sizes.Length * 0 + 300);
            using var g = Graphics.FromImage(sheet);
            g.Clear(dark ? Color.FromArgb(0x11, 0x1A, 0x24) : Color.White);
            var paper = ControlPaint.Light(scheme.IconFill, 0.85F);
            for (int i = 0; i < FileTypeIcons.All.Count; i++)
            {
                int x = 10 + (i % 7) * cell, y = 10 + (i / 7) * cell;
                FileTypeIcons.Draw(g, new RectangleF(x, y, 56, 56), FileTypeIcons.All[i], scheme.IconOutline, paper);
                TextRenderer.DrawText(g, FileTypeIcons.All[i].Id, SystemFonts.DefaultFont, new Point(x, y + 60), dark ? Color.White : Color.Black);
            }
            int sx = 10;
            foreach (int size in sizes)
            {
                FileTypeIcons.Draw(g, new RectangleF(sx, 400 - 10 - size, size, size), FileTypeIcons.All[size % 28], scheme.IconOutline, paper);
                sx += size + 12;
            }
            sheet.Save(Path.Combine(screenshots, dark ? "icons-dark.png" : "icons-light.png"), ImageFormat.Png);
        }
    }

    /// <summary>PF-C visual check and paint comparison in the Shell: format icons and availability states in all views and themes.</summary>
    internal static void PathfinderPfCVisual(string? screenshots)
    {
        using var context = new UiContext();
        using var temp = new TestDirectory();
        var paths = new HubPaths(Path.Combine(temp.Root, "hub"));
        string links = Path.Combine(temp.Root, "launcher", "links.json");
        RozcestnikIntegrationTests.CreateFile(links);
        var store = new LinkStore(links);
        AppData seed = store.LoadOrCreate().Data!;
        string group = seed.Groups[0].Id;
        char unused = "QWXYZJKLMNOP".First(letter => !DriveInfo.GetDrives().Any(d => char.ToUpperInvariant(d.Name[0]) == letter));
        string[] names = ["Rozpočet.xlsx", "Smlouva.docx", "Faktura.pdf", "Prezentace.pptx", "Export.csv", "Feed.xml", "Nastavení.json",
            "Poznámky.txt", "Evidence.accdb", "Dotaz.sql", "Archiv.zip", "Záloha.tar.gz", "Instalace.exe", "Zástupce.lnk", "Fotka.jpg",
            "Logo.png", "Návrh.psd", "Skript.py", "Makro.bas", "Stránka.html", "Readme.md", "Spustit.bat", "Úloha.ps1", "Data.7z"];
        foreach (string name in names.Take(20)) File.WriteAllText(Path.Combine(temp.Root, name), "x");
        seed.Links = names.Select((name, i) => LinkItem.Create(Path.GetFileNameWithoutExtension(name),
            i < 20 ? Path.Combine(temp.Root, name) : i < 22 ? Path.Combine(temp.Root, "chybi", name) : unused + @":\sit\" + name,
            group, ItemIconType.File, (i % 3) switch { 0 => "blue", 1 => "green", _ => "orange" })).ToList();
        // Targets with a state and two available ones share the second group for the state captures.
        string states = seed.Groups[1].Id;
        for (int i = 18; i < seed.Links.Count; i++) seed.Links[i].GroupId = states;
        seed.Links.Add(LinkItem.Create("Složka", temp.Root, group, ItemIconType.Folder));
        seed.Links.Add(LinkItem.Create("Web", "https://example.invalid/a.pdf", group));
        Check(store.TrySave(seed, out _), "Seed");
        byte[] saved = File.ReadAllBytes(links);

        var composition = ShellComposition.Start(paths, links);
        var module = new RozcestnikModule(composition.Lifecycle.EnterWriter, links);
        var form = composition.CreateShell(module);
        try
        {
            form.Size = new(1280, 820);
            form.SetTheme(HubTheme.Dark);
            form.Show();
            form.OpenModule("Rozcestnik"); UiEvents();
            var view = (Form1)module.Screen;
            T Field<T>(string name) => (T)typeof(Form1).GetField(name, PfcFlags)!.GetValue(view)!;
            Field<Control>("_groupsPanel").Controls.OfType<Button>().Single(b => (string)b.Tag! == group).PerformClick(); UiEvents();
            var cards = Field<List<ItemCard>>("_displayedItemControls");
            void Shot(string name)
            {
                Pump(() => !Field<System.Windows.Forms.Timer>("_itemRenderTimer").Enabled);
                Pump(() => cards.Where(c => c.Item.HasLocation).All(c => c.Availability != PathAvailability.Unchecked));
                if (screenshots == null) return;
                Directory.CreateDirectory(screenshots);
                using var shot = Capture(form);
                shot.Save(Path.Combine(screenshots, name + ".png"), ImageFormat.Png);
            }
            Field<Button>("_gridViewButton").PerformClick();
            Shot("dark-tiles-1280");
            var tiles = Field<FlowLayoutPanel>("_tilesPanel");
            void Group(string id) { Field<Control>("_groupsPanel").Controls.OfType<Button>().Single(b => (string)b.Tag! == id).PerformClick(); UiEvents(); }
            Group(states);
            Field<Button>("_listViewButton").PerformClick();
            Shot("dark-list-1280-states");
            Check(cards.Count(c => c.Availability == PathAvailability.Missing) == 2 && cards.Count(c => c.Availability == PathAvailability.Unavailable) == 2 &&
                cards.Count(c => c.Availability == PathAvailability.Available) == 2, "States shown");
            form.Size = new(980, 720);
            form.SetTheme(HubTheme.Light);
            Field<Button>("_condensedViewButton").PerformClick();
            Shot("light-condensed-980-states");
            Group(group);
            Field<Button>("_condensedViewButton").PerformClick();
            Shot("light-condensed-980");
            Field<Button>("_gridViewButton").PerformClick();
            Shot("light-tiles-980");

            // Paint comparison of the whole tile view: format icons vs. the same cards with the generic icon.
            form.Size = new(1280, 820);
            UiEvents();
            saved = File.ReadAllBytes(links);
            view.RefreshAvailability();
            Pump(() => cards.Where(c => c.Item.HasLocation).All(c => c.Availability != PathAvailability.Unchecked));
            double Paint() { var times = new List<double>(); for (int i = 0; i < 7; i++) { var w = Stopwatch.StartNew(); tiles.Refresh(); times.Add(w.Elapsed.TotalMilliseconds); } return times.Order().ElementAt(3); }
            double withFormats = Paint();
            var originalPaths = seed.Links.ToDictionary(l => l.Id, l => l.Path);
            foreach (var card in cards) typeof(LinkItem).GetProperty("Path")!.SetValue(card.Item, Path.ChangeExtension(card.Item.Path, ".abc"));
            double genericOnly = Paint();
            foreach (var card in cards) typeof(LinkItem).GetProperty("Path")!.SetValue(card.Item, originalPaths[card.Item.Id]);
            Console.WriteLine($"  tile view paint ({cards.Count} cards, median of 7): format icons {withFormats:0.0} ms, generic {genericOnly:0.0} ms");
            Check(withFormats <= genericOnly * 1.5 + 5, "Format icons keep paint cost");
            Check(saved.SequenceEqual(File.ReadAllBytes(links)), "Icons and availability never change links.json");
        }
        finally
        {
            if (!form.IsDisposed) { form.TrayIcon.ContextMenuStrip!.Items[4].PerformClick(); Pump(() => form.IsDisposed); }
        }
    }
}
