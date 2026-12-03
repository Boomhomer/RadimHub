using System.Drawing.Imaging;
using System.Net;
using System.Reflection;
using System.Security;
using System.Text;
using System.Text.Json;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.ImageDownloading;
using RadimHub.Shell;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

public static partial class StartupHook
{
    private static async void BeginG62(object? sender,EventArgs e)
    {
        if(Application.OpenForms.OfType<MainForm>().FirstOrDefault() is not {} app)return;
        Application.Idle-=BeginG62;
        Control.CheckForIllegalCrossThreadCalls=true;
        string path=Path.GetFullPath(Environment.GetEnvironmentVariable("RADIMHUB_G62_EVIDENCE")!);
        Directory.CreateDirectory(path);
        try
        {
            var journey=new MappingJourney(app,path);
            await journey.VerifyG62(app);
            File.WriteAllText(Path.Combine(path,"result.json"),JsonSerializer.Serialize(new{Process=Environment.ProcessPath,
                Build=typeof(MainForm).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
                Dpi=app.DeviceDpi,Tests=journey.Passed,Images=journey.DpiImages},new JsonSerializerOptions{WriteIndented=true}));
        }
        catch(Exception error){File.WriteAllText(Path.Combine(path,"failed.txt"),error.ToString());Environment.ExitCode=1;}
        finally{if(!app.IsDisposed)app.Close();}
    }

    private sealed partial class MappingJourney
    {
        internal async Task VerifyG62(MainForm app)
        {
            await OpenShell();
            app.ClientSize=new(1530,900);
            var catalog=_scheduler.Catalog;
            catalog.SetProductSchema(true);
            var schema=catalog.ReadSemanticSchema().Fields.ToDictionary(f=>f.Key);
            var worker=new WorkerClient(Path.Combine(AppContext.BaseDirectory,"XmlWorker","RadimHub.XmlWorker.exe"));
            var feedB=Guid.NewGuid();
            var sourceA=await Build(_feed,"Ateliér Orion · syntetický","other.png",["one.svg"],null);
            var sourceB=await Build(feedB,"Studio Boreal · syntetický","light.png",["light.png","brand.svg","retry.png","spare.png"],null);

            byte[] png;
            using(var bitmap=new Bitmap(384,240))
            using(var canvas=Graphics.FromImage(bitmap))
            using(var bytes=new MemoryStream())
            {
                canvas.Clear(Color.FromArgb(238,232,218));
                using var dark=new SolidBrush(Color.FromArgb(58,78,94));
                using var brass=new SolidBrush(Color.FromArgb(192,121,58));
                using var pen=new Pen(Color.FromArgb(58,78,94),8);
                canvas.FillEllipse(brass,130,38,124,80);canvas.FillEllipse(dark,150,187,86,24);
                canvas.DrawLine(pen,192,109,192,193);canvas.FillRectangle(dark,139,112,106,11);
                bitmap.Save(bytes,ImageFormat.Png);png=bytes.ToArray();
            }
            byte[] vector=Encoding.UTF8.GetBytes("<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 160 96'><g transform='translate(0 3)'><path d='M 16 70 L 56 24 L 90 61 L 114 42 L 144 70 Z' fill='#b56e39'/><circle cx='125' cy='24' r='8' fill='#436479'/></g></svg>");
            var transport=new WorkspaceMedia(png,vector);
            var operations=Field<object>(_screen,"_operations");
            var constructor=typeof(ImageDownloadEngine).GetConstructor(BindingFlags.Instance|BindingFlags.NonPublic,null,
                [typeof(ImageDownloadSettings),typeof(HttpMessageHandler)],null)!;
            Func<ImageDownloadSettings,ImageDownloadEngine> factory=options=>(ImageDownloadEngine)constructor.Invoke([options,new WorkspaceHandler(transport)]);
            operations.GetType().GetProperty("CreateImageDownloader",BindingFlags.Instance|BindingFlags.NonPublic)!.SetValue(operations,factory);

            Click(_screen,"NavigateAnalysis");SelectTab(_screen,"AnalyticsWorkspaces","Obohacování dat");
            var fields=Grid(_screen,"EnrichmentFields");await Until(()=>fields.Rows.Count>20,"G6.2 semantic fields available");
            Find<TextBox>(_screen,"EnrichmentInput").Text="EAN\tInterní kód\r\n000042\tINT-701\r\n000042\tINT-702";
            Click(_screen,"EnrichmentPreviewRun");await Until(()=>Grid(_screen,"EnrichmentPreview").RowCount==2,"G6.2 input loaded");
            var feeds=Find<CheckedListBox>(_screen,"EnrichmentFeeds");
            Find<CheckBox>(_screen,"EnrichmentAllFeeds").Checked=false;
            for(int i=0;i<feeds.Items.Count;i++)feeds.SetItemChecked(i,!feeds.Items[i]!.ToString()!.StartsWith("Dílna Atlas",StringComparison.Ordinal));
            var imageIds=new[]{schema["image"].Id,schema["gallery"].Id};
            foreach(DataGridViewRow field in fields.Rows)field.Cells[0].Value=imageIds.Contains((Guid)field.Tag!);
            SelectTab(_screen,"EnrichmentSteps","4 · Strategie");
            var preference=Find<ListBox>(_screen,"EnrichmentPriority");
            preference.SelectedIndex=Enumerable.Range(0,preference.Items.Count).Single(i=>preference.Items[i]!.ToString()!.StartsWith("Studio Boreal",StringComparison.Ordinal));
            while(preference.SelectedIndex>0)Click(_screen,"EnrichmentPriorityUp");
            var strategy=Find<ComboBox>(_screen,"EnrichmentStrategy");
            Choose(strategy,"ManualOnly");Click(_screen,"EnrichmentRun");
            var enrichment=Grid(_screen,"EnrichmentResults");
            await Until(()=>enrichment.RowCount==2 && Equals(enrichment.Rows[0].Cells[8].Value,"— ⚠"),
                "manual strategy marks the missing value and retains the conflict");
            await OpenManager(async manual=>
            {
                var candidates=Grid(manual,"ProductImageEntries");await Until(()=>candidates.RowCount>=2,"documented candidates in manual strategy");
                Check(!candidates.Rows.Cast<DataGridViewRow>().Any(row=>Equals(row.Cells[0].Value,"Ano")),"No automatic candidates for ManualOnly");
                Click(manual,"ProductImageSelectAll");Check(!candidates.Rows.Cast<DataGridViewRow>().Any(row=>Equals(row.Cells[0].Value,"Ano")),"Bulk selection preserves strategy");
                SelectRow(candidates,0);Click(manual,"ProductImageToggle");Check(Equals(candidates.Rows[0].Cells[0].Value,"Ano"),"Explicitly approved candidate");
                Click(manual,"ProductImageClose");await Task.CompletedTask;
            });
            Passed.Add("G4 ManualOnly leaves confirmed candidates unselected until individual approval.");
            SelectRow(enrichment,0);enrichment.CurrentCell=enrichment.Rows[0].Cells[8];
            await DriveModal(_screen,"EnrichmentDetail","EnrichmentCandidateWindow",async candidates=>
            {
                var grid=Grid(candidates,"EnrichmentCandidates");await Until(()=>grid.RowCount>=2,"G4 manual candidates");
                int boreal=grid.Rows.Cast<DataGridViewRow>().First(row=>row.Cells[1].Value?.ToString()?.Contains("light.png",StringComparison.Ordinal)==true).Index;
                SelectRow(grid,boreal);Click(candidates,"EnrichmentChooseCandidate");
            });
            await Until(()=>enrichment.Rows[0].Cells[8].Value?.ToString()?.Contains("light.png",StringComparison.Ordinal)==true,"G4 manual choice visible");
            await OpenManager(async form=>
            {
                var gallery=Grid(form,"ProductImageEntries");await Until(()=>gallery.RowCount>=2,"manual choice received");
                Check(gallery.Rows.Cast<DataGridViewRow>().Any(row=>Equals(row.Cells[0].Value,"Ano") && Equals(row.Cells[2].Value,"light.png")),
                    "Existing G4 manual candidate stays selected in the image snapshot");
                Click(form,"ProductImageClose");
            });
            Passed.Add("A candidate previously chosen in the G4 record picker is preserved by the snapshot.");
            SelectTab(_screen,"EnrichmentSteps","4 · Strategie");Choose(strategy,"SelectedSource");
            Find<CheckBox>(_screen,"EnrichmentAllFeeds").Checked=true;
            Click(_screen,"EnrichmentRun");
            await Until(()=>enrichment.Rows.Count==2 && enrichment.Rows[1].Cells[8].Value?.ToString()?.Contains("light.png",StringComparison.Ordinal)==true &&
                Find<TabControl>(_screen,"EnrichmentSteps").SelectedIndex==4,"selected source values projected into both rows");
            string originalDir=Path.Combine(output,"originals"),convertedDir=Path.Combine(output,"converted");
            Directory.CreateDirectory(originalDir);Directory.CreateDirectory(convertedDir);
            await OpenManager(async form=>
            {
                var grid=Grid(form,"ProductImageProducts");var gallery=Grid(form,"ProductImageEntries");
                await Until(()=>grid.RowCount==2 && gallery.RowCount==4,"product snapshot deduplicates transformed main and gallery");
                Check(HasRow(grid,1,"000042") && HasRow(grid,2,"INT-701") && HasRow(grid,2,"INT-702") && transport.Count==0 &&
                    gallery.Rows.Cast<DataGridViewRow>().All(row=>Equals(row.Cells[3].Value,"Studio Boreal · syntetický")) &&
                    gallery.Rows.Cast<DataGridViewRow>().Count(row=>Equals(row.Cells[2].Value,"light.png"))==1,
                    "Input IDs, proof, one main image, and no automatic preview");
                await CapturePolish(form,"01-pracovni-snapshot");
                SelectRow(gallery,0);Click(form,"ProductImageLoadPreview");
                await Until(()=>Find<PictureBox>(form,"ProductImagePreview").Image!=null,"preview loaded");
                await CapturePolish(form,"02-bezpecny-nahled");
                Check(transport.Count==1,"one requested preview");
                SelectRow(gallery,3);Click(form,"ProductImageToggle");
                SelectRow(gallery,1);Click(form,"ProductImageUp");Click(form,"ProductImageSetMain");
                Click(form,"ProductImageLoadPreview");await Until(()=>Find<PictureBox>(form,"ProductImagePreview").Image!=null,"reordered SVG preview");
                await CapturePolish(form,"03-role-a-poradi");
                Check(gallery.Rows.Cast<DataGridViewRow>().Count(row=>Equals(row.Cells[1].Value,"Hlavní"))==1,"single manually chosen main");
                await Build(feedB,"Studio Boreal · syntetický","new.png",["changed.svg"],sourceB);
                Click(form,"ProductImageGoOutput");Find<TextBox>(form,"ProductImageOutputRoot").Text=originalDir;
                Find<TextBox>(form,"ProductImageTemplate").Text="{InternalId}";
                await DriveModal(form,"ProductImageNames","ProductImageNamesWindow",async names=>
                {
                    var proposed=Find<ListBox>(names,"ProductImageProposedNames");
                    Check(proposed.Items.Cast<string>().Any(name=>name.StartsWith("INT-701.",StringComparison.Ordinal)) &&
                        proposed.Items.Cast<string>().Any(name=>name.StartsWith("INT-701_1.",StringComparison.Ordinal)),
                        "proposed internal code and consecutive gallery numbering");
                    await CapturePolish(names,"04-navrh-nazvu");Click(names,"ProductImageNamesClose");
                });
                Click(form,"ProductImageRun");
                await Until(()=>Find<Label>(form,"ProductImageStatus").Text.Contains("Dokončeno",StringComparison.Ordinal),"original batch settled");
                Check(File.ReadAllBytes(Path.Combine(originalDir,"INT-701.svg")).SequenceEqual(vector) && File.ReadAllBytes(Path.Combine(originalDir,"INT-702.png")).SequenceEqual(png) &&
                    !transport.Paths.Contains("/new.png"),"byte-for-byte originals, stable separate input keys and pinned source");
                SelectTab(form,"ProductImageTabs","Výstup a předvolby");
                Find<TextBox>(form,"ProductImageOutputRoot").Text=convertedDir;Choose(Find<ComboBox>(form,"ProductImageFormat"),"JPEG");
                Find<TrackBar>(form,"ProductImageQuality").Value=82;
                await CapturePolish(form,"05-format-a-kvalita");
                await DriveModal(form,"ProductImageAdvanced","ProductImageAdvancedWindow",async advanced=>
                {
                    SelectTab(advanced,"ProductImageAdvancedTabs","Rozměry, ořez a SVG");
                    Choose(Find<ComboBox>(advanced,"ImageResizeMode"),"Nejdelší strana");
                    Find<TextBox>(advanced,"ImageResizeWidth").Text="128";
                    Find<TextBox>(advanced,"ImageSvgWidth").Text="200";Find<TextBox>(advanced,"ImageSvgHeight").Text="120";
                    await CapturePolish(advanced,"06-svg-a-rozmery");Click(advanced,"ImageApplyAdvanced");
                });
                await DriveModal(form,"ProductImageProfileSave","ProductImageProfileNameWindow",named=>
                {
                    Find<TextBox>(named,"ProductImageProfileName").Text="Katalog JPEG 82";Click(named,"ProductImageProfileNameAccept");return Task.CompletedTask;
                });
                Find<TrackBar>(form,"ProductImageQuality").Value=44;
                var presets=Find<ComboBox>(form,"ProductImageProfiles");presets.SelectedIndex=-1;presets.SelectedIndex=0;
                Check(Find<TrackBar>(form,"ProductImageQuality").Value==82,"stored profile reloaded");
                transport.FailNext=true;
                Click(form,"ProductImageRun");
                await Until(()=>Find<Label>(form,"ProductImageStatus").Text.Contains("čeká",StringComparison.Ordinal),"running progress shown");
                await Until(()=>Find<Label>(form,"ProductImageStatus").Text.Contains("Dokončeno",StringComparison.Ordinal),"converted batch settled");
                var results=Grid(form,"ProductImageResults");
                await CapturePolish(form,"07-manifest-vysledku");
                using(var converted=new Bitmap(Path.Combine(convertedDir,"INT-701.jpg")))
                    Check(converted.Width==128 && converted.Height<128,"converted JPEG geometry from SVG and resize");
                int failed=results.Rows.Cast<DataGridViewRow>().First(r=>Equals(r.Cells[8].Value,"Síťová chyba")).Index;
                SelectRow(results,failed);Click(form,"ProductImageRetry");
                await Until(()=>Find<Label>(form,"ProductImageStatus").Text.Contains("Dokončeno 1/1",StringComparison.Ordinal),"one chosen request retried");
                Check(results.Rows[failed].Cells[8].Value?.ToString()=="Publikováno","selected retry published");
                await DriveModal(form,"ProductImageExport","ExportCenterWindow",async export=>
                {
                    string manifest=Path.Combine(output,"synthetic-image-manifest.csv");
                    Choose(Find<ComboBox>(export,"ExportFormat"),"Csv");Find<CheckBox>(export,"ExportAdvanced").Checked=true;
                    Find<CheckBox>(export,"ExportInformation").Checked=false;Find<CheckBox>(export,"ExportProvenance").Checked=true;
                    Find<TextBox>(export,"ExportPath").Text=manifest;Click(export,"ExportRun");
                    await Until(()=>File.Exists(manifest) && Find<Label>(export,"ExportStatus").Text.Contains("Dokončeno",StringComparison.Ordinal),"manifest exported");
                    string text=await File.ReadAllTextAsync(manifest);
                    Check(text.Contains("INT-701",StringComparison.Ordinal) && text.Contains("INT-702",StringComparison.Ordinal) &&
                        text.Contains("Provenance (JSON)",StringComparison.Ordinal) && text.Contains(sourceB.GenerationId.ToString(),StringComparison.Ordinal) &&
                        !text.Contains("token=",StringComparison.Ordinal),"manifest IDs, source proof and redacted URL");
                    string workbook=Path.Combine(output,"synthetic-image-manifest.xlsx");
                    Choose(Find<ComboBox>(export,"ExportFormat"),"Xlsx");Find<TextBox>(export,"ExportPath").Text=workbook;Click(export,"ExportRun");
                    await Until(()=>File.Exists(workbook) && Find<Label>(export,"ExportStatus").Text.Contains("Dokončeno",StringComparison.Ordinal),"XLSX manifest exported");
                    var written=XlsxInput.Read(workbook,"Výsledky",true);
                    Check(written.Rows.Any(row=>row[0]=="INT-701" && row[1]=="000042"),"XLSX preserves text identifiers");
                    Click(export,"ExportClose");
                });
                SelectTab(form,"ProductImageTabs","Výstup a předvolby");
                string canceled=Path.Combine(output,"canceled");Directory.CreateDirectory(canceled);
                Find<TextBox>(form,"ProductImageOutputRoot").Text=canceled;transport.Hold=true;
                Click(form,"ProductImageRun");await Until(()=>transport.Holding>0,"active network operation before cancellation");
                Click(form,"ProductImageCancel");
                await Until(()=>Find<Label>(form,"ProductImageStatus").Text.Contains("Dokončeno",StringComparison.Ordinal) && transport.Holding==0,"workers actually stopped");
                await Until(()=>Field<TaskService>(app,"_tasks").Snapshot.Any(task=>task.Name.Contains("produktové obrázky",StringComparison.Ordinal) &&
                    task.State==WorkState.Canceled),"TaskService canceled after drain with result report retained");
                Check(!Directory.EnumerateFiles(canceled).Any(),"cancellation leaves no output or staging");
                transport.Hold=false;
                Click(form,"ProductImageClose");
            });
            Passed.Add("G4 SelectedSource, distinct internal IDs, generation snapshot, explicit preview, role/reorder, original bytes, JPEG/SVG, profile, retry, manifest and drained cancellation.");
            app.SetTheme(HubTheme.Dark);
            await OpenManager(async form=>
            {
                var grid=Grid(form,"ProductImageEntries");await Until(()=>grid.RowCount>=4,"dark image workspace");
                Click(form,"ProductImageLoadPreview");await Until(()=>Find<PictureBox>(form,"ProductImagePreview").Image!=null,"dark preview");
                await CapturePolish(form,"08-spravce-tmavy");Click(form,"ProductImageClose");
            });
            app.ShowHome();await _module.ShutdownAsync(CancellationToken.None);
            Passed.Add("Light and dark published Windows workspace closed and module shut down.");

            Task OpenManager(Func<Form,Task> scenario)=>DriveModal(()=>
                _=DriveModal(_screen,"EnrichmentImages","ProductImageScopeWindow",scope=>
                {Click(scope,"ProductImageScopeAccept");return Task.CompletedTask;}),"ProductImageManagerWindow",scenario);

            async Task<GenerationIdentity> Build(Guid feed,string title,string main,string[] gallery,GenerationIdentity? previous)
            {
                string file=Path.Combine(_root,feed+".xml");
                string FileName(string name)=>SecurityElement.Escape(name+"?token=synthetic");
                await File.WriteAllTextAsync(file,"<feed><r><e>000042</e><n>Stolní lampa</n><main>"+FileName(main)+"</main>"+
                    string.Concat(gallery.Select(item=>"<pic>"+FileName(item)+"</pic>"))+"</r></feed>");
                catalog.SaveFeed(new(feed,title,[new(Guid.NewGuid(),SourceKind.File,file)],[]));
                Guid acquisition=(await new FeedAcquirer(catalog,worker).AcquireAsync(feed)).AcquisitionId!.Value;
                const string recordPath="/Element:0:4:feed/Element:0:1:r";
                Guid revision;
                if(previous?.RevisionId is Guid existing)revision=existing;
                else
                {
                    var mapper=new FeedMapping(catalog,worker);var profile=await mapper.ProfileSnapshotAsync(feed,acquisition);
                    var plan=new MappingPlan(recordPath,new(),[FieldFor("gtin","e"),FieldFor("main","main"),FieldFor("gallery","pic"),FieldFor("name","n")]);
                    var draft=catalog.SaveEditorDraft(feed,null,plan,[schema["gtin"].Id]);
                    var preview=await mapper.PreviewEditorAsync(feed,acquisition,profile.Id,plan,[schema["gtin"].Id],[1]);
                    revision=catalog.ConfirmEditorDraft(draft.RevisionId,acquisition,profile.Id,preview.Proof).RevisionId;
                }
                var index=await new FeedIndex(catalog,worker).BuildAsync(feed,new(IndexMode.Semantic,recordPath,RevisionId:revision,KeyFields:[schema["gtin"].Id]));
                catalog.ActivateGeneration(index.Identity,previous?.GenerationId);return index.Identity;
            }
            MappingField FieldFor(string key,string selector)
            {
                var field=schema[key=="main"?"image":key];
                return new(field.Id,field.Name,selector,field.Category,Policy:field.Multiple?Multiplicity.All:Multiplicity.First,
                    Type:field.Type,Transforms:key is "main" or "gallery"?[new(TransformKind.Prefix,"https://studio.example/")]:null);
            }
        }
    }

    private sealed class WorkspaceMedia(byte[] raster,byte[] vector)
    {
        internal readonly byte[] Raster=raster,Vector=vector;
        internal readonly System.Collections.Concurrent.ConcurrentBag<string> Paths=[];
        internal int Count,Holding;
        internal volatile bool FailNext,Hold;
    }
    private sealed class WorkspaceHandler(WorkspaceMedia source):HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            string path=request.RequestUri!.AbsolutePath;source.Paths.Add(path);Interlocked.Increment(ref source.Count);
            if(source.Hold)
            {
                Interlocked.Increment(ref source.Holding);
                try{await Task.Delay(Timeout.Infinite,token);}finally{Interlocked.Decrement(ref source.Holding);}
            }
            await Task.Delay(150,token);
            if(source.FailNext && path=="/retry.png"){source.FailNext=false;return new(HttpStatusCode.NotFound);}
            return new(HttpStatusCode.OK){Content=new ByteArrayContent(path.EndsWith(".svg",StringComparison.Ordinal)?source.Vector:source.Raster)};
        }
    }
}
