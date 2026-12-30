using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace RadimHub.Mastermind;

/// <summary>Osnova OPML 2.0. Poznámka je v atributu _note, který používají běžné outlinery.</summary>
internal static class ExchangeOpml
{
    private const string NoteName = "_note";

    /// <summary>XML neumí zapsat řídicí znaky; ostatní text se nemění.</summary>
    internal static string Clean(string text)
    {
        text = Exchange.Lines(text);
        var clean = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            if (i + 1 < text.Length && char.IsSurrogatePair(text[i], text[i + 1])) clean.Append(text[i]).Append(text[++i]);
            else if (XmlConvert.IsXmlChar(text[i])) clean.Append(text[i]);
        }
        return clean.ToString();
    }

    public static byte[] Write(Sheet sheet, string title)
    {
        var children = sheet.Nodes.OrderBy(n => n.Order).ToLookup(n => n.ParentId);
        using var buffer = new MemoryStream();
        var settings = new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = true, NewLineHandling = NewLineHandling.Entitize, NewLineChars = "\n" };
        using (var xml = XmlWriter.Create(buffer, settings))
        {
            xml.WriteStartElement("opml");
            xml.WriteAttributeString("version", "2.0");
            xml.WriteStartElement("head");
            xml.WriteElementString("title", Clean(title));
            xml.WriteEndElement();
            xml.WriteStartElement("body");
            void Topic(Node n)
            {
                xml.WriteStartElement("outline");
                xml.WriteAttributeString("text", Clean(n.Text));
                if (n.Note.Length > 0) xml.WriteAttributeString(NoteName, Clean(n.Note));
                foreach (var child in children[n.Id]) Topic(child);
                xml.WriteEndElement();
            }
            foreach (var top in children[null].OrderBy(n => n.Id == sheet.RootId ? 0 : 1)) Topic(top);
            xml.WriteEndElement();
            xml.WriteEndElement();
        }
        return buffer.ToArray();
    }

    public static ImportedMap Read(byte[] bytes, string name)
    {
        XDocument document;
        try
        {
            using var reader = XmlReader.Create(new MemoryStream(bytes), new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MapFile.Limit
            });
            document = XDocument.Load(reader, LoadOptions.SetLineInfo);
        }
        catch (XmlException e) { throw new InvalidDataException($"Soubor OPML má chybný nebo nepovolený zápis (řádek {e.LineNumber}).", e); }

        static bool Is(XElement e, string local) => e.Name.LocalName.Equals(local, StringComparison.OrdinalIgnoreCase);
        if (document.Root is not { } opml || !Is(opml, "opml") || opml.Elements().FirstOrDefault(e => Is(e, "body")) is not { } body)
            throw new InvalidDataException("Soubor není osnova OPML.");
        string? title = opml.Elements().FirstOrDefault(e => Is(e, "head"))?.Elements().FirstOrDefault(e => Is(e, "title"))?.Value;

        var notes = new ImportNotes();
        OutlineItem Convert(XElement e, int depth)
        {
            if (depth > 256) throw new InvalidDataException("Osnova je příliš hluboká, nejvíc může mít 256 úrovní.");
            int line = ((IXmlLineInfo)e).LineNumber;
            string? text = null, fallback = null, note = "";
            foreach (var a in e.Attributes())
            {
                if (a.IsNamespaceDeclaration) continue;
                if (a.Name == "text") text = a.Value;
                else if (a.Name == "title") fallback = a.Value;
                else if (a.Name == NoteName) note = a.Value;
                else notes.Add($"Vlastnost „{SheetBuilder.Short(a.Name.LocalName)}“ se nepřevzala", line);
            }
            if (text == null && fallback == null) notes.Add("Položka bez textu", line);
            if (text != null && fallback != null && fallback != text) notes.Add("Vlastnost „title“ se nepřevzala", line);
            var item = new OutlineItem(text ?? fallback ?? "") { Note = note };
            item.Children.AddRange(Below(e, depth + 1));
            return item;
        }
        IEnumerable<OutlineItem> Below(XElement e, int depth)
        {
            foreach (var child in e.Elements())
            {
                if (Is(child, "outline")) yield return Convert(child, depth);
                else notes.Add($"Prvek „{SheetBuilder.Short(child.Name.LocalName)}“ se nepřevzal", ((IXmlLineInfo)child).LineNumber);
            }
        }
        var root = SheetBuilder.Root([.. Below(body, 0)], "", string.IsNullOrWhiteSpace(title) ? name : title);
        return new(SheetBuilder.FromOutline(root), ExchangeFormat.Opml, notes.ToArray());
    }
}
