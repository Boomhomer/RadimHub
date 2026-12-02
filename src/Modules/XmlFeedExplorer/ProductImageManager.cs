using System.Diagnostics;
using System.Text.Json;
using RadimHub.Controls;
using RadimHub.FileNaming;
using RadimHub.ImageDownloading;
using RadimHub.ImageProcessing;
using static RadimHub.Modules.XmlFeedExplorer.MappingPresentation;

namespace RadimHub.Modules.XmlFeedExplorer;

internal static class ProductImageManager
{
    private static readonly string[] Formats=["Zachovat originál","JPEG","PNG","WebP","AVIF","TIFF","BMP","Statický GIF","ICO"];
    private static readonly string[] Filters=["Všechny","Úspěšné","Přeskočené","Duplicitní","Konfliktní","Neúspěšné","Zrušené","Neověřené"];

    internal static int Scope(Control owner,bool dark,string[] scopes)
    {
        using var dialog=ExplorerUi.Dialog(owner,"Rozsah produktových obrázků",new(610,175));dialog.Name="ProductImageScopeWindow";
        var choices=ExplorerUi.Choice("ProductImageScope","Rozsah pracovního snapshotu");choices.Items.AddRange(scopes);choices.SelectedIndex=0;
        var actions=ExplorerUi.Actions();Action(actions,"Otevřít správce","ProductImageScopeAccept",140,()=>dialog.DialogResult=DialogResult.OK,true);
        Action(actions,"Zavřít","ProductImageScopeClose",90,dialog.Close);
        dialog.Controls.Add(ExplorerUi.Rows((choices,false),(actions,false)));ExplorerUi.Theme(dialog,dark);
        return dialog.ShowDialog(owner)==DialogResult.OK?choices.SelectedIndex:-1;
    }

    internal static async Task Show(Control owner,ExplorerOperations operations,ProductImageSnapshot snapshot,bool dark,CancellationToken lifetime)
    {
        using var form=ExplorerUi.Dialog(owner,"Správce produktových obrázků",new(1370,840));
        form.Name="ProductImageManagerWindow";
        using var stop=CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        using var timer=new System.Windows.Forms.Timer {Interval=125};
        var tabs=MappingTabs("ProductImageTabs","Správce produktových obrázků");
        var status=ExplorerUi.Label(snapshot.Diagnostic??(snapshot.Products.Length==0?"Rozsah neobsahuje doložené produktové obrázky.":""));status.Name="ProductImageStatus";
        var count=ExplorerUi.Label("");count.Name="ProductImageSelectedCount";
        var details=ExplorerUi.Label("");details.Name="ProductImageDetails";
        var previewInfo=ExplorerUi.Label("Vyberte obrázek a načtěte náhled.");previewInfo.Name="ProductImagePreviewInfo";
        var box=new PictureBox{Name="ProductImagePreview",Dock=DockStyle.Fill,SizeMode=PictureBoxSizeMode.Zoom,MinimumSize=new(80,100)};

        var products=new ExplorerGrid<ProductImageProduct>("ProductImageProducts","Produkty v pracovním snapshotu",item=>item.Id,
        [new("Produkt",111,item=>item.Label),new("EAN",87,item=>item.Keys.Ean??""),new("Interní kód",92,item=>item.Keys.InternalId??""),
         new("Stav zdroje",142,item=>item.Diagnostic)]) {MultiSelect=false};
        var images=new ExplorerGrid<ProductImageEntry>("ProductImageEntries","Obrázky vybraného produktu",item=>item.Id,
        [new("Vybrán",68,item=>item.Use?"Ano":""),new("Role",82,item=>item.Main?"Hlavní":"Galerie"),
         new("Obrázek",138,item=>item.Label),new("Dodavatel",178,item=>item.Supplier??""),new("Autorita URL",150,item=>item.Authority),
         new("Důkaz",190,item=>item.Diagnostic)]) {MultiSelect=false};

        var productNames=snapshot.Products.SelectMany(p=>p.Images.Select(i=>(i.Id, p.Label))).ToDictionary(p=>p.Id.ToString("N"),p=>p.Label);
        var resultGrid=new ExplorerGrid<ImageDownloadResult>("ProductImageResults","Výsledky všech provedených požadavků",result=>Guid.Parse(result.RequestId),
        [new("Produkt",138,r=>productNames.GetValueOrDefault(r.RequestId,"")),new("Identifikátor",108,ProductImageManifest.Identifier),
         new("Dodavatel",145,r=>r.Supplier??""),new("Role",76,r=>r.Role==ImageRole.Main?"Hlavní":"Galerie"),new("Pořadí",63,r=>r.Ordinal.ToString()),
         new("Formáty",95,r=>$"{r.Image?.Format} / {r.Output?.Image.Format}"),
         new("Rozměry",150,r=>$"{ProductImageManifest.Dimensions(r.Image?.Width,r.Image?.Height)} / {ProductImageManifest.Dimensions(r.Output?.Image.Width,r.Output?.Image.Height)}"),
         new("Bajty",140,r=>$"{r.Bytes:N0} / {(r.Pages?.Sum(p=>p.Output.Bytes)??r.Output?.Bytes):N0}"),new("Stav",130,r=>State(r.State)),
         new("Soubor",170,r=>(Path.GetFileName(r.OutputPath)??"")+(r.Pages is {Count:>1}?$" ({r.Pages.Count} stran)":"")),
         new("Pokusy",65,r=>r.Attempts.ToString()),new("Diagnostika",210,r=>r.Diagnostic??"")]);

        var output=ExplorerUi.TextBox("ProductImageOutputRoot",maxLength:2048);
        var format=ExplorerUi.Choice("ProductImageFormat","Výstupní formát");format.Items.AddRange(Formats);
        var quality=new FluentSlider{Name="ProductImageQuality",AccessibleName="Kvalita ztrátové komprese",Minimum=1,Maximum=100,Value=90,
            TickStyle=TickStyle.None,Dock=DockStyle.Fill,SmallChange=1,LargeChange=5};
        var qualityValue=ExplorerUi.Label("90");
        var qualityRow=new TableLayoutPanel {Dock=DockStyle.Fill,Height=45,ColumnCount=2,RowCount=1,Margin=Padding.Empty};
        qualityRow.ColumnStyles.Add(new(SizeType.Percent,100));qualityRow.ColumnStyles.Add(new(SizeType.Absolute,42));
        quality.AutoSize=false;qualityValue.AutoSize=false;qualityValue.Dock=DockStyle.Fill;qualityValue.TextAlign=ContentAlignment.MiddleCenter;
        qualityRow.Controls.Add(quality,0,0);qualityRow.Controls.Add(qualityValue,1,0);
        var template=ExplorerUi.TextBox("ProductImageTemplate","{EAN}",maxLength:256);
        var presets=ExplorerUi.Choice("ProductImageProfiles","Předvolba nastavení obrázků");
        var filter=ExplorerUi.Choice("ProductImageResultFilter","Filtr všech výsledků");filter.Items.AddRange(Filters);filter.SelectedIndex=0;
        filter.Width=166;filter.Dock=DockStyle.None;
        var settings=new ImageDownloadSettings();
        ImageDownloadRequest[] last=[];
        ImageDownloadSettings? lastSettings=null;
        string? lastRoot=null;
        var results=new Dictionary<string,ImageDownloadResult>(StringComparer.Ordinal);
        var cache=new Dictionary<string,ImageDownloadPreview>(StringComparer.Ordinal);
        long cachedBytes=0;
        CancellationTokenSource? activeCancel=null,previewCancel=null;
        Task work=Task.CompletedTask,previewWork=Task.CompletedTask;
        ImageDownloadProgress? currentProgress=null;
        ProductImageProduct? selectedProduct=null;
        ProductImageEntry? selectedImage=null;
        Guid? profileId=null;
        bool closing=false,applying=false;

        var outputSettings=ExplorerUi.FormFields();
        ExplorerUi.Field(outputSettings,"Výstupní složka",output);
        ExplorerUi.Field(outputSettings,"Formát",format);
        ExplorerUi.Field(outputSettings,"Kvalita (1–100)",qualityRow);
        ExplorerUi.Field(outputSettings,"Šablona názvu",template);
        ExplorerUi.Field(outputSettings,"Předvolba",presets);
        var outputActions=ExplorerUi.Actions();
        Add(outputActions,"Vybrat složku…","ProductImageBrowse",()=>
        {using var dialog=new FolderBrowserDialog{Description="Vyberte výstupní adresář"};if(dialog.ShowDialog(form)==DialogResult.OK) output.Text=dialog.SelectedPath;});
        Add(outputActions,"Rozšířená nastavení…","ProductImageAdvanced",()=>{if(ProductImageSettingsDialog.Show(form,ReadSettings(),dark) is {} next) Apply(next);});
        Add(outputActions,"Náhled názvů…","ProductImageNames",ShowNames);
        Add(outputActions,"Stáhnout vybrané","ProductImageRun",()=>StartDownload(false),true);
        var profiles=ExplorerUi.Actions();
        Add(profiles,"Uložit…","ProductImageProfileSave",()=>SaveProfile(false));
        Add(profiles,"Duplikovat…","ProductImageProfileCopy",()=>SaveProfile(true));
        Add(profiles,"Přejmenovat…","ProductImageProfileRename",RenameProfile);
        Add(profiles,"Odstranit","ProductImageProfileDelete",()=>
        {if(profileId is Guid id){operations.ImageProfiles.RemoveAll(p=>p.Id==id);profileId=null;operations.SaveExportProfiles();RefreshProfiles();}});
        Add(profiles,"Výchozí","ProductImageDefaults",()=>{profileId=null;RefreshProfiles();Apply(new());});
        Add(profiles,"Import JSON…","ProductImageProfileImport",ImportProfile);
        Add(profiles,"Export JSON…","ProductImageProfileExport",ExportProfile);
        tabs.TabPages.Add(ExplorerUi.Tab("Výstup a předvolby",ExplorerUi.Rows((outputSettings,false),(outputActions,false),(profiles,false),(new Panel(),true))));

        var global=ExplorerUi.Actions();
        Add(global,"Vybrat všechny","ProductImageSelectAll",()=>SelectMany(snapshot.Products,Approved));
        Add(global,"Pouze hlavní","ProductImageSelectMain",()=>SelectMany(snapshot.Products,i=>i.Main && Approved(i)));
        Add(global,"Zrušit výběr","ProductImageClear",()=>SelectMany(snapshot.Products,_=>false));
        Add(global,"Výstup…","ProductImageGoOutput",()=>tabs.SelectedIndex=1);
        var gallery=ExplorerUi.Actions();
        Add(gallery,"Označit / odznačit","ProductImageToggle",()=>
        {if(selectedImage!=null){selectedImage.Use=!selectedImage.Use;if(selectedImage.Use)selectedImage.CandidateApproved=true;RefreshImages(selectedImage.Id);}});
        Add(gallery,"Celá galerie","ProductImageAllGallery",()=>{if(selectedProduct!=null)SelectMany([selectedProduct],Approved);});
        Add(gallery,"Výše","ProductImageUp",()=>Move(-1));
        Add(gallery,"Níže","ProductImageDown",()=>Move(1));
        Add(gallery,"Určit jako hlavní","ProductImageSetMain",()=>
        {if(selectedProduct!=null && selectedImage!=null){foreach(var image in selectedProduct.Images)image.Main=false;selectedImage.Main=true;RefreshImages(selectedImage.Id);}});
        Add(gallery,"Načíst náhled","ProductImageLoadPreview",StartPreview,true);
        Add(gallery,"Zvětšit náhled","ProductImageZoom",()=>{if(box.Image!=null)ShowBitmap(form,new Bitmap(box.Image),dark,"Náhled obrázku");});
        var workSplit=new ExplorerSplit("ProductImageWorkspaceSplit",Orientation.Vertical,270,400,34);
        workSplit.SetLayout(null);
        workSplit.Panel1.Controls.Add(products);
        workSplit.Panel2.Controls.Add(ExplorerUi.Rows((images,true),(gallery,false),(box,true),(previewInfo,false)));
        tabs.TabPages.Insert(0,ExplorerUi.Tab("Produkty a galerie",ExplorerUi.Rows((global,false),(workSplit,true))));
        var resultActions=ExplorerUi.Actions();resultActions.Controls.Add(filter);
        Add(resultActions,"Zopakovat vybrané chyby","ProductImageRetry",()=>StartDownload(true));
        Add(resultActions,"Otevřít složku","ProductImageOpenFolder",OpenFolder);
        Add(resultActions,"Zobrazit rastrový výstup","ProductImageOpenFile",()=>StartWork(OpenResult));
        Add(resultActions,"Detail výsledku…","ProductImageResultDetail",ShowResultDetail);
        Add(resultActions,"Exportovat manifest…","ProductImageExport",()=>StartWork(Export));
        tabs.TabPages.Add(ExplorerUi.Tab("Výsledky",ExplorerUi.Rows((resultActions,false),(resultGrid,true),(details,false))));
        var bottom=ExplorerUi.Actions();
        Add(bottom,"Zrušit dávku","ProductImageCancel",()=>{if(activeCancel!=null){status.Text="Ruším probíhající dávku…";activeCancel.Cancel();}});
        Add(bottom,"Zavřít","ProductImageClose",form.Close);
        form.Controls.Add(ExplorerUi.Rows((tabs,true),(count,false),(status,false),(bottom,false)));

        products.SelectionUpdated+=(_,_)=>
        {
            selectedProduct=products.SelectedItems.FirstOrDefault();
            RefreshImages();
        };
        images.SelectionUpdated+=(_,_)=>
        {
            var item=images.SelectedItems.FirstOrDefault();
            if(selectedImage?.Id==item?.Id) return;
            selectedImage=item;ClearPreview();
        };
        images.CellDoubleClick+=(_,e)=>{if(e.RowIndex>=0)StartPreview();};
        resultGrid.SelectionUpdated+=(_,_)=>
        {
            var item=resultGrid.SelectedItems.FirstOrDefault();
            details.Text=item==null?"":$"SHA-256 originálu {item.Sha256??"—"} · výstupu {item.Output?.Sha256??"—"}\n"+
                $"Provenance {item.Provenance?.Source??"—"} {item.Provenance?.Record} · {item.Image?.Validation}";
        };
        presets.SelectedIndexChanged+=(_,_)=>
        {if(!applying && presets.SelectedItem is ProfileChoice choice){profileId=choice.Profile.Id;Apply(choice.Profile.Settings);}};
        format.SelectedIndexChanged+=(_,_)=>UpdateQuality();quality.ValueChanged+=(_,_)=>qualityValue.Text=quality.Value.ToString();
        filter.SelectedIndexChanged+=(_,_)=>RefreshResults();
        timer.Tick+=(_,_)=>
        {
            if(work.IsCompleted || Volatile.Read(ref currentProgress) is not {} report || activeCancel?.IsCancellationRequested==true) return;
            var s=report.Batch;
            status.Text=$"{s.Finished:N0}/{s.Total:N0} · čeká {Math.Max(0,s.Total-s.Started):N0} · síť {s.ActiveTransfers:N0} · staženo {s.Originals:N0} · zpracováno {s.Converted:N0} · "+
                $"publikováno {s.Published:N0} · přeskočeno {s.Skipped:N0} · chyby {s.Failed:N0} · zrušeno {s.Canceled:N0} · {s.TransferredBytes:N0} B";
        };
        form.FormClosing+=(_,e)=>
        {
            if(work.IsCompleted && previewWork.IsCompleted)return;
            e.Cancel=true;
            if(closing)return;
            closing=true;stop.Cancel();
            _=AfterClose();
        };
        using var registration=lifetime.Register(()=>
        {
            try {if(form.IsHandleCreated && !form.IsDisposed) form.BeginInvoke(form.Close);}
            catch(InvalidOperationException) { }
        });
        ExplorerUi.Theme(form,dark);products.UseTheme(dark);images.UseTheme(dark);resultGrid.UseTheme(dark);
        Apply(settings);RefreshProfiles();products.SetRows(snapshot.Products);tabs.SelectedIndex=0;
        if(snapshot.Products.Length>0) products.SelectId(snapshot.Products[0].Id);
        RefreshCount();timer.Start();
        try {form.ShowDialog(owner);}
        finally {timer.Stop();stop.Cancel();await Task.WhenAll(work,previewWork);box.Image?.Dispose();box.Image=null;}

        async Task AfterClose(){await Task.WhenAll(work,previewWork);if(!form.IsDisposed) form.Close();}

        void Add(FlowLayoutPanel row,string text,string key,Action action,bool primary=false)=>
            Action(row,text,key,Math.Max(70,text.Length*7+18),()=>
            {
                try {action();}
                catch(Exception error) when(error is ArgumentException or IOException or InvalidOperationException or UnauthorizedAccessException or JsonException)
                {status.Text=error.Message;}
            },primary);

        void Apply(ImageDownloadSettings next)
        {
            applying=true;settings=next;
            var convert=next.Processing;
            format.SelectedIndex=convert?.PreserveOriginal!=false?0:convert.IconSize!=null?8:1+Array.IndexOf(Formats[1..8],DisplayFormat(convert.Conversion!.Format));
            quality.Value=convert?.Conversion?.Quality??90;
            template.Text=(next.Naming??new()).Template;
            applying=false;UpdateQuality();
        }
        void UpdateQuality()
        {
            bool applicable=format.SelectedIndex is 1 or 4 || format.SelectedIndex==3 && settings.Processing?.Conversion?.WebPLossless!=true;
            quality.Enabled=applicable;qualityValue.Text=applicable?quality.Value.ToString():"—";
        }
        ImageDownloadSettings ReadSettings()
        {
            var next=settings with {Naming=(settings.Naming??new()) with {Template=template.Text}};
            if(format.SelectedIndex==0) next=next with {Processing=new()};
            else
            {
                var previous=next.Processing??new();
                var orig=previous.Conversion??new();
                var chosen=format.SelectedIndex==8?ImageFileFormat.Png:format.SelectedIndex switch
                {1=>ImageFileFormat.Jpeg,2=>ImageFileFormat.Png,3=>ImageFileFormat.WebP,4=>ImageFileFormat.Avif,5=>ImageFileFormat.Tiff,6=>ImageFileFormat.Bmp,_=>ImageFileFormat.Gif};
                next=next with {Processing=previous with {PreserveOriginal=false,IconSize=format.SelectedIndex==8?previous.IconSize??64:null,
                    Conversion=orig with {Format=chosen,Quality=quality.Value,WebPLossless=chosen==ImageFileFormat.WebP && orig.WebPLossless,
                        JpegProgressive=chosen==ImageFileFormat.Jpeg && orig.JpegProgressive,Resize=format.SelectedIndex==8?new():orig.Resize}}};
            }
            next.Validate();return next;
        }
        void RefreshProfiles()
        {
            applying=true;presets.Items.Clear();
            foreach(var p in operations.ImageProfiles) presets.Items.Add(new ProfileChoice(p));
            presets.SelectedItem=presets.Items.Cast<ProfileChoice>().FirstOrDefault(p=>p.Profile.Id==profileId);applying=false;
        }
        void SaveProfile(bool duplicate)
        {
            var chosen=ReadSettings();var prior=operations.ImageProfiles.FirstOrDefault(p=>p.Id==profileId);
            string? name=Prompt(form,dark,duplicate?"Duplikovat předvolbu":"Uložit předvolbu",prior?.Name+(duplicate?" · kopie":""));
            if(name==null)return;
            Guid id=duplicate?Guid.NewGuid():profileId??Guid.NewGuid();
            Store(new(1,id,name,chosen));
        }
        void RenameProfile()
        {
            var prior=operations.ImageProfiles.FirstOrDefault(p=>p.Id==profileId);if(prior==null)return;
            string? name=Prompt(form,dark,"Přejmenovat předvolbu",prior.Name);if(name!=null) Store(prior with {Name=name});
        }
        void Store(ProductImageProfile profile)
        {
            if(!ProductImageProfile.Valid(profile) || operations.ImageProfiles.Any(p=>p.Id!=profile.Id && p.Name.Equals(profile.Name,StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Zadejte platný a jedinečný název předvolby.");
            if(operations.ImageProfiles.Count>=32 && operations.ImageProfiles.All(p=>p.Id!=profile.Id))throw new InvalidOperationException("Byl dosažen limit 32 předvoleb.");
            operations.ImageProfiles.RemoveAll(p=>p.Id==profile.Id);operations.ImageProfiles.Add(profile);profileId=profile.Id;
            operations.SaveExportProfiles();RefreshProfiles();Apply(profile.Settings);status.Text="Předvolba uložena.";
        }
        void ExportProfile()
        {
            using var dialog=new SaveFileDialog {Filter="Profil obrázků|*.json",DefaultExt="json"};
            if(dialog.ShowDialog(form)!=DialogResult.OK)return;
            string name=operations.ImageProfiles.FirstOrDefault(p=>p.Id==profileId)?.Name??"Obrázky";
            File.WriteAllText(dialog.FileName,JsonSerializer.Serialize(new ProductImageProfile(1,profileId??Guid.NewGuid(),name,ReadSettings()),new JsonSerializerOptions{WriteIndented=true}));
        }
        void ImportProfile()
        {
            using var dialog=new OpenFileDialog {Filter="Profil obrázků|*.json"};if(dialog.ShowDialog(form)!=DialogResult.OK)return;
            using var input=File.OpenRead(dialog.FileName);
            if(input.Length>64<<10)throw new IOException("Předvolba překročila velikostní limit.");
            var external=JsonSerializer.Deserialize<ProductImageProfile>(input);
            if(!ProductImageProfile.Valid(external))throw new InvalidOperationException("Neplatná předvolba obrázků.");
            string? name=Prompt(form,dark,"Importovat předvolbu",external!.Name);
            if(name!=null)Store(external with {Id=Guid.NewGuid(),Name=name});
        }
        void SelectMany(IEnumerable<ProductImageProduct> list,Func<ProductImageEntry,bool> select)
        {foreach(var product in list)foreach(var image in product.Images)image.Use=select(image);RefreshImages(selectedImage?.Id);}
        static bool Approved(ProductImageEntry item)=>item.Selected || item.CandidateApproved;
        void Move(int delta)
        {
            if(selectedProduct==null || selectedImage==null)return;
            var list=selectedProduct.Images;int i=list.IndexOf(selectedImage),next=i+delta;
            if(i<0 || next<0 || next>=list.Count)return;
            (list[i],list[next])=(list[next],list[i]);RefreshImages(selectedImage.Id);
        }
        void RefreshImages(Guid? retain=null)
        {
            images.SetRows(selectedProduct?.Images.ToArray()??[]);
            if(retain is Guid id)images.SelectId(id);
            else if(selectedProduct?.Images.FirstOrDefault() is {} first)images.SelectId(first.Id);
            RefreshCount();
        }
        void RefreshCount()=>count.Text=$"{snapshot.Products.Length:N0} produktů · {snapshot.Products.Sum(p=>p.Images.Count(i=>i.Use)):N0} vybraných obrázků"+
            (snapshot.Diagnostic==null?"":" · "+snapshot.Diagnostic);
        void ClearPreview()
        {
            previewCancel?.Cancel();box.Image?.Dispose();box.Image=null;previewInfo.Text="Vyberte obrázek a načtěte náhled.";
        }
        void StartPreview()
        {
            if(selectedImage is not {} image || !work.IsCompleted)return;
            if(cache.TryGetValue(image.Url,out var existing)){PresentPreview(existing);return;}
            var prior=previewWork;previewCancel?.Cancel();
            var request=CancellationTokenSource.CreateLinkedTokenSource(stop.Token);previewCancel=request;
            previewInfo.Text="Načítám bezpečný náhled…";
            var config=settings;
            previewWork=Load();
            async Task Load()
            {
                try
                {
                    await prior;request.Token.ThrowIfCancellationRequested();
                    await using var engine=operations.CreateImageDownloader(config);
                    var result=await engine.PreviewAsync(image.Url,request.Token);
                    if(request.IsCancellationRequested || selectedImage?.Id!=image.Id || form.IsDisposed)return;
                    if(result.Png is { } png)
                    {
                        if(cache.Count==6 || cachedBytes+png.Length>12<<20){cache.Clear();cachedBytes=0;}
                        cache[image.Url]=result;cachedBytes+=png.Length;
                    }
                    PresentPreview(result);
                }
                catch(OperationCanceledException) { }
                catch(Exception error){if(!request.IsCancellationRequested && selectedImage?.Id==image.Id) previewInfo.Text="Náhled nelze načíst · "+error.GetType().Name;}
                finally {if(ReferenceEquals(previewCancel,request))previewCancel=null;request.Dispose();}
            }
        }
        void PresentPreview(ImageDownloadPreview result)
        {
            box.Image?.Dispose();box.Image=null;
            if(result.Png is { } image){using var stream=new MemoryStream(image);using var decoded=Image.FromStream(stream,true,true);box.Image=new Bitmap(decoded);}
            previewInfo.Text=result.Image is {} info?$"{info.Format} · {ProductImageManifest.Dimensions(info.Width,info.Height)??"rozměry neurčeny"} · {result.Bytes:N0} B · "+
                $"{info.Frames} snímků / stran · alfa {info.HasAlpha?.ToString()??"—"} · {info.Validation} · {result.Diagnostic}":result.Diagnostic??"Náhled není k dispozici.";
        }
        void ShowNames()
        {
            var config=ReadSettings();var planner=new ImageNamePlanner(config.Naming??new());
            string extension=ImageDownloadEngine.OutputExtension(config.Processing??new());
            using var dialog=ExplorerUi.Dialog(form,"Náhled názvů obrázků",new(760,435));dialog.Name="ProductImageNamesWindow";
            var rows=new ListBox {Name="ProductImageProposedNames",Dock=DockStyle.Fill,HorizontalScrollbar=true};
            foreach(var item in snapshot.Products.SelectMany(p=>p.Requests()).Take(20))
            {
                try
                {
                    var plan=planner.Plan(item.Identifiers,item.Supplier,item.Role,item.GalleryOrdinal!.Value,item.GroupIncludesMain==true);
                    rows.Items.Add(extension.Length>0?plan.RelativePath(extension):Path.Combine([..plan.Directories,plan.Stem+".[podle obsahu]"]));
                    if(extension.Length>0 && config.Processing?.SplitTiffPages==true)
                        rows.Items.Add("  TIFF s více stranami · "+(plan with {Stem=plan.Stem+"_p001"}).RelativePath(extension)+" …");
                }
                catch(ArgumentException error){rows.Items.Add(error.Message);}
            }
            var buttons=ExplorerUi.Actions();Add(buttons,"Zavřít","ProductImageNamesClose",dialog.Close);
            dialog.Controls.Add(ExplorerUi.Rows((rows,true),(buttons,false)));ExplorerUi.Theme(dialog,dark);dialog.ShowDialog(form);
        }
        void StartDownload(bool retry)
        {
            if(!work.IsCompleted)return;
            var selectedErrors=resultGrid.SelectedItems.Where(Retryable).Select(result=>result.RequestId).ToHashSet(StringComparer.Ordinal);
            var batch=retry?last.Where(item=>selectedErrors.Contains(item.Id)).ToArray():snapshot.Products.SelectMany(p=>p.Requests()).ToArray();
            if(batch.Length==0){status.Text=retry?"Vyberte položky, které lze zopakovat.":"Vyberte obrázky ke stažení.";return;}
            var config=retry?lastSettings!:ReadSettings();string root=retry?lastRoot!:output.Text.Trim();
            StartWork(async token=>
            {
                var preflight=await Task.Run(()=>ImageDownloadEngine.CheckOutputDirectory(root),token);
                if(preflight!=null){status.Text=preflight;return;}
                if(!retry){last=batch;lastSettings=config;lastRoot=root;results.Clear();RefreshResults();}
                tabs.SelectedIndex=2;status.Text=retry?"Opakuji ze stejného snapshotu a nastavení…":"Spouštím stahování…";
                Volatile.Write(ref currentProgress,null);
                var downloaded=await operations.RunTracked("produktové obrázky",async (_,ct,taskProgress)=>
                {
                    await using var engine=operations.CreateImageDownloader(config);
                    var progress=new BatchReporter(value=>Volatile.Write(ref currentProgress,value),taskProgress);
                    return await engine.DownloadAsync(batch,root,progress,ct);
                },token,error=>"Úlohu obrázků nelze dokončit · "+error.GetType().Name,returnCanceledResults:true);
                foreach(var item in downloaded.Results)results[item.RequestId]=item;
                RefreshResults();var total=downloaded.Summary;
                status.Text=$"Dokončeno {total.Finished:N0}/{total.Total:N0} · publikováno {total.Published:N0} · přeskočeno {total.Skipped:N0} · chyby {total.Failed:N0} · zrušeno {total.Canceled:N0} · {total.TransferredBytes:N0} B";
            });
        }
        void StartWork(Func<CancellationToken,Task> action)
        {
            if(!work.IsCompleted || stop.IsCancellationRequested)return;
            var request=CancellationTokenSource.CreateLinkedTokenSource(stop.Token);activeCancel=request;
            previewCancel?.Cancel();work=Run();
            async Task Run()
            {
                try{await previewWork;await action(request.Token);}
                catch(OperationCanceledException){status.Text="Operace byla ukončena po zrušení.";}
                catch(Exception error){status.Text=error.Message;}
                finally{activeCancel=null;request.Dispose();}
            }
        }
        ImageDownloadResult[] VisibleResults()=>last.Select(item=>results.GetValueOrDefault(item.Id)).OfType<ImageDownloadResult>().Where(r=>filter.SelectedIndex switch
        {
            1=>r.State is DownloadState.Completed or DownloadState.ExistingIdentical,
            2=>r.State is DownloadState.SkippedExisting or DownloadState.ExistingIdentical,
            3=>r.Duplicates is {GalleryRequest:not null} or {UrlRequest:not null} or {ContentRequest:not null} or {OutputRequest:not null},
            4=>r.State==DownloadState.NameConflict || r.Pages?.Any(page=>page.State==DownloadState.NameConflict)==true,
            5=>Retryable(r),6=>r.State==DownloadState.Canceled,
            7=>r.State==DownloadState.PublicationUncertain || r.Pages?.Any(page=>page.State==DownloadState.PublicationUncertain)==true ||
                r.Image?.Validation==OriginalValidationLevel.Container,_=>true
        }).ToArray();
        void RefreshResults()=>resultGrid.SetRows(VisibleResults());
        async Task Export(CancellationToken token)
        {
            if(results.Count==0)return;
            await ExportCenter.Show(form,operations,token,dark,new Dictionary<string,RadimHub.XmlFeeds.ExportSource>
            { ["Všechny výsledky dávky"]=ProductImageManifest.Export(last.Select(item=>results.GetValueOrDefault(item.Id)).OfType<ImageDownloadResult>().ToArray(),productNames),
              ["Všechny výsledky aktuálního filtru"]=ProductImageManifest.Export(VisibleResults(),productNames) });
        }
        void OpenFolder()
        {
            if(lastRoot is {} root && ImageDownloadEngine.CheckOutputDirectory(root)==null)
                Process.Start(new ProcessStartInfo("explorer.exe") {ArgumentList={root}});
        }
        void ShowResultDetail()
        {
            if(resultGrid.SelectedItems.FirstOrDefault() is not {} item)return;
            using var dialog=ExplorerUi.Dialog(form,"Detail výsledku obrázku",new(830,510));
            var report=new TextBox {Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Both,Dock=DockStyle.Fill,Text=JsonSerializer.Serialize(new
            {
                item.RequestId,item.DisplayUrl,item.State,item.Image,item.Bytes,item.Sha256,item.Output,item.OutputPath,item.Attempts,
                item.Duplicates,item.Provenance,item.Pages,item.Diagnostic
            },new JsonSerializerOptions{WriteIndented=true})};
            var button=ExplorerUi.Actions();Add(button,"Zavřít","ProductImageResultDetailClose",dialog.Close);
            dialog.Controls.Add(ExplorerUi.Rows((report,true),(button,false)));ExplorerUi.Theme(dialog,dark);dialog.ShowDialog(form);
        }
        async Task OpenResult(CancellationToken token)
        {
            if(resultGrid.SelectedItems.FirstOrDefault() is not {OutputPath:string path,Output: {} outputImage} item ||
                item.State is not (DownloadState.Completed or DownloadState.ExistingIdentical or DownloadState.PartiallyPublished))return;
            if(outputImage.Image.Format is OriginalImageFormat.Svg or OriginalImageFormat.Heif or OriginalImageFormat.Ico)
            {status.Text="Tento výstup se automaticky neotevírá. Je dostupný v cílové složce.";return;}
            if(ImageDownloadEngine.CheckOutputDirectory(Path.GetDirectoryName(path)!)!=null || (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
                throw new IOException("Výstupní cestu nelze ověřit.");
            var bitmap=await Task.Run(async () =>
            {
                await using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
                if(file.Length!=outputImage.Bytes || Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(file,token))!=outputImage.Sha256)
                    throw new IOException("Obsah výstupu se změnil od publikace.");
                file.Position=0;using var rendered=new MemoryStream();
                var converted=await new ImageProcessor().ConvertAsync(file,rendered,new(){Format=ImageFileFormat.Png,
                    Resize=new(){Mode=ImageResizeMode.Fit,Width=720,Height=720}},token);
                if(!converted.Succeeded)throw new IOException(converted.Error!.Message);
                rendered.Position=0;using var image=Image.FromStream(rendered,true,true);return new Bitmap(image);
            },token);
            ShowBitmap(form,bitmap,dark,Path.GetFileName(path));
        }
    }

    private sealed record ProfileChoice(ProductImageProfile Profile) {public override string ToString()=>Profile.Name;}
    private sealed class BatchReporter(Action<ImageDownloadProgress> update,IProgress<double> task):IProgress<ImageDownloadProgress>
    {
        private readonly object gate=new();private long last;
        public void Report(ImageDownloadProgress value)
        {
            update(value);
            lock(gate)
            {
                long now=Environment.TickCount64;
                if(now-last<125 && value.Batch.Finished!=value.Batch.Total)return;
                last=now;task.Report(value.Batch.Total==0?1:(double)value.Batch.Finished/value.Batch.Total);
            }
        }
    }
    private static bool Retryable(ImageDownloadResult result)=>result.Pages?.Any(page=>page.State==DownloadState.PublicationUncertain)!=true &&
        result.State is DownloadState.NetworkError or DownloadState.InvalidContent or DownloadState.UnsupportedFormat or DownloadState.LimitExceeded or
            DownloadState.FileError or DownloadState.Canceled or DownloadState.ConversionError or DownloadState.PartiallyPublished;
    private static string DisplayFormat(ImageFileFormat format)=>format switch {ImageFileFormat.WebP=>"WebP",ImageFileFormat.Gif=>"Statický GIF",_=>format.ToString().ToUpperInvariant()};
    private static string State(DownloadState state)=>state switch
    {
        DownloadState.Completed=>"Publikováno",DownloadState.ExistingIdentical=>"Stejný existující",DownloadState.SkippedExisting=>"Přeskočeno",
        DownloadState.DuplicateUrl or DownloadState.DuplicateContent=>"Duplicita",DownloadState.NameConflict=>"Kolize",DownloadState.Canceled=>"Zrušeno",
        DownloadState.PublicationUncertain=>"Neověřená publikace",DownloadState.ConversionError=>"Selhání konverze",DownloadState.NetworkError=>"Síťová chyba",
        DownloadState.PartiallyPublished=>"Část stran publikována",
        DownloadState.FileError=>"Chyba souboru",DownloadState.InvalidName=>"Neplatný název",DownloadState.RejectedUrl=>"Zakázaná URL",
        DownloadState.InvalidContent=>"Neplatný obsah",DownloadState.UnsupportedFormat=>"Nepodporovaný formát",DownloadState.LimitExceeded=>"Dosažen limit",_=>state.ToString()
    };
    private static string? Prompt(Control owner,bool dark,string title,string? text)
    {
        using var dialog=ExplorerUi.Dialog(owner,title,new(470,165));dialog.Name="ProductImageProfileNameWindow";
        var name=ExplorerUi.TextBox("ProductImageProfileName",text??"",maxLength:100);
        var actions=ExplorerUi.Actions();Action(actions,"Použít","ProductImageProfileNameAccept",95,()=>dialog.DialogResult=DialogResult.OK,true);
        Action(actions,"Zavřít","ProductImageProfileNameClose",88,dialog.Close);
        dialog.Controls.Add(ExplorerUi.Rows((name,false),(actions,false)));ExplorerUi.Theme(dialog,dark);
        return dialog.ShowDialog(owner)==DialogResult.OK && !string.IsNullOrWhiteSpace(name.Text)?name.Text.Trim():null;
    }
    private static void ShowBitmap(Control owner,Bitmap bitmap,bool dark,string title)
    {
        using(bitmap)
        using(var dialog=ExplorerUi.Dialog(owner,title,new(840,630)))
        {
            var picture=new PictureBox {Dock=DockStyle.Fill,SizeMode=PictureBoxSizeMode.Zoom,Image=bitmap};
            dialog.Controls.Add(picture);ExplorerUi.Theme(dialog,dark);dialog.ShowDialog(owner);picture.Image=null;
        }
    }
}
