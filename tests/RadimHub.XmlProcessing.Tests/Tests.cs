using System.Security.Cryptography;
using System.Text;
using RadimHub.XmlProcessing;

internal static class Tests
{
    private static MemoryStream Input(string xml) => new(Encoding.UTF8.GetBytes(xml));
    private static void Require(bool value, string reason)
    {
        if (!value) throw new InvalidDataException(reason);
    }
    private static void Reject(string code, Action action)
    {
        try { action(); }
        catch (XmlProcessingException e) when (e.Code == code) { return; }
        throw new InvalidDataException("Expected " + code);
    }

    internal static void Run()
    {
        foreach (Action test in new Action[] { Profile, EncodingAndEvents, LongValue, ValueLengths, Navigation, Limits, Extreme, Cancellation })
        {
            test();
            Console.WriteLine("PASS " + test.Method.Name);
        }
        if (OperatingSystem.IsWindows())
            foreach (var mode in new[] { "normal", "memory", "timeout" })
            {
                Worker.Check(mode);
                Console.WriteLine("PASS isolated " + mode);
            }
    }

    private static void Profile()
    {
        using var file = Input("<s><p><x/><x> </x></p><p/><p><x>007</x></p></s>");
        var a = XmlEngine.Analyze(file);
        var x = a.Structure.Single(s => s.Path.LocalName == "x");
        Require((x.Occurrences,x.ParentCount,x.ParentsContaining,x.Minimum,x.Maximum) == (3,3,2,0,2), "cardinality");
        Require((x.Empty,x.WhitespaceOnly,x.Nonempty) == (1,1,1) && x.Samples.Contains("007"), "presence");
        Require(x.EstimatedType == "integer" && a.RecordCandidates.Contains(x.Path), "hint");
        Require(XmlEngine.Analyze(Input("<root a='1'/>")).RecordCandidates.Count == 0, "single root");
        var ns = XmlEngine.Analyze(Input("<r xmlns:a='u' xmlns:b='u' xmlns:c='v'><a:x/><b:x/><c:x/></r>"));
        Require(ns.Structure.Single(p => p.Path.NamespaceUri == "u").Occurrences == 2, "alias");
        Require(ns.Structure.Single(p => p.Path.NamespaceUri == "v").Occurrences == 1, "distinct uri");
        Require(ns.Structure.Count(p => p.Path.Kind == NodeKind.Namespace) == 3, "declarations");
    }

    private static void EncodingAndEvents()
    {
        foreach (var encoding in new Encoding[] { Encoding.UTF8, Encoding.Unicode, Encoding.BigEndianUnicode })
        {
            string xml = $"<?xml version='1.0' encoding='{encoding.WebName}'?><?cmd yes?><a x='000'>a\r\nb<![CDATA[&]]><!--c--><b/>z</a>";
            byte[] bytes = encoding.GetPreamble().Concat(encoding.GetBytes(xml)).ToArray();
            using var stream = new MemoryStream(bytes);
            var trace = new Trace();
            var a = XmlEngine.Analyze(stream, sink: trace);
            Require(a.Sha256 == Convert.ToHexString(SHA256.HashData(bytes)) && a.Bytes == bytes.Length && stream.CanRead, "digest/ownership");
            Require(trace.Nesting.Count == 0 && a.Page[2].ValuePrefix == "a\nb&z", "mixed content");
            Require(a.Page.Any(n => n.Address.Path.Kind == NodeKind.Attribute && n.ValuePrefix == "000"), "attribute");
            Require(a.Structure.Any(s => s.Path.Kind == NodeKind.CData) && a.Structure.Any(s => s.Path.Kind == NodeKind.Comment), "events");
        }
    }

    private static void Navigation()
    {
        const string xml = "<r xml:lang='cs' xmlns='urn:a'><i>first</i><i>last</i></r>";
        var all = XmlEngine.Analyze(Input(xml));
        var node = all.Page.Single(n => n.Address.Path.LocalName == "i" && n.Address.Occurrence == 2);
        var locator = new NodeLocator(all.Sha256, node.Address);
        Require(XmlNavigation.Resolve(Input(xml), locator) == node && XmlNavigation.FindCached(all, locator) == node, "resolve");
        Require(XmlEngine.Analyze(Input(xml), page: new(100, 2)).Page.Count == 0, "past end");
        Reject("SnapshotMismatch", () => XmlNavigation.Resolve(Input(xml + " "), locator));
        Reject("NodeMissing", () => XmlNavigation.Resolve(Input(xml), locator with { Address = new(node.Address.Path, 3) }));
        var selected = XmlEngine.Analyze(Input(xml), page: new(0, 1, node.Address.Path.Canonical, [2]));
        Require(selected.Page.SequenceEqual(new[] { node }), "sparse page");
        var miss = new NodeLocator(all.Sha256, new(node.Address.Path, 1));
        Require(XmlNavigation.FindCached(selected, miss) == null, "cache miss");
        string context = "<r xmlns:p='u' xml:lang='cs' xml:space='preserve' xml:base='dir/'><p:n> 007 </p:n><s xmlns:p='v'><p:n>08</p:n></s></r>";
        byte[] utf16 = Encoding.Unicode.GetPreamble().Concat(Encoding.Unicode.GetBytes(context)).ToArray();
        var scoped = XmlEngine.Analyze(new MemoryStream(utf16));
        foreach (var uri in new[] { "u", "v" })
        {
            var expected = scoped.Page.Single(n => n.Address.Path.NamespaceUri == uri);
            var actual = XmlNavigation.Resolve(new MemoryStream(utf16), new(scoped.Sha256, expected.Address));
            Require(actual.ValuePrefix == (uri == "u" ? " 007 " : "08"), "context replay");
        }
    }

    private static void LongValue()
    {
        string text = string.Concat(Enumerable.Repeat("0123456789á", 25000));
        var receiver = new ValueCheck(text);
        using var stream = Input("<v>" + text + "</v>");
        var result = XmlEngine.Analyze(stream, new() { SampleCharacters = 7 }, sink: receiver);
        Require(receiver.Count == text.Length && receiver.Chunks > 1, "complete chunk stream");
        Require(result.Page[0].Truncated && result.Page[0].ValuePrefix == "0123456", "bounded preview");
        var unicode = XmlEngine.Analyze(Input("<v>a😀</v>"), new() { SampleCharacters = 2 });
        Require(unicode.Page[0].Truncated && unicode.Page[0].ValuePrefix == "a", "Unicode boundary");
    }

    private static void ValueLengths()
    {
        Require(ValueLength.Of("") == 0 && ValueLength.Of("a😀") == 3 && ValueLength.Of("😀😀") == 4 &&
            ValueLength.Of("\ud83d") == 1 && ValueLength.Of("\ude00a") == 2 &&
            ValueLength.Of("é") == 1 && ValueLength.Of("e\u0301") == 2, "UTF-16 code units without normalization");
        Require(ValueLength.OfChunk("a\ud83d") == 2 && ValueLength.OfChunk("\ude00b") == 2 &&
            ValueLength.OfChunk("a\ud83d") + ValueLength.OfChunk("\ude00b") == ValueLength.Of("a😀b"), "split surrogate pair");
        foreach (var (maximum, expected) in new (long, int)[] { (0, 16), (10, 16), (12, 16), (13, 17), (80, 100), (100, 130),
            (1000, 1300), (1234, 1600), (52428, 65536), (65536, 65536), (1_000_000, 65536) })
            Require(ValueLength.Suggest(maximum) == expected, $"suggestion {maximum}");
        RejectArgument(() => ValueLength.Suggest(-1));

        var a = XmlEngine.Analyze(Input("<feed><r id='&#x1F600;ab'><name>x😀</name><name>12345</name><d>hi<i>the😀</i>!<!--long comment--></d></r>" +
            "<r id='z'><d><![CDATA[c]]></d></r></feed>"));
        Require(a.ValueLengths.Count == a.Structure.Count &&
            a.ValueLengths.Select(v => v.Canonical).SequenceEqual(a.Structure.Select(s => s.Path.Canonical)), "aligned with structure");
        PathValueLength Of(NodeKind kind, string name) =>
            a.ValueLengths[a.Structure.ToList().FindIndex(s => s.Path.Kind == kind && s.Path.LocalName == name)];
        Require(Of(NodeKind.Attribute, "id") is { Text: 4, Deep: 4 }, "attribute measured after entity expansion in UTF-16");
        Require(Of(NodeKind.Element, "name") is { Text: 5, Deep: 5 }, "multi-valued maximum");
        Require(Of(NodeKind.Element, "d") is { Text: 3, Deep: 8 }, "direct text vs string value, comment ignored");
        Require(Of(NodeKind.Element, "r") is { Text: 0, Deep: 16 }, "descendants without attributes");
        Require(Of(NodeKind.Element, "feed") is { Text: 0, Deep: 17 }, "CDATA in string value");

        var paths = a.Structure.Select(s => s.Path).ToArray();
        var footer = FooterValueLengths.Of(a);
        Require(footer.Algorithm == "utf16-v1" && footer.Verify(paths) is { } verified &&
            verified.SequenceEqual(a.ValueLengths), "UTF-16 footer round trip");
        int element = Array.FindIndex(paths, p => p.Kind == NodeKind.Element), attribute = Array.FindIndex(paths, p => p.Kind == NodeKind.Attribute);
        long[] With(long[] values, int index, long value) { var copy = values.ToArray(); copy[index] = value; return copy; }
        foreach (var invalid in new[]
        {
            footer with { Algorithm = "codepoints-v1" }, footer with { Text = footer.Text[1..] }, footer with { Deep = null! },
            footer with { Text = With(footer.Text, element, -1) }, footer with { Deep = With(footer.Deep, element, footer.Text[element] - 1) },
            footer with { Deep = With(footer.Deep, attribute, footer.Text[attribute] + 1) }
        })
            Require(invalid.Verify(paths) == null, "invalid lengths rejected");

        string text = string.Concat(Enumerable.Repeat("😀x", 30000));
        var chunked = XmlEngine.Analyze(Input("<v>" + text + "</v>"));
        Require(chunked.ValueLengths.Single(v => v.Canonical == chunked.Structure.Single(s => s.Path.Kind == NodeKind.Element).Path.Canonical)
            is { Text: 90000, Deep: 90000 }, "chunked astral text");
    }

    private static void RejectArgument(Action action)
    {
        try { action(); }
        catch (ArgumentOutOfRangeException) { return; }
        throw new InvalidDataException("Expected ArgumentOutOfRange");
    }

    private sealed class ValueCheck(string expected) : IXmlEventSink
    {
        internal int Count, Chunks;
        public void Begin(NodeAddress node) { }
        public void End(NodeAddress node) { }
        public void Characters(ReadOnlySpan<char> value)
        {
            Require(value.Length <= 4096 && expected.AsSpan(Count, value.Length).SequenceEqual(value), "chunk");
            Count += value.Length;
            Chunks++;
        }
    }

    private static void Limits()
    {
        void Check(string xml, XmlLimits limits, string code)
        {
            using var input = Input(xml);
            Reject(code, () => XmlEngine.Analyze(input, limits));
            Require(input.CanRead, "borrow on rejection");
        }
        Check("<a><secret></a>", new(), "XmlRejected");
        Check("<!DOCTYPE a SYSTEM 'file:///unused'><a/>", new(), "XmlRejected");
        Check("<a><b/></a>", new() { Depth = 1 }, "Depth");
        Check("<a a='1'/>", new() { Attributes = 0 }, "Attributes");
        Check("<a/>", new() { DocumentBytes = 3 }, "DocumentBytes");
        Check("<a/>", new() { DocumentCharacters = 3 }, "XmlRejected");
        Check("<a>xx</a>", new() { Events = 1 }, "Events");
        Check("<a><b/></a>", new() { Paths = 1 }, "Paths");
        Check("<a/>", new() { PathCharacters = 1 }, "PathCharacters");
        string many = "<r>" + string.Concat(Enumerable.Range(0, 10000).Select(i => $"<n{i}/>")) + "</r>";
        Check(many, new() { Names = 100 }, "NameTable");
        Check(many, new() { InternedCharacters = 500 }, "NameTable");
    }

    private static void Extreme()
    {
        string large = new('x', 1024 * 1024);
        foreach (var (label, xml, code) in new[] {
            ("attribute", $"<r a='{large}'/>", "ValueLength"), ("CDATA", $"<r><![CDATA[{large}]]></r>", "ValueLength"),
            ("comment", $"<!--{large}--><r/>", "ValueLength"), ("name", $"<{large}/>", "NameLength"),
            ("namespace", $"<r xmlns='{large}'/>", "NameLength") })
        {
            using var stream = Input(xml);
            Reject(code, () => XmlEngine.Analyze(stream, new() { ValueCharacters = 8192 }));
            Console.WriteLine($"{label}: {code}, input bytes consumed {stream.Position}/{stream.Length}");
        }
    }

    private sealed class Trace(Action<NodeAddress>? begin = null, Action? value = null) : IXmlEventSink
    {
        internal readonly Stack<NodeAddress> Nesting = [];
        public void Begin(NodeAddress node) { Nesting.Push(node); begin?.Invoke(node); }
        public void Characters(ReadOnlySpan<char> chars) => value?.Invoke();
        public void End(NodeAddress node) => Require(Nesting.Pop() == node, "event order");
    }

    private sealed class SlowInput : MemoryStream
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }
    }
    private static void Cancellation()
    {
        using var stop = new CancellationTokenSource();
        void Canceled(Action read)
        {
            try { read(); }
            catch (OperationCanceledException) { return; }
            throw new InvalidDataException("Expected cancellation");
        }
        using var slow = new SlowInput();
        stop.CancelAfter(50);
        Canceled(() => XmlEngine.Analyze(slow, cancellation: stop.Token));
        Require(slow.CanRead, "borrow on cancellation");
        using var text = new CancellationTokenSource();
        Canceled(() => XmlEngine.Analyze(Input("<a>" + new string('t', 200000) + "</a>"),
            sink: new Trace(value: text.Cancel), cancellation: text.Token));
        using var nested = new CancellationTokenSource();
        Canceled(() => XmlEngine.Analyze(Input("<r>" + string.Concat(Enumerable.Repeat("<a><b/></a>", 5000)) + "</r>"),
            sink: new Trace(n => { if (n.Occurrence == 500) nested.Cancel(); }), cancellation: nested.Token));
        using var token = new CancellationTokenSource();
        Canceled(() => XmlEngine.Analyze(Input("<r><!--" + new string('x', 200000) + "--></r>"),
            new() { ValueCharacters = 5 }, progress: n => { if (n >= 65536) token.Cancel(); }, cancellation: token.Token));
    }
}
