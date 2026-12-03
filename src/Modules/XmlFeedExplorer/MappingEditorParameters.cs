using RadimHub.Controls;
using RadimHub.XmlProcessing;
using static RadimHub.Modules.XmlFeedExplorer.MappingPresentation;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed partial class MappingEditor
{
    private static bool IsParameterTarget(Target target) => target.Field?.Key=="parameters" &&
        target.Field.Category==ProductParameterLimits.Category && target.Field.Type==Interpretation.Text && target.Field.Multiple;

    private void EditParameters(Target target,PathStatistics? source=null)
    {
        if (_recordPath.Length==0 || !IsParameterTarget(target)) return;
        if (source!=null && target.Binding is { Parameters:null } && !Confirm(this,
            "Nahradit anonymní vazbu v tomto konceptu pojmenovanými parametry?", "Produktové parametry")) return;
        var namespaces=new Dictionary<string,string>(_namespaces,StringComparer.Ordinal);
        var items=target.Binding?.Parameters?.ToList()??[];
        var owner=DefaultBinding(target.Field!,".") with {Overflow=null};
        using var dialog=ExplorerUi.Dialog(this,"Produktové parametry",new(890,510));
        dialog.Name="MappingProductParameters";
        var grid=new ExplorerGrid<ProductParameter>("MappingParameterRows","Pojmenované parametry",p=>p.Binding.FieldId,
            [new("Název",218,p=>p.Binding.Name),new("Relativní selektor",232,p=>p.Binding.Selector),
             new("Typ",100,p=>Type(p.Binding.Type)),new("Jednotka",82,p=>p.Unit),
             new("Identita porovnání",155,p=>p.ComparisonKey)]);
        grid.MultiSelect=false;
        var status=ExplorerUi.Label("");
        var tools=ExplorerUi.Actions();
        bool editable=CanEdit, changed=false;
        void Present(Guid? selected=null)
        {
            grid.SetRows(items.ToArray());
            if(selected is Guid id) grid.SelectId(id);
            status.Text=$"{items.Count}/{ProductParameterLimits.Definitions} parametrů";
        }

        void Edit(ProductParameter? current,PathStatistics? node)
        {
            if(current==null && items.Count>=ProductParameterLimits.Definitions)
            {
                status.Text="Kolekce dosáhla limitu parametrů.";
                return;
            }
            try
            {
                var aliases=new Dictionary<string,string>(namespaces,StringComparer.Ordinal);
                var draft=current??new(new MappingField(Guid.NewGuid(),ParameterName(node?.Path.LocalName),
                    node==null?"":RelativeSelector(node,aliases),Maximum:ProductParameterLimits.ValuesPerParameter,
                    CountLimit:ProductParameterLimits.ValuesPerParameter,ValueLimit:ProductParameterLimits.ValueCharacters)
                    {Overflow=OverflowPolicy.Omit});
                var settings=new ParameterBindingSettings(draft);
                var binding=ChooseBinding(draft.Binding,null,aliases,node,!editable,settings,dialog);
                if(binding==null) return;
                var next=settings.Parameter with { Binding=binding };
                if(items.Any(p=>p.Binding.FieldId!=binding.FieldId && next.ComparisonKey.Length>0 && next.ComparisonKey==p.ComparisonKey))
                {
                    status.Text="Identita porovnání už je použita u jiného parametru.";
                    return;
                }
                if(current==null) items.Add(next);
                else items[items.IndexOf(current)]=next;
                namespaces=aliases;
                changed=true;
                Present(binding.FieldId);
            }
            catch(Exception error) { status.Text=Error(error); }
        }

        void Move(int delta)
        {
            if(grid.SelectedItems.FirstOrDefault() is not { } item) return;
            int from=items.IndexOf(item), to=from+delta;
            if(to<0 || to>=items.Count) return;
            (items[from],items[to])=(items[to],items[from]);
            changed=true;
            Present(item.Binding.FieldId);
        }

        void Selected()
        {
            if(grid.SelectedItems.FirstOrDefault() is { } item) Edit(item,null);
        }
        grid.CellDoubleClick+=(_,e)=>{if(e.RowIndex>=0) Selected();};
        if(editable)
        {
            Action(tools,"Přidat…","MappingParameterAdd",82,()=>Edit(null,
                _xmlTree.SelectedPath is { } node && CanAssign(node)?node:null));
            Action(tools,"Upravit","MappingParameterEdit",80,Selected);
            Action(tools,"Odebrat","MappingParameterRemove",80,()=>
            {
                if(grid.SelectedItems.FirstOrDefault() is not { } item) return;
                items.Remove(item);
                changed=true;
                Present();
            });
            Action(tools,"↑","MappingParameterUp",35,()=>Move(-1));
            Action(tools,"↓","MappingParameterDown",35,()=>Move(1));
            Action(tools,"Použít kolekci","MappingParameterApply",115,()=>
            {
                if(!changed) {dialog.DialogResult=DialogResult.Cancel;return;}
                try
                {
                    var fields=_bindings.Values.Where(b=>b.FieldId!=target.Id);
                    if(items.Count>0) fields=fields.Append(owner with {Parameters=items.ToArray()});
                    _=MappingRules.FieldPaths(new(_recordPath,namespaces,fields.ToArray()));
                    dialog.DialogResult=DialogResult.OK;
                }
                catch(Exception error) {status.Text=Error(error);}
            },primary:true);
        }
        Action(tools,"Zavřít","MappingParameterClose",78,dialog.Close);
        dialog.Controls.Add(ExplorerUi.Rows((grid,true),(status,false),(tools,false)));
        ExplorerUi.Theme(dialog,_dark);
        grid.UseTheme(_dark);
        Present();
        if(source!=null) dialog.Shown+=(_,_)=>dialog.BeginInvoke(()=>Edit(null,source));
        if(dialog.ShowDialog(this)!=DialogResult.OK || !editable) return;
        if(items.Count>0) SetBinding(owner with {Parameters=items.ToArray()},namespaces);
        else
        {
            _bindings.Remove(target.Id);
            ShowSuggestions();
            Changed();
            _targets.SelectId(target.Id);
        }
    }

    private static string ParameterName(string? source)
    {
        if(string.IsNullOrEmpty(source)) return "Parametr";
        var name=System.Text.RegularExpressions.Regex.Replace(source.Replace('_',' ').Replace('-',' '),
            @"(?<=[\p{Ll}\p{Nd}])(?=\p{Lu})"," ");
        return ViewerPresentation.Short(name,ProductParameterLimits.NameCharacters-1);
    }

    private sealed class ParameterBindingSettings(ProductParameter value)
    {
        public ProductParameter Parameter {get;set;}=value;
    }

    private UnitNormalization? EditParameterUnits(Control owner,UnitTarget target,UnitNormalization? current,
        Dictionary<string,string> namespaces,bool readOnly)
    {
        using var dialog=ExplorerUi.Dialog(owner,"Normalizace parametru",new(760,605));
        dialog.Name="MappingParameterUnits";
        var pane=new UnitBindingPane(target,current,_dark,readOnly,()=>
            _xmlTree.SelectedPath is { } path && CanAssign(path)?RelativeSelector(path,namespaces):null);
        var actions=ExplorerUi.Actions();
        if(!readOnly) Action(actions,"Použít","MappingParameterUnitsApply",86,()=>dialog.DialogResult=DialogResult.OK,primary:true);
        Action(actions,"Zavřít","MappingParameterUnitsClose",80,dialog.Close);
        dialog.Controls.Add(ExplorerUi.Rows((pane,true),(actions,false)));
        ExplorerUi.Theme(dialog,_dark);
        return dialog.ShowDialog(owner)==DialogResult.OK?pane.Read():current;
    }
}
