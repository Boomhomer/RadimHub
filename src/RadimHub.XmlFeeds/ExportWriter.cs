using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Xml;

namespace RadimHub.XmlFeeds;

public static class ExportWriter
{
    public const int RowBudget=1_000_000,CellBudget=4_000_000,ValueBudget=1_000_000;
    public const long FileBudget=256L<<20,SpoolBudget=256L<<20;
    private const string Ns="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Rel="http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly CultureInfo Invariant=CultureInfo.InvariantCulture;

    public static async Task<ExportResult> WriteAsync(ExportSource source,ExportProfile profile,string target,
        ExportCollision collision=ExportCollision.Ask,IProgress<ExportProgress>? progress=null,CancellationToken cancellation=default)
    {
        ExportProfiles.Validate(profile,source);target=Path.GetFullPath(target);
        string parent=Path.GetDirectoryName(target)??throw new IOException("ExportDirectory");
        if(!Directory.Exists(parent)) throw new DirectoryNotFoundException(parent);
        if(Path.GetExtension(target)!=(profile.Format==ExportFormat.Xlsx?".xlsx":".csv")) throw new ArgumentException("ExportExtension");
        if(File.Exists(target) && collision==ExportCollision.Ask) throw new IOException("ExportCollision");
        if(collision==ExportCollision.Unique) target=Unique(target);
        string token=Guid.NewGuid().ToString("N");string temporary=Path.Combine(parent,".radimhub-"+token+".tmp");
        string extra=Path.Combine(parent,".radimhub-"+token+".values"),proof=Path.Combine(parent,".radimhub-"+token+".proof");
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancellation);deadline.CancelAfter(TimeSpan.FromMinutes(5));
        var ct=deadline.Token;long rows=0,cells=0,diagnostics=0;
        progress?.Report(new(ExportStage.Preparing,0,source.Count));
        try
        {
            using(var output=new FileStream(temporary,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,65536))
            using(var extraStream=new FileStream(extra,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None))
            using(var proofStream=new FileStream(proof,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None))
            using(var extraWriter=new StreamWriter(extraStream,new UTF8Encoding(false),65536,leaveOpen:true))
            using(var proofWriter=new StreamWriter(proofStream,new UTF8Encoding(false),65536,leaveOpen:true))
            {
                ZipArchive? zip=profile.Format==ExportFormat.Xlsx?new(output,ZipArchiveMode.Create,leaveOpen:true):null;
                XmlWriter? xml=null;StreamWriter? csv=null;
                var headings=profile.Fields.SelectMany(f=>f.Multiple==ExportMultiple.Columns?
                    Enumerable.Range(1,f.Occurrences).Select(i=>f.Header+" "+i):[f.Header]).Append("Diagnostika / úplnost").ToArray();
                try
                {
                    if(zip!=null) xml=StartSheet(zip,"xl/worksheets/sheet1.xml",headings,profile);
                    else csv=new(output,new UTF8Encoding(profile.Bom),65536,leaveOpen:true);
                    if(profile.Header) WriteRow(headings.Select(h=>new ExportValue(h)).ToArray(),0);
                    progress?.Report(new(ExportStage.Reading,0,source.Count));
                    await foreach(var row in source.Read(ct).WithCancellation(ct).ConfigureAwait(false))
                    {
                        ct.ThrowIfCancellationRequested();if(++rows>RowBudget) throw new InvalidDataException("ExportRowBudget");
                        if(row.Id.Length>16384) throw new InvalidDataException("ExportIdentityBudget");
                        long rowBytes=0;
                        var notes=new List<string>();if(source.Diagnostic!=null) notes.Add(source.Diagnostic);if(row.Diagnostic!=null) notes.Add(row.Diagnostic);
                        var values=new List<ExportValue>();
                        foreach(var f in profile.Fields)
                        {
                            var original=row.Values.GetValueOrDefault(f.Id)??new(null);
                            if(original.Diagnostic!=null) notes.Add(f.Header+": "+original.Diagnostic);
                            var many=f.Raw?original.Original??original.Values??(original.Text==null?[]:[original.Text]):original.Values??(original.Text==null?[]:[original.Text]);
                            if(many.Any(v=>v?.Length>ValueBudget) || many.Length>4096) throw new InvalidDataException("ExportValueBudget");
                            rowBytes+=many.Sum(s=>(long)(s?.Length??0)*2);if(rowBytes>8L<<20)throw new InvalidDataException("ExportRowMemoryBudget");
                            if(f.Multiple==ExportMultiple.Sheet && many.Length>0)
                            {
                                for(int i=0;i<many.Length;i++) Spill(row.Id,f.Id,i+1,many[i]??"",extraWriter);
                                values.Add(new($"Výskyty: {many.Length} · řádek {row.Id}"));
                            }
                            else if(f.Multiple==ExportMultiple.Columns)
                            {
                                if(many.Length>f.Occurrences) throw new InvalidDataException("ExportOccurrenceLimit");
                                for(int i=0;i<f.Occurrences;i++) values.Add(Prepare(i<many.Length?many[i]:null,f,row.Id,notes));
                            }
                            else values.Add(Prepare(many.Length==0?null:string.Join(f.Separator,many),f,row.Id,notes));
                            if(profile.Provenance && original.Provenance!=null) Spill(row.Id,f.Id,0,original.Provenance,proofWriter);
                        }
                        values.Add(new(string.Join(" · ",notes.Distinct(StringComparer.Ordinal))));diagnostics+=notes.Count;
                        WriteRow(values.ToArray(),rows);
                        if(rows%64==0) {progress?.Report(new(ExportStage.Writing,rows,source.Count));await extraWriter.FlushAsync(ct);await proofWriter.FlushAsync(ct);}
                        if(output.Length>FileBudget || extraStream.Length+proofStream.Length>SpoolBudget) throw new InvalidDataException("ExportStorageBudget");
                    }
                    if(xml!=null) {EndSheet(xml,headings.Length,rows+(profile.Header?1:0),profile);xml.Dispose();xml=null;}
                    if(csv!=null) {await csv.FlushAsync(ct);csv.Dispose();csv=null;}
                    await extraWriter.FlushAsync(ct);await proofWriter.FlushAsync(ct);
                    progress?.Report(new(ExportStage.Finalizing,rows,source.Count));
                    if(zip!=null)
                    {
                        var names=new List<string>{"Výsledky"};
                        if(extraStream.Length>0) {extraStream.Position=0;names.Add("Výskyty");WriteSpool(extraStream,names.Count);}
                        if(proofStream.Length>0) {proofStream.Position=0;names.Add("Provenance");WriteSpool(proofStream,names.Count);}
                        if(profile.Information)
                        {
                            names.Add("Informace");using var info=StartSheet(zip,$"xl/worksheets/sheet{names.Count}.xml",["Vlastnost","Hodnota"],profile);
                            SheetRow(info,[new("Zdroj"),new(source.Name)],1);SheetRow(info,[new("Rozsah / úplnost"),new(source.Diagnostic??"Dostupný rozsah podle zvoleného zdroje")],2);
                            SheetRow(info,[new("Řádky"),new(rows.ToString(Invariant),ExportCellType.Number)],3);
                            SheetRow(info,[new("Čas UTC"),new(DateTimeOffset.UtcNow.ToString("O",Invariant))],4);
                            EndSheet(info,2,4,profile with {Header=false});
                        }
                        Package(zip,names);zip.Dispose();zip=null;
                    }
                    output.Flush(true);if(output.Length>FileBudget) throw new InvalidDataException("ExportFileBudget");

                    void WriteRow(ExportValue[] value,long index)
                    {
                        cells+=value.Length;if(cells>CellBudget) throw new InvalidDataException("ExportCellBudget");
                        if(xml!=null) SheetRow(xml,value,index+(profile.Header?1:0),profile.Wrap);
                        else csv!.WriteLine(string.Join(profile.Delimiter,value.Select(v=>Csv(v,profile.SafeCsv))));
                    }
                    ExportValue Prepare(string? value,ExportField field,string id,List<string> notes)
                    {
                        var type=field.Type;
                        if(type==ExportCellType.Number && value!=null && !SafeNumber(value))
                        {type=ExportCellType.Text;notes.Add(field.Header+": NumberStoredAsText");}
                        if(profile.Format==ExportFormat.Xlsx && value!=null && (value.Length>32767 || value.Count(c=>c=='\n')>253))
                        {
                            if(profile.LongText==ExportLongText.Reject) throw new InvalidDataException("XlsxCellLimitChooseLinkedSheetOrCsv");
                            if(profile.LongText==ExportLongText.Truncate) {value=SafeChunk(value,0,Math.Min(32700,value.Length));notes.Add(field.Header+": ExplicitlyTruncated");}
                            else {Spill(id,field.Id,1,value,extraWriter);value="Dlouhá hodnota: list Výskyty · řádek "+id;notes.Add(field.Header+": LinkedLongValue");}
                        }
                        if(profile.Format==ExportFormat.Csv && profile.SafeCsv && type==ExportCellType.Text && value!=null && Dangerous(value))
                        {value="'"+value;notes.Add(field.Header+": CsvTextProtected");}
                        if(profile.Format==ExportFormat.Csv && type==ExportCellType.Number && profile.DecimalComma) value=value?.Replace('.',',');
                        return new(value,type);
                    }
                    void Spill(string id,string field,int occurrence,string text,StreamWriter writer)
                    {
                        int part=0;for(int start=0;start<Math.Max(1,text.Length);)
                        {
                            string chunk=SafeChunk(text,start,Math.Min(16000,text.Length-start));
                            writer.WriteLine(JsonSerializer.Serialize(new[]{id,field,occurrence.ToString(Invariant),(++part).ToString(Invariant),chunk}));
                            if(writer.BaseStream.Length>SpoolBudget)throw new InvalidDataException("ExportSpoolBudget");
                            if(chunk.Length==0)break;start+=chunk.Length;
                        }
                    }
                    void WriteSpool(Stream stream,int sheet)
                    {
                        using var sx=StartSheet(zip!,$"xl/worksheets/sheet{sheet}.xml",["Řádek","Pole","Výskyt","Část","Hodnota"],profile);
                        SheetRow(sx,[new("Řádek"),new("Pole"),new("Výskyt"),new("Část"),new("Hodnota")],1);
                        using var reader=new StreamReader(stream,new UTF8Encoding(false),leaveOpen:true);long at=1;
                        while(reader.ReadLine() is {} line) {ct.ThrowIfCancellationRequested();if(++at>1_048_576)throw new InvalidDataException("XlsxSheetRowLimit");
                            cells+=5;if(cells>CellBudget)throw new InvalidDataException("ExportCellBudget");
                            SheetRow(sx,JsonSerializer.Deserialize<string[]>(line)!.Select(s=>new ExportValue(s)).ToArray(),at);}
                        EndSheet(sx,5,at,profile);
                    }
                }
                finally {xml?.Dispose();csv?.Dispose();zip?.Dispose();}
            }
            ct.ThrowIfCancellationRequested();
            if(collision==ExportCollision.Unique) target=Unique(target);
            File.Move(temporary,target,collision==ExportCollision.Overwrite);
            var result=new ExportResult(target,rows,cells,new FileInfo(target).Length,diagnostics);
            progress?.Report(new(ExportStage.Complete,rows,source.Count));return result;
        }
        catch(OperationCanceledException) {progress?.Report(new(ExportStage.Canceled,rows,source.Count));throw;}
        catch {progress?.Report(new(ExportStage.Error,rows,source.Count));throw;}
        finally {foreach(var owned in new[]{temporary,extra,proof}) if(File.Exists(owned)) File.Delete(owned);}
    }

    private static string Unique(string target)
    {string parent=Path.GetDirectoryName(target)!,name=Path.GetFileNameWithoutExtension(target),extension=Path.GetExtension(target);
        for(int i=0;i<10000;i++){string path=i==0?target:Path.Combine(parent,$"{name} ({i}){extension}");if(!File.Exists(path))return path;}throw new IOException("ExportNameLimit");}
    public static bool SafeNumber(string value)=>ComparisonRules.Parse(value,out _) &&
        value.TrimStart('-','+').Replace(".","",StringComparison.Ordinal).TrimStart('0').Length<=15;
    private static bool Dangerous(string value)
    {
        string normalized=value.Normalize(NormalizationForm.FormKC);
        foreach(var r in normalized.EnumerateRunes())
        {var category=Rune.GetUnicodeCategory(r);if(Rune.IsWhiteSpace(r) || category is UnicodeCategory.Control or UnicodeCategory.Format)continue;
            return r.Value is '=' or '+' or '-' or '@';}return false;
    }
    private static string Csv(ExportValue value,bool safe)
    {if(value.Text==null)return "";string text=value.Text;if(safe && value.Type!=ExportCellType.Number && Dangerous(text))text="'"+text;
        return "\""+text.Replace("\"","\"\"",StringComparison.Ordinal)+"\"";}
    private static string SafeChunk(string value,int start,int length)
    {int lines=0;for(int i=start;i<start+length;i++)if(value[i]=='\n' && ++lines>250){length=i-start;break;}
        if(length>0 && start+length<value.Length && char.IsHighSurrogate(value[start+length-1]))length--;return value.Substring(start,length);}
    private static XmlWriter Writer(Stream stream)=>XmlWriter.Create(stream,new(){Encoding=new UTF8Encoding(false),CloseOutput=true,NewLineHandling=NewLineHandling.Entitize});
    private static XmlWriter StartSheet(ZipArchive zip,string path,string[] headings,ExportProfile profile)
    {
        var xml=Writer(zip.CreateEntry(path,CompressionLevel.Fastest).Open());xml.WriteStartDocument();xml.WriteStartElement("worksheet",Ns);
        if(profile.Freeze && profile.Header){xml.WriteStartElement("sheetViews");xml.WriteStartElement("sheetView");xml.WriteAttributeString("workbookViewId","0");
            xml.WriteStartElement("pane");xml.WriteAttributeString("ySplit","1");xml.WriteAttributeString("topLeftCell","A2");xml.WriteAttributeString("state","frozen");xml.WriteEndElement();xml.WriteEndElement();xml.WriteEndElement();}
        xml.WriteStartElement("cols");for(int i=0;i<headings.Length;i++){xml.WriteStartElement("col");xml.WriteAttributeString("min",(i+1).ToString(Invariant));xml.WriteAttributeString("max",(i+1).ToString(Invariant));
            xml.WriteAttributeString("width",profile.Width.ToString(Invariant));xml.WriteAttributeString("customWidth","1");xml.WriteEndElement();}xml.WriteEndElement();xml.WriteStartElement("sheetData");return xml;
    }
    private static void EndSheet(XmlWriter xml,int columns,long rows,ExportProfile p)
    {xml.WriteEndElement();if(p.AutoFilter && p.Header && rows>0){xml.WriteStartElement("autoFilter");xml.WriteAttributeString("ref",$"A1:{ColumnName(columns)}{rows}");xml.WriteEndElement();}xml.WriteEndElement();xml.WriteEndDocument();}
    private static string ColumnName(int n){string result="";while(n>0){n--;result=(char)('A'+n%26)+result;n/=26;}return result;}
    private static void SheetRow(XmlWriter xml,ExportValue[] values,long row,bool wrap=false)
    {
        xml.WriteStartElement("row");xml.WriteAttributeString("r",row.ToString(Invariant));
        for(int i=0;i<values.Length;i++)
        {
            var v=values[i];xml.WriteStartElement("c");xml.WriteAttributeString("r",ColumnName(i+1)+row);
            if(wrap)xml.WriteAttributeString("s","1");
            if(v.Text!=null)
            {
                if(v.Text.Length>32767 || v.Text.Count(c=>c=='\n')>253)throw new InvalidDataException("XlsxCellLimitChooseLinkedSheetOrCsv");
                bool number=v.Type==ExportCellType.Number && SafeNumber(v.Text);bool boolean=v.Type==ExportCellType.Boolean && bool.TryParse(v.Text,out _);
                xml.WriteAttributeString("t",number?"n":boolean?"b":"inlineStr");
                if(number || boolean) xml.WriteElementString("v",boolean?(bool.Parse(v.Text)?"1":"0"):v.Text);
                else {xml.WriteStartElement("is");xml.WriteStartElement("t");xml.WriteAttributeString("xml","space",null,"preserve");xml.WriteString(XmlText(v.Text));xml.WriteEndElement();xml.WriteEndElement();}
            }
            xml.WriteEndElement();
        }
        xml.WriteEndElement();
    }
    private static string XmlText(string text)
    {
        var b=new StringBuilder(text.Length);
        for(int i=0;i<text.Length;i++)
        {char c=text[i];if(c=='_' && i+6<text.Length && text[i+1]=='x' && text[i+6]=='_' && text.AsSpan(i+2,4).ToString().All(Uri.IsHexDigit)) {b.Append("_x005F_");continue;}
            if(char.IsHighSurrogate(c) && i+1<text.Length && char.IsLowSurrogate(text[i+1])) {b.Append(c).Append(text[++i]);continue;}
            if(!XmlConvert.IsXmlChar(c)) b.Append("_x").Append(((int)c).ToString("X4",Invariant)).Append('_');else b.Append(c);}
        return b.ToString();
    }
    private static void Package(ZipArchive zip,List<string> sheets)
    {
        const string packageRel="http://schemas.openxmlformats.org/package/2006/relationships";
        using(var xml=Writer(zip.CreateEntry("[Content_Types].xml").Open()))
        {xml.WriteStartElement("Types","http://schemas.openxmlformats.org/package/2006/content-types");
            void Part(string element,string key,string value,string type){xml.WriteStartElement(element);xml.WriteAttributeString(key,value);xml.WriteAttributeString("ContentType",type);xml.WriteEndElement();}
            Part("Default","Extension","rels","application/vnd.openxmlformats-package.relationships+xml");Part("Default","Extension","xml","application/xml");
            Part("Override","PartName","/xl/workbook.xml","application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml");
            Part("Override","PartName","/xl/styles.xml","application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml");
            for(int i=1;i<=sheets.Count;i++)Part("Override","PartName",$"/xl/worksheets/sheet{i}.xml","application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml");xml.WriteEndElement();}
        using(var xml=Writer(zip.CreateEntry("_rels/.rels").Open()))
        {xml.WriteStartElement("Relationships",packageRel);Relationship(xml,"rId1",Rel+"/officeDocument","xl/workbook.xml");xml.WriteEndElement();}
        using(var xml=Writer(zip.CreateEntry("xl/workbook.xml").Open()))
        {xml.WriteStartElement("workbook",Ns);xml.WriteStartElement("sheets");for(int i=0;i<sheets.Count;i++)
            {xml.WriteStartElement("sheet");xml.WriteAttributeString("name",sheets[i]);xml.WriteAttributeString("sheetId",(i+1).ToString(Invariant));xml.WriteAttributeString("r","id",Rel,"rId"+(i+1));xml.WriteEndElement();}xml.WriteEndElement();xml.WriteEndElement();}
        using(var xml=Writer(zip.CreateEntry("xl/_rels/workbook.xml.rels").Open()))
        {xml.WriteStartElement("Relationships",packageRel);for(int i=1;i<=sheets.Count;i++)Relationship(xml,"rId"+i,Rel+"/worksheet",$"worksheets/sheet{i}.xml");
            Relationship(xml,"rStyles",Rel+"/styles","styles.xml");xml.WriteEndElement();}
        using(var stream=zip.CreateEntry("xl/styles.xml").Open())
        using(var writer=new StreamWriter(stream,new UTF8Encoding(false)))writer.Write("""
            <?xml version="1.0" encoding="utf-8"?><styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><fonts count="1"><font><sz val="11"/><name val="Calibri"/></font></fonts><fills count="2"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill></fills><borders count="1"><border/></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="2"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0" applyAlignment="1"><alignment wrapText="1"/></xf></cellXfs><cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles></styleSheet>
            """);
    }
    private static void Relationship(XmlWriter xml,string id,string type,string target)
    {xml.WriteStartElement("Relationship");xml.WriteAttributeString("Id",id);xml.WriteAttributeString("Type",type);xml.WriteAttributeString("Target",target);xml.WriteEndElement();}
}
