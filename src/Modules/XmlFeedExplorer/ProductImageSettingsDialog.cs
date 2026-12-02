using System.Globalization;
using RadimHub.Controls;
using RadimHub.FileNaming;
using RadimHub.ImageDownloading;
using RadimHub.ImageProcessing;
using static RadimHub.Modules.XmlFeedExplorer.MappingPresentation;

namespace RadimHub.Modules.XmlFeedExplorer;

internal static class ProductImageSettingsDialog
{
    internal static ImageDownloadSettings? Show(Control owner,ImageDownloadSettings current,bool dark)
    {
        using var form=ExplorerUi.Dialog(owner,"Rozšířená nastavení obrázků",new(750,620));
        form.Name="ProductImageAdvancedWindow";
        var tabs=MappingTabs("ProductImageAdvancedTabs","Skupiny pokročilého nastavení obrázků");
        var network=current.Network??new();
        var processing=current.Processing??new();
        var image=processing.Conversion??new();
        var naming=current.Naming??new();
        var number=naming.Numbering??new();
        var size=image.Resize;
        var transfer=Page("Stahování");
        var workers=Text(transfer,"Současná stahování","ImageWorkers",network.Workers);
        var host=Text(transfer,"Přenosy na host","ImageHostTransfers",network.PerHost);
        var connect=Text(transfer,"Čas připojení (s)","ImageConnectSeconds",network.ConnectSeconds);
        var duration=Text(transfer,"Čas pokusu (s)","ImageAttemptSeconds",network.AttemptSeconds);
        var retries=Text(transfer,"Opakování","ImageRetries",network.Retries);
        var delay=Text(transfer,"Minimální prodleva (ms)","ImageRetryDelay",network.RetryDelayMilliseconds);
        var redirects=Text(transfer,"Přesměrování","ImageRedirects",network.Redirects);
        var bytes=Text(transfer,"Limit originálu (MiB)","ImageByteLimit",(current.Limits??new()).MaxImageBytes>>20);
        var http=Check(transfer,"Povolit veřejné HTTP bez query","ImagePublicHttp",network.AllowPublicHttp);

        var compression=Page("Formát a komprese");
        var progressive=Check(compression,"Progresivní JPEG","ImageJpegProgressive",image.JpegProgressive);
        var png=Text(compression,"Komprese PNG (0–9)","ImagePngCompression",image.PngCompression);
        var webp=Check(compression,"Bezztrátový WebP","ImageWebpLossless",image.WebPLossless);
        var avif=Text(compression,"Rychlost AVIF (0–9)","ImageAvifSpeed",image.AvifSpeed);
        var tiff=Choice(compression,"Komprese TIFF","ImageTiffCompression",image.TiffCompression);
        var gif=Text(compression,"Počet barev GIF (2–256)","ImageGifColors",image.GifColors);
        var icon=Text(compression,"Velikost ikony","ImageIconSize",processing.IconSize??64);
        var page=Text(compression,"Stránka TIFF (prázdné = celý TIFF)","ImageTiffPage",processing.TiffPage);
        var split=Check(compression,"Rozdělit vícestránkový TIFF na soubory","ImageSplitTiffPages",processing.SplitTiffPages);
        page.Enabled=!split.Checked;split.CheckedChanged+=(_,_)=>page.Enabled=!split.Checked;
        progressive.Enabled=image.Format==ImageFileFormat.Jpeg;
        png.Enabled=image.Format==ImageFileFormat.Png && processing.IconSize==null;
        webp.Enabled=image.Format==ImageFileFormat.WebP;
        avif.Enabled=image.Format==ImageFileFormat.Avif;
        tiff.Enabled=image.Format==ImageFileFormat.Tiff;
        gif.Enabled=image.Format==ImageFileFormat.Gif;
        icon.Enabled=processing.IconSize!=null;

        var geometry=Page("Rozměry, ořez a SVG");
        var modes=ExplorerUi.Choice("ImageResizeMode","Režim rozměrů");
        var choices=new (string,ImageResizeMode)[]{("Původní",ImageResizeMode.None),("Nejdelší strana",ImageResizeMode.Fit),
            ("Podle šířky",ImageResizeMode.Width),("Podle výšky",ImageResizeMode.Height),("Vejít se do rozměrů",ImageResizeMode.Fit),
            ("Přizpůsobit plátnu",ImageResizeMode.Pad),("Vyplnit a oříznout",ImageResizeMode.FillCrop)};
        modes.Items.AddRange(choices.Select(option=>(object)option.Item1).ToArray());
        modes.SelectedIndex=size.Mode==ImageResizeMode.Fit && size.Width==size.Height?1:Array.FindLastIndex(choices,choice=>choice.Item2==size.Mode);
        if(modes.SelectedIndex<0) modes.SelectedIndex=0;
        ExplorerUi.Field(geometry,"Rozměry",modes);
        var width=Text(geometry,"Šířka nebo nejdelší strana","ImageResizeWidth",size.Width);
        var height=Text(geometry,"Výška","ImageResizeHeight",size.Height);
        var upscale=Check(geometry,"Povolit zvětšení","ImageUpscale",size.AllowUpscale);
        var trim=Check(geometry,"Oříznout prázdný okraj před změnou rozměrů","ImageTrim",image.WhiteBorderTrim.Enabled);
        var svgWidth=Text(geometry,"Šířka rasterizace SVG","ImageSvgWidth",processing.Svg?.Width);
        var svgHeight=Text(geometry,"Výška rasterizace SVG","ImageSvgHeight",processing.Svg?.Height);
        var svgAspect=Check(geometry,"Zachovat poměr stran SVG","ImageSvgAspect",processing.Svg?.KeepAspect??true);
        void GeometryControls()
        {
            width.Enabled=processing.IconSize==null && modes.SelectedIndex is 1 or 2 or 4 or 5 or 6;
            height.Enabled=processing.IconSize==null && modes.SelectedIndex is 3 or 4 or 5 or 6;
            upscale.Enabled=processing.IconSize==null && modes.SelectedIndex>0;
        }
        modes.Enabled=processing.IconSize==null;
        modes.SelectedIndexChanged+=(_,_)=>GeometryControls();GeometryControls();
        geometry.Enabled=!processing.PreserveOriginal;
        compression.Enabled=!processing.PreserveOriginal;

        var metadata=Page("Pozadí a metadata");
        var background=Text(metadata,"Pozadí JPEG (#RRGGBB)","ImageJpegBackground",
            $"#{image.JpegBackground.R:X2}{image.JpegBackground.G:X2}{image.JpegBackground.B:X2}");
        var clearPad=Check(metadata,"Průhledné okraje plátna","ImageTransparentPadding",size.PaddingColor.A==0);
        var metadataChoice=Choice(metadata,"Metadata","ImageMetadata",image.Metadata);
        metadata.Enabled=!processing.PreserveOriginal;

        var namingPage=Page("Pojmenování a složky");
        var fallback=Text(namingPage,"Záložní identifikátor","ImageFallback",naming.Fallback);
        var separator=Text(namingPage,"Oddělovač čísla","ImageNumberSeparator",number.Separator);
        var start=Text(namingPage,"První číslo","ImageNumberStart",number.Start);
        var padding=Text(namingPage,"Minimální šířka čísla","ImageNumberWidth",number.Width);
        var countMain=Check(namingPage,"Číslovat hlavní obrázek","ImageNumberMain",number.NumberMain);
        var countGallery=Check(namingPage,"Číslovat galerii","ImageNumberGallery",number.NumberGallery);
        var layout=Choice(namingPage,"Adresářová struktura","ImageDirectories",naming.Layout);
        var directoryTemplate=Text(namingPage,"Šablona složky produktu","ImageDirectoryTemplate",naming.ProductDirectoryTemplate);
        var collisionPage=Page("Duplicity a kolize");
        var collision=Choice(collisionPage,"Kolize výstupů","ImageCollision",current.Collision);
        var duplicates=Choice(collisionPage,"Shodná galerie","ImageDuplicates",current.GalleryDuplicates);
        var actions=ExplorerUi.Actions();
        var status=ExplorerUi.Label("");
        ImageDownloadSettings? result=null;
        Action(actions,"Použít","ImageApplyAdvanced",95,()=>
        {
            try
            {
                var resized=choices[modes.SelectedIndex].Item2;
                int? w=width.Enabled?Read(width):null,h=height.Enabled?Read(height):null;
                if(modes.SelectedIndex==1) h=w;
                if(processing.IconSize!=null) resized=ImageResizeMode.None;
                var chosen=current with
                {
                    Network=network with {Workers=Read(workers),PerHost=Read(host),ConnectSeconds=Read(connect),AttemptSeconds=Read(duration),
                        Retries=Read(retries),RetryDelayMilliseconds=Read(delay),Redirects=Read(redirects),AllowPublicHttp=http.Checked},
                    Limits=(current.Limits??new()) with {MaxImageBytes=checked((long)Read(bytes)<<20)},
                    Naming=naming with {Fallback=Optional(fallback),Layout=Value<ImageDirectoryLayout>(layout),ProductDirectoryTemplate=Optional(directoryTemplate),
                        Numbering=new(separator.Text,Read(start),Read(padding),countMain.Checked,countGallery.Checked)},
                    Collision=Value<DownloadCollision>(collision),GalleryDuplicates=Value<GalleryDuplicatePolicy>(duplicates),
                    Processing=processing.PreserveOriginal?processing:processing with
                    {
                        Conversion=image with {JpegProgressive=progressive.Enabled && progressive.Checked,PngCompression=Read(png),
                            WebPLossless=webp.Enabled && webp.Checked,AvifSpeed=Read(avif),TiffCompression=Value<TiffCompression>(tiff),GifColors=Read(gif),
                            Resize=new(){Mode=resized,Width=w,Height=h,AllowUpscale=upscale.Enabled && upscale.Checked,
                                PaddingColor=clearPad.Checked?RgbaColor.Transparent:RgbaColor.White},
                            WhiteBorderTrim=image.WhiteBorderTrim with {Enabled=trim.Checked},JpegBackground=ParseColor(background.Text),
                            Metadata=Value<ImageMetadataMode>(metadataChoice),PreserveGps=false},
                        Svg=new(ReadOptional(svgWidth),ReadOptional(svgHeight),svgAspect.Checked),IconSize=processing.IconSize==null?null:Read(icon),
                        TiffPage=split.Checked?null:ReadOptional(page),SplitTiffPages=split.Checked
                    }
                };
                chosen.Validate();result=chosen;form.Close();
            }
            catch(Exception error) when(error is ArgumentException or FormatException or OverflowException) {status.Text="Neplatná volba · "+error.Message;}
        },true);
        Action(actions,"Zavřít","ImageCancelAdvanced",88,form.Close);
        form.Controls.Add(ExplorerUi.Rows((tabs,true),(status,false),(actions,false)));
        ExplorerUi.Theme(form,dark);form.ShowDialog(owner);
        return result;

        TableLayoutPanel Page(string title)
        {
            var table=ExplorerUi.FormFields();table.Dock=DockStyle.Top;
            var scroll=new Panel {Dock=DockStyle.Fill,AutoScroll=true};scroll.Controls.Add(table);
            tabs.TabPages.Add(ExplorerUi.Tab(title,scroll));return table;
        }
        static FluentTextBox Text(TableLayoutPanel group,string label,string key,object? value)
        {var box=ExplorerUi.TextBox(key,Convert.ToString(value,CultureInfo.InvariantCulture)??"",maxLength:256);ExplorerUi.Field(group,label,box);return box;}
        static FluentCheckBox Check(TableLayoutPanel group,string label,string key,bool value)
        {var box=new FluentCheckBox{Name=key,Text=label,Checked=value,AutoSize=true};ExplorerUi.Field(group,"",box);return box;}
        static FluentComboBox Choice<T>(TableLayoutPanel group,string label,string key,T value) where T:struct,Enum
        {var box=ExplorerUi.Choice(key,label);box.Items.AddRange(Enum.GetValues<T>().Cast<object>().ToArray());box.SelectedItem=value;ExplorerUi.Field(group,label,box);return box;}
        static T Value<T>(FluentComboBox box) where T:struct,Enum=>(T)box.SelectedItem!;
        static int Read(FluentTextBox box)=>int.TryParse(box.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int value)?value:throw new FormatException(box.Name);
        static int? ReadOptional(FluentTextBox box)=>Optional(box)==null?null:Read(box);
        static string? Optional(FluentTextBox box)=>string.IsNullOrWhiteSpace(box.Text)?null:box.Text.Trim();
        static RgbaColor ParseColor(string text)
        {
            if(text.Length!=7 || text[0]!='#' || !int.TryParse(text.AsSpan(1),NumberStyles.HexNumber,CultureInfo.InvariantCulture,out int rgb))
                throw new FormatException("Barva pozadí má tvar #RRGGBB.");
            return new((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb);
        }
    }
}
