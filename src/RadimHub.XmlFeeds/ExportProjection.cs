using System.Globalization;
using System.Text;
using System.Text.Json;
using RadimHub.XmlProcessing;

namespace RadimHub.XmlFeeds;

public sealed record ExportPreview(string[] Headers,ExportValue[][] Rows);

internal enum ExportAttachmentKind { Values, Provenance }
internal sealed record ExportAttachment(ExportAttachmentKind Kind,string Row,string Field,int Occurrence,string Text);
internal sealed record ProjectedExportRow(ExportValue[] Cells,int Diagnostics);

/// <summary>Shared logical cells for preview and physical export, with optional XLSX attachments.</summary>
internal sealed class ExportProjection(ExportSource source,ExportProfile profile)
{
    private bool Csv=>profile.Format==ExportFormat.Csv;
    private bool InlineProvenance=>Csv && profile.Provenance;

    internal ExportValue[] Headers()
    {
        var headings=profile.Fields.SelectMany(f=>f.Multiple==ExportMultiple.Columns?
            Enumerable.Range(1,f.Occurrences).Select(i=>f.Header+" "+i):[f.Header]);
        if(InlineProvenance) headings=headings.Append("Provenance (JSON)");
        return headings.Append("Diagnostika / úplnost").Select(h=>SafeText(h,out _)).ToArray();
    }

    internal ProjectedExportRow Row(ExportRecord row,Action<ExportAttachment>? attach=null)
    {
        if(row.Id.Length>16384) throw new InvalidDataException("ExportIdentityBudget");
        var notes=new List<string>();
        if(!string.IsNullOrEmpty(source.Diagnostic)) notes.Add(source.Diagnostic);
        if(!string.IsNullOrEmpty(row.Diagnostic)) notes.Add(row.Diagnostic);
        var cells=new List<ExportValue>();
        var provenance=InlineProvenance?new Dictionary<string,string>(StringComparer.Ordinal):null;
        long bytes=0;
        foreach(var field in profile.Fields)
        {
            var value=row.Values.GetValueOrDefault(field.Id)??new(null);
            string? diagnostic=field.Raw?value.OriginalDiagnostic??value.Diagnostic:value.Diagnostic;
            if(!string.IsNullOrEmpty(diagnostic)) notes.Add(field.Header+": "+diagnostic);
            string[] values=(field.Raw?value.Original:null)??value.Values??(value.Text==null?[]:[value.Text]);
            var evidence=field.Raw && value.OriginalOmissions!=null?value.OriginalOmissions:value.Omissions;
            var state=IndexedValueEvidence.State(values,evidence);
            if(evidence is {Length:>0})
                notes.Add($"{field.Header}: ValueState={state}; {IndexedValueEvidence.Diagnostic(evidence)}");
            else if(value.Indexed && value.Parameters==null && state is IndexedValueState.Missing or IndexedValueState.Empty)
                notes.Add($"{field.Header}: ValueState={state}");
            if(value.Parameters is { } parameters)
            {
                var json=parameters.Where(item=>field.Raw || !item.Value.SkipEmpty || item.Value.Original.Length==0 ||
                    !item.Value.Original.All(string.IsNullOrWhiteSpace))
                    .Select(item=>
                    {
                        var p=item.Value;
                        return JsonSerializer.Serialize(new
                        {
                            p.Id,p.Name,Values=field.Raw?p.Original.Cast<object>().ToArray():
                                p.Interpreted.Select(text=>ParameterValue(p.Type,text)).ToArray(),
                            Type=p.Type.ToString(),p.Unit,p.Original,p.Path,p.Issues,p.UnitValues,Source=item.Record
                        },ParameterJson);
                    });
                values=field.Multiple==ExportMultiple.Joined?["["+string.Join(",",json)+"]"]:json.ToArray();
                var issues=parameters.SelectMany(p=>p.Value.Issues).Distinct(StringComparer.Ordinal).ToArray();
                if(issues.Length>0) notes.Add(field.Header+": "+string.Join(" · ",issues));
                foreach(var parameter in parameters)
                {
                    var omitted=IndexedValueEvidence.Select(parameter.Value.Omissions,field.Raw);
                    if(omitted.Length>0) notes.Add($"{field.Header} / {parameter.Value.Name}: {IndexedValueEvidence.Diagnostic(omitted)}");
                }
            }
            Budget(values);
            if(field.Multiple==ExportMultiple.Sheet && values.Length>0)
            {
                for(int i=0;i<values.Length;i++)
                    attach?.Invoke(new(ExportAttachmentKind.Values,row.Id,field.Id,i+1,values[i]??""));
                cells.Add(new($"Výskyty: {values.Length} · list Výskyty · řádek {row.Id}"));
            }
            else if(field.Multiple==ExportMultiple.Columns)
            {
                if(values.Length>field.Occurrences) throw new InvalidDataException("ExportOccurrenceLimit");
                for(int i=0;i<field.Occurrences;i++)
                    cells.Add(Prepare(i<values.Length?values[i]:null,field,i+1));
            }
            else
            {
                bytes+=2L*Math.Max(0,values.Length-1)*field.Separator.Length;
                CheckMemory();
                cells.Add(Prepare(values.Length==0?null:string.Join(field.Separator,values),field,1));
            }
            if(profile.Provenance && value.Provenance is string proof)
            {
                Budget([proof]);
                if(provenance!=null) provenance.Add(field.Id,proof);
                else attach?.Invoke(new(ExportAttachmentKind.Provenance,row.Id,field.Id,0,proof));
            }
        }
        if(provenance!=null)
        {
            string? json=provenance.Count==0?null:JsonSerializer.Serialize(provenance);
            if(json!=null) Budget([json]);
            cells.Add(SafeText(json,out _));
        }
        string summary=string.Join(" · ",notes.Distinct(StringComparer.Ordinal));
        Budget([summary]);
        cells.Add(Prepare(summary,new ExportField("diagnostics","Diagnostika / úplnost"),1,addNote:false));
        return new(cells.ToArray(),notes.Count);

        ExportValue Prepare(string? value,ExportField field,int occurrence,bool addNote=true)
        {
            if(value==null) return new(null,field.Type);
            var type=field.Type;
            if(type==ExportCellType.Number && !ExportWriter.SafeNumber(value))
            {
                type=ExportCellType.Text;
                if(addNote) notes.Add(field.Header+": NumberStoredAsText");
            }
            if(type==ExportCellType.Boolean)
            {
                if(bool.TryParse(value,out var boolean)) value=boolean?"true":"false";
                else
                {
                    type=ExportCellType.Text;
                    if(addNote) notes.Add(field.Header+": BooleanStoredAsText");
                }
            }
            if(!Csv && (value.Length>32767 || value.Count(c=>c=='\n')>253))
            {
                if(profile.LongText==ExportLongText.Reject) throw new InvalidDataException("XlsxCellLimitChooseLinkedSheetOrCsv");
                type=ExportCellType.Text;
                if(profile.LongText==ExportLongText.Truncate)
                {
                    if(row.Values.GetValueOrDefault(field.Id)?.Parameters!=null)
                        throw new InvalidDataException("XlsxCellLimitChooseLinkedSheetOrCsv");
                    value=SafeChunk(value,0,Math.Min(32700,value.Length));
                    if(addNote) notes.Add(field.Header+": ExplicitlyTruncated");
                    else value+=" · Diagnostika zkrácena";
                }
                else
                {
                    attach?.Invoke(new(ExportAttachmentKind.Values,row.Id,field.Id,occurrence,value));
                    value="Dlouhá hodnota: list Výskyty · řádek "+row.Id;
                    if(addNote) notes.Add(field.Header+": LinkedLongValue");
                }
            }
            if(type==ExportCellType.Text)
            {
                var text=SafeText(value,out var protectedText);
                if(addNote && protectedText) notes.Add(field.Header+": CsvTextProtected");
                return text;
            }
            if(Csv && type==ExportCellType.Number && profile.DecimalComma) value=value.Replace('.',',');
            return new(value,type);
        }

        void Budget(string[] values)
        {
            if(values.Length>4096 || values.Any(v=>v?.Length>ExportWriter.ValueBudget))
                throw new InvalidDataException("ExportValueBudget");
            bytes+=values.Sum(s=>(long)(s?.Length??0)*2);
            CheckMemory();
        }

        void CheckMemory()
        {
            if(bytes>8L<<20) throw new InvalidDataException("ExportRowMemoryBudget");
        }
    }

    private static readonly JsonSerializerOptions ParameterJson=new()
    {
        Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static object ParameterValue(Interpretation type,string text) => type switch
    {
        Interpretation.Number when decimal.TryParse(text,NumberStyles.Number,CultureInfo.InvariantCulture,out decimal number)=>number,
        Interpretation.Boolean when bool.TryParse(text,out bool boolean)=>boolean,
        _=>text
    };

    private ExportValue SafeText(string? value,out bool changed)
    {
        changed=Csv && profile.SafeCsv && value!=null && Dangerous(value);
        return new(changed?"'"+value:value);
    }

    private static bool Dangerous(string value)
    {
        foreach(var rune in value.Normalize(NormalizationForm.FormKC).EnumerateRunes())
        {
            var category=Rune.GetUnicodeCategory(rune);
            if(Rune.IsWhiteSpace(rune) || category is UnicodeCategory.Control or UnicodeCategory.Format) continue;
            return rune.Value is '=' or '+' or '-' or '@';
        }
        return false;
    }

    internal static string SafeChunk(string value,int start,int length)
    {
        int lines=0;
        for(int i=start;i<start+length;i++)
            if(value[i]=='\n' && ++lines>250) {length=i-start;break;}
        if(length>0 && start+length<value.Length && char.IsHighSurrogate(value[start+length-1])) length--;
        return value.Substring(start,length);
    }

    public static async Task<ExportPreview> Preview(ExportSource source,ExportProfile profile,CancellationToken cancellation)
    {
        ExportProfiles.Validate(profile,source);
        var projection=new ExportProjection(source,profile);
        var rows=new List<ExportValue[]>(5);
        await foreach(var row in source.Read(cancellation).WithCancellation(cancellation).ConfigureAwait(false))
        {
            rows.Add(projection.Row(row).Cells);
            if(rows.Count==5) break;
        }
        return new(projection.Headers().Select(h=>h.Text!).ToArray(),rows.ToArray());
    }
}
