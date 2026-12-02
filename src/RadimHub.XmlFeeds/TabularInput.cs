using System.Text;

namespace RadimHub.XmlFeeds;

public static class TabularInput
{
    public static EnrichmentInput Read(string text,char separator='\t',bool header=false)
    {
        if(separator is not ('\t' or ';' or ',') || Encoding.UTF8.GetByteCount(text)>EnrichmentLimits.InputBytes)
            throw new InvalidDataException("InputBudget");
        var rows=new List<string?[]>();var row=new List<string?>();var cell=new StringBuilder();
        bool quoted=false,wasQuoted=false,closed=false;
        for(int i=0;i<text.Length;i++)
        {
            char c=text[i];
            if(quoted)
            {
                if(c=='"') {if(i+1<text.Length && text[i+1]=='"') {cell.Append('"');i++;}else {quoted=false;closed=true;}}
                else cell.Append(c);
            }
            else if(c=='"' && cell.Length==0 && !closed) {quoted=true;wasQuoted=true;}
            else if(c==separator) FinishCell();
            else if(c is '\r' or '\n') {if(c=='\r' && i+1<text.Length && text[i+1]=='\n') i++;FinishRow();}
            else {if(closed) throw new InvalidDataException("CsvAfterQuote");cell.Append(c);}
            if(cell.Length>EnrichmentLimits.ValueCharacters) throw new InvalidDataException("InputValueBudget");
        }
        if(quoted) throw new InvalidDataException("CsvUnclosedQuote");
        if(cell.Length>0 || row.Count>0 || wasQuoted || text.Length==0) FinishRow();
        int width=rows.Count==0?1:rows.Max(r=>r.Length);
        if(width>EnrichmentLimits.Columns || (long)rows.Count*width>EnrichmentLimits.Cells) throw new InvalidDataException("InputCellBudget");
        var names=header && rows.Count>0?rows[0].Select((x,i)=>x??$"Sloupec {i+1}").ToArray():Enumerable.Range(1,width).Select(i=>$"Sloupec {i}").ToArray();
        Array.Resize(ref names,width);
        for(int i=0;i<names.Length;i++) names[i]??=$"Sloupec {i+1}";
        return new(names,rows.Skip(header?1:0).Select(r=>{Array.Resize(ref r,width);return r;}).ToArray(),[]);

        void FinishCell() {row.Add(cell.Length==0 && !wasQuoted?null:cell.ToString());cell.Clear();wasQuoted=false;closed=false;
            if(row.Count>EnrichmentLimits.Columns) throw new InvalidDataException("InputColumnBudget");}
        void FinishRow() {FinishCell();rows.Add(row.ToArray());row.Clear();
            if(rows.Count>EnrichmentLimits.Rows+1) throw new InvalidDataException("InputRowBudget");}
    }
}
