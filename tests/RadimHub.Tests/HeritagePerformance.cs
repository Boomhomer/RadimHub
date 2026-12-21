using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using RadimHub.Archivist;
using RadimHub.Controls;
using RadimHub.Modules.Archivist.UI;

internal static partial class ArchivistTests
{
    // One Release harness for both revisions. Only the candidate has a profile and a portfolio.
    private static void HeritagePerformance()
    {
        string evidence = _screenshots ?? throw new InvalidOperationException("Specify an evidence directory.");
        string media = Path.Combine(evidence, "media-3000");
        bool baseline = typeof(GalleryView).Assembly.GetType("RadimHub.Modules.Archivist.UI.RecordProfile") == null;
        string fixture = Path.Combine(media, "fixture.json");
        if (!File.Exists(fixture))
        {
            Check(!Directory.Exists(media), "use a fresh evidence directory");
            fixture = HeritageFixture(media, 3000);
        }
        var rows = new List<object>();
        using var sessionRoot = new Env();
        using var session = new Session(sessionRoot, size: new(1280,860));
        session.Import(fixture, "Sbírka");
        var view = session.View;
        var gallery = view.Gallery;
        var thumbs = view.Thumbnails!;
        Check(session.Shell.DeviceDpi == 96 && view.Selection.Results.Count == 3000, "100% DPI and 3000 records");
        Press(view, "ArchivistDismiss");
        view.Navigate(true);
        view.Store.SetMediaFolder("Sbírka", media);
        view.Pick("P000001");
        var pending = (HashSet<string>)typeof(ThumbnailManager).GetField("_inFlight", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(thumbs)!;
        var lru = (System.Collections.IDictionary)typeof(ThumbnailManager).GetField("_entries", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(thumbs)!;
        using var process = Process.GetCurrentProcess();
        long peak = 0;
        long Sample()
        {
            process.Refresh();
            long current = process.PrivateMemorySize64;
            peak = Math.Max(peak, current);
            return current;
        }
        void Paint()
        {
            gallery.Refresh();
            Application.DoEvents();
            Pump(() => { Sample(); return pending.Count == 0; }, "pending thumbnails");
            gallery.Update();
            Sample();
        }
        double Time(Action operation)
        {
            var watch = Stopwatch.StartNew();
            operation();
            return Math.Round(watch.Elapsed.TotalMilliseconds, 2);
        }

        bool largeOnly = Environment.GetCommandLineArgs().Contains("--large-only");
        foreach (int percent in largeOnly ? new[] { 140 } : new[] { 100, 140 })
        for (int pair = 1; pair <= 3; pair++)
        {
            Find<FluentSlider>(view, "ArchivistCardSize").Value = percent;
            thumbs.ClearMemory();
            view.ThumbCache!.Clear(); // only this test's newly created, isolated profile
            Check(view.ThumbCache.TotalBytes() == 0, "cold cache");
            foreach (bool warm in new[] { false, true })
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                peak = 0;
                long start = Sample();
                double open = Time(() =>
                {
                    view.Navigate(false);
                    gallery.GoToPage(0);
                    gallery.AutoScrollPosition = Point.Empty;
                    Paint();
                });
                Check(thumbs.CachedBitmapCount > 0, "no visible thumbnails");
                double Scroll()
                {
                    var samples = new List<double>();
                    for (int i = 1; i <= 10; i++)
                    {
                        samples.Add(Time(() =>
                        {
                            gallery.AutoScrollPosition = new(0, i * gallery.ClientSize.Height);
                            gallery.Refresh();
                            Application.DoEvents();
                        }));
                        Paint();
                    }
                    samples.Sort();
                    return samples[(int)Math.Ceiling(samples.Count * .95)-1];
                }
                if (pair == 1 && !warm) Capture(session.Shell, $"her-{(baseline ? "before" : "after")}-{percent}");
                double p95 = Scroll();
                view.Pick(gallery[299].Id);
                gallery.GoToPage(1);
                view.Pick(gallery[0].Id, toggle: true);
                Check(view.Selection.Count == 2 && gallery.Page == 1, "selection across page boundary");
                Paint();
                double filter = Time(() => { view.Ask(new() { Search = "Stará věž" }); Answered(session); Paint(); });
                Check(gallery.Count > 0 && view.Selection.Results.Count < 3000, "filter was not applied");
                view.Pick("P000002");
                Paint();
                double profile = 0, back = 0;
                if (baseline)
                {
                    var watch = Stopwatch.StartNew();
                    var asked = Answers(session, On<ImageViewerForm>(v =>
                    {
                        Pump(() => v.HasImage);
                        Sample();
                        v.Go(1);
                        Pump(() => v.CurrentIndex == 1 && v.HasImage);
                        profile = watch.Elapsed.TotalMilliseconds;
                        Sample();
                        Press(v, "ViewerClose");
                    }));
                    view.OpenImageViewer("P000002", "front");
                    asked();
                }
                else
                {
                    var page = Find<Control>(view, "RecordProfile");
                    var images = All(page).OfType<PictureBox>().ToArray();
                    profile = Time(() =>
                    {
                        Key(gallery, Keys.Enter);
                        Pump(() => images.Count(p => p.Image != null) == 2);
                        page.Refresh();
                    });
                    Sample();
                    back = Time(() => { Press(view, "ArchivistBack"); Paint(); });
                    Check(images.All(p => p.Image == null) && view.Selection.Current == "P000002", "return to filtered record");
                }
                view.Ask(new());
                Answered(session);
                Paint();
                view.Navigate(ArchivistWorkspace.Place.Collections);
                Application.DoEvents();
                double collection = Time(() =>
                {
                    if (baseline) Press(view, "ArchivistCollectionOpen");
                    else Find<Button>(view, "Cover.S0001").PerformClick();
                    Answered(session);
                    Paint();
                });
                Check(view.Selection.Results.Count == 3000, "collection members");
                double collectionP95 = Scroll();
                long bytes = 0;
                foreach (var value in lru.Values)
                    if (value!.GetType().GetField("Bitmap")!.GetValue(value) is Bitmap b) bytes += 4L*b.Width*b.Height;
                long disk = view.ThumbCache.TotalBytes();
                Check(disk <= 256L*1024*1024 && thumbs.CachedBitmapCount <= 240 && (baseline || bytes <= 96L*1024*1024), "cache bounds");
                Sample();
                var row = new { baseline, percent, pair, warm, open, p95, filter, profile, back, collection, collectionP95,
                    disk, bitmaps = thumbs.CachedBitmapCount, bytes, peakMiB = (peak-start)/1048576d };
                rows.Add(row);
                Console.WriteLine(JsonSerializer.Serialize(row));
                File.WriteAllText(Path.Combine(evidence, baseline ? "base.json" : largeOnly ? "large.json" : "modern.json"), JsonSerializer.Serialize(rows));
                view.Navigate(true);
                if (baseline) { view.Ask(new()); Answered(session); }
                view.Pick("P000001");
                gallery.GoToPage(0);
                gallery.AutoScrollPosition = Point.Empty;
                session.Settle();
            }
        }
    }

    private static void HeritageEditorPerformance()
    {
        string evidence = _screenshots ?? Path.Combine(Path.GetTempPath(), "radimhub-her12-perf");
        Directory.CreateDirectory(evidence);
        string media = Path.Combine(evidence, "media-3000");
        string fixture = Path.Combine(media, "fixture.json");
        if (!File.Exists(fixture)) fixture = HeritageFixture(media, 3000);

        var firstRuns = new List<double>();
        var repeatRuns = new List<double>();
        using var env = new Env();
        // Import once into isolated profile so each cold module start opens the same 3 000-record catalogue.
        using (var prep = new Session(env, size: new(1280, 860)))
        {
            prep.Import(fixture, "Sbírka");
            prep.View.Store.SetMediaFolder("Sbírka", media);
        }

        for (int run = 1; run <= 3; run++)
        {
            using var session = new Session(env, size: new(1280, 860));
            var view = session.View;
            Pump(() => view.Catalog != null && !view.Busy && view.Selection.Results.Count == 3000, "catalogue loaded");
            view.Pick("P000001");
            session.Settle();

            // 1. First open after module start
            var sw = Stopwatch.StartNew();
            view.StartEdit();
            view.Editor.Refresh();
            Application.DoEvents();
            sw.Stop();
            double firstMs = Math.Round(sw.Elapsed.TotalMilliseconds, 2);
            string firstTiming = view.LastEditorTiming;
            firstRuns.Add(firstMs);
            Check(view.Editing, "editor opened on first run");

            // Close and reopen on another record (repeated open)
            session.Await(view.LeaveDraft());
            view.Pick("P000002");
            session.Settle();

            sw.Restart();
            view.StartEdit();
            view.Editor.Refresh();
            Application.DoEvents();
            sw.Stop();
            double repeatMs = Math.Round(sw.Elapsed.TotalMilliseconds, 2);
            repeatRuns.Add(repeatMs);
            Check(view.Editing, "editor opened on repeat run");
            session.Await(view.LeaveDraft());
            Console.WriteLine($"run={run} firstMs={firstMs:F2} [{firstTiming}] repeatMs={repeatMs:F2} [{view.LastEditorTiming}]");
        }

        firstRuns.Sort();
        repeatRuns.Sort();
        Console.WriteLine($"MEDIAN firstMs={firstRuns[1]:F2} repeatMs={repeatRuns[1]:F2} (first=[{string.Join(", ", firstRuns)}] repeat=[{string.Join(", ", repeatRuns)}])");
    }
}
