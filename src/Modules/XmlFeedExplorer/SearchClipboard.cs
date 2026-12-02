using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml;

namespace RadimHub.Modules.XmlFeedExplorer;

internal readonly record struct SearchClipboardCell(string Text, bool Number=false, bool Limited=false);

internal static class SearchClipboard
{
    internal const string Spreadsheet = "XML Spreadsheet";
    internal const int CharacterLimit = 1_000_000;
    internal const int CellLimit = 5000;
    internal const string Budget = "Výběr je příliš velký pro schránku. Vyberte menší oblast.";
    internal const string Empty = "Výběr neobsahuje hodnotu ke kopírování.";
    internal const string Unavailable = "Schránka je právě nedostupná.";
    private const string Namespace = "urn:schemas-microsoft-com:office:spreadsheet";
    private const int ExcelCellLimit = 32767;

    internal static void Write(DataObject data) => Clipboard.SetDataObject(data,true,3,20);

    internal sealed record Formats(string Text, byte[]? Xml, bool TextChanged, bool XmlChanged, bool Limited)
    {
        internal string Publish(Action<DataObject> set)
        {
            var data=new DataObject();
            using var stream=Xml==null?null:new MemoryStream(Xml,writable:false);
            if(stream!=null) data.SetData(Spreadsheet,false,stream);
            data.SetData(DataFormats.UnicodeText,false,Text);
            try { set(data); }
            catch(ExternalException) { return Unavailable; }
            string message=Xml==null?"Zkopírován bezpečný text. Dlouhá hodnota přesahuje kapacitu buňky Excelu.":
                "Zkopírována tabulka pro Excel a bezpečný text.";
            if(TextChanged) message+=" Textová varianta používá značku [Text] nebo zápis řídicích znaků.";
            if(XmlChanged && Xml!=null) message+=" Znaky mimo rozsah XML jsou zapsány viditelným kódem.";
            if(Limited) message+=" Výběr obsahuje označené neúplné údaje.";
            return message;
        }
    }

    internal static SearchClipboardCell?[][] Rectangle(DataGridView grid,IEnumerable<(int Row,int Column)> selection,
        Func<int,int,SearchClipboardCell> value)
    {
        int[] rows=grid.Rows.Cast<DataGridViewRow>().Where(row=>row.Visible).Select(row=>row.Index).ToArray();
        int[] columns=grid.Columns.Cast<DataGridViewColumn>().Where(col=>col.Visible).OrderBy(col=>col.DisplayIndex)
            .Select(col=>col.Index).ToArray();
        var rowPositions=rows.Select((id,i)=>(id,i)).ToDictionary(p=>p.id,p=>p.i);
        var columnPositions=columns.Select((id,i)=>(id,i)).ToDictionary(p=>p.id,p=>p.i);
        var cells=selection.Where(p=>rowPositions.ContainsKey(p.Row) && columnPositions.ContainsKey(p.Column))
            .Select(p=>(Row:rowPositions[p.Row],Column:columnPositions[p.Column])).ToHashSet();
        if(cells.Count==0) return [];
        int firstRow=cells.Min(c=>c.Row), firstColumn=cells.Min(c=>c.Column);
        int height=cells.Max(c=>c.Row)-firstRow+1, width=cells.Max(c=>c.Column)-firstColumn+1;
        if((long)height*width>CellLimit) throw new InvalidDataException(Budget);
        var result=new SearchClipboardCell?[height][];
        for(int i=0;i<height;i++) result[i]=new SearchClipboardCell?[width];
        foreach(var cell in cells)
            result[cell.Row-firstRow][cell.Column-firstColumn]=value(rows[cell.Row],columns[cell.Column]);
        return result;
    }

    internal static Formats Encode(SearchClipboardCell?[][] rows)
    {
        if(rows.Length==0 || rows[0].Length==0) throw new InvalidDataException(Empty);
        int width=rows[0].Length;
        if((long)rows.Length*width>CellLimit) throw new InvalidDataException(Budget);
        var plain=new StringBuilder();
        bool any=false, textChanged=false, xmlChanged=false, limited=false, excel=true;
        using var stream=new MemoryStream();
        using(var xml=XmlWriter.Create(stream,new() {Encoding=new UTF8Encoding(false),NewLineHandling=NewLineHandling.Entitize}))
        {
            xml.WriteStartDocument();
            xml.WriteProcessingInstruction("mso-application","progid=\"Excel.Sheet\"");
            xml.WriteStartElement("Workbook",Namespace);
            xml.WriteAttributeString("xmlns","ss",null,Namespace);
            xml.WriteStartElement("Worksheet",Namespace);
            xml.WriteAttributeString("ss","Name",Namespace,"RadimHub");
            xml.WriteStartElement("Table",Namespace);
            xml.WriteAttributeString("ss","ExpandedColumnCount",Namespace,width.ToString(CultureInfo.InvariantCulture));
            xml.WriteAttributeString("ss","ExpandedRowCount",Namespace,rows.Length.ToString(CultureInfo.InvariantCulture));
            for(int r=0;r<rows.Length;r++)
            {
                if(rows[r].Length!=width) throw new InvalidDataException("Tabulka nemá obdélníkový tvar.");
                if(r>0) plain.Append("\r\n");
                xml.WriteStartElement("Row",Namespace);
                for(int c=0;c<width;c++)
                {
                    if(c>0) plain.Append('\t');
                    xml.WriteStartElement("Cell",Namespace);
                    if(rows[r][c] is { } cell)
                    {
                        if(cell.Text.Length>CharacterLimit-plain.Length) throw new InvalidDataException(Budget);
                        bool number=cell.Number && !cell.Limited && SafeNumber(cell.Text);
                        string fallback=number?cell.Text:TextCell(cell.Text);
                        textChanged|=fallback!=cell.Text;
                        limited|=cell.Limited;
                        any|=cell.Text.Length!=0;
                        plain.Append(fallback);
                        string spreadsheet=Escape(cell.Text,xmlOnly:true);
                        xmlChanged|=spreadsheet!=cell.Text;
                        excel&=spreadsheet.Length<=ExcelCellLimit;
                        xml.WriteStartElement("Data",Namespace);
                        xml.WriteAttributeString("ss","Type",Namespace,number?"Number":"String");
                        if(!number) xml.WriteAttributeString("xml","space",null,"preserve");
                        WriteCellText(xml,spreadsheet);
                        xml.WriteEndElement();
                    }
                    xml.WriteEndElement();
                    if(plain.Length>CharacterLimit) throw new InvalidDataException(Budget);
                }
                xml.WriteEndElement();
            }
            xml.WriteEndDocument();
            xml.Flush();
            if(stream.Length>CharacterLimit*4L) throw new InvalidDataException(Budget);
        }
        if(!any) throw new InvalidDataException(Empty);
        stream.WriteByte(0); // Native Excel clipboard XML is a null-terminated UTF-8 stream.
        return new(plain.ToString(),excel?stream.ToArray():null,textChanged,xmlChanged,limited);
    }

    private static void WriteCellText(XmlWriter xml,string value)
    {
        // Excel collapses literal whitespace in the XML clipboard stream, even with xml:space.
        int start=0;
        for(int i=0;i<value.Length;i++)
        {
            if(value[i] is not ('\t' or '\r' or '\n')) continue;
            if(i>start) xml.WriteString(value[start..i]);
            xml.WriteCharEntity(value[i]);
            start=i+1;
        }
        if(start<value.Length) xml.WriteString(value[start..]);
    }

    private static bool SafeNumber(string text)
    {
        if(text.Length is 0 or >32) return false;
        var magnitude=text.AsSpan(text[0]=='-'?1:0);
        int dot=magnitude.IndexOf('.');
        var integral=dot<0?magnitude:magnitude[..dot];
        var fraction=dot<0?ReadOnlySpan<char>.Empty:magnitude[(dot+1)..];
        if(integral.IsEmpty || dot>=0 && fraction.IsEmpty || integral.Length>1 && integral[0]=='0') return false;
        if(integral.ContainsAnyExceptInRange('0','9') || fraction.ContainsAnyExceptInRange('0','9')) return false;
        // Excel numbers retain at most 15 significant decimal digits.
        return ((dot<0 ? magnitude.ToString() : string.Concat(integral,fraction)).TrimStart('0')).Length<=15;
    }

    private static string TextCell(string text)
    {
        if(text.Length==0) return text;
        string value=Escape(text,xmlOnly:false);
        string normalized=value.Normalize(NormalizationForm.FormKC);
        var first=normalized.EnumerateRunes().FirstOrDefault(r=>!Rune.IsWhiteSpace(r));
        // A visible literal prefix also prevents type inference for digit-leading identifiers.
        return value!=text || Rune.IsDigit(first) || first.Value is '=' or '+' or '-' or '@' or '"' or '\'' or '.' ?
            "[Text] "+value : value;
    }

    private static string Escape(string value,bool xmlOnly)
    {
        var result=new StringBuilder(value.Length);
        for(int i=0;i<value.Length;i++)
        {
            char ch=value[i];
            if(char.IsHighSurrogate(ch) && i+1<value.Length && char.IsLowSurrogate(value[i+1]))
            {
                char low=value[++i];
                if(!xmlOnly && Rune.GetUnicodeCategory(new Rune(ch,low))==UnicodeCategory.Format)
                    result.Append("\\u").Append(((int)ch).ToString("X4")).Append("\\u").Append(((int)low).ToString("X4"));
                else result.Append(ch).Append(low);
                continue;
            }
            bool escape=!XmlConvert.IsXmlChar(ch) || !xmlOnly &&
                char.GetUnicodeCategory(ch) is UnicodeCategory.Control or UnicodeCategory.Format or
                    UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator;
            if(escape) result.Append(ch switch { '\t'=>"\\t",'\r'=>"\\r",'\n'=>"\\n",_=>$"\\u{(int)ch:X4}" });
            else if(!xmlOnly && ch=='\\') result.Append("\\\\");
            else result.Append(ch);
        }
        return result.ToString();
    }
}
