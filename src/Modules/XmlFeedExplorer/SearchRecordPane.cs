using RadimHub.Controls;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static RadimHub.Modules.XmlFeedExplorer.MappingPresentation;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed class SearchRecordPane : UserControl
{
    private readonly ExplorerOperations _operations;
    private readonly CancellationToken _lifetime;
    private readonly Func<string,CancellationToken,Task<byte[]>> _fetchImage=ProductImageSource.FetchAsync;
    private readonly Action<GenerationIdentity,string,long> _openViewer;
    private readonly FluentTabControl _tabs;
    private readonly Label _heading=ExplorerUi.Label("Vyberte výsledek");
    private readonly Label _status=ExplorerUi.Label("");
    private readonly Label _treeNote=ExplorerUi.Label("");
    private readonly Label _xmlNote=ExplorerUi.Label("Rekonstruovaný výřez indexu");
    private readonly TextBox _xml=new() {Name="SearchXmlText",Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,WordWrap=false,ScrollBars=ScrollBars.Both};
    private readonly TextBox _source=new() {Name="SearchOriginText",Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical};
    private readonly TreeView _tree=new() {Name="SearchOriginalTree",Dock=DockStyle.Fill,ShowNodeToolTips=true,HideSelection=false};
    private readonly ListBox _images=new() {Name="SearchImageUrls",Dock=DockStyle.Fill,HorizontalScrollbar=true};
    private readonly PictureBox _picture=new() {Name="SearchImagePreview",Dock=DockStyle.Fill,SizeMode=PictureBoxSizeMode.Zoom};
    private readonly ExplorerGrid<FieldRow> _fields;
    private readonly ExplorerGrid<ProductParameterValue> _parameters;
    private readonly TabPage _parameterPage;
    private readonly Control _cancelRead,_cancelImage;
    private readonly ProductHistoryPane? _history;
    private readonly TabPage? _historyPage;
    private Task _work=Task.CompletedTask,_imageWork=Task.CompletedTask;
    private CancellationTokenSource? _readCancel,_imageCancel;
    private long _version,_imageVersion;
    private bool _dark,_stopping,_xmlLimited;
    private BoundRecord? _selection;
    private RecordDetail? _detail;
    private SearchValuePage? _values;
    private Form? _zoom;
    private string? _loadedUrl;

    private sealed record BoundRecord(IndexSearch Session,SearchHit Hit,string Name,SemanticSchema Schema,FeedLibrary Library,SearchOrigin? Origin)
    {
        public SearchRecord Record=>new(Hit.Identity,Hit.Ordinal);
    }
    private sealed record FieldRow(Guid Id,string Group,string Name,SearchValue? Original,SearchValue? Interpreted,string Unit,string Status,
        IndexedOmission? Omission=null);
    private sealed record Picture(string Original,string Display)
    {
        public override string ToString()=>Display;
    }

    public SearchRecordPane(ExplorerOperations operations,CancellationToken lifetime,Action<GenerationIdentity,string,long> openViewer,
        bool expanded=false,Action<HistoryProductSeed>? openHistory=null)
    {
        _operations=operations;
        _lifetime=lifetime;
        _openViewer=openViewer;
        _tabs=MappingTabs("SearchRecordTabs","Detail výsledku",compact:!expanded);
        Name="SearchRecordDetail";
        AccessibleName="Detail vybraného záznamu";
        Dock=DockStyle.Fill;
        _fields=new("SearchDetailValues","Hodnoty záznamu",r=>r.Id,
        [
            new("Skupina",expanded?138:72,r=>r.Group), new("Pole",expanded?155:83,r=>r.Name),
            new(expanded?"Původní hodnota":"Původní",expanded?193:83,r=>FormatValue(r.Original,r.Omission,true)),
            new(expanded?"Interpretovaná hodnota":"Interpretovaná",expanded?193:106,r=>FormatValue(r.Interpreted,r.Omission,false)),
            new("Jednotka",expanded?102:91,r=>r.Unit), new("Stav",expanded?188:174,r=>r.Status)
        ]) {MultiSelect=false,SelectionMode=DataGridViewSelectionMode.CellSelect,ClipboardCopyMode=DataGridViewClipboardCopyMode.Disable};
        _fields.ColumnHeadersDefaultCellStyle.WrapMode=DataGridViewTriState.False;
        // Celou hodnotu otevře dvojklik nebo Enter, kopírování Ctrl+C; obojí je i v kontextové nabídce.
        _fields.AddCommands(new GridCommand("Celá vybraná hodnota…","SearchFullValue",()=>ShowValue(false),()=>_fields.CurrentCell!=null));
        _fields.AddCopy("SearchCopyValue",()=>ShowValue(true),"Kopírovat vybranou hodnotu");
        _fields.CellToolTipTextNeeded+=(_,e)=>
        {
            if(e.RowIndex>=0 && _fields.TryItemAt(e.RowIndex,out var field))
                e.ToolTipText=e.ColumnIndex switch
                {
                    2=>ViewerPresentation.Short(FormatValue(field.Original,field.Omission,true),320),
                    3=>ViewerPresentation.Short(FormatValue(field.Interpreted,field.Omission,false),320),
                    _=>$"{field.Group} · {field.Name} · {field.Status}"
                };
        };
        _fields.CellEnter+=(_,e)=>
        {
            if(e.RowIndex>=0 && _fields.TryItemAt(e.RowIndex,out var field))
                _status.Text=_selection?.Origin?.Revision is {} revision
                    ?(field.Status.Length==0?"":field.Status+" · ")+$"Revize r{revision.Number}":field.Status;
        };
        // Další hodnoty záznamu se dočtou při posunu na konec tabulky.
        GridPaging.LoadOnScroll(_fields,NextValues);
        _tabs.TabPages.Add(ExplorerUi.Tab(expanded?"Hodnoty":"Data",_fields));
        if(openHistory!=null)
        {
            // Produktová karta: historie se načte sama při otevření záložky, Analýza zůstává pro upřesnění.
            _history=new(operations,lifetime,openHistory);
            _historyPage=ExplorerUi.Tab("Historie",_history);
            _tabs.TabPages.Add(_historyPage);
            _tabs.SelectedIndexChanged+=(_,_)=>_history.Activate(_tabs.SelectedTab==_historyPage);
        }
        _tree.AfterSelect+=(_,e)=>{ if(e.Node!=null) _status.Text=NodeStatus(e.Node); };
        _tree.NodeMouseClick+=(_,e)=>{ if(e.Button==MouseButtons.Right) _tree.SelectedNode=e.Node; };
        _tree.ContextMenuStrip=new ContextMenuStrip();
        _tree.ContextMenuStrip.Items.Add("Kopírovat uzel",null,(_,_)=>CopyNode());
        _tree.KeyDown+=(_,e)=>{ if(e.Control && e.KeyCode==Keys.C) { e.SuppressKeyPress=true; CopyNode(); } };
        _tabs.TabPages.Add(ExplorerUi.Tab(expanded?"Struktura":"Uzly",ExplorerUi.Rows((_treeNote,false),(_tree,true))));
        var xml=ExplorerUi.Actions();
        Action(xml,"Načíst ze snapshotu…","SearchReadXml",162,ReadSourceXml);
        Action(xml,"Otevřít v prohlížeči","SearchOpenViewer",161,OpenViewer);
        Action(xml,"Kopírovat XML","SearchCopyXml",112,CopyXml);
        _xml.ContextMenuStrip=new ContextMenuStrip();
        _xml.ContextMenuStrip.Items.Add("Kopírovat XML",null,(_,_)=>CopyXml());
        _xml.KeyDown+=(_,e)=>{if(e.Control && e.KeyCode==Keys.C) { e.SuppressKeyPress=true; CopyXml(); }};
        _tabs.TabPages.Add(ExplorerUi.Tab("XML",ExplorerUi.Rows((_xmlNote,false),(_xml,true),(xml,false))));
        var pictures=ExplorerUi.Actions();
        Action(pictures,"Správce obrázků…","SearchRecordManageImages",138,()=>
        {
            if(_selection is not {} selected)return;
            Run(async token=>
            {
                var snapshot=await Task.Run(()=>ProductImageSnapshots.FromSearch(selected.Session,selected.Schema,selected.Library,
                    [(selected.Record,selected.Hit.ValueOmitted || selected.Hit.PathOmitted)],null,token),token);
                await ProductImageManager.Show(this,_operations,snapshot,_dark,token);
            });
        });
        Action(pictures,"Načíst náhled","SearchLoadImage",112,()=>LoadImage(),true);
        Action(pictures,"Otevřít obrázek","SearchOpenImageUrl",112,()=>LoadImage(open:true));
        Action(pictures,"Kopírovat URL","SearchCopyImageUrl",114,CopyImageUrl);
        Action(pictures,"‹","SearchPreviousImage",30,()=>MoveImage(-1));
        Action(pictures,"›","SearchNextImage",30,()=>MoveImage(1));
        _cancelImage=Action(pictures,"Zrušit","SearchCancelImage",69,()=>_imageCancel?.Cancel());
        var imageLayout=new ExplorerSplit("SearchImages",Orientation.Horizontal,70,68,29);
        imageLayout.SetLayout(null);
        imageLayout.Panel1.Controls.Add(_images); imageLayout.Panel2.Controls.Add(_picture);
        _images.SelectedIndexChanged+=(_,_)=>ClearImage();
        _picture.DoubleClick+=(_,_)=>ZoomImage();
        _tabs.TabPages.Add(ExplorerUi.Tab("Obrázky",ExplorerUi.Rows((imageLayout,true),(pictures,false))));
        _tabs.TabPages.Add(ExplorerUi.Tab("Zdroj",_source));
        _parameters=new("SearchProductParameters","Pojmenované produktové parametry",p=>p.Id,
            [new("Parametr",155,p=>p.Name),new("Hodnota",145,ParameterResult),
             new("Jednotka",90,p=>p.Unit),new("Původní hodnota",163,p=>ParameterValues(p.Original,IndexedValueEvidence.Select(p.Omissions,true))),
             new("Typ",105,p=>Type(p.Type)),new("Diagnostika",164,p=>string.Join(" · ",p.Issues.Select(Diagnostic)))]);
        _parameters.MultiSelect=false;
        _parameters.CellToolTipTextNeeded+=(_,e)=>
        {
            if(_parameters.TryItemAt(e.RowIndex,out var item))
                e.ToolTipText=CanonicalDisplay(item.Path);
        };
        _parameters.AddCommands(new GridCommand("Detail parametru…","SearchParameterDetail",
            ()=>{if(HistorySection.Current(_parameters) is {} item) ShowParameter(item);},()=>HistorySection.Current(_parameters)!=null));
        _parameterPage=ExplorerUi.Tab("Parametry",_parameters);
        var bottom=ExplorerUi.Actions();
        _cancelRead=Action(bottom,"Zrušit čtení","SearchCancelDetail",99,()=>_readCancel?.Cancel());
        bottom.Controls.Add(_status);
        Controls.Add(ExplorerUi.Rows((_heading,false),(_tabs,true),(bottom,false)));
        Resize+=(_,_)=>{ var width=new Size(Math.Max(200,Width-15),0); _status.MaximumSize=width; _heading.MaximumSize=width;
            _treeNote.MaximumSize=new(Math.Max(150,Width-30),0); };
        Blank();
        ShowRunning();
    }

    public void UseTheme(bool dark)
    {
        _dark=dark;
        ExplorerUi.Theme(this,dark);
        var palette=ControlTokens.For(dark);
        _fields.UseTheme(dark);
        _parameters.UseTheme(dark);
        ExplorerUi.Theme(_parameterPage,dark);
        _tree.BackColor=palette.Panel; _tree.ForeColor=palette.Text;
        _picture.BackColor=palette.Panel;
        _history?.UseTheme(dark);
    }

    public void ShowRecord(IndexSearch session,SearchHit hit,string name,SemanticSchema schema,FeedLibrary library)
    {
        if(_stopping || (_selection?.Session==session && _selection.Hit==hit)) return;
        var pending=Clear();
        var selected=new BoundRecord(session,hit,name,schema,library,null);
        _selection=selected;
        _heading.Text=$"{name} · záznam {hit.Occurrence:N0}";
        Run(async token=>
        {
            await pending;
            var result=await Task.Run(()=>(session.OpenDetail(hit.Identity,hit.Ordinal,token),
                session.RecordValues(selected.Record,cancellation:token),session.Origin(hit.Identity,token),
                session.RecordParameters(selected.Record,token)),token);
            token.ThrowIfCancellationRequested();
            selected=selected with {Origin=result.Item3};
            _selection=selected;
            if(_history!=null && HistoryKey(selected) is Guid key)
                _history.SetProduct(new(selected.Record.Identity.FeedId,key,ct=>selected.Session.ReadHistoryRecordKey(selected.Record,key,ct),selected.Library));
            else _history?.SetProduct(null,"Záznam nemá namapovaný EAN / GTIN, historii produktu nelze načíst.");
            _detail=result.Item1;
            _values=result.Item2;
            var fragment=SearchPresentation.Fragment(_detail);
            PresentStructure(fragment);
            PresentValues(selected,result.Item2);
            _parameters.SetRows(result.Item4?.Values??[]);
            if(result.Item4!=null && !_tabs.TabPages.Contains(_parameterPage)) _tabs.TabPages.Add(_parameterPage);
            PresentSource(selected,result.Item1);
            _status.Text=result.Item2.More?"Další hodnoty se načtou při posunu.":"";
        });
    }

    public Task Clear()
    {
        _version++;
        _readCancel?.Cancel();
        _readCancel=null;
        ClearImage();
        _selection=null;
        _detail=null;
        _values=null;
        if(!IsDisposed) Blank();
        return Task.WhenAll(_work,_imageWork);
    }

    public Task StopAsync()
    {
        _stopping=true;
        _zoom?.Close();
        return Task.WhenAll(Clear(),_history?.StopAsync()??Task.CompletedTask);
    }

    private void Blank()
    {
        _heading.Text="Vyberte výsledek";
        _status.Text="";
        _fields.SetRows([]);
        _parameters.SetRows([]);
        _tabs.TabPages.Remove(_parameterPage);
        _treeNote.Text="";
        _xmlNote.Text="Rekonstruovaný výřez indexu";
        _xml.Clear(); _source.Clear(); _tree.Nodes.Clear(); _images.Items.Clear();
        _history?.SetProduct(null);
    }

    private static string ParameterValues(string[] values,IndexedOmission[]? omissions=null) =>
        IndexedValuePresentation.Display(values,omissions);

    private static string ParameterResult(ProductParameterValue item) => item.Interpreted.Length>0 || item.Omissions is {Length:>0}
        ? ParameterValues(item.Interpreted,item.Omissions) : item.Original.Length==0 ? "— chybí" :
            item.Issues.Any(i=>i!="ParameterUnitUnverified") ? "— bez výsledku" : "— prázdná, vynechána";

    private void ShowParameter(ProductParameterValue item)
    {
        using var dialog=ExplorerUi.Dialog(this,item.Name,new(820,520));
        var text=ExplorerUi.TextBox("SearchParameterDetail",height:84);
        text.ReadOnly=true;
        text.Dock=DockStyle.Fill;
        text.Text=CanonicalDisplay(item.Path)+Environment.NewLine+
            "Původní hodnota · "+ParameterValues(item.Original,IndexedValueEvidence.Select(item.Omissions,true))+Environment.NewLine+
            "Výsledek · "+ParameterResult(item)+" "+item.Unit+Environment.NewLine+
            string.Join(Environment.NewLine,item.Issues.Select(Diagnostic)
                .Concat(item.UnitValues?.Select(UnitPresentation.Explain)??[]));
        var actions=ExplorerUi.Actions();
        Action(actions,"Zavřít","SearchParameterDetailClose",79,dialog.Close);
        dialog.Controls.Add(ExplorerUi.Rows((text,true),(actions,false)));
        ExplorerUi.Theme(dialog,_dark);
        dialog.ShowDialog(this);
    }

    private static Guid? HistoryKey(BoundRecord selected)
    {
        var field=selected.Schema.Fields.FirstOrDefault(f=>!f.Archived && f.Key=="gtin");
        var origin=selected.Origin;
        if(field==null || origin?.Revision?.Plan.Fields.FirstOrDefault(f=>f.FieldId==field.Id) is not {} mapping ||
            !field.Accepts(mapping) || origin.Definition.Fields?.Contains(field.Id)==false) return null;
        return field.Id;
    }

    private void Run(Func<CancellationToken,Task> action)
    {
        if(_stopping || _lifetime.IsCancellationRequested) return;
        long version=_version;
        var prior=_work;
        _readCancel?.Cancel();
        var stop=CancellationTokenSource.CreateLinkedTokenSource(_lifetime);
        _readCancel=stop;
        ShowRunning();
        _work=Work();
        async Task Work()
        {
            bool done=false;
            try { await prior; stop.Token.ThrowIfCancellationRequested(); await action(stop.Token); done=true; }
            catch(OperationCanceledException) { if(Current()) _status.Text="Čtení bylo zrušeno."; }
            catch(InvalidOperationException error) { if(Current()) _status.Text=error.Message=="SearchExpiredRepeatSearch"?SearchPresentation.Error(error):error.Message; }
            catch(Exception error) { if(Current()) _status.Text=SearchPresentation.Error(error); }
            finally
            {
                if(ReferenceEquals(_readCancel,stop)) _readCancel=null;
                stop.Dispose();
                ShowRunning();
                // Po chybě nebo zrušení se další hodnoty samy znovu nenačítají.
                if(done && Current()) GridPaging.Check(_fields);
            }
            bool Current()=>!_stopping && !IsDisposed && _version==version;
        }
    }

    /// <summary>Připojí další stránku hodnot; načtené hodnoty se zobrazí jako jeden celek.</summary>
    private void NextValues()
    {
        if(_readCancel!=null || _selection is not { } selected || _values is not {More:true} page || page.Rows.Count==0) return;
        long after=page.Rows[^1].Id;
        long version=_version;
        Run(async token=>
        {
            var values=await Task.Run(()=>selected.Session.RecordValues(selected.Record,after,cancellation:token),token);
            token.ThrowIfCancellationRequested();
            if(_version!=version || !ReferenceEquals(_values,page)) return;
            _values=new SearchValuePage([..page.Rows,..values.Rows],values.More) {Omissions=page.Omissions};
            PresentValues(selected,_values,keepView:true);
            _status.Text=values.More?"Další hodnoty se načtou při posunu.":"Načteny všechny indexované hodnoty.";
        });
    }

    private void PresentValues(BoundRecord selected,SearchValuePage page,bool keepView=false)
    {
        var schema=selected.Schema.Fields.ToDictionary(f=>f.Id);
        var groups=selected.Schema.Groups.ToDictionary(g=>g.Id);
        var map=(selected.Origin?.Revision?.Plan.Fields??[]).ToDictionary(f=>f.FieldId);
        var rows=new List<(int Group,int Order,FieldRow Row)>();
        foreach(var value in page.Rows.Where(v=>v.Field==null))
            Add(null,SearchPresentation.ExpandedPath(value.Path),value.Interpreted?null:value,value.Interpreted?value:null,"Původní struktura");
        var mapped=page.Rows.Where(v=>v.Field!=null).GroupBy(v=>v.Field!.Value);
        foreach(var fieldValues in mapped)
        {
            var field=schema.GetValueOrDefault(fieldValues.Key);
            var binding=map.GetValueOrDefault(fieldValues.Key);
            string label=binding?.Name??field?.Name??SearchPresentation.ExpandedPath(fieldValues.First().Path);
            var originals=fieldValues.Where(v=>!v.Interpreted).ToArray();
            var interpreted=fieldValues.Where(v=>v.Interpreted).ToArray();
            bool boundary=page.More && fieldValues.Key==page.Rows[^1].Field;
            if(binding?.Normalization!=null && !boundary && originals.Length==interpreted.Length && originals.Length>0 &&
                originals.All(v=>v.Unit!=null) && interpreted.All(v=>v.Unit?.Conversion!=null))
            {
                var byIndex=originals.ToDictionary(v=>v.Unit!.OriginalIndex);
                if(interpreted.Select(v=>v.Unit!.OriginalIndex).ToHashSet().SetEquals(byIndex.Keys))
                {
                    foreach(var value in interpreted) Add(field,label,byIndex[value.Unit!.OriginalIndex],value,"");
                    continue;
                }
            }
            // The generation stores the two arrays in source order. Pair only a complete field
            // whose historical binding guarantees one interpreted value per raw value.
            bool pair=!boundary && originals.Length==interpreted.Length && originals.Length>0 &&
                binding is {Policy:Multiplicity.All or Multiplicity.ExactlyOne,Normalization:null} && binding.Transforms is null or {Length:0};
            if(pair)
            {
                for(int i=0;i<originals.Length;i++) Add(field,label,originals[i],interpreted[i],"");
                continue;
            }
            foreach(var value in originals) Add(field,label,value,null,boundary?"Část původní množiny":"Původní množina");
            foreach(var value in interpreted) Add(field,label,null,value,boundary?"Část interpretované množiny":"Interpretovaná množina");
        }
        {
            var present=page.Rows.Select(v=>v.Field).ToHashSet();
            foreach(var omitted in page.Omissions.Where(o=>o.Field==o.Owner))
            {
                present.Add(omitted.Field);
                var field=schema.GetValueOrDefault(omitted.Field);
                foreach(var item in omitted.Evidence)
                    Add(field,map.GetValueOrDefault(omitted.Field)?.Name??field?.Name??omitted.Field.ToString(),null,null,
                        "Překročen limit vazby",item);
            }
            foreach(var binding in map.Values.Where(b=>!present.Contains(b.FieldId)))
            {
                var indexed=selected.Origin?.Definition.Fields;
                string status=indexed!=null && !indexed.Contains(binding.FieldId)?"Neindexováno":
                    page.More?ViewerPresentation.UnknownMark:"[Hodnota v indexu chybí]";
                Add(schema.GetValueOrDefault(binding.FieldId),binding.Name,null,null,status);
            }
        }
        // Po dočtení zůstane zachované místo, kde uživatel v tabulce je.
        int firstShown=_fields.FirstDisplayedScrollingRowIndex;
        var cell=_fields.CurrentCell is {} active?(Row:active.RowIndex,Column:active.ColumnIndex):(Row:-1,Column:-1);
        _fields.SetRows(rows.OrderBy(r=>r.Group).ThenBy(r=>r.Order).Select(r=>r.Row).ToArray());
        if(keepView && cell.Row>=0 && _fields.RowCount>0)
        {
            _fields.CurrentCell=_fields[cell.Column,Math.Min(cell.Row,_fields.RowCount-1)];
            if(firstShown>=0) _fields.FirstDisplayedScrollingRowIndex=Math.Min(firstShown,_fields.RowCount-1);
        }
        else if(_fields.TryItemAt(0,out var top)) _fields.CurrentCell=_fields[top.Original==null && top.Interpreted!=null?3:2,0];
        var photos=page.Rows.Where(v=>v.Interpreted && v.Field is Guid id && schema.TryGetValue(id,out var f) &&
                f.Category=="image" && f.Key is "image" or "gallery" && v.Text!=null)
            .Select(v=>(Value:v.Text!,Field:schema[v.Field!.Value])).OrderBy(v=>v.Field.Key=="image"?0:1)
            .DistinctBy(v=>v.Value,StringComparer.Ordinal);
        if(!keepView) _images.Items.Clear();
        var known=_images.Items.OfType<Picture>().Select(p=>p.Original).ToHashSet(StringComparer.Ordinal);
        foreach(var item in photos)
        {
            if(_images.Items.Count>=128 || !known.Add(item.Value) || !ProductImageSource.TryUrl(item.Value,out var url)) continue;
            string role=item.Field.Key=="image"?"Hlavní obrázek":"Galerie";
            string disclosed=url.Query.Length==0?url.GetLeftPart(UriPartial.Path):url.GetLeftPart(UriPartial.Authority)+"/[…]";
            _images.Items.Add(new Picture(item.Value,$"{role} · {disclosed}"));
        }
        if(_images.Items.Count>0 && _images.SelectedIndex<0) _images.SelectedIndex=0;

        void Add(SemanticField? field,string label,SearchValue? original,SearchValue? interpreted,string status,IndexedOmission? omission=null)
        {
            var group=field!=null?groups.GetValueOrDefault(field.Group):null;
            string name=label+(field?.Archived==true?" · archivováno":"");
            if(original?.Omitted==true || interpreted?.Omitted==true)
                status=(status.Length>0?status+" · ":"")+"Hodnota v náhledu vynechána";
            var proof=interpreted?.Unit?.Conversion;
            string? normalization=interpreted?.Normalization switch
            {
                SearchNormalizationStatus.Unknown when field?.Unit.Length>0=>"Původ převodu v tomto výřezu není dostupný",
                SearchNormalizationStatus.Unproven when field?.Unit.Length>0=>"Bez doložené normalizace · jednotka je cíl pole",
                _ when proof!=null=>UnitPresentation.Explain(proof),
                _=>null
            };
            if(normalization!=null) status=(status.Length>0?status+" · ":"")+normalization;
            string section=group?.Name??(original?.Field!=null || interpreted?.Field!=null || map.Values.Any(f=>f.Name==label)
                ?"Historická pole":"Původní struktura");
            rows.Add((group?.Order??int.MaxValue,field?.Order??int.MaxValue,
                new(Guid.NewGuid(),section,name,original,interpreted,proof!=null?UnitPresentation.Symbol(proof.TargetUnit):
                    interpreted!=null && field?.Unit.Length>0?"Cíl pole · "+field.Unit:"",status,omission)));
        }
    }

    private static string FormatValue(SearchValue? value,IndexedOmission? omission=null,bool raw=false) => omission?.AppliesTo(raw)==true
        ? IndexedValuePresentation.Omission(omission) : value switch
    {
        null => "",
        {Omitted:true} => "[Výřez vynechán]",
        {Text:""} => IndexedValuePresentation.Display([""]),
        _ => value.Text??""
    };

    private void PresentStructure(ViewerFragment fragment)
    {
        _treeNote.Text=fragment.BoundaryLimited?
            "Omezený výřez indexu · "+ViewerPresentation.UnknownMark+" u nezachycených uzlů." :
            fragment.Limited?"Výřez indexu · obsahuje zkrácené hodnoty":"Úplný výřez záznamu v indexu";
        _tree.BeginUpdate();
        _tree.Nodes.Clear();
        var nodes=new TreeNode[fragment.Values.Count];
        for(int i=0;i<nodes.Length;i++)
        {
            var value=fragment.Values[i];
            string text=ViewerPresentation.Completeness(value)+ViewerPresentation.ExpandedName(value.Path);
            if(value.Text!=null) text+=" · "+(value.Text.Length==0 && !value.BoundaryLimited && !value.Limited
                ?"(prázdné)":ViewerPresentation.Short(value.Text.ReplaceLineEndings(" ↵ "),99));
            nodes[i]=new(text) {Tag=value};
            if(value.Parent>=0 && value.Parent<i) nodes[value.Parent].Nodes.Add(nodes[i]);
            else _tree.Nodes.Add(nodes[i]);
        }
        foreach(var node in nodes)
            node.ToolTipText=SearchPresentation.ExpandedPath(((ViewerValue)node.Tag!).Path.Canonical)+"\r\n"+NodeStatus(node);
        if(_tree.Nodes.Count>0) _tree.Nodes[0].Expand();
        _tree.EndUpdate();
        PresentXml(fragment,"Rekonstruovaný výřez indexu");
    }

    private static string NodeStatus(TreeNode node)
    {
        var value=(ViewerValue)node.Tag!;
        if(value.Limited) return ViewerPresentation.TruncatedMark+"Index zachytil pouze začátek hodnoty.";
        if(value.BoundaryLimited) return ViewerPresentation.PartialMark+
            (value.Text==null?ViewerPresentation.UnknownMark+" u dalších uzlů.":"Hodnota leží na hranici výřezu.");
        if(value.Text is { } text) return text.Length==0?"Prázdná hodnota.":
            text.ReplaceLineEndings(" ↵ ").Length>99?"Úplná hodnota · zobrazený náhled má výpustku.":"Úplná hodnota.";
        bool content=node.Nodes.Cast<TreeNode>().Any(child=>((ViewerValue)child.Tag!).Path.Kind is
            NodeKind.Element or NodeKind.Text or NodeKind.CData or NodeKind.Whitespace);
        return content?"Uzavřený element v indexovém výřezu.":"Prázdný element · text a vnořené elementy chybí.";
    }

    private void CopyNode()
    {
        if(_tree.SelectedNode is not {Tag:ViewerValue value} node) return;
        string mark=ViewerPresentation.Completeness(value);
        string text=mark+(value.Text??SearchPresentation.ExpandedPath(value.Path.Canonical));
        if(value.Text==null || text.Length==0) text+="\r\n"+NodeStatus(node);
        CopyTableValue(new(text,Limited:value.Limited || value.BoundaryLimited));
    }

    private void PresentXml(ViewerFragment fragment,string label)
    {
        _xmlLimited=fragment.Limited || fragment.BoundaryLimited;
        try { _xml.Text=ViewerPresentation.Reconstruct(fragment); }
        catch(Exception e) when(e is ArgumentException or InvalidOperationException or System.Xml.XmlException)
        {
            _xml.Text="Dostupné uzly lze prohlédnout ve stromu detailu.";
            _xmlLimited=true;
        }
        _xmlNote.Text=label+(_xmlLimited?" · neúplný":" · struktura XML");
    }

    private void PresentSource(BoundRecord selected,RecordDetail detail)
    {
        var g=selected.Hit.Identity;
        var feed=selected.Library.Feeds.FirstOrDefault(f=>f.Id==g.FeedId);
        var groups=selected.Library.Groups.Where(gr=>feed?.Groups.Contains(gr.Id)==true).Select(gr=>gr.Name);
        // Nahoře čitelný původ záznamu; identifikátory a hash jsou pod „Podrobnosti“ pro dohledání a podporu.
        _source.Text=string.Join(Environment.NewLine,
        [
            $"Feed · {selected.Name}", $"Skupiny · {(groups.Any()?string.Join(", ",groups):"—")}",
            $"Získáno · {FeedText.Date(selected.Origin?.Acquired)}",
            $"Data · {(feed?.ActiveGeneration==g.GenerationId?"aktuální":"starší stažení")}",
            $"Mapování · {(selected.Origin?.Revision is { } r?$"revize r{r.Number}":"bez mapování")}",
            $"Záznam · výskyt {detail.Occurrence:N0}", $"Cesta · {SearchPresentation.ExpandedPath(detail.Path)}",
            $"Nalezené pole · {(selected.Hit.Field is Guid field ? selected.Origin?.Revision?.Plan.Fields.FirstOrDefault(f=>f.FieldId==field)?.Name??"—" : "—")}",
            $"Nalezená cesta · {SearchPresentation.ExpandedPath(selected.Hit.Path)}",
            "",
            "Podrobnosti",
            $"Režim indexu · {(selected.Origin?.Definition.Mode is { } mode?FeedText.Index(mode):"—")}",
            $"Pořadí v indexu · {detail.Ordinal:N0}",
            $"Akvizice · {g.AcquisitionId?.ToString()??"—"}", $"Generace · {g.GenerationId}",
            $"Revize mapování · {g.RevisionId?.ToString()??"—"}", $"SHA-256 · {g.Hash}",
            $"Nalezené pole (ID) · {(selected.Hit.Field is Guid id?id.ToString():"—")}"
        ]);
    }

    private void ShowValue(bool copy)
    {
        if(_selection is not { } selected || _fields.CurrentCell is not { } cell ||
            !_fields.TryItemAt(cell.RowIndex,out var row)) return;
        var value=cell.ColumnIndex switch {2=>row.Original,3=>row.Interpreted,_=>row.Original??row.Interpreted};
        if(value==null) return;
        Run(async token=>
        {
            string text=value.Text??await Task.Run(()=>selected.Session.ReadValue(value.Record.Identity,value.Record.Ordinal,value.Id,token),token);
            token.ThrowIfCancellationRequested();
            if(copy)
            {
                bool number=value.Interpreted && selected.Origin?.Revision?.Plan.Fields.Any(f=>
                    f.FieldId==value.Field && f.Type==Interpretation.Number)==true;
                CopyTableValue(new(text,number));
                return;
            }
            using var dialog=ExplorerUi.Dialog(this,"Celá indexovaná hodnota",new(730,460));
            var view=new TextBox {Dock=DockStyle.Fill,ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Both,Text=text};
            dialog.Controls.Add(view);
            ExplorerUi.Theme(dialog,_dark);
            dialog.ShowDialog(this);
        });
    }

    private void OpenViewer()
    {
        if(_detail is not { } detail || !Confirm(this,
            "Prohlížeč otevře přesný snapshot výsledku. U velkého dokumentu může jeho ověření chvíli trvat.",
            "Otevření v prohlížeči")) return;
        _openViewer(detail.Identity,detail.Path,detail.Occurrence);
    }

    private void ReadSourceXml()
    {
        if(_selection is not { } selected || _detail is not { } detail) return;
        if(!Confirm(this,"Ověření může provést celý průchod přes původní snapshot. Čtení lze zrušit. Načíst výskyt ze snapshotu?",
            "Čtení původního snapshotu")) return;
        _status.Text="Zpracovávám původní snapshot v izolovaném workeru…";
        Run(async token=>
        {
            var fragment=await _operations.Run("čtení záznamu ze snapshotu",async (scheduler,ct)=>
            {
                _=selected.Session.Origin(detail.Identity,ct);
                using var viewer=await scheduler.CreateViewer().OpenSnapshotAsync(detail.Identity.FeedId,detail.Identity.Hash,cancellation:ct);
                return viewer.ReadPage(detail.Path,detail.Occurrence,1,ct).Single();
            },token,SearchPresentation.Error);
            token.ThrowIfCancellationRequested();
            PresentXml(fragment,"Rekonstrukce z původního snapshotu");
            _status.Text="Výskyt je načtený ze stejného stažení feedu.";
        });
    }

    private void CopyXml()
    {
        if(_xmlLimited && !Confirm(this,"XML může obsahovat pouze část záznamu. Zkopírovat s označením neúplnosti?","Kopírování XML")) return;
        if(_xml.Text.Length==0) return;
        TryCopy(_xmlNote.Text+"\r\n"+(_xmlLimited?ViewerPresentation.PartialMark+"\r\n":"")+_xml.Text);
    }

    private void MoveImage(int delta)
    {
        int index=_images.SelectedIndex+delta;
        if(index>=0 && index<_images.Items.Count) _images.SelectedIndex=index;
    }

    private void CopyImageUrl()
    {
        if(_images.SelectedItem is Picture picture) TryCopy(picture.Original);
    }

    private void TryCopy(string text)
    {
        try { SearchPresentation.Copy(text); _status.Text="Zkopírováno jako text."; }
        catch(InvalidDataException error) { _status.Text=error.Message; }
        catch(System.Runtime.InteropServices.ExternalException) { _status.Text=SearchClipboard.Unavailable; }
    }

    private void CopyTableValue(SearchClipboardCell cell)
    {
        try { _status.Text=SearchClipboard.Encode([[cell]]).Publish(SearchClipboard.Write); }
        catch(InvalidDataException error) { _status.Text=error.Message; }
    }

    private void LoadImage(bool open=false)
    {
        if(_stopping || _images.SelectedItem is not Picture url || _imageCancel!=null) return;
        if(_loadedUrl==url.Original)
        {
            if(open) ZoomImage();
            return;
        }
        var previous=_imageWork;
        long version=_imageVersion;
        var stop=CancellationTokenSource.CreateLinkedTokenSource(_lifetime);
        _imageCancel=stop;
        ShowRunning();
        _status.Text="Načítám vybraný obrázek…";
        _imageWork=Load(previous);
        async Task Load(Task prior)
        {
            Bitmap? bitmap=null;
            try
            {
                await prior;
                bitmap=await Task.Run(async ()=>SearchImage.Decode(await _fetchImage(url.Original,stop.Token)),stop.Token);
                if(!Current() || stop.IsCancellationRequested) return;
                _picture.Image=bitmap; bitmap=null; _loadedUrl=url.Original;
                _status.Text="Náhled vybraného obrázku je načtený.";
                if(open) ZoomImage();
            }
            catch(OperationCanceledException) { if(Current()) _status.Text="Načítání obrázku bylo zrušeno."; }
            catch(Exception) { if(Current()) _status.Text="Obrázek se nepodařilo načíst. Ověřte dostupnost, formát a bezpečnostní limity."; }
            finally
            {
                bitmap?.Dispose();
                if(ReferenceEquals(_imageCancel,stop)) _imageCancel=null;
                stop.Dispose();
                ShowRunning();
            }
            bool Current()=>!_stopping && !IsDisposed && version==_imageVersion;
        }
    }

    /// <summary>Zrušení čtení a obrázku je vidět jen během běhu.</summary>
    private void ShowRunning()
    {
        if(IsDisposed) return;
        ExplorerUi.Running(_cancelRead,_readCancel!=null);
        ExplorerUi.Running(_cancelImage,_imageCancel!=null);
    }

    private void ClearImage()
    {
        _imageVersion++;
        _imageCancel?.Cancel();
        _imageCancel=null;
        _loadedUrl=null;
        var image=_picture.Image;
        _picture.Image=null;
        image?.Dispose();
    }

    private void ZoomImage()
    {
        if(_picture.Image is not Image source) return;
        using var zoom=ExplorerUi.Dialog(this,"Obrázek z původní URL",new(945,690));
        using var image=new Bitmap(source);
        var view=new PictureBox {Dock=DockStyle.Fill,SizeMode=PictureBoxSizeMode.Zoom,Image=image};
        zoom.Controls.Add(view);
        ExplorerUi.Theme(zoom,_dark);
        _zoom=zoom;
        try { zoom.ShowDialog(this); }
        finally { _zoom=null; }
    }

    protected override void Dispose(bool disposing)
    {
        if(disposing)
        {
            ClearImage();
            _tree.ContextMenuStrip?.Dispose();
            _xml.ContextMenuStrip?.Dispose();
            if(!_tabs.TabPages.Contains(_parameterPage)) _parameterPage.Dispose();
        }
        base.Dispose(disposing);
    }
}
