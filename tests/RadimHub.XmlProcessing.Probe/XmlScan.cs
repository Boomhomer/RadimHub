using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Xml;

internal static class XmlScan
{
    public const string FeedNs = "urn:probe";
    public static XmlReaderSettings Settings() => new()
    {
        DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null,
        MaxCharactersInDocument = 2_147_483_648L, MaxCharactersFromEntities = 4096
    };

    // Exact-sized deterministic UTF-8 document. Padding is legal trailing whitespace.
    public static void Generate(string file, long size)
    {
        using var output = new FileStream(file, FileMode.CreateNew, FileAccess.Write);
        byte[] start = Encoding.UTF8.GetBytes("<feed xmlns='urn:probe'>");
        byte[] end = "</feed>"u8.ToArray();
        output.Write(start);
        var payload = new string('x', (int)Math.Min(8192, size / 8));
        for (int i = 0; ; i++)
        {
            string code = i.ToString("D8", CultureInfo.InvariantCulture);
            string extra = i % 3 == 0 ? "<tag>A</tag><tag>B</tag>" : "";
            byte[] row = Encoding.UTF8.GetBytes($"<r code='{code}'><title>Blue product {code}</title>{extra}<body>Úvod <b>bold</b><![CDATA[ & ]]>{payload}</body></r>");
            if (output.Position + row.Length + end.Length > size) break;
            output.Write(row);
        }
        output.Write(end);
        output.Write(Encoding.ASCII.GetBytes(new string(' ', checked((int)(size - output.Position)))));
    }

    public sealed record Result(long Records, int Paths, string Hash, double PreviewMs, double TotalMs);
    public static Result Read(Stream input, bool profile, Action<string,string>? row = null,
        CancellationToken token = default)
    {
        var timer = Stopwatch.StartNew();
        using var hash = SHA256.Create();
        using var stream = new CryptoStream(input, hash, CryptoStreamMode.Read, leaveOpen: true);
        using var reader = XmlReader.Create(stream, Settings());
        var paths = new Dictionary<(int Parent, bool Attribute, string Uri, string Name), int>();
        int[] stack = new int[129];
        char[] buffer = new char[4096];
        long records = 0;
        double preview = 0;
        string code = "";
        bool inRecord = false, inTitle = false;
        var title = new StringBuilder();
        void Observe(bool attribute)
        {
            if (!profile) return;
            int depth = reader.Depth;
            var key = (stack[depth], attribute, reader.NamespaceURI, reader.LocalName);
            if (!paths.TryGetValue(key, out int id))
            {
                if (paths.Count >= 8192) throw new InvalidDataException("Path budget exceeded");
                paths.Add(key, id = paths.Count + 1);
            }
            if (!attribute) stack[depth + 1] = id;
        }
        while (reader.Read())
        {
            token.ThrowIfCancellationRequested();
            if (reader.Depth >= 127 || reader.AttributeCount > 128) throw new InvalidDataException("XML quota");
            if (reader.NodeType == XmlNodeType.Element)
            {
                Observe(false);
                if (reader.Depth == 1)
                {
                    inRecord = reader.LocalName == "r" && reader.NamespaceURI == FeedNs;
                    title.Clear();
                    code = "";
                }
                if (reader.Depth == 2)
                    inTitle = inRecord && reader.LocalName == "title" && reader.NamespaceURI == FeedNs && !reader.IsEmptyElement;
                if (reader.MoveToFirstAttribute())
                {
                    do
                    {
                        Observe(true);
                        if (inRecord && reader.Depth == 2 && reader.LocalName == "code" && reader.NamespaceURI == "")
                        {
                            int n = reader.ReadValueChunk(buffer, 0, 257);
                            if (n > 256) throw new InvalidDataException("Key quota");
                            code = new string(buffer, 0, n);
                        }
                    } while (reader.MoveToNextAttribute());
                    reader.MoveToElement();
                }
            }
            if (reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace or XmlNodeType.Whitespace)
            {
                int count;
                while ((count = reader.ReadValueChunk(buffer, 0, buffer.Length)) > 0)
                {
                    token.ThrowIfCancellationRequested();
                    if (!inTitle) continue;
                    if (title.Length + count > 4096) throw new InvalidDataException("Title quota");
                    title.Append(buffer, 0, count);
                }
            }
            if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == 2) inTitle = false;
            if (inRecord && reader.Depth == 1 && (reader.NodeType == XmlNodeType.EndElement || reader.IsEmptyElement))
            {
                records++;
                row?.Invoke(code, title.ToString());
                if (records == 1) preview = timer.Elapsed.TotalMilliseconds;
                inRecord = false;
            }
        }
        return new(records, paths.Count, Convert.ToHexString(hash.Hash!), preview, timer.Elapsed.TotalMilliseconds);
    }
}
