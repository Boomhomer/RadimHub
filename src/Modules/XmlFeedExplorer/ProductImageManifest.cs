using System.Globalization;
using System.Text.Json;
using RadimHub.ImageDownloading;
using RadimHub.XmlFeeds;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed record ProductImageProfile(int Version,Guid Id,string Name,ImageDownloadSettings Settings)
{
    internal static bool Valid(ProductImageProfile? profile)
    {
        if(profile is not {Version:1,Name.Length:>0 and <=100}) return false;
        try {profile.Settings.Validate();return true;}
        catch(Exception error) when(error is ArgumentException or NullReferenceException) {return false;}
    }
}

internal static class ProductImageManifest
{
    internal static string Identifier(ImageDownloadResult result)=>result.Name?.OriginalStem??result.Identifiers.InternalId??result.Identifiers.Ean??result.RequestId;
    internal static string? Dimensions(int? width,int? height)=>width is int x && height is int y?$"{x} × {y}":null;

    internal static ExportSource Export(IReadOnlyCollection<ImageDownloadResult> items,IReadOnlyDictionary<string,string> productNames)
    {
        ExportColumn[] columns=[new("identity","Použitý identifikátor",Identifier:true),new("ean","EAN / GTIN",Identifier:true),
            new("product","Produkt"),new("supplier","Dodavatel"),new("role","Role"),new("order","Pořadí",ExportCellType.Number),
            new("url","Autorita URL"),new("origin_format","Originál"),new("output_format","Výstup"),
            new("origin_dimensions","Rozměry originálu"),new("output_dimensions","Rozměry výstupu"),
            new("origin_size","Bajty originálu",ExportCellType.Number),new("output_size","Bajty výstupu",ExportCellType.Number),
            new("filename","Soubor"),new("state","Stav"),new("attempts","Pokusy",ExportCellType.Number),
            new("origin_sha","SHA-256 originálu",Identifier:true),new("output_sha","SHA-256 výstupu",Identifier:true),
            new("validation","Validace"),new("duplicate","Vazba duplicity"),new("pages","Výsledky jednotlivých stran")];
        return ExportSources.Snapshot("product-images","Výsledky obrázků",columns,items.Select(result=>
        {
            string? proof=result.Provenance==null?null:JsonSerializer.Serialize(result.Provenance);
            return new ExportRecord(result.RequestId,new Dictionary<string,ExportValue>
            {
                ["identity"]=new(Identifier(result)),["ean"]=new(result.Identifiers.Ean),["product"]=new(productNames.GetValueOrDefault(result.RequestId),Provenance:proof),
                ["supplier"]=new(result.Supplier),["role"]=new(result.Role.ToString()),["order"]=Numeric(result.Ordinal),["url"]=new(result.DisplayUrl),
                ["origin_format"]=new(result.Image?.Format.ToString()),["output_format"]=new(result.Output?.Image.Format.ToString()),
                ["origin_dimensions"]=new(Dimensions(result.Image?.Width,result.Image?.Height)),
                ["output_dimensions"]=new(Dimensions(result.Output?.Image.Width,result.Output?.Image.Height)),
                ["origin_size"]=Numeric(result.Bytes),["output_size"]=Numeric(result.Pages?.Sum(page=>page.Output.Bytes)??result.Output?.Bytes),["filename"]=new(Path.GetFileName(result.OutputPath)),
                ["state"]=new(result.State.ToString()),["attempts"]=Numeric(result.Attempts),["origin_sha"]=new(result.Sha256),["output_sha"]=new(result.Output?.Sha256),
                ["validation"]=new(result.Image?.Validation.ToString()),["duplicate"]=new(result.Duplicates.GalleryRequest??
                    result.Duplicates.UrlRequest??result.Duplicates.OutputRequest??result.Duplicates.ContentRequest),
                ["pages"]=new(null,Values:result.Pages?.Select(page=>$"{page.Page}: {Path.GetFileName(page.OutputPath)} · {page.State} · "+
                    $"{Dimensions(page.Output.Image.Width,page.Output.Image.Height)} · {page.Output.Bytes} B · {page.Output.Sha256}").ToArray())
            },result.Diagnostic);
        }).ToArray());

        static ExportValue Numeric(long? number)=>new(number?.ToString(CultureInfo.InvariantCulture),ExportCellType.Number);
    }
}
