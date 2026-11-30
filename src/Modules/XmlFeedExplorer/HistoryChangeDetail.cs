using RadimHub.Controls;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;
using static RadimHub.Modules.XmlFeedExplorer.HistoryValuePresentation;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed partial class HistorySection
{
    private ExplorerGrid<HistoryValueChange> BuildChangesGrid()
    {
        var grid=new ExplorerGrid<HistoryValueChange>("HistoryValueChanges","Porovnané hodnoty produktu",x=>x.Field,
            [new("Pole",156,x=>x.Name),new("Výchozí hodnota",137,x=>Display(x.Before)),new("Cílová hodnota",137,x=>Display(x.After)),
             new("Rozdíl hodnot",112,x=>WithDirection(x,x.AbsoluteDifference)),new("Relativní %",96,x=>WithDirection(x,x.RelativePercent)),
             new("Stav",136,x=>HistoryValuePresentation.State(x.State)+(x.Conditional?" · podmíněně":"")+
                 (x.WithinTolerance==true && x.State==HistoryValueState.Changed?" · v toleranci":"")),
             new("Příčina",175,x=>Cause(x.Cause))]);
        grid.SelectionUpdated+=(_,_)=>RefreshAvailability();
        grid.CurrentCellChanged+=(_,_)=>RefreshAvailability();
        ExplorerUi.ColumnKeys(grid,"field","before","after","absolute","relative","state","cause");
        grid.CellDoubleClick+=(_,e)=>{if(e.RowIndex>=0) Begin(OpenChange);};
        return grid;
    }

    private string Display(HistoryValueSide side)=>selection?.Request.Values?.Raw==true?
        Evidence(side.Original,side.OriginalCoverage):SideValues(side);

    private SearchClipboardCell ChangeCell(int row,int column)
    {
        if(changes==null || !changes.TryItemAt(row,out var change)) return new("");
        string text=changes[column,row].Value?.ToString()??"";
        bool numeric=selection?.Request.Values?.Raw!=true && selection?.Schema.Fields.FirstOrDefault(f=>f.Id==change.Field)?.Type==Interpretation.Number;
        var side=column==1?change.Before:change.After;
        var coverage=selection?.Request.Values?.Raw==true?side.OriginalCoverage:side.InterpretedCoverage;
        decimal? number=column is 1 or 2 or 3 or 4 && numeric &&
            decimal.TryParse(text,System.Globalization.NumberStyles.AllowLeadingSign|System.Globalization.NumberStyles.AllowDecimalPoint,
                System.Globalization.CultureInfo.InvariantCulture,out decimal value)?value:null;
        bool limited=(column is 1 or 2 && coverage!=QualityValueCoverage.Complete) || change.State==HistoryValueState.Incomplete;
        return HistoryValuePresentation.Clipboard(text,number,change.Conditional,limited);
    }

    private static string WithDirection(HistoryValueChange row,string? value)=>value==null?"—":
        (row.Direction<0?"-":row.Direction>0?"+":"")+value;

    private async Task OpenChange(CancellationToken token)
    {
        if(changes==null || Current(changes) is not {} row || session is not {} run || selection is not {} selected) return;
        using var window=ExplorerUi.Dialog(this,"Důkazy historické změny",new(1120,620));
        window.Name="HistoryValueEvidenceWindow";
        var description=ExplorerUi.Label($"{row.Name}  ·  {HistoryValuePresentation.State(row.State)}   ·   {Cause(row.Cause)}"+
            (row.Conditional?"   ·   Podmíněné porovnání":"")+
            (row.AbsoluteDifference==null?"":$"\nRozdíl hodnot {WithDirection(row,row.AbsoluteDifference)}   ·   Relativní rozdíl "+
                (row.RelativePercent==null?"—":WithDirection(row,row.RelativePercent)+" %")));
        var panel=new TableLayoutPanel {Dock=DockStyle.Fill,ColumnCount=2,RowCount=2,Padding=new(0,8,0,4)};
        panel.ColumnStyles.Add(new(SizeType.Percent,50));panel.ColumnStyles.Add(new(SizeType.Percent,50));
        panel.RowStyles.Add(new(SizeType.AutoSize));panel.RowStyles.Add(new(SizeType.Percent,100));
        panel.Controls.Add(ExplorerUi.Label("Výchozí generace"),0,0);
        panel.Controls.Add(ExplorerUi.Label("Cílová generace"),1,0);
        panel.Controls.Add(EvidenceBox("HistoryValueBeforeProof",row.Before),0,1);
        panel.Controls.Add(EvidenceBox("HistoryValueAfterProof",row.After),1,1);
        var buttons=ExplorerUi.Actions();
        HistoryValueSide? open=null;
        Add(buttons,"Výchozí záznam","HistoryValueOpenBefore",135,()=>{open=row.Before;window.Close();}).Enabled=row.Before.Record!=null;
        Add(buttons,"Cílový záznam","HistoryValueOpenAfter",133,()=>{open=row.After;window.Close();}).Enabled=row.After.Record!=null;
        var close=Add(buttons,"Zavřít","HistoryValueClose",86,window.Close);
        window.CancelButton=close;
        window.Controls.Add(ExplorerUi.Rows((description,false),(panel,true),(buttons,false)));
        window.ActiveControl=close;
        ExplorerUi.Theme(window,dark);
        Owned(window);
        if(open is {Record:{} record,Path:{} path,Occurrence:long occurrence})
            await OpenHistoricalRecord(run.RecordNavigation,record,path,occurrence,selected.Schema,selected.Library,token);
    }

    internal static TextBox EvidenceBox(string name,HistoryValueSide side)=>new()
    {
        Name=name,AccessibleName="Původ hodnoty a mapovací revize",Multiline=true,Dock=DockStyle.Fill,ReadOnly=true,
        ScrollBars=ScrollBars.Vertical,Text=SideSummary(side)
    };
}
