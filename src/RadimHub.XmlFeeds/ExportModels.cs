using System.Text.Json;
using System.Text.Json.Serialization;

namespace RadimHub.XmlFeeds;

public enum ExportFormat { Xlsx, Csv }
public enum ExportCellType { Text, Number, Boolean, DateTime }
public enum ExportMultiple { Joined, Columns, Sheet }
public enum ExportLongText { Reject, LinkedSheet, Truncate }
public enum ExportCollision { Ask, Overwrite, Unique }
public enum ExportStage { Preparing, Reading, Writing, Finalizing, Complete, Canceling, Canceled, Error }
public sealed record ExportColumn(string Id,string Name,ExportCellType Type=ExportCellType.Text,bool Identifier=false);
public sealed record ExportValue(string? Text,ExportCellType Type=ExportCellType.Text,string[]? Values=null,string[]? Original=null,
    string? Diagnostic=null,string? Provenance=null,string? OriginalDiagnostic=null)
{
    public ExportParameter[]? Parameters { get; init; }
    public RadimHub.XmlProcessing.IndexedOmission[]? Omissions { get; init; }
    public RadimHub.XmlProcessing.IndexedOmission[]? OriginalOmissions { get; init; }
    public bool Indexed { get; init; }
}
public sealed record ExportParameter(RadimHub.XmlProcessing.ProductParameterValue Value,SearchRecord? Record=null);
public sealed record ExportRecord(string Id,IReadOnlyDictionary<string,ExportValue> Values,string? Diagnostic=null);
public sealed record ExportField(string Id,string Header,ExportCellType Type=ExportCellType.Text,bool Raw=false,
    ExportMultiple Multiple=ExportMultiple.Joined,int Occurrences=8,string Separator=" | ");

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ExportProfile(int Version,Guid Id,string Name,string Source,ExportFormat Format,ExportField[] Fields,
    char Delimiter=';',bool Bom=true,bool Header=true,bool DecimalComma=true,bool SafeCsv=true,
    ExportLongText LongText=ExportLongText.Reject,bool Provenance=false,bool Information=true,bool Freeze=true,
    bool AutoFilter=true,bool Wrap=false,int Width=24);
public sealed record ExportProgress(ExportStage Stage,long Rows,long? Total);
public sealed record ExportResult(string Path,long Rows,long Cells,long Bytes,long Diagnostics);
public sealed record ExportSource(string Kind,string Name,ExportColumn[] Columns,
    Func<CancellationToken,IAsyncEnumerable<ExportRecord>> Read,long? Count=null,string? Diagnostic=null,string[]? PreferredColumns=null);

public static class ExportProfiles
{
    public static ExportProfile Default(ExportSource source)=>new(1,Guid.NewGuid(),"Výchozí · "+source.Name,source.Kind,ExportFormat.Xlsx,
        source.Columns.OrderBy(c=>{int at=Array.IndexOf(source.PreferredColumns??[],c.Id);return at<0?int.MaxValue:at;})
            .Select(c=>new ExportField(c.Id,c.Name,c.Type)).ToArray());
    public static string ToJson(ExportProfile profile)=>JsonSerializer.Serialize(profile,new JsonSerializerOptions{WriteIndented=true});
    public static ExportProfile FromJson(string json,bool forEditing=false)
    {
        if(System.Text.Encoding.UTF8.GetByteCount(json)>512<<10) throw new InvalidDataException("ExportProfileBudget");
        var profile=JsonSerializer.Deserialize<ExportProfile>(json)??throw new InvalidDataException("ExportProfile");
        ValidateShape(profile,null);
        if(!forEditing) ValidateFormat(profile);
        return profile;
    }
    public static void Validate(ExportProfile p,ExportSource? source)
    {
        ValidateShape(p,source);
        ValidateFormat(p);
    }

    private static void ValidateShape(ExportProfile p,ExportSource? source)
    {
        if(p.Fields?.Any(f=>f==null)==true)throw new InvalidDataException("ExportProfileInvalidField");
        if(p.Fields?.Any(f=>f.Type!=ExportCellType.Text && (f.Id is "identity" or "ean" or "gtin" or "mpn" or "sku" or "kn8" ||
            source?.Columns.Any(c=>c.Id==f.Id && c.Identifier)==true))==true)
            throw new InvalidDataException("ExportIdentifiersMustRemainText");
        if(p.Version!=1 || p.Id==Guid.Empty || string.IsNullOrWhiteSpace(p.Name) || p.Name.Length>100 ||
            !Enum.IsDefined(p.Format) || !Enum.IsDefined(p.LongText) || p.Fields is not {Length:>0 and <=128} ||
            p.Delimiter is not (';' or ',' or '\t') || p.Width is <4 or >100 ||
            p.Fields.Any(f=>string.IsNullOrWhiteSpace(f.Id) || f.Id.Length>128 || f.Header==null || f.Header.Length>512 ||
                !Enum.IsDefined(f.Type) || !Enum.IsDefined(f.Multiple) || f.Occurrences is <1 or >64 || f.Separator==null || f.Separator.Length>100) ||
            p.Fields.Select(f=>f.Id).Distinct(StringComparer.Ordinal).Count()!=p.Fields.Length ||
            p.Fields.Sum(f=>f.Multiple==ExportMultiple.Columns?f.Occurrences:1)>256 ||
            source!=null && (p.Source!=source.Kind || p.Fields.Any(f=>source.Columns.All(c=>c.Id!=f.Id))))
            throw new InvalidDataException("ExportProfileInvalidOrMissingField");
    }

    private static void ValidateFormat(ExportProfile profile)
    {
        if(profile.Format!=ExportFormat.Csv) return;
        if(profile.Information) throw new InvalidDataException("CSV nepodporuje list Informace. Vypněte tuto volbu nebo zvolte XLSX.");
        if(profile.Fields.Any(f=>f.Multiple==ExportMultiple.Sheet))
            throw new InvalidDataException("CSV nepodporuje list Výskyty. Zvolte spojené hodnoty, očíslované sloupce nebo XLSX.");
        if(profile.LongText!=ExportLongText.Reject)
            throw new InvalidDataException("Nastavení dlouhých buněk patří do XLSX. Pro CSV zvolte výchozí nastavení Reject.");
    }
}
