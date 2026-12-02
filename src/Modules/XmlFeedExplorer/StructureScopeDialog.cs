using RadimHub.Controls;
using RadimHub.XmlFeeds;
using static RadimHub.Modules.XmlFeedExplorer.MappingPresentation;

namespace RadimHub.Modules.XmlFeedExplorer;

internal static class StructureScopeDialog
{
    internal static StructureMonitorQuery? Show(Control owner,IReadOnlyDictionary<Guid,string> feeds,IReadOnlyList<FeedGroup> groups,
        StructureMonitorQuery selected,bool dark,Func<Form,DialogResult> show)
    {
        using var form=ExplorerUi.Dialog(owner,"Rozsah strukturálního monitoringu",new(815,565));
        form.Name="StructureScopeWindow";
        var scope=selected.Scope;
        var all=Check("StructureAllFeeds","Všechny feedy",scope is null or {All:true});
        var byFeed=MakeList("StructureFeedChoices","Jednotlivé feedy",feeds.OrderBy(x=>x.Value,StringComparer.CurrentCulture)
            .Select(x=>(x.Key,x.Value)),scope?.Feeds);
        var byGroup=MakeList("StructureGroupChoices","Skupiny feedů",groups.OrderBy(x=>x.Name,StringComparer.CurrentCulture)
            .Select(x=>(x.Id,x.Name)),scope?.Groups);
        var split=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=Padding.Empty};
        split.ColumnStyles.Add(new(SizeType.Percent,50));split.ColumnStyles.Add(new(SizeType.Percent,50));
        split.Controls.Add(ExplorerUi.Rows((ExplorerUi.Label("Jednotlivé feedy"),false),(byFeed,true)),0,0);
        split.Controls.Add(ExplorerUi.Rows((ExplorerUi.Label("Skupiny feedů"),false),(byGroup,true)),1,0);
        void Enable()=>byFeed.Enabled=byGroup.Enabled=!all.Checked;
        all.CheckedChanged+=(_,_)=>Enable();
        Enable();
        var dates=ExplorerUi.FormFields();
        var from=Date("StructureFrom",selected.From);
        var to=Date("StructureTo",selected.To);
        ExplorerUi.Field(dates,"Pozorováno od",from);
        ExplorerUi.Field(dates,"Pozorováno do včetně",to);
        var footer=ExplorerUi.Actions();
        var save=MappingButton("Použít rozsah","StructureScopeSave",114,true);
        var cancel=MappingButton("Zrušit","StructureScopeCancel",76);
        cancel.DialogResult=DialogResult.Cancel;
        footer.Controls.AddRange([save,cancel]);
        var status=ExplorerUi.Label("Zaškrtnuté datum omezí období podle dne pozorování.");
        StructureMonitorQuery? value=null;
        save.Click+=(_,_)=>
        {
            var selectedFeeds=Checked(byFeed);
            var selectedGroups=Checked(byGroup);
            if(!all.Checked && (selectedFeeds.Length+selectedGroups.Length==0 || selectedFeeds.Length>128 || selectedGroups.Length>128))
            {status.Text="Vyberte feed nebo skupinu. Limit je 128 samostatně vybraných feedů a skupin každého typu.";return;}
            if(from.Checked && to.Checked && from.Value.Date>to.Value.Date)
            {status.Text="Začátek období musí být nejpozději v poslední den.";return;}
            var start=from.Checked?Local(from.Value.Date):null;
            var end=to.Checked?Local(to.Value.Date.AddDays(1).AddTicks(-1)):null;
            value=selected with {Scope=all.Checked?null:new(selectedFeeds,selectedGroups),From=start,To=end};
            form.DialogResult=DialogResult.OK;
        };
        form.Controls.Add(ExplorerUi.Rows((all,false),(split,true),(dates,false),(status,false),(footer,false)));
        form.AcceptButton=save;form.CancelButton=cancel;
        ExplorerUi.Theme(form,dark);
        var colors=ControlTokens.For(dark);
        foreach(var box in new[]{byFeed,byGroup}) {box.BackColor=colors.Panel;box.ForeColor=colors.Text;}
        return show(form)==DialogResult.OK?value:null;
    }

    private static DateTimeOffset? Local(DateTime date)=>new(date,TimeZoneInfo.Local.GetUtcOffset(date));
    private static DateTimePicker Date(string name,DateTimeOffset? selected)=>new()
    {
        Name=name,Format=DateTimePickerFormat.Short,ShowCheckBox=true,
        Value=selected?.LocalDateTime.Date??DateTime.Today,Checked=selected!=null
    };
    private static CheckedListBox MakeList(string name,string label,IEnumerable<(Guid Id,string Name)> choices,Guid[]? selected)
    {
        var control=new CheckedListBox {Name=name,AccessibleName=label,Dock=DockStyle.Fill,CheckOnClick=true,IntegralHeight=false};
        foreach(var entry in choices) control.Items.Add(new Option<Guid>(entry.Id,entry.Name),selected?.Contains(entry.Id)==true);
        return control;
    }

    private static Guid[] Checked(CheckedListBox box)=>box.CheckedItems.Cast<Option<Guid>>().Select(x=>x.Value).ToArray();
}
