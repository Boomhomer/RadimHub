using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

namespace RadimHub.Modules.XmlFeedExplorer;

internal static class IndexedValuePresentation
{
    internal static string Display(string[] values,IndexedOmission[]? omitted=null)
    {
        var state=IndexedValueEvidence.State(values,omitted);
        if(state==IndexedValueState.Missing) return "—";
        var text=values.Select(value=>value.Length==0?"⟨prázdné⟩":value);
        return string.Join(" · ",text.Concat(omitted?.Select(Omission)??[]));
    }

    internal static string Omission(IndexedOmission item) => item.Stage==OverflowStage.Join
        ? $"⟨spojený výsledek vynechán · {item.Maximum:N0} / {item.Limit:N0} UTF-16⟩"
        : item.Count==1 ? $"⟨vynecháno · {item.Maximum:N0} / {item.Limit:N0} UTF-16⟩"
        : $"⟨vynecháno {item.Count:N0} · maximum {item.Maximum:N0} / {item.Limit:N0} UTF-16⟩";
}
