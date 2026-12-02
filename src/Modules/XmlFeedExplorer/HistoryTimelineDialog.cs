using RadimHub.Controls;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static RadimHub.Modules.XmlFeedExplorer.MappingPresentation;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed record HistoryTimelinePreferences(Guid[] Feeds,HistoryIdentity Identity,HistoryValueOptions Values);
internal sealed record HistoryProductSeed(Guid Feed,Guid Field,string Identity,Guid[]? Feeds=null);

internal static class HistoryTimelineDialog
{
    internal static HistoryTimelineRequest? Select(Control owner,FeedLibrary library,SemanticSchema schema,HistoryTimelinePreferences? prefs,
        HistoryTimelineRequest? last,HistoryProductSeed? seed,bool dark,Func<Form,DialogResult> show)
    {
        using var window=ExplorerUi.Dialog(owner,"Rozsah časové historie",new(1030,640));
        window.Name="HistoryTimelineWindow";
        ExplorerUi.FitDialog(window,owner,new(850,565));
        var options=new HistoryValueSettings("HistoryTimeline",schema,prefs?.Values);
        var tabs=MappingTabs("HistoryTimelineSettings","Rozsah a pravidla časové historie");
        var choices=new CheckedListBox {Name="HistoryTimelineFeeds",AccessibleName="Samostatné řady feedů",Dock=DockStyle.Fill,CheckOnClick=true,IntegralHeight=false};
        var selectedFeeds=seed is {} s?s.Feeds??[s.Feed]:prefs?.Feeds??library.Feeds.Take(1).Select(f=>f.Id).ToArray();
        foreach(var item in library.Feeds.OrderBy(x=>x.Name,StringComparer.CurrentCulture))
            choices.Items.Add(new Option<Guid>(item.Id,item.Name),selectedFeeds.Contains(item.Id));
        var optionsById=new Guid?[]{null}.Concat(schema.Fields.Where(x=>x.Type==Interpretation.Text).Select(x=>(Guid?)x.Id)).ToArray();
        var defaults=seed is {} suggested?[suggested.Field]:prefs?.Identity.Fields??schema.Fields.Where(f=>f.Key=="gtin" && !f.Archived).Select(f=>f.Id).ToArray();
        var keys=new FluentComboBox[4];
        var product=new FluentTextBox[4];
        var panel=ExplorerUi.FormFields();
        var pairs=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=5,AutoSize=true,Margin=new(0,0,0,6)};
        pairs.ColumnStyles.Add(new(SizeType.Percent,48));pairs.ColumnStyles.Add(new(SizeType.Percent,52));
        pairs.Controls.Add(ExplorerUi.Label("Složky klíče v pořadí"),0,0);
        pairs.Controls.Add(ExplorerUi.Label("Přesné původní hodnoty"),1,0);
        for(int i=0;i<4;i++)
        {
            keys[i]=Options($"HistoryTimelineKey{i+1}",$"Složka klíče {i+1}",optionsById,i<defaults.Length?defaults[i]:null,
                id=>id==null?"Bez pole":schema.Fields.First(x=>x.Id==id).Name);
            product[i]=ExplorerUi.TextBox($"HistoryTimelineProduct{i+1}",seed!=null?i==0?seed.Identity:null:last?.Product.ElementAtOrDefault(i),512);
            product[i].AccessibleName=$"Hodnota složky {i+1}";product[i].Dock=DockStyle.Top;
            pairs.Controls.Add(keys[i],0,i+1);pairs.Controls.Add(product[i],1,i+1);
            var box=keys[i];var input=product[i];
            void Enable()=>input.Enabled=(box.SelectedItem as Option<Guid?>)?.Value!=null;
            box.SelectedIndexChanged+=(_,_)=>Enable();Enable();
        }
        var ignore=Check("HistoryTimelineIgnoreCase","Ignorovat velikost písmen",seed==null && prefs?.Identity.IgnoreCase==true);
        var trim=Check("HistoryTimelineTrim","Oříznout okrajové mezery",seed==null && prefs?.Identity.Trim==true);
        var conditional=Check("HistoryTimelineConditional","Povolit podmíněnou shodu klíče",seed==null && prefs?.Identity.AllowConditional==true);
        var flags=ExplorerUi.Actions();flags.Controls.AddRange([ignore,trim,conditional]);
        // Produkt předaný z karty si nese období, které karta zobrazovala.
        var from=Date("HistoryTimelineFrom",seed!=null?ProductHistory.DefaultStart:last?.From);
        var through=Date("HistoryTimelineThrough",seed!=null?null:last?.Through);
        ExplorerUi.Field(panel,"Akvizice od",from);ExplorerUi.Field(panel,"Akvizice do",through);
        var columns=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1};
        columns.ColumnStyles.Add(new(SizeType.Percent,32));columns.ColumnStyles.Add(new(SizeType.Percent,68));
        columns.Controls.Add(ExplorerUi.Rows((ExplorerUi.Label("Feedy · nejvýše čtyři"),false),(choices,true)),0,0);
        var entry=ExplorerUi.Rows((pairs,false),(flags,false),(panel,false),(ExplorerUi.Label(
            "Zaškrtnuté datum omezuje akvizice. Každý feed má vlastní řadu."),false));
        entry.Padding=new(12,0,0,0);columns.Controls.Add(entry,1,0);
        tabs.TabPages.Add(ExplorerUi.Tab("Produkt, feedy a období",columns));
        options.AddTabs(tabs);
        var status=ExplorerUi.Label(seed==null?"":"Identita byla převzata z vybraného záznamu. Potvrďte její rozsah.");
        var actions=ExplorerUi.Actions();
        HistoryTimelineRequest? selection=null;
        window.AcceptButton=HistorySection.Add(actions,"Použít výběr","HistoryTimelineAccept",130,Save,true);
        window.CancelButton=HistorySection.Add(actions,"Zavřít","HistoryTimelineClose",85,window.Close);
        window.Controls.Add(ExplorerUi.Rows((tabs,true),(status,false),(actions,false)));
        ExplorerUi.Theme(window,dark);
        return show(window)==DialogResult.OK?selection:null;

        void Save()
        {
            var feeds=choices.CheckedItems.Cast<Option<Guid>>().Select(x=>x.Value).ToArray();
            var parts=keys.Select((k,i)=>(Key:(k.SelectedItem as Option<Guid?>)?.Value,Match:product[i].Text)).Where(x=>x.Key!=null).ToArray();
            var fields=parts.Select(x=>x.Key!.Value).ToArray();
            var values=options.Read();
            if(feeds.Length is <1 or >HistoryTimeline.FeedLimit || parts.Length==0 || fields.Distinct().Count()!=fields.Length ||
                parts.Any(p=>string.IsNullOrWhiteSpace(p.Match)) || values==null || from.Checked && through.Checked && from.Value.Date>through.Value.Date)
            {
                status.Text="Vyberte 1 až 4 feedy, vyplňte hodnoty různých polí klíče, nastavte platné období a 1 až 12 sledovaných polí.";
                return;
            }
            var start=from.Checked?new DateTimeOffset(from.Value.Date):(DateTimeOffset?)null;
            var end=through.Checked?new DateTimeOffset(through.Value.Date.AddDays(1)).AddTicks(-1):(DateTimeOffset?)null;
            selection=new(feeds,new(fields,ignore.Checked,trim.Checked,conditional.Checked),parts.Select(x=>x.Match).ToArray(),start,end,values);
            window.DialogResult=DialogResult.OK;
        }
    }

    private static DateTimePicker Date(string name,DateTimeOffset? value)=>new()
    {
        Name=name,Format=DateTimePickerFormat.Short,ShowCheckBox=true,Value=value?.LocalDateTime??DateTime.Today,Checked=value!=null
    };
}
