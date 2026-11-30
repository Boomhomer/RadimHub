using System.Text;
using System.Xml;
using System.Xml.Linq;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed class ViewerCell
{
    internal List<string> Values { get; } = [];
    internal bool Truncated { get; set; }
    internal bool BoundaryLimited { get; set; }
}

internal static class ViewerPresentation
{
    internal const string TruncatedMark = "[Zkráceno] ";
    internal const string PartialMark = "[Možná neúplné] ";
    internal const string PartialListMark = "[Možná neúplný seznam] ";
    internal const string UnknownMark = "[Přítomnost neznámá]";

    internal static string Completeness(ViewerValue value) => value.Limited ? TruncatedMark :
        value.BoundaryLimited ? PartialMark : "";

    internal static string Name(NodePath path) => path.Kind switch
    {
        NodeKind.Attribute => "@" + path.LocalName,
        NodeKind.Namespace => path.LocalName == "xmlns" ? "xmlns" : "xmlns:" + path.LocalName,
        NodeKind.Text => "text()",
        NodeKind.Whitespace => "mezery()",
        NodeKind.CData => "CDATA()",
        NodeKind.Comment => "komentář()",
        NodeKind.Instruction => "instrukce(" + path.LocalName + ")",
        NodeKind.Declaration => "deklarace XML",
        _ => path.LocalName
    };

    internal static string ExpandedName(NodePath path)
    {
        if (path.NamespaceUri.Length == 0 || path.Kind == NodeKind.Namespace) return Name(path);
        return (path.Kind == NodeKind.Attribute ? "@" : "") + "Q{" + path.NamespaceUri + "}" + path.LocalName;
    }

    internal static string Kind(NodeKind kind) => kind switch
    {
        NodeKind.Element => "Element",
        NodeKind.Attribute => "Atribut",
        NodeKind.Namespace => "Namespace",
        NodeKind.CData => "CDATA",
        NodeKind.Whitespace => "Mezery",
        NodeKind.Comment => "Komentář",
        NodeKind.Instruction => "Instrukce",
        NodeKind.Declaration => "Deklarace",
        _ => "Text"
    };

    internal static Dictionary<string, ViewerCell> Values(ViewerFragment fragment, HashSet<string> wanted)
    {
        var result = new Dictionary<string, ViewerCell>(StringComparer.Ordinal);
        var elements = new Dictionary<int, (StringBuilder Text, bool Truncated)>();
        for (int i = 0; i < fragment.Values.Count; i++)
        {
            var value = fragment.Values[i];
            if (value.Path.Kind == NodeKind.Element && wanted.Contains(value.Path.Canonical))
                elements.Add(i, (new(), false));
            else if (value.Path.Kind == NodeKind.Attribute && wanted.Contains(value.Path.Canonical))
                Add(value.Path.Canonical, value.Text!, value.Limited, false);
            else if (value.Path.Kind is NodeKind.Text or NodeKind.Whitespace or NodeKind.CData &&
                elements.TryGetValue(value.Parent, out var element))
            {
                element.Text.Append(value.Text);
                if (value.Limited) elements[value.Parent] = (element.Text, true);
            }
        }
        foreach (var (index, value) in elements)
        {
            var node = fragment.Values[index];
            Add(node.Path.Canonical, value.Text.ToString(), value.Truncated, node.BoundaryLimited);
        }
        return result;

        void Add(string path, string value, bool truncated, bool boundaryLimited)
        {
            if (!result.TryGetValue(path, out var cell)) result[path] = cell = new();
            cell.Values.Add(value);
            cell.Truncated |= truncated;
            cell.BoundaryLimited |= boundaryLimited;
        }
    }

    internal static string Short(string text, int limit = 160)
    {
        if (text.Length <= limit) return text;
        if (char.IsHighSurrogate(text[limit - 1])) limit--;
        return text[..limit] + "…";
    }

    internal static string Reconstruct(ViewerFragment fragment)
    {
        if (fragment.Values.Count == 0) return "";
        if (fragment.Values[0].Path.Kind != NodeKind.Element) return fragment.Values[0].Text ?? "";
        var elements = new Dictionary<int, XElement>();
        for (int i = 0; i < fragment.Values.Count; i++)
        {
            var value = fragment.Values[i];
            var path = value.Path;
            var parent = elements.GetValueOrDefault(value.Parent);
            switch (path.Kind)
            {
                case NodeKind.Element:
                    var element = new XElement(XName.Get(path.LocalName, path.NamespaceUri));
                    parent?.Add(element);
                    elements.Add(i, element);
                    break;
                case NodeKind.Attribute:
                    parent?.Add(new XAttribute(XName.Get(path.LocalName, path.NamespaceUri), value.Text!));
                    break;
                case NodeKind.Namespace when !value.Limited && path.LocalName != "xml":
                    parent?.Add(new XAttribute(path.LocalName == "xmlns" ? XName.Get("xmlns") : XNamespace.Xmlns + path.LocalName, value.Text!));
                    break;
                case NodeKind.Text or NodeKind.Whitespace:
                    parent?.Add(new XText(value.Text!));
                    break;
                case NodeKind.CData:
                    parent?.Add(new XCData(value.Text!));
                    break;
                case NodeKind.Comment when !value.Limited:
                    parent?.Add(new XComment(value.Text!));
                    break;
                case NodeKind.Instruction when !value.Limited:
                    parent?.Add(new XProcessingInstruction(path.LocalName, value.Text!));
                    break;
            }
        }
        var text = new StringBuilder();
        using (var writer = XmlWriter.Create(text, new() { Indent = true, OmitXmlDeclaration = true, NewLineHandling = NewLineHandling.Entitize }))
            elements[0].WriteTo(writer);
        return text.ToString();
    }
}
