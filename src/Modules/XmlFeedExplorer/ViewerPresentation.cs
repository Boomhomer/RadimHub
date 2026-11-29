using System.Text;
using System.Xml;
using System.Xml.Linq;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

namespace RadimHub.Modules.XmlFeedExplorer;

internal static class ViewerPresentation
{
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

    internal static Dictionary<string, List<string>> Values(ViewerFragment fragment, HashSet<string> wanted)
    {
        var result = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var elements = new Dictionary<int, StringBuilder>();
        for (int i = 0; i < fragment.Values.Count; i++)
        {
            var value = fragment.Values[i];
            if (value.Path.Kind == NodeKind.Element && wanted.Contains(value.Path.Canonical))
                elements.Add(i, new());
            else if (value.Path.Kind == NodeKind.Attribute && wanted.Contains(value.Path.Canonical))
                Add(value.Path.Canonical, value.Text!);
            else if (value.Path.Kind is NodeKind.Text or NodeKind.Whitespace or NodeKind.CData &&
                elements.TryGetValue(value.Parent, out var element))
                element.Append(value.Text);
        }
        foreach (var (index, value) in elements) Add(fragment.Values[index].Path.Canonical, value.ToString());
        return result;

        void Add(string path, string value)
        {
            if (!result.TryGetValue(path, out var list)) result[path] = list = [];
            list.Add(value);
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
