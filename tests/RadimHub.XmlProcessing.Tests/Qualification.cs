using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using RadimHub.XmlProcessing;

internal static class Qualification
{
    internal static void Run(int size, bool dense)
    {
        if (size is not (50000000 or 600000000 or 1000000000)) throw new ArgumentException("Unsupported size");
        if (!Directory.Exists(".git") || !File.Exists("RadimHub.slnx"))
            throw new InvalidOperationException("Run the benchmark from the repository root.");
        var artifacts = Directory.CreateDirectory("artifacts");
        if (artifacts.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new IOException("Redirected artifacts path");
        var directory = artifacts.CreateSubdirectory("xml-engine");
        if (directory.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new IOException("Redirected benchmark path");
        string file = Path.Combine(directory.FullName, Guid.NewGuid().ToString("N") + ".xml");
        using var source = new FileStream(file, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None,
            65536, FileOptions.SequentialScan | FileOptions.DeleteOnClose);
        string body = new('x', dense ? 1024 : 16384);
        string start = dense ? "<log><zone>" : "<catalog xmlns='urn:b'>";
        string end = dense ? "</zone></log>" : "</catalog>";
        using (var writer = new StreamWriter(source, new UTF8Encoding(false), 65536, true))
        {
            writer.Write(start);
            long written = start.Length;
            for (int i = 1; ; i++)
            {
                string id = i.ToString("D8", CultureInfo.InvariantCulture);
                string row = dense ? $"<item>{id}<m q='v'/>{body}</item>" : $"<item>{id}<![CDATA[{body}]]></item>";
                if (written + row.Length + end.Length > size) break;
                writer.Write(row);
                written += row.Length;
            }
            writer.Write(end);
            writer.Write(new string(' ', checked((int)(size - written - end.Length))));
        }
        source.Position = 0;
        var watch = Stopwatch.StartNew();
        var timing = new FirstRecord(watch);
        using var process = Process.GetCurrentProcess();
        var analysis = XmlEngine.Analyze(source, sink: timing);
        double profileMs = watch.Elapsed.TotalMilliseconds;
        process.Refresh();
        long profilePeakWorkingSet = process.PeakWorkingSet64;
        var records = analysis.Structure.Single(p => p.Path.Kind == NodeKind.Element && p.Path.LocalName == "item");
        var navigation = new List<object>();
        long[] targets = [1, records.Occurrences / 2, records.Occurrences];
        source.Position = 0;
        watch.Restart();
        var bookmarks = XmlEngine.Analyze(source, page: new(0, 3, records.Path.Canonical, targets));
        double prepareMs = watch.Elapsed.TotalMilliseconds;
        foreach (long ordinal in targets)
        {
            var locator = new NodeLocator(analysis.Sha256, new(records.Path, ordinal));
            source.Position = 0;
            long beforeReplay = GC.GetAllocatedBytesForCurrentThread();
            watch.Restart();
            var replay = XmlNavigation.Resolve(source, locator);
            double replayMs = watch.Elapsed.TotalMilliseconds;
            long replayAllocated = GC.GetAllocatedBytesForCurrentThread() - beforeReplay;
            watch.Restart();
            PreviewNode? found = null;
            long beforeCache = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 10000; i++) found = XmlNavigation.FindCached(bookmarks, locator);
            double cachedMicroseconds = watch.Elapsed.TotalMicroseconds / 10000;
            double cachedAllocated = (GC.GetAllocatedBytesForCurrentThread() - beforeCache) / 10000d;
            if (found != replay || found == null || !found.ValuePrefix.StartsWith(ordinal.ToString("D8", CultureInfo.InvariantCulture),
                StringComparison.Ordinal)) throw new InvalidDataException("Navigation failed");
            navigation.Add(new { ordinal, replayMs, replayAllocated, cachedMicroseconds, cachedAllocated,
                retainedPrefixChars = found.ValuePrefix.Length });
        }
        process.Refresh();
        Console.WriteLine(JsonSerializer.Serialize(new { size, dense, records = records.Occurrences, analysis.Nodes,
            analysis.Sha256, timing.PreviewMs, profileMs, MBps = size / profileMs / 1000,
            profilePeakWorkingSet, prepareMs, peakWorkingSet = process.PeakWorkingSet64, navigation, auxiliaryDiskBytes = 0 }));
    }

    private sealed class FirstRecord(Stopwatch clock) : IXmlEventSink
    {
        public double PreviewMs { get; private set; }
        public void Begin(NodeAddress node) { }
        public void Characters(ReadOnlySpan<char> value) { }
        public void End(NodeAddress node)
        {
            if (PreviewMs == 0 && node.Path.LocalName == "item" && node.Path.Kind == NodeKind.Element)
                PreviewMs = clock.Elapsed.TotalMilliseconds;
        }
    }
}
