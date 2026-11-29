using System.Globalization;
using System.Text;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

namespace RadimHub.Modules.XmlFeedExplorer;

internal static class SearchPresentation
{
    internal static string Mode(MatchMode value) => value switch
    {
        MatchMode.Prefix => "Začátek hodnoty", MatchMode.Substring => "Podřetězec · trigram",
        MatchMode.Words => "Fulltext · všechna slova", MatchMode.Phrase => "Fulltext · fráze",
        MatchMode.WordPrefix => "Fulltext · začátky slov", _ => "Přesná shoda"
    };

    internal static string Coverage(SearchCoverageKind value) => value switch
    {
        SearchCoverageKind.NoIndex => "Bez aktivního indexu",
        SearchCoverageKind.StructureOnly => "Pouze strukturální index",
        SearchCoverageKind.IncompatibleMode => "Index nepodporuje sémantické hodnoty",
        SearchCoverageKind.NoTrigram => "Chybí trigramový index",
        SearchCoverageKind.MissingFieldOrPath => "Pole nebo cesta v indexu chybí",
        SearchCoverageKind.PartialFields => "Prohledána jen část polí",
        _ => "Prohledatelný"
    };

    internal static string Error(Exception error) => error switch
    {
        TimeoutException => "Vypršel časový limit. Pokračujte novým vyhledáním nebo opakujte načtení stránky.",
        {Message:"SearchExpiredRepeatSearch" or "DetailMissingRepeatSearch" or "ValueMissingRepeatSearch"} =>
            "Výsledková relace nebo její data již nejsou dostupná. Vyhledejte znovu.",
        {Message:"FeedScopeBudget"} => "Rozsah může zahrnovat nejvýše 4 096 feedů.",
        {Message:"SubstringRequiresTrigramAndThreeCharacters"} => "Podřetězec musí mít alespoň tři znaky a vyžaduje trigramový index.",
        {Message:"DetailByteBudget"} => "Indexový výřez překročil rozpočet detailu.",
        {Message:"ImageFormat"} or ArgumentException => "Zkontrolujte parametry operace nebo formát obrázku.",
        _ => "Operaci se nepodařilo dokončit."
    };

    internal static string ExpandedPath(string canonical)
    {
        if (canonical.Length==0) return "—";
        var remaining=canonical.AsSpan();
        var result=new StringBuilder();
        while(remaining.Length>0 && remaining[0]=='/')
        {
            remaining=remaining[1..];
            int colon=remaining.IndexOf(':');
            if(colon<1) return canonical;
            string kind=remaining[..colon].ToString();
            remaining=remaining[(colon+1)..];
            if(!Component(ref remaining,out var uri) || !Component(ref remaining,out var name)) return canonical;
            result.Append('/');
            if(kind=="Attribute") result.Append('@');
            if(uri.Length>0) result.Append("Q{").Append(uri).Append('}');
            result.Append(name.Length==0?kind:name);
        }
        return remaining.IsEmpty ? result.ToString() : canonical;

        static bool Component(ref ReadOnlySpan<char> span,out string value)
        {
            value="";
            int colon=span.IndexOf(':');
            if(colon<=0 || !int.TryParse(span[..colon],NumberStyles.None,CultureInfo.InvariantCulture,out int size) ||
                size>span.Length-colon-1) return false;
            value=span.Slice(colon+1,size).ToString();
            span=span[(colon+1+size)..];
            return true;
        }
    }

    internal static ViewerFragment Fragment(RecordDetail detail)
    {
        var stack=new Stack<int>();
        var values=new List<ViewerValue>();
        bool limited=detail.Limited;
        foreach(var item in detail.Events)
        {
            if (!detail.Paths.TryGetValue(item.Path,out var path)) continue;
            if (item.Closing)
            {
                if(stack.TryPeek(out int open) && values[open].Path==path) stack.Pop();
                continue;
            }
            string expected=MappingRules.ParentPath(path);
            while(stack.TryPeek(out int openParent) && values[openParent].Path.Canonical!=expected)
            {
                stack.Pop();
                limited=true;
            }
            int parent=stack.TryPeek(out int current)?current:-1;
            if(path.Kind==NodeKind.Element)
            {
                stack.Push(values.Count);
                values.Add(new(path,parent,null,false));
            }
            else if(item.Text!=null) values.Add(new(path,parent,item.Text,detail.Limited));
        }
        return new(detail.Occurrence,values,limited || stack.Count!=0);
    }

    // The same normalized-prefix rule as guarded report exports. TSV also forbids structural control characters.
    internal static string Tsv(IEnumerable<IEnumerable<string>> rows)
    {
        var result=new StringBuilder();
        foreach(var row in rows)
        {
            if(result.Length>0) result.AppendLine();
            bool first=true;
            foreach(string value in row)
            {
                if (!first) result.Append('\t');
                first=false;
                string normalized=value.Normalize(NormalizationForm.FormKC);
                var leading=normalized.EnumerateRunes().FirstOrDefault(r=>!Rune.IsWhiteSpace(r));
                bool risky=leading.Value is '=' or '+' or '-' or '@' ||
                    normalized.EnumerateRunes().Any(r=>Rune.GetUnicodeCategory(r) is UnicodeCategory.Control or UnicodeCategory.Format);
                if(risky) throw new InvalidDataException("Některá buňka obsahuje více řádků, řídicí znaky nebo možný vzorec. Zkopírujte ji samostatně jako text.");
                result.Append(value);
                if(result.Length>1_000_000) throw new InvalidDataException("Výběr překročil limit jednoho milionu znaků.");
            }
        }
        return result.ToString();
    }

    internal static void Copy(string text)
    {
        if(text.Length is >0 and <=1_000_000) Clipboard.SetText(text);
    }
}
