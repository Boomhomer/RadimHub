using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace RadimHub.XmlFeeds;

public static partial class XlsxInput
{
    private const string Ns="http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Rel="http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    public static string[] Sheets(string path)
    {using var zip=Open(path);return Xml(zip,"xl/workbook.xml").Descendants(XName.Get("sheet",Ns)).Select(e=>(string)e.Attribute("name")!).ToArray();}
    public static EnrichmentInput Read(string path,string sheet,bool header)
    {
        using var zip=Open(path);var book=Xml(zip,"xl/workbook.xml");
        var chosen=book.Descendants(XName.Get("sheet",Ns)).SingleOrDefault(e=>(string?)e.Attribute("name")==sheet)??throw new InvalidDataException("XlsxSheet");
        string id=(string)chosen.Attribute(XName.Get("id",Rel))!;
        var relationship=Xml(zip,"xl/_rels/workbook.xml.rels").Root!.Elements().Single(e=>(string?)e.Attribute("Id")==id);
        if((string?)relationship.Attribute("TargetMode")=="External")throw new InvalidDataException("XlsxExternalSheet");
        string target=(string)relationship.Attribute("Target")!;
        string sheetPath=target.StartsWith('/')?target.TrimStart('/'):"xl/"+target;
        if(sheetPath.Contains("..",StringComparison.Ordinal) || sheetPath.Contains('\\'))throw new InvalidDataException("XlsxSheetPath");
        var shared=new List<string>();long sharedBytes=0;
        if(zip.GetEntry("xl/sharedStrings.xml") is {} sharedPart)
        {
            using var strings=Reader(sharedPart.Open());
            while(strings.Read())if(strings.NodeType==XmlNodeType.Element && strings.LocalName=="si" && strings.NamespaceURI==Ns)
            {
                XElement item;using(var subtree=strings.ReadSubtree())item=XElement.Load(subtree);
                string text=Decode(string.Concat(item.Descendants(XName.Get("t",Ns)).Select(t=>t.Value)));sharedBytes+=2L*text.Length;
                if(text.Length>EnrichmentLimits.ValueCharacters || shared.Count>=100_000 || sharedBytes>32L<<20)throw new InvalidDataException("XlsxSharedStringsBudget");
                shared.Add(text);
            }
        }
        var rows=new List<string?[]>();var warnings=new List<string>();long bytes=0;int width=0,lastRow=0,numeric=0;
        using(var reader=Reader(zip.GetEntry(sheetPath)?.Open()??throw new InvalidDataException("XlsxSheetMissing")))
        {
            while(reader.Read())
            {
                if(reader.NodeType!=XmlNodeType.Element || reader.LocalName!="row" || reader.NamespaceURI!=Ns)continue;
                XElement element;using(var subtree=reader.ReadSubtree())element=XElement.Load(subtree);
                int number=int.Parse((string?)element.Attribute("r")??(lastRow+1).ToString(CultureInfo.InvariantCulture),CultureInfo.InvariantCulture);
                if(number<=lastRow || number>EnrichmentLimits.Rows+1)throw new InvalidDataException("XlsxRowBudget");
                while(++lastRow<number)rows.Add([]);
                var cells=new Dictionary<int,string?>();
                foreach(var cell in element.Elements(XName.Get("c",Ns)))
                {
                    string address=(string?)cell.Attribute("r")??throw new InvalidDataException("XlsxCellAddress");int col=0;
                    foreach(char c in address.TakeWhile(char.IsLetter)){if(c is <'A' or >'Z')throw new InvalidDataException("XlsxColumn");col=checked(col*26+c-'A'+1);}
                    if(col<1 || col>EnrichmentLimits.Columns || cells.ContainsKey(col))throw new InvalidDataException("XlsxColumnBudget");
                    string? type=(string?)cell.Attribute("t"),value=cell.Element(XName.Get("v",Ns))?.Value;
                    if(type=="s" && value!=null){int at=int.Parse(value,CultureInfo.InvariantCulture);value=at>=0 && at<shared.Count?shared[at]:throw new InvalidDataException("XlsxSharedString");}
                    else if(type=="inlineStr")value=Decode(string.Concat(cell.Descendants(XName.Get("t",Ns)).Select(t=>t.Value)));
                    else if(type=="str")value=value==null?null:Decode(value);
                    else if(type=="b" && value!=null)value=value=="1"?"true":"false";
                    else if(value!=null && (type==null || type=="n"))
                    {numeric++;if(warnings.Count<100)warnings.Add($"Buňka {address} je číselná: původní počáteční nuly nebo ztracenou přesnost identifikátoru nelze obnovit.");}
                    if(cell.Element(XName.Get("f",Ns))!=null && warnings.Count<100)warnings.Add($"Buňka {address} obsahuje vzorec. Použita pouze uložená hodnota, vzorec se nespouští.");
                    if(value?.Length>EnrichmentLimits.ValueCharacters)throw new InvalidDataException("InputValueBudget");
                    bytes+=System.Text.Encoding.UTF8.GetByteCount(value??"");if(bytes>EnrichmentLimits.InputBytes)throw new InvalidDataException("InputBudget");
                    cells.Add(col,value);width=Math.Max(width,col);
                }
                var row=new string?[cells.Count==0?0:cells.Keys.Max()];foreach(var (col,value) in cells)row[col-1]=value;rows.Add(row);
                if((long)rows.Count*width>EnrichmentLimits.Cells)throw new InvalidDataException("InputCellBudget");
            }
        }
        if(numeric>100)warnings.Add($"Celkem {numeric} číselných buněk; zobrazena nejvýše první stovka upozornění.");
        width=Math.Max(1,width);string[] headers=Enumerable.Range(1,width).Select(i=>$"Sloupec {i}").ToArray();
        if(header && rows.Count>0)for(int i=0;i<rows[0].Length;i++)headers[i]=rows[0][i]??headers[i];
        return new(headers,rows.Skip(header?1:0).Select(r=>{Array.Resize(ref r,width);return r;}).ToArray(),warnings.ToArray());
    }
    private static ZipArchive Open(string path)
    {
        if(new FileInfo(path).Length>EnrichmentLimits.InputBytes)throw new InvalidDataException("XlsxFileBudget");
        var zip=ZipFile.OpenRead(path);
        try {if(zip.Entries.Count>512 || zip.Entries.Sum(e=>e.Length)>128L<<20 || zip.Entries.Any(e=>e.Length>32L<<20) ||
            zip.Entries.GroupBy(e=>e.FullName,StringComparer.Ordinal).Any(g=>g.Count()>1) ||
            zip.Entries.Any(e=>e.FullName.Contains("vbaProject",StringComparison.OrdinalIgnoreCase)))throw new InvalidDataException("XlsxPackageBudgetOrMacro");return zip;}
        catch{zip.Dispose();throw;}
    }
    private static XmlReader Reader(Stream input)=>XmlReader.Create(input,new(){DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,
        MaxCharactersInDocument=32L<<20,MaxCharactersFromEntities=0,CloseInput=true});
    private static XDocument Xml(ZipArchive zip,string name)
    {var part=zip.GetEntry(name)??throw new InvalidDataException("XlsxPartMissing");if(part.Length>1<<20)throw new InvalidDataException("XlsxMetadataBudget");
        using var input=Reader(part.Open());return XDocument.Load(input);}
    [GeneratedRegex("_x([0-9a-fA-F]{4})_")]
    private static partial Regex Escapes();
    private static string Decode(string text)=>Escapes().Replace(text,m=>((char)int.Parse(m.Groups[1].Value,NumberStyles.HexNumber,CultureInfo.InvariantCulture)).ToString());
}
