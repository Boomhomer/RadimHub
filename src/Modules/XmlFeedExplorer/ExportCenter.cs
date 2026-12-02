using System.Diagnostics;
using RadimHub.Controls;
using RadimHub.XmlFeeds;
using static RadimHub.Modules.XmlFeedExplorer.MappingPresentation;

namespace RadimHub.Modules.XmlFeedExplorer;

internal static class ExportCenter
{
    internal static async Task Show(Control owner,ExplorerOperations operations,CancellationToken lifetime,bool dark,
        IReadOnlyDictionary<string,ExportSource> scopes,Func<Func<CancellationToken,Task<ExportResult>>,CancellationToken,Task<ExportResult>>? hold=null)
    {
        using var window=ExplorerUi.Dialog(owner,"Exportní centrum",new(1180,800));window.Name="ExportCenterWindow";
        var source=ExplorerUi.Choice("ExportScope","Rozsah exportu");source.Items.AddRange(scopes.Keys.Cast<object>().ToArray());source.SelectedIndex=0;
        var profiles=ExplorerUi.Choice("ExportProfiles","Exportní profil");
        var profileName=ExplorerUi.TextBox("ExportProfileName","Produktový export",maxLength:100);
        var format=ExplorerUi.Choice("ExportFormat","Formát");format.Items.AddRange(Enum.GetNames<ExportFormat>());format.SelectedIndex=0;
        var sep=ExplorerUi.Choice("ExportDelimiter","Oddělovač CSV");sep.Items.AddRange(["Středník","Čárka","Tabulátor"]);sep.SelectedIndex=0;
        var longText=ExplorerUi.Choice("ExportLongText","Dlouhé hodnoty");longText.Items.AddRange(Enum.GetNames<ExportLongText>());longText.SelectedIndex=0;
        var bom=new FluentCheckBox{Text="UTF-8 BOM",Checked=true,AutoSize=true};var safe=new FluentCheckBox{Text="Bezpečné CSV pro Excel",Checked=true,AutoSize=true};
        var comma=new FluentCheckBox{Text="Desetinná čárka CSV",Checked=true,AutoSize=true};var provenance=new FluentCheckBox{Name="ExportProvenance",Text="Přidat provenanci",AutoSize=true};
        var info=new FluentCheckBox{Name="ExportInformation",Text="List Informace (XLSX)",Checked=true,AutoSize=true};var wrap=new FluentCheckBox{Text="Zalamovat text XLSX",AutoSize=true};
        var header=new FluentCheckBox{Text="Záhlaví",Checked=true,AutoSize=true};var freeze=new FluentCheckBox{Text="Ukotvit záhlaví",Checked=true,AutoSize=true};
        var autofilter=new FluentCheckBox{Text="Automatický filtr",Checked=true,AutoSize=true};
        var status=ExplorerUi.Label("");status.Name="ExportStatus";
        var path=ExplorerUi.TextBox("ExportPath",maxLength:8192);path.Dock=DockStyle.Fill;
        // Editable column schemas need native typed grid cells, unavailable in shared Fluent controls.
        var grid=new DataGridView{Name="ExportColumns",AccessibleName="Výběr a pořadí exportních sloupců",Dock=DockStyle.Fill,
            AllowUserToAddRows=false,AllowUserToDeleteRows=false,RowHeadersVisible=false,BackgroundColor=Color.White,BorderStyle=BorderStyle.None,EnableHeadersVisualStyles=false};
        grid.Columns.Add(new DataGridViewCheckBoxColumn{HeaderText="Použít",Width=60});
        grid.Columns.Add(new DataGridViewTextBoxColumn{HeaderText="Zdrojový sloupec",ReadOnly=true,Width=190});
        grid.Columns.Add(new DataGridViewTextBoxColumn{HeaderText="Vlastní záhlaví",Width=180});
        grid.Columns.Add(new DataGridViewComboBoxColumn{HeaderText="Typ",DataSource=Enum.GetNames<ExportCellType>(),Width=95});
        grid.Columns.Add(new DataGridViewCheckBoxColumn{HeaderText="Původní",Width=70});
        grid.Columns.Add(new DataGridViewComboBoxColumn{HeaderText="Více hodnot",DataSource=Enum.GetNames<ExportMultiple>(),Width=100});
        grid.Columns.Add(new DataGridViewTextBoxColumn{HeaderText="Max. výskytů",Width=85});
        grid.Columns.Add(new DataGridViewTextBoxColumn{HeaderText="Spojovač",Width=80});
        var preview=new DataGridView{Name="ExportPreview",AccessibleName="Náhled prvních pěti exportních řádků",Dock=DockStyle.Fill,
            ReadOnly=true,AllowUserToAddRows=false,RowHeadersVisible=false,BackgroundColor=Color.White,BorderStyle=BorderStyle.None,EnableHeadersVisualStyles=false};
        var tabs=MappingTabs("ExportTabs","Exportní profil a náhled");
        var colActions=ExplorerUi.Actions();Button(colActions,"Výše","ExportColumnUp",()=>MoveRow(-1));Button(colActions,"Níže","ExportColumnDown",()=>MoveRow(1));
        tabs.TabPages.Add(ExplorerUi.Tab("Profil a sloupce",ExplorerUi.Rows((colActions,false),(grid,true))));
        var previewNote=ExplorerUi.Label("Náhled ukazuje prvních pět řádků. Další řádky mohou obsahovat hodnoty, které se nevejdou do zvoleného formátu.");
        tabs.TabPages.Add(ExplorerUi.Tab("Náhled",ExplorerUi.Rows((previewNote,false),(preview,true))));
        var options=ExplorerUi.Actions();foreach(var box in new Control[]{bom,safe,comma,header,provenance,info,freeze,autofilter,wrap}) options.Controls.Add(box);
        var form=ExplorerUi.FormFields();ExplorerUi.Field(form,"Rozsah",source);ExplorerUi.Field(form,"Profil",profiles);
        ExplorerUi.Field(form,"Název profilu",profileName);ExplorerUi.Field(form,"Formát",format);ExplorerUi.Field(form,"CSV oddělovač",sep);
        ExplorerUi.Field(form,"Dlouhá buňka XLSX",longText);
        var profileActions=ExplorerUi.Actions();Guid active=Guid.NewGuid();Task pending=Task.CompletedTask;bool closeRequested=false;
        var advanced=new FluentCheckBox{Name="ExportAdvanced",Text="Rozšířená nastavení",AutoSize=true};profileActions.Controls.Add(advanced);
        void Advanced(){options.Visible=advanced.Checked;foreach(int row in new[]{4,5})foreach(int column in new[]{0,1})
            if(form.GetControlFromPosition(column,row) is {} control)control.Visible=advanced.Checked;}
        advanced.CheckedChanged+=(_,_)=>Advanced();Advanced();
        var formatHint=ExplorerUi.Label("");formatHint.Name="ExportFormatHint";
        void ExplainFormat()
        {
            bool csv=format.SelectedIndex==1;
            formatHint.Text=csv?"CSV ukládá provenanci ve sloupci JSON. Běžné otevření v Excelu může odstranit počáteční nuly."+
                (info.Checked?" V rozšířeném nastavení vypněte list Informace.":""):"XLSX ukládá provenanci na samostatný list.";
        }
        format.SelectedIndexChanged+=(_,_)=>ExplainFormat();
        info.CheckedChanged+=(_,_)=>ExplainFormat();
        ExplainFormat();
        var cancel=CancellationTokenSource.CreateLinkedTokenSource(lifetime);string? completed=null;
        ExportSource Current()=>scopes[(string)source.SelectedItem!];
        ExportProfile ReadProfile()
        {
            grid.EndEdit();return new(1,active,profileName.Text,Current().Kind,Enum.Parse<ExportFormat>((string)format.SelectedItem!),
                grid.Rows.Cast<DataGridViewRow>().Where(r=>r.Cells[0].Value is true).Select(r=>new ExportField((string)r.Tag!,
                    r.Cells[2].Value?.ToString()??"",Enum.Parse<ExportCellType>(r.Cells[3].Value!.ToString()!),r.Cells[4].Value is true,
                    Enum.Parse<ExportMultiple>(r.Cells[5].Value!.ToString()!),int.TryParse(r.Cells[6].Value?.ToString(),out int n)?n:8,
                    r.Cells[7].Value?.ToString()??" | ")).ToArray(),sep.SelectedIndex==0?';':sep.SelectedIndex==1?',':'\t',bom.Checked,header.Checked,
                comma.Checked,safe.Checked,Enum.Parse<ExportLongText>((string)longText.SelectedItem!),provenance.Checked,info.Checked,freeze.Checked,autofilter.Checked,wrap.Checked);
        }
        void Apply(ExportProfile p)
        {
            active=p.Id;profileName.Text=p.Name;format.SelectedItem=p.Format.ToString();sep.SelectedIndex=p.Delimiter==';'?0:p.Delimiter==','?1:2;
            bom.Checked=p.Bom;header.Checked=p.Header;comma.Checked=p.DecimalComma;safe.Checked=p.SafeCsv;longText.SelectedItem=p.LongText.ToString();
            provenance.Checked=p.Provenance;info.Checked=p.Information;freeze.Checked=p.Freeze;autofilter.Checked=p.AutoFilter;wrap.Checked=p.Wrap;
            grid.Rows.Clear();var available=Current().Columns;
            foreach(var f in p.Fields.Concat(available.Where(c=>p.Fields.All(f=>f.Id!=c.Id)).Select(c=>new ExportField(c.Id,c.Name,c.Type))))
            {var c=available.FirstOrDefault(c=>c.Id==f.Id);int at=grid.Rows.Add(p.Fields.Any(x=>x.Id==f.Id),c?.Name??"Chybějící pole: "+f.Id,
                f.Header,f.Type.ToString(),f.Raw,f.Multiple.ToString(),f.Occurrences,f.Separator);grid.Rows[at].Tag=f.Id;}
        }
        void RefreshProfiles(){profiles.Items.Clear();foreach(var p in operations.ExportProfiles.Where(p=>p.Source==Current().Kind))profiles.Items.Add(p.Name);}
        profiles.SelectedIndexChanged+=(_,_)=>{if(profiles.SelectedItem is string name && operations.ExportProfiles.FirstOrDefault(p=>p.Source==Current().Kind && p.Name==name) is {} p)Apply(p);};
        source.SelectedIndexChanged+=(_,_)=>{RefreshProfiles();Apply(ExportProfiles.Default(Current()));};
        Button(profileActions,"Uložit profil","ExportSaveProfile",()=>{var p=ReadProfile();ExportProfiles.Validate(p,Current());
            operations.ExportProfiles.RemoveAll(x=>x.Id==active);operations.ExportProfiles.Add(p);operations.SaveExportProfiles();RefreshProfiles();profiles.SelectedItem=p.Name;status.Text="Profil uložen.";});
        Button(profileActions,"Duplikovat","ExportDuplicateProfile",()=>{active=Guid.NewGuid();profileName.Text+=" · kopie";});
        Button(profileActions,"Odstranit","ExportDeleteProfile",()=>{operations.ExportProfiles.RemoveAll(x=>x.Id==active);operations.SaveExportProfiles();RefreshProfiles();Apply(ExportProfiles.Default(Current()));});
        Button(profileActions,"Výchozí profil","ExportResetProfile",()=>Apply(ExportProfiles.Default(Current())));
        Button(profileActions,"Import JSON…","ExportImportProfile",()=>{using var file=new OpenFileDialog{Filter="Exportní profil|*.json"};
            if(file.ShowDialog(window)==DialogResult.OK){if(new FileInfo(file.FileName).Length>512<<10)throw new InvalidDataException("ExportProfileBudget");
                var p=ExportProfiles.FromJson(File.ReadAllText(file.FileName),forEditing:true);Apply(p);status.Text="Profil otevřen. Chybějící pole opravte před exportem.";}});
        Button(profileActions,"Export JSON…","ExportExportProfile",()=>{using var file=new SaveFileDialog{Filter="Exportní profil|*.json",DefaultExt="json"};
            if(file.ShowDialog(window)==DialogResult.OK)File.WriteAllText(file.FileName,ExportProfiles.ToJson(ReadProfile()));});
        Button(profileActions,"Obnovit náhled","ExportPreviewRun",()=>Start(async ()=>
        {
            var p=ReadProfile();
            var selectedSource=Current();
            var token=cancel.Token;
            var projected=await Task.Run(()=>ExportWriter.PreviewAsync(selectedSource,p,token),token);
            preview.Columns.Clear();
            for(int i=0;i<projected.Headers.Length;i++)
            {
                int column=preview.Columns.Add("preview-"+i,projected.Headers[i]);
                bool diagnostic=i==projected.Headers.Length-1;
                preview.Columns[column].Width=diagnostic?540:140;
                if(diagnostic)preview.Columns[column].DefaultCellStyle.WrapMode=DataGridViewTriState.True;
            }
            foreach(var row in projected.Rows)
            {
                var line=preview.Rows[preview.Rows.Add(row.Select(v=>(object)(v.Text??"")).ToArray())];
                line.Height=Math.Max(line.Height,preview.Font.Height*3+8);
                for(int i=0;i<row.Length-1;i++)line.Cells[i].ToolTipText=row[i].Type.ToString();
            }
            tabs.SelectedIndex=1;
            status.Text="Náhled je připravený.";
        }));
        var actions=ExplorerUi.Actions();
        Button(actions,"Vybrat soubor…","ExportBrowse",()=>{using var file=new SaveFileDialog{Filter=format.SelectedIndex==0?"Excel|*.xlsx":"CSV|*.csv",DefaultExt=format.SelectedIndex==0?"xlsx":"csv"};
            if(file.ShowDialog(window)==DialogResult.OK)path.Text=file.FileName;});
        Button(actions,"Exportovat","ExportRun",()=>Start(async ()=>
        {
            var p=ReadProfile();ExportProfiles.Validate(p,Current());string target=path.Text;if(string.IsNullOrWhiteSpace(target))throw new InvalidDataException("Vyberte výstupní cestu.");
            ExportCollision collision=ExportCollision.Ask;
            if(File.Exists(target)){var answer=MessageBox.Show(window,"Soubor existuje. Přepsat? Ne = vytvořit unikátní název.","Existující soubor",MessageBoxButtons.YesNoCancel);
                if(answer==DialogResult.Cancel)return;collision=answer==DialogResult.Yes?ExportCollision.Overwrite:ExportCollision.Unique;}
            var progress=new Progress<ExportProgress>(p=>status.Text=$"{p.Stage} · {p.Rows:N0}"+(p.Total is long total?$" / {total:N0}":""));
            var current=Current();var result=await operations.Run("export",(_,ct)=>Task.Run(async ()=>hold==null?
                await ExportWriter.WriteAsync(current,p,target,collision,progress,ct):await hold(t=>ExportWriter.WriteAsync(current,p,target,collision,progress,t),ct),ct),cancel.Token,
                e=>"Export se nezdařil: "+e.Message);
            completed=result.Path;status.Text=$"Dokončeno: {result.Rows:N0} řádků, {result.Bytes:N0} B · {result.Diagnostics:N0} diagnostických údajů.";
        }),true);
        Button(actions,"Zrušit export","ExportCancel",()=>{status.Text="Ruším export…";cancel.Cancel();});
        Button(actions,"Otevřít soubor","ExportOpenFile",()=>{if(completed!=null)Process.Start(new ProcessStartInfo(completed){UseShellExecute=true});});
        Button(actions,"Otevřít umístění","ExportOpenDirectory",()=>{if(completed!=null)Process.Start(new ProcessStartInfo("explorer.exe",Path.GetDirectoryName(completed)!){UseShellExecute=true});});
        Button(actions,"Zavřít","ExportClose",window.Close);
        window.FormClosing+=(_,e)=>{if(!pending.IsCompleted){closeRequested=true;cancel.Cancel();e.Cancel=true;}};
        using var registration=lifetime.Register(()=>{if(window.IsHandleCreated && !window.IsDisposed)window.BeginInvoke(window.Close);});
        window.Controls.Add(ExplorerUi.Rows((form,false),(profileActions,false),(options,false),(formatHint,false),(tabs,true),(path,false),(status,false),(actions,false)));
        ExplorerUi.Theme(window,dark);RefreshProfiles();Apply(ExportProfiles.Default(Current()));
        try{window.ShowDialog(owner);}finally{cancel.Cancel();await pending;cancel.Dispose();}

        void Start(Func<Task> action)
        {if(!pending.IsCompleted)return;if(cancel.IsCancellationRequested){cancel.Dispose();cancel=CancellationTokenSource.CreateLinkedTokenSource(lifetime);}
            pending=Execute();async Task Execute(){try{await action();}catch(OperationCanceledException){status.Text="Export zrušen; původní soubor zůstal zachovaný.";}
                catch(Exception e){status.Text="Operace se nezdařila: "+e.Message;}finally{if(closeRequested && !window.IsDisposed)window.BeginInvoke(window.Close);}}}
        void Button(FlowLayoutPanel bar,string text,string name,Action action,bool primary=false)
        {var button=ExplorerUi.Button(text,name,Math.Max(90,text.Length*7+16),primary);button.Click+=(_,_)=>{try{action();}catch(Exception e){status.Text=e.Message;}};bar.Controls.Add(button);}
        void MoveRow(int delta){int at=grid.CurrentCell?.RowIndex??-1;if(at<0 || at+delta<0 || at+delta>=grid.Rows.Count)return;
            grid.EndEdit();var row=grid.Rows[at];grid.Rows.RemoveAt(at);grid.Rows.Insert(at+delta,row);grid.CurrentCell=row.Cells[2];}
    }
}
