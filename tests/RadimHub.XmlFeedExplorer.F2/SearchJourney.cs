using System.Drawing.Imaging;
using System.Reflection;
using System.Text.Json;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Shell;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

public static partial class StartupHook
{
    private static async void BeginSearch(object? sender,EventArgs e)
    {
        if(Application.OpenForms.OfType<MainForm>().FirstOrDefault() is not { } shell) return;
        Application.Idle-=BeginSearch;
        Control.CheckForIllegalCrossThreadCalls=true;
        string output=Path.GetFullPath(Environment.GetEnvironmentVariable("RADIMHUB_F5_EVIDENCE")!);
        Directory.CreateDirectory(output);
        try
        {
            var run=new MappingJourney(shell,output);
            await run.VerifySearch(shell);
            File.WriteAllText(Path.Combine(output,"result.json"),JsonSerializer.Serialize(new
            {
                Process=Environment.ProcessPath,
                Build=typeof(MainForm).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
                shell.DeviceDpi,Tests=run.Passed,Images=run.Images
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
        public async Task VerifySearch(MainForm app)
        {
            await OpenShell();
            await BuildSearchFixture();
            app.Location=new Point(12,12);
            app.ClientSize=new Size(1500,875);
            Click(_screen,"NavigateSearch");
            var section=Field<Control>(_screen,"_search");
            var choices=Find<ComboBox>(_screen,"SearchTarget");
            await Until(()=>choices.Items.Cast<object>().Any(c=>c.ToString()=="EAN / GTIN"),"search metadata");
            var input=Find<TextBox>(_screen,"SearchText");
            var grid=Grid(_screen,"SearchResults");
            var pane=Find<Control>(_screen,"SearchRecordDetail");
            var detail=Grid(pane,"SearchDetailValues");
            var pictures=Find<ListBox>(pane,"SearchImageUrls");
            var image=Find<PictureBox>(pane,"SearchImagePreview");
            byte[] fixture=SearchPng();
            int requested=0,canceled=0;
            bool wait=false;
            SetField<Func<string,CancellationToken,Task<byte[]>>>(pane,"_fetchImage",async (_,token)=>
            {
                Interlocked.Increment(ref requested);
                try
                {
                    if(wait) await Task.Delay(Timeout.Infinite,token);
                    return fixture;
                }
                catch(OperationCanceledException) { Interlocked.Increment(ref canceled); throw; }
            });
            Choose(choices,"EAN / GTIN");
            input.Text="000042";
            Click(_screen,"SearchRun");
            await Until(()=>grid.RowCount==40 && detail.RowCount>0,"exact search first page with detail");
            Check(HasRow(grid,1,"000042") && HasRow(detail,2,"000042") && requested==0,"leading zero and no automatic image requests");
            await Capture(app,"01-vyhledavani-svetle");
            // Posun na konec tabulky připojí další připnutou stránku; tlačítka stránkování už nejsou.
            Check(_screen.Controls.Find("SearchNext",true).Length==0 && _screen.Controls.Find("SearchPrevious",true).Length==0,"no paging buttons");
            grid.CurrentCell=grid[0,grid.RowCount-1];
            await Until(()=>grid.RowCount==47,"next pinned page appended on scroll");
            await Task.Delay(300);
            Check(grid.RowCount==47 && HasRow(grid,1,"000042"),"appended page keeps loaded rows and stops at the end");
            grid.FirstDisplayedScrollingRowIndex=grid.RowCount-1;
            await Capture(app,"01b-docteno-pri-posunu");
            grid.FirstDisplayedScrollingRowIndex=0;grid.CurrentCell=grid[0,0];
            app.SetTheme(HubTheme.Dark);
            await Capture(app,"02-vyhledavani-tmave");
            await DriveModal(_screen,"SearchCoverage","SearchCoverageDialog",async form=>
            {
                var coverage=Grid(form,"SearchCoverageRows");
                Check(HasRow(coverage,1,"Bez aktivního indexu") && HasRow(coverage,1,"Prohledatelný"),"explicit coverage reasons");
                await Capture(form,"07-pokryti-indexu");
                Click(form,"SearchCoverageClose");
            });
            Passed.Add("Exact query across semantic GUIDs, leading zero, next/previous, partial coverage and both themes");

            var header=app.ClientSize;
            app.ClientSize=new Size(1150,730);
            await Task.Delay(120);
            Check(grid.ClientSize.Width>200 && pane.Width>200,"search panes resize");
            app.ClientSize=header;
            await DriveModal(_screen,"SearchWindow","SearchRecordWindow",async form=>
            {
                var values=Grid(form,"SearchDetailValues");
                await Until(()=>values.RowCount>=10,"record values");
                Check(HasRow(values,2,"000042") && HasRow(values,3,"000042"),"raw and interpreted");
                await Capture(form,"03-semanticke-hodnoty");
                SelectTab(form,"SearchRecordTabs","XML");
                Check(Find<TextBox>(form,"SearchXmlText").Text.Contains("000042"),"XML reconstructed");
                await Capture(form,"04-xml-detail");
                Click(form,"SearchCloseWindow");
            });
            await Until(()=>pictures.Items.Count==3,"image/gallery list");
            SelectTab(pane,"SearchRecordTabs","Obrázky");
            Click(pane,"SearchLoadImage");
            await Until(()=>image.Image!=null,"explicit decoded fixture");
            Check(requested==1 && image.Image!.Width==640,"image decode once for selected URL");
            await DriveModal(_screen,"SearchWindow","SearchRecordWindow",async form=>
            {
                var expanded=Find<Control>(form,"SearchRecordDetail");
                SetField<Func<string,CancellationToken,Task<byte[]>>>(expanded,"_fetchImage",(_,_)=>Task.FromResult(fixture));
                await Until(()=>Find<ListBox>(expanded,"SearchImageUrls").Items.Count==3,"expanded image list");
                SelectTab(expanded,"SearchRecordTabs","Obrázky");
                Click(expanded,"SearchLoadImage");
                await Until(()=>Find<PictureBox>(expanded,"SearchImagePreview").Image!=null,"expanded image");
                await Capture(form,"05-obrazky");
                Click(form,"SearchCloseWindow");
            });
            pictures.SelectedIndex=1;
            Check(image.Image==null && requested==1,"gallery selection invalidates old bitmap without fetching");
            wait=true;
            Click(pane,"SearchLoadImage");
            await Until(()=>requested==2,"pending image request");
            SelectRow(grid,1);
            await Until(()=>canceled==1 && pictures.Items.Count==3,"selecting result cancels image");
            Check(image.Image==null,"stale bitmap discarded");
            wait=false;
            SelectTab(pane,"SearchRecordTabs","Data");
            Passed.Add("Record modal, original XML, media URL roles, explicit decode and stale image cancellation");

            Find<CheckBox>(_screen,"SearchBulk").Checked=true;
            input.Text="000042\r\n000042\r\n000099\r\n\r\n";
            Click(_screen,"SearchRun");
            var bulk=Grid(_screen,"SearchBulkRows");
            await Until(()=>bulk.RowCount==5,"ordered bulk rows");
            Check(bulk.Rows.Cast<DataGridViewRow>().Count(r=>Equals(r.Cells[1].Value,"000042"))==2 &&
                HasRow(bulk,2,"Nenalezeno v prohledané části") && HasRow(bulk,2,"Neplatný vstup"),"bulk statuses");
            SelectRow(bulk,0);
            await Until(()=>grid.RowCount==40 && detail.RowCount>0,"bulk record detail");
            await Capture(app,"06-hromadne-vyhledavani");
            Check(Descendants(section).OfType<Label>().Any(l=>l.Text.Contains("neúplné pokrytí")),"bulk partial coverage status");

            Find<CheckBox>(_screen,"SearchBulk").Checked=false;
            input.Text="000042";
            Click(_screen,"SearchRun");
            Click(_screen,"SearchCancel");
            await Until(()=>Descendants(section).OfType<Label>().Any(l=>l.Text=="Dotaz byl zrušen."),"canceled search state");
            Click(_screen,"SearchRun");
            await Until(()=>grid.RowCount==40,"repeat after cancellation");
            SelectRow(grid,1);
            await Until(()=>Find<TextBox>(pane,"SearchXmlText").Text.Contains("Jantarová lampa 02"),"selected record XML identity");
            SelectTab(pane,"SearchRecordTabs","XML");
            var approval=Answer("Otevření v prohlížeči",6);
            Click(pane,"SearchOpenViewer");
            await approval;
            var viewer=Field<Control>(_screen,"_viewer");
            var hash=_scheduler.Catalog.Load(_feed).LastSuccess!.Hash;
            await Until(()=>Field<Label>(viewer,"_document").Text.Contains(hash[..12]) &&
                Find<TextBox>(viewer,"ViewerOrdinal").Text=="2","viewer opens exact snapshot occurrence");
            Click(_screen,"NavigateSearch");
            Click(_screen,"SearchRun");
            await _module.ShutdownAsync(CancellationToken.None);
            Passed.Add("Bulk preserves duplicates and zeroes, drill-down, cancellation, exact Viewer navigation and safe shutdown");

            var assembly=pane.GetType().Assembly;
            var decode=assembly.GetType("RadimHub.Modules.XmlFeedExplorer.SearchImage")!.GetMethod("Decode",BindingFlags.Static|BindingFlags.NonPublic)!;
            AssertBad([0x48,0x54,0x4d,0x4c]);
            AssertBad(new byte[ProductImageSource.MaximumBytes+1]);
            byte[] oversized=fixture.ToArray();
            oversized[16]=0x01;
            AssertBad(oversized);
            Passed.Add("Image format, byte and dimension limits");

            void AssertBad(byte[] value)
            {
                try { decode.Invoke(null,[value]); throw new InvalidOperationException("Malformed image accepted"); }
                catch(TargetInvocationException error) when(error.InnerException is InvalidDataException) { }
            }
        }

        private async Task BuildSearchFixture(bool hardening=false, bool polish=false)
        {
            var catalog=_scheduler.Catalog;
            var worker=new WorkerClient(Path.Combine(AppContext.BaseDirectory,"XmlWorker","RadimHub.XmlWorker.exe"));
            var mapper=_scheduler.CreateMapping();
            var acquirer=new FeedAcquirer(catalog,worker);
            await Task.Run(()=>catalog.SetProductSchema(true));
            var schema=await Task.Run(catalog.ReadSemanticSchema);
            string firstXml="<catalog>"+string.Concat(Enumerable.Range(1,46).Select(i=>
                $"""<product id="000042"><title>Jantarová lampa {i:00}</title><brand>Orion</brand><img>https://images.example.com/main.png</img><gallery><image>https://images.example.com/a.png</image><image>https://images.example.com/b.png</image></gallery>{(hardening?Extra(i):"")}</product>"""))+"</catalog>";
            await File.WriteAllTextAsync(_fixture,firstXml);
            await Build(_feed,"product",hardening?["@id","title","brand","img","gallery/image","price"]:["@id","title","brand","img","gallery/image"],
                hardening?["gtin","name","brand","image","gallery","sale_price"]:["gtin","name","brand","image","gallery"],true);
            string path=Path.Combine(_root,"alternativni.xml");
            await File.WriteAllTextAsync(path,"<list><entry><ean>000042</ean><name>Lampa Delta</name><supplier>Atlas</supplier></entry></list>");
            var other=new Feed(Guid.NewGuid(),"Studio Delta · kolekce",[new(Guid.NewGuid(),SourceKind.File,path)],[]);
            await Task.Run(()=>catalog.SaveFeed(other));
            await Build(other.Id,"entry",["ean","name","supplier"],["gtin","name","brand"],false);

            async Task Build(Guid feed,string node,string[] selectors,string[] fields,bool trigram)
            {
                await Task.Run(async ()=>
                {
                    var receipt=await acquirer.AcquireAsync(feed);
                    var snapshot=receipt.AcquisitionId!.Value;
                    var profile=await mapper.ProfileSnapshotAsync(feed,snapshot);
                    var path=profile.Paths.Single(p=>p.Path.Kind==NodeKind.Element && p.Path.LocalName==node);
                    var plan=new MappingPlan(path.Path.Canonical,new(),fields.Select((key,i)=>
                    {
                        var f=schema.Fields.Single(x=>x.Key==key);
                        var policy = polish ? key switch
                        {
                            "gallery" => Multiplicity.First,
                            "gtin" => Multiplicity.ExactlyOne,
                            "sale_price" => Multiplicity.ExactlyOne,
                            _ => f.Multiple?Multiplicity.All:Multiplicity.First
                        } : f.Multiple?Multiplicity.All:Multiplicity.First;
                        return new MappingField(f.Id,f.Name,selectors[i],f.Category,Policy:policy,
                            Type:hardening && f.Key=="sale_price"?Interpretation.Number:Interpretation.Text);
                    }).ToArray());
                    var draft=catalog.SaveEditorDraft(feed,null,plan,[]);
                    var preview=await mapper.PreviewEditorAsync(feed,snapshot,profile.Id,plan,[],[1]);
                    var signed=catalog.ConfirmEditorDraft(draft.RevisionId,snapshot,profile.Id,preview.Proof);
                    var index=await new FeedIndex(catalog,worker).BuildAsync(feed,new(IndexMode.Semantic,RevisionId:signed.RevisionId,Trigram:trigram));
                    catalog.ActivateGeneration(index.Identity,null);
                });
            }

            static string Extra(int i) =>
                $"<price>{(i==1?"-12.5":"0.25")}</price><notes><empty code=\"\"/><summary>{new string('ž',145)}</summary>"+
                (i==2?$"<variants><detail>{new string('x',9000)}</detail><missing/></variants>":"")+"</notes>";
        }

        private static byte[] SearchPng()
        {
            using var bitmap=new Bitmap(640,400);
            using var drawing=Graphics.FromImage(bitmap);
            drawing.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            drawing.Clear(Color.FromArgb(239,230,213));
            using var muted=new SolidBrush(Color.FromArgb(192,167,136));
            using var amber=new SolidBrush(Color.FromArgb(194,100,41));
            using var pole=new SolidBrush(Color.FromArgb(73,47,35));
            using var shine=new SolidBrush(Color.FromArgb(239,171,104));
            drawing.FillEllipse(muted,193,318,259,47);
            drawing.FillEllipse(pole,236,318,171,34);
            drawing.FillRectangle(pole,310,149,19,180);
            drawing.FillPolygon(amber,[new Point(274,101),new Point(365,101),new Point(409,207),new Point(230,207)]);
            drawing.FillEllipse(shine,230,187,179,34);
            drawing.FillEllipse(amber,274,87,91,25);
            using var stream=new MemoryStream();
            bitmap.Save(stream,ImageFormat.Png);
            return stream.ToArray();
        }
    }
}
