using System.Data.Common;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Shell;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

public static partial class StartupHook
{
    private static async void BeginSearchHardening(object? sender,EventArgs e)
    {
        if(Application.OpenForms.OfType<MainForm>().FirstOrDefault() is not { } shell) return;
        Application.Idle-=BeginSearchHardening;
        Control.CheckForIllegalCrossThreadCalls=true;
        string output=Path.GetFullPath(Environment.GetEnvironmentVariable("RADIMHUB_F51_EVIDENCE")!);
        Directory.CreateDirectory(output);
        try
        {
            var run=new MappingJourney(shell,output);
            string excel=await run.VerifySearchHardening(shell);
            File.WriteAllText(Path.Combine(output,"result.json"),JsonSerializer.Serialize(new
            {
                Process=Environment.ProcessPath,
                Build=typeof(MainForm).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
                shell.DeviceDpi,Tests=run.Passed,Images=run.Images,Excel=excel
            },new JsonSerializerOptions {WriteIndented=true}));
        }
        catch(Exception error)
        {
            File.WriteAllText(Path.Combine(output,"failed.txt"),error.ToString());
            Environment.ExitCode=1;
        }
        finally { if(!shell.IsDisposed) shell.Close(); }
    }

    private sealed partial class MappingJourney
    {
        private const string XmlSpreadsheet="XML Spreadsheet";
        private static readonly XNamespace SpreadsheetNamespace="urn:schemas-microsoft-com:office:spreadsheet";
        private const BindingFlags HiddenInstance=BindingFlags.Instance|BindingFlags.NonPublic;
        private const BindingFlags HiddenStatic=BindingFlags.Static|BindingFlags.NonPublic;

        public async Task<string> VerifySearchHardening(MainForm app)
        {
            await OpenShell();
            await BuildSearchFixture(hardening:true);
            app.Location=new Point(12,12);
            app.ClientSize=new Size(1500,875);
            app.SetTheme(HubTheme.Light);
            Click(_screen,"NavigateSearch");
            var section=Field<Control>(_screen,"_search");
            var input=Find<TextBox>(section,"SearchText");
            var choices=Find<ComboBox>(section,"SearchTarget");
            var grid=Grid(section,"SearchResults");
            var pane=Find<Control>(section,"SearchRecordDetail");
            await Until(()=>choices.Items.Cast<object>().Any(c=>c.ToString()=="EAN / GTIN"),"search metadata");
            Choose(choices,"EAN / GTIN");
            SetField(section,"_pinInterval",TimeSpan.FromMilliseconds(180));
            using var block=new RenewalBlock();
            SetField<Func<IndexSearch,TimeSpan,CancellationToken,bool>>(section,"_renewPins",block.Renew);
            input.Text="000042";
            await Search();

            await CheckStructure();
            CheckGeometry();
            await Capture(app,"02-vyber-a-kopirovani");
            string excel=CheckClipboard(section.GetType().Assembly);
            await CheckRenewals();
            return excel;

            async Task Search()
            {
                Click(section,"SearchRun");
                await Until(()=>grid.RowCount==40 && Field<object?>(section,"_run")!=null,"search result page");
            }

            async Task CheckStructure()
            {
                SelectTab(pane,"SearchRecordTabs","Uzly");
                var tree=Find<TreeView>(pane,"SearchOriginalTree");
                await Until(()=>tree.Nodes.Count>0,"complete tree from index");
                var notes=tree.Nodes[0].Nodes.Cast<TreeNode>().Single(n=>n.Text=="notes");
                var empty=notes.Nodes.Cast<TreeNode>().Single(n=>n.Text=="empty");
                var summary=notes.Nodes.Cast<TreeNode>().Single(n=>n.Text=="summary").Nodes[0];
                Check(empty.ToolTipText.Contains("chybí") && empty.Nodes[0].Text.Contains("(prázdné)"),"empty element and present empty attribute");
                Check(summary.Text.EndsWith('…') && summary.ToolTipText.Contains("Úplná hodnota"),"visual truncation distinct from lost data");
                tree.SelectedNode=summary;
                ((ToolStripMenuItem)tree.ContextMenuStrip!.Items[0]).PerformClick();
                Check(Clipboard.GetText()==new string('ž',145),"visual truncation does not clip copy");
                SelectRow(grid,1);
                await Until(()=>Field<Label>(pane,"_treeNote").Text.Contains("Přítomnost neznámá"),"limited tree notice");
                var limited=FindTreeNode(tree.Nodes,n=>n.Text.StartsWith("[Zkráceno]",StringComparison.Ordinal));
                Check(limited?.Parent?.Text.StartsWith("[Možná neúplné]",StringComparison.Ordinal)==true &&
                    limited.ToolTipText.Contains("pouze začátek"),"definite leaf truncation; open ancestor uncertain");
                tree.SelectedNode=limited;
                ((ToolStripMenuItem)tree.ContextMenuStrip!.Items[0]).PerformClick();
                string prefix=Clipboard.GetText();
                Check(prefix.StartsWith("[Zkráceno] x") && prefix.Length<9000,"copied truncated value carries marker");
                var detail=Field<RecordDetail>(pane,"_detail");
                var oldDetail=detail with {Events=detail.Events.Select(ev=>ev with {Truncated=false}).ToArray()};
                var fragment=section.GetType().Assembly.GetType("RadimHub.Modules.XmlFeedExplorer.SearchPresentation")!
                    .GetMethod("Fragment",HiddenStatic)!.Invoke(null,[oldDetail])!;
                var values=(IReadOnlyList<ViewerValue>)fragment.GetType().GetProperty("Values")!.GetValue(fragment)!;
                Check(values.Last().BoundaryLimited && !values.Last().Limited,"old generation uses conservative boundary");
                var xml=Find<TextBox>(pane,"SearchXmlText");
                Check(xml.Text.Contains("000042") && Field<Label>(pane,"_xmlNote").Text.Contains("Rekonstruovaný"),"indexed XML labelled");
                SelectTab(pane,"SearchRecordTabs","XML");
                var confirmation=Answer("Kopírování XML",6);
                Click(pane,"SearchCopyXml");
                await confirmation;
                Check(Clipboard.GetText().StartsWith("Rekonstruovaný výřez indexu · neúplný\r\n[Možná neúplné]",StringComparison.Ordinal),
                    "copied XML labels reconstruction and incompleteness");
                SelectTab(pane,"SearchRecordTabs","Uzly");
                app.SetTheme(HubTheme.Dark);
                await DriveModal(section,"SearchWindow","SearchRecordWindow",async form=>
                {
                    SelectTab(form,"SearchRecordTabs","Struktura");
                    var modalTree=Find<TreeView>(form,"SearchOriginalTree");
                    await Until(()=>modalTree.Nodes.Count>0,"expanded limited tree");
                    modalTree.ExpandAll();
                    modalTree.SelectedNode=FindTreeNode(modalTree.Nodes,n=>n.Text.StartsWith("[Zkráceno]",StringComparison.Ordinal));
                    await Capture(form,"01-omezeny-indexovy-vyrez");
                    Click(form,"SearchCloseWindow");
                });
                app.SetTheme(HubTheme.Light);
                await Until(()=>Find<Button>(section,"SearchWindow").Enabled,"detail dialog released");
                Passed.Add("A · complete and limited indexed tree, definite and legacy truncation, visible preview, empty and missing, labelled copy");
            }

            void CheckGeometry()
            {
                int name=Column("Název"), brand=Column("Značka"), price=Column("Prodejní cena"), gtin=Column("EAN / GTIN");
                Invoke(grid,"OnColumnHeaderMouseClick",new DataGridViewCellMouseEventArgs(name,-1,0,0,
                    new MouseEventArgs(MouseButtons.Left,1,0,0,0)));
                Check(grid[name,0].Value?.ToString()=="Jantarová lampa 01","sorted page");
                grid.Columns[price].DisplayIndex=2;
                grid.Columns[brand].Visible=false;
                grid.SelectionMode=DataGridViewSelectionMode.CellSelect;
                grid.CurrentCell=grid[gtin,0];
                grid.ClearSelection();
                grid[gtin,0].Selected=true;
                grid[name,2].Selected=true;
                grid[price,2].Selected=true;
                Invoke(grid,"OnCellMouseDown",new DataGridViewCellMouseEventArgs(name,2,0,0,
                    new MouseEventArgs(MouseButtons.Right,1,0,0,0)));
                Check(grid.SelectedCells.Count==3,"context click preserves sparse selection");
                Menu("Kopírovat výběr");
                var copied=ReadClipboard();
                var rows=SpreadsheetRows(copied.Xml);
                var cols=grid.Columns.Cast<DataGridViewColumn>().Where(c=>c.Visible).OrderBy(c=>c.DisplayIndex).ToArray();
                int origin=Array.FindIndex(cols,col=>col.Index==gtin);
                int nameOffset=Array.FindIndex(cols,col=>col.Index==name)-origin;
                int priceOffset=Array.FindIndex(cols,col=>col.Index==price)-origin;
                Check(rows.Length==3 && rows.All(r=>r.Length==nameOffset+1) && rows[0].Count(c=>c.Value.Length>0)==1 &&
                    rows[0][0]==("String","000042") && rows[1].All(c=>c.Value.Length==0) &&
                    rows[2][nameOffset]==("String","Jantarová lampa 03") && rows[2][priceOffset]==("Number","0.25"),
                    "sparse visual rectangle preserves row gaps and only selected cells");
                var plain=copied.Text.Split("\r\n").Select(row=>row.Split('\t')).ToArray();
                Check(plain.Length==3 && plain.All(r=>r.Length==nameOffset+1) && plain[1].All(string.IsNullOrEmpty),
                    "text path keeps geometry");
                Invoke(grid,"OnKeyDown",new KeyEventArgs(Keys.Control|Keys.C));
                Check(ReadClipboard()==copied,"Ctrl+C and context menu publish identical content");
                grid.CurrentCell=grid[price,0];
                grid.ClearSelection();
                grid[price,0].Selected=true;
                Menu("Kopírovat buňku");
                Check(SpreadsheetRows(ReadClipboard().Xml).Single().Single()==("Number","-12.5"),"single typed cell");
                grid.SelectionMode=DataGridViewSelectionMode.FullRowSelect;
                SelectRow(grid,0);
                Invoke(grid,"OnKeyDown",new KeyEventArgs(Keys.Control|Keys.C));
                Check(SpreadsheetRows(ReadClipboard().Xml).Single().Length==cols.Length,"full row includes only visible columns");
                grid.SelectionMode=DataGridViewSelectionMode.CellSelect;
                grid.CurrentCell=grid[gtin,0];
                grid.ClearSelection();
                grid[gtin,0].Selected=true;
                grid[name,2].Selected=true;
                Menu("Kopírovat výběr");
                Passed.Add("D · sorted grid, hidden and reordered columns, holes, blank intervening row, single cell and whole row");

                int Column(string title)=>grid.Columns.Cast<DataGridViewColumn>().Single(c=>c.HeaderText==title).Index;
                void Menu(string title)=>grid.ContextMenuStrip!.Items.OfType<ToolStripMenuItem>().Single(i=>i.Text==title).PerformClick();
            }

            async Task CheckRenewals()
            {
                var search=Session();
                string id=Field<string>(search,"session");
                var queryDone=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                section.GetType().GetMethod("Begin",HiddenInstance,null,[typeof(Func<CancellationToken,Task>)],null)!
                    .Invoke(section,[new Func<CancellationToken,Task>(async token=>
                    {
                        Check((await Task.Run(()=>search.Query("000042").Next(token),token)).Count>0,"active pinned query has hits");
                        await queryDone.Task.WaitAsync(token);
                    })]);
                LowerDeadline(id);
                await Until(()=>Deadline(id)>DateTimeOffset.UtcNow.ToUnixTimeSeconds()+100,"renew while query work pending");
                Check(!Field<Task>(section,"_work").IsCompleted,"search work still pending when pins renewed");
                queryDone.SetResult();
                await Until(()=>Field<Task>(section,"_work").IsCompleted,"query work released");

                var identity=search.Generations.Single(g=>g.FeedId==_feed);
                await DriveModal(section,"SearchWindow","SearchRecordWindow",async form=>
                {
                    var detailPane=Find<Control>(form,"SearchRecordDetail");
                    await Until(()=>Find<TextBox>(detailPane,"SearchXmlText").Text.Contains("Jantarová"),"modal detail ready");
                    LowerDeadline(id);
                    await Until(()=>Deadline(id)>DateTimeOffset.UtcNow.ToUnixTimeSeconds()+100,"pins renewed while modal open");
                    await ActivateReplacement(identity);
                    await Until(()=>Field<Label>(section,"_status").Text.Contains("novější generaci"),"new generation reported");
                    Check(search.Generations.Contains(identity) && search.OpenDetail(identity,1).Identity==identity,"old generation still readable");
                    SelectTab(form,"SearchRecordTabs","XML");
                    var approval=Answer("Otevření v prohlížeči",6);
                    Click(detailPane,"SearchOpenViewer");
                    await approval;
                });
                var viewer=Field<Control>(_screen,"_viewer");
                await Until(()=>Field<Label>(viewer,"_document").Text.Contains(identity.Hash[..12]),"Viewer opens exact old snapshot");
                await Until(()=>Deadline(id)==0,"navigation releases old session");
                Click(_screen,"NavigateSearch");
                await Search();

                // Take a real SQLite write lock and check that an unsuccessful attempt keeps the search usable.
                search=Session();
                id=Field<string>(search,"session");
                using(var session=OpenPinConnection(out DbConnection db))
                using(var transaction=db.BeginTransaction())
                {
                    Check(!await Task.Run(()=>search.TryRenew(TimeSpan.FromMinutes(3))),"busy database gives retryable result");
                    Check(search.OpenDetail(search.Generations.Single(g=>g.FeedId==_feed),1).Ordinal==1,"reads remain usable during contention");
                }
                LowerDeadline(id);
                await Until(()=>Deadline(id)>DateTimeOffset.UtcNow.ToUnixTimeSeconds()+100,"renewal recovers after contention");

                WriteDeadline(id,0);
                await Until(()=>Field<Label>(section,"_status").Text.Contains("vypršela") && grid.RowCount==0,"actual expiration invalidates and reports");
                await Until(()=>PinSql("SELECT count(*) FROM GenerationPins WHERE session=@id",id,0)==0 &&
                    Field<Task>(section,"_work").IsCompleted,"expiration removed pin rows");
                await Search();

                await ChangeDuringRenewal(()=>input.Text="000043","replacement cancels and joins old renewal");
                input.Text="000042";
                await Search();
                await ChangeDuringRenewal(()=>Click(_screen,"NavigateLibrary"),"view exit cancels and joins old renewal");
                Click(_screen,"NavigateSearch");
                await Search();
                Task? shutdown=null;
                await ChangeDuringRenewal(()=>shutdown=_module.ShutdownAsync(CancellationToken.None),"module shutdown joins renewal");
                await shutdown!;
                Passed.Add("B · renewal during query and modal, generation replacement and historical Viewer, SQLite contention, expiration and join on replacement/exit/shutdown");

                async Task ChangeDuringRenewal(Action change,string evidence)
                {
                    string old=Field<string>(Session(),"session");
                    block.Arm();
                    try
                    {
                        await Until(()=>block.Entered,"renewal enters worker");
                        change();
                        await Until(()=>block.Canceled,"renewal canceled before releasing session");
                        Check(Deadline(old)>0 && block.InFlight==1,"pin held until blocked renewal can leave");
                    }
                    finally { block.Resume(); }
                    await Until(()=>Deadline(old)==0 && block.InFlight==0,evidence);
                }
            }

            IndexSearch Session()=>Field<IndexSearch>(Field<object>(section,"_run"),"<Session>k__BackingField");
        }

        private async Task ActivateReplacement(GenerationIdentity identity)
        {
            string xml=await File.ReadAllTextAsync(_fixture);
            await File.WriteAllTextAsync(_fixture,xml.Replace("Jantarová lampa","Nová jantarová lampa",StringComparison.Ordinal));
            await Task.Run(async ()=>
            {
                var catalog=_scheduler.Catalog;
                var worker=new WorkerClient(Path.Combine(AppContext.BaseDirectory,"XmlWorker","RadimHub.XmlWorker.exe"));
                await new FeedAcquirer(catalog,worker).AcquireAsync(_feed);
                var next=await new FeedIndex(catalog,worker).BuildAsync(_feed,new(IndexMode.Semantic,RevisionId:identity.RevisionId,Trigram:true));
                catalog.ActivateGeneration(next.Identity,identity.GenerationId);
            });
        }

        private IDisposable OpenPinConnection(out DbConnection db)
        {
            var catalog=_scheduler.Catalog;
            var session=(IDisposable)catalog.GetType().GetMethod("OpenIndexSession",HiddenInstance)!.Invoke(catalog,[1])!;
            db=Field<DbConnection>(session,"Db");
            return session;
        }

        private long Deadline(string id)=>PinSql("SELECT coalesce(max(expires),0) FROM GenerationPins WHERE session=@id",id,0);
        private void LowerDeadline(string id)=>WriteDeadline(id,DateTimeOffset.UtcNow.ToUnixTimeSeconds()+40);
        private void WriteDeadline(string id,long deadline)=>PinSql("UPDATE GenerationPins SET expires=@expiry WHERE session=@id",id,deadline);

        private long PinSql(string sql,string id,long deadline)
        {
            using var session=OpenPinConnection(out DbConnection db);
            using var cmd=db.CreateCommand();
            cmd.CommandText=sql;
            Add("@id",id);
            if(sql.Contains("@expiry",StringComparison.Ordinal)) Add("@expiry",deadline);
            return (long?)cmd.ExecuteScalar()??0;

            void Add(string name,object value)
            {
                var parameter=cmd.CreateParameter();
                parameter.ParameterName=name;
                parameter.Value=value;
                cmd.Parameters.Add(parameter);
            }
        }

        private sealed class RenewalBlock : IDisposable
        {
            private readonly ManualResetEventSlim _resume=new(true);
            private int _armed,_entered,_canceled,_inFlight;
            public bool Entered=>Volatile.Read(ref _entered)>0;
            public bool Canceled=>Volatile.Read(ref _canceled)>0;
            public int InFlight=>Volatile.Read(ref _inFlight);

            public void Arm()
            {
                Volatile.Write(ref _entered,0);
                Volatile.Write(ref _canceled,0);
                _resume.Reset();
                Volatile.Write(ref _armed,1);
            }

            public bool Renew(IndexSearch search,TimeSpan lease,CancellationToken token)
            {
                if(Interlocked.Exchange(ref _armed,0)==0) return search.TryRenew(lease,token);
                Interlocked.Increment(ref _inFlight);
                Volatile.Write(ref _entered,1);
                try
                {
                    using var registration=token.Register(()=>Volatile.Write(ref _canceled,1));
                    if(!_resume.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException("test renewal gate");
                    return search.TryRenew(lease,token);
                }
                finally { Interlocked.Decrement(ref _inFlight); }
            }

            public void Resume()=>_resume.Set();
            public void Dispose() { _resume.Set(); _resume.Dispose(); }
        }

        private static TreeNode? FindTreeNode(TreeNodeCollection nodes,Func<TreeNode,bool> match)
        {
            foreach(TreeNode node in nodes)
            {
                if(match(node)) return node;
                if(FindTreeNode(node.Nodes,match) is { } result) return result;
            }
            return null;
        }

        private static void Invoke(Control control,string method,EventArgs args)=>
            control.GetType().GetMethod(method,HiddenInstance)!.Invoke(control,[args]);

        private static (string Xml,string Text) ReadClipboard()
        {
            var data=Clipboard.GetDataObject()!;
            using var stream=(MemoryStream)data.GetData(XmlSpreadsheet,false)!;
            return (Encoding.UTF8.GetString(stream.ToArray()).TrimEnd('\0'),(string)data.GetData(DataFormats.UnicodeText,false)!);
        }

        private static (string? Type,string Value)[][] SpreadsheetRows(string xml)=>
            XDocument.Parse(xml,LoadOptions.PreserveWhitespace).Descendants(SpreadsheetNamespace+"Row").Select(row=>
                row.Elements(SpreadsheetNamespace+"Cell").Select(cell=>
                {
                    var data=cell.Element(SpreadsheetNamespace+"Data");
                    return ((string?)data?.Attribute(SpreadsheetNamespace+"Type"),data?.Value??"");
                }).ToArray()).ToArray();

        private string CheckClipboard(Assembly assembly)
        {
            var clipboard=assembly.GetType("RadimHub.Modules.XmlFeedExplorer.SearchClipboard")!;
            var cell=assembly.GetType("RadimHub.Modules.XmlFeedExplorer.SearchClipboardCell")!;
            Type nullable=typeof(Nullable<>).MakeGenericType(cell);
            var encode=clipboard.GetMethod("Encode",HiddenStatic)!;
            var write=(Action<DataObject>)clipboard.GetMethod("Write",HiddenStatic)!.CreateDelegate(typeof(Action<DataObject>));
            var content=new (string Text,bool Number,bool Limited)[][]
            {
                [("000042",false,false),("-12.5",true,false),("0.25",true,false),("Žluťoučký kůň\nřádek\třádek",false,false)],
                [("",false,false),("=1+1",false,false),("＝1+1",false,false),("\u200B+1+1",false,false)],
                [("-12.5",false,false),("[Zkráceno] začátek",false,true),("\t@1+1",false,false),("a\u0000b",false,false)]
            };
            object payload=Encode(content);
            string failed=Publish(payload,_=>throw new ExternalException());
            Check(failed=="Schránka je právě nedostupná.","clipboard error never reported as success");
            Reject([[("",false,false)]],"empty payload");
            Reject([[(new string('x',1_000_001),false,false)]],"character limit");
            Reject(Enumerable.Repeat(content[0],1251).ToArray(),"area limit");
            var longValue=Encode([[(new string('x',32768),false,false)]]);
            Check(longValue.GetType().GetProperty("Xml")!.GetValue(longValue)==null,"long value offered as text");

            string status=Publish(payload,write);
            Check(status.Contains("zapsány viditelným kódem") && status.Contains("neúplné údaje"),"clipboard discloses representation changes");
            var data=ReadClipboard();
            var parsed=SpreadsheetRows(data.Xml);
            Check(parsed[0][0]==("String","000042") && parsed[0][1]==("Number","-12.5") && parsed[0][2]==("Number","0.25") &&
                parsed[0][3]==("String",content[0][3].Text) && parsed[1][0]==("String","") && parsed[2][0]==("String","-12.5") &&
                parsed[2][3]==("String","a\\u0000b"),"XML typed values and explicit escaped unsupported control");
            Check(!data.Xml.Contains("Formula",StringComparison.Ordinal) && parsed[1][1]==("String","=1+1") &&
                parsed[1][2]==("String","＝1+1") && parsed[1][3]==("String","\u200B+1+1"),"formula variants are literal");
            var plain=data.Text.Split("\r\n").Select(row=>row.Split('\t')).ToArray();
            Check(plain.Length==3 && plain.All(row=>row.Length==4) && plain[0][0]=="[Text] 000042" &&
                plain[0][3].Contains("\\n") && plain[0][3].Contains("\\t") && plain[1][0]=="" &&
                plain[1].Skip(1).All(v=>v.StartsWith("[Text] ",StringComparison.Ordinal)) &&
                plain[2][0]=="[Text] -12.5" && plain[2][2].StartsWith("[Text] ",StringComparison.Ordinal),
                "text fallback retains boundaries and neutralizes suspicious prefixes and controls");
            Passed.Add("C · native XML Spreadsheet plus safe Unicode fallback, number provenance, text/control/empty/limits, clipboard error");
            return PasteIntoExcel(()=>Publish(payload,write),content[0][3].Text);

            object Encode((string Text,bool Number,bool Limited)[][] values)
            {
                var shape=Array.CreateInstance(nullable.MakeArrayType(),values.Length);
                for(int r=0;r<values.Length;r++)
                {
                    var row=Array.CreateInstance(nullable,values[r].Length);
                    for(int c=0;c<values[r].Length;c++)
                    {
                        var v=values[r][c];
                        row.SetValue(Activator.CreateInstance(cell,v.Text,v.Number,v.Limited),c);
                    }
                    shape.SetValue(row,r);
                }
                return encode.Invoke(null,[shape])!;
            }

            static string Publish(object value,Action<DataObject> writer)=>
                (string)value.GetType().GetMethod("Publish",HiddenInstance)!.Invoke(value,[writer])!;

            void Reject((string,bool,bool)[][] value,string description)
            {
                try { Encode(value); }
                catch(TargetInvocationException error) when(error.InnerException is InvalidDataException) { return; }
                throw new InvalidOperationException("Clipboard encoding should reject "+description);
            }
        }

        private static string PasteIntoExcel(Action copy,string multiline)
        {
            var excelType=Type.GetTypeFromProgID("Excel.Application");
            if(excelType==null) return "Skipped: Excel is not registered";
            var running=Process.GetProcessesByName("EXCEL");
            try { if(running.Length>0) return "Skipped: Excel is already open"; }
            finally { foreach(var process in running) process.Dispose(); }
            dynamic excel;
            try { excel=Activator.CreateInstance(excelType)!; }
            catch(COMException error) { return $"Skipped: Excel could not be started (0x{error.HResult:X8})"; }
            dynamic? book=null, sheet=null, destination=null;
            try
            {
                excel.DisplayAlerts=false;
                excel.AutomationSecurity=3;
                excel.EnableEvents=false;
                book=excel.Workbooks.Add(-4167);
                sheet=book.Worksheets[1];
                destination=sheet.Range["A1"];
                copy();
                sheet.Paste(destination);
                object[,] values=sheet.Range["A1:D3"].Value2;
                Check(values[1,1] is string id && id=="000042" && values[1,2] is double negative && negative==-12.5 &&
                    values[1,3] is double fraction && fraction==0.25 && Equals(values[1,4],multiline),"Excel preserves literal ID, numbers and multiline/tab/Unicode");
                Check((values[2,1] is null or "") && Equals(values[2,2],"=1+1") && Equals(values[2,3],"＝1+1") &&
                    Equals(values[2,4],"\u200B+1+1") && Equals(values[3,1],"-12.5") && Equals(values[3,3],"\t@1+1") &&
                    !(bool)sheet.Range["B2"].HasFormula && !(bool)sheet.Range["C2"].HasFormula && !(bool)sheet.Range["D2"].HasFormula &&
                    !(bool)sheet.Range["C3"].HasFormula,"Excel pastes formula-like values as text and preserves blank geometry");
                return $"Passed: Excel {excel.Version}, normal Paste into a new, unsaved workbook (typed values, geometry, no formulas)";
            }
            finally
            {
                if(book!=null) book.Close(false);
                excel.Quit();
                foreach(object? item in new object?[] {destination,sheet,book,excel})
                    if(item!=null) Marshal.FinalReleaseComObject(item);
            }
        }
    }
}
