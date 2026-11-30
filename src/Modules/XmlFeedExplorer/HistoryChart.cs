using System.Drawing.Drawing2D;
using RadimHub.Controls;
using RadimHub.XmlFeeds;
using RadimHub.VisualIdentity;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed class HistoryChart : Control
{
    private HistoryPoint[] items=[];
    private IReadOnlyDictionary<Guid,string> feeds=new Dictionary<Guid,string>();
    private Guid field;
    private string? basis;
    private ControlTokens palette=ControlTokens.Light;
    private Color[] colors=[];

    internal HistoryChart()
    {
        Name="HistoryTimelineChart";AccessibleName="Číselná historie podle skutečného času akvizice";
        Dock=DockStyle.Fill;DoubleBuffered=true;
    }

    internal void UseTheme(ControlTokens tokens,bool dark)
    {
        palette=tokens;BackColor=tokens.Panel;
        colors=[ModuleIdentity.For(XmlFeedExplorerModule.Id).AccentFor(dark),dark?Color.DeepSkyBlue:Color.DarkBlue,
            dark?Color.LightGreen:Color.SeaGreen,dark?Color.Plum:Color.Purple];
        Invalidate();
    }

    internal void SetSeries(HistoryPoint[] items,Guid field,string? basis,IReadOnlyDictionary<Guid,string> feeds,string name)
    {
        this.items=items;this.field=field;this.basis=basis;this.feeds=feeds;
        AccessibleDescription=name.Length==0?"Vyberte číselné pole.":name+(basis==null?"":" · "+basis);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var ink=new SolidBrush(palette.Text);
        using var muted=new SolidBrush(palette.Muted);
        if(items.Length==0 || field==Guid.Empty)
        {
            e.Graphics.DrawString("Graf vyžaduje dostupné číselné hodnoty s doloženým kontextem.",Font,muted,7,9);
            return;
        }
        var series=items.GroupBy(x=>x.Feed).ToArray();
        var data=items.Select(Value).OfType<HistoryTimelineValue>().Select(x=>x.Number!.Value).ToArray();
        if(data.Length==0)
        {
            e.Graphics.DrawString("Pro vybranou jednotku nebo cenový základ nejsou dostupné hodnoty.",Font,muted,7,9);
            return;
        }
        e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
        decimal low=data.Min(),high=data.Max();
        long start=items.Min(x=>x.Acquired.UtcTicks),end=items.Max(x=>x.Acquired.UtcTicks);
        int u(int value)=>LogicalToDeviceUnits(value);
        string lowText=HistoryValuePresentation.Significant(low),highText=HistoryValuePresentation.Significant(high);
        int labelWidth=(int)Math.Ceiling(Math.Max(e.Graphics.MeasureString(lowText,Font).Width,e.Graphics.MeasureString(highText,Font).Width));
        int left=Math.Max(u(108),labelWidth+u(14));
        var axes=new Rectangle(left,u(20),Math.Max(1,Width-left-u(26)),Math.Max(1,Height-u(83)));
        using var edge=new Pen(palette.Border);
        using var gap=new Pen(palette.Muted);
        e.Graphics.DrawLine(edge,axes.Left,axes.Top,axes.Right,axes.Top);
        e.Graphics.DrawLine(edge,axes.Left,axes.Bottom,axes.Right,axes.Bottom);
        e.Graphics.DrawLine(edge,axes.Left,axes.Top,axes.Left,axes.Bottom);
        e.Graphics.DrawString(highText,Font,muted,u(7),axes.Top-u(7));
        if(low!=high) e.Graphics.DrawString(lowText,Font,muted,u(7),axes.Bottom-u(8));
        var first=items.Min(x=>x.Acquired).ToLocalTime().ToString("g");
        var last=items.Max(x=>x.Acquired).ToLocalTime().ToString("g");
        e.Graphics.DrawString(first,Font,ink,axes.Left,axes.Bottom+u(7));
        if(start!=end) e.Graphics.DrawString(last,Font,ink,Math.Max(axes.Left,axes.Right-e.Graphics.MeasureString(last,Font).Width),axes.Bottom+u(7));

        float legend=axes.Left;
        for(int i=0;i<series.Length;i++)
        {
            Color color=colors.Length==0?palette.Text:colors[i%colors.Length];
            using var brush=new SolidBrush(color);
            using var stroke=new Pen(color,u(2));
            using var conditionalStroke=new Pen(color,u(2)){DashStyle=DashStyle.Dash};
            PointF? previous=null;int? segment=null;
            foreach(var point in series[i])
            {
                float x=axes.Left+(start==end?.5f:(float)((double)(point.Acquired.UtcTicks-start)/(end-start)))*axes.Width;
                var observed=Value(point);
                if(observed?.Number is not decimal number)
                {
                    int y=axes.Bottom;
                    e.Graphics.DrawLine(gap,x-u(3),y-u(3),x+u(3),y+u(3));
                    e.Graphics.DrawLine(gap,x-u(3),y+u(3),x+u(3),y-u(3));
                    previous=null;segment=null;continue;
                }
                float yValue=axes.Bottom-(float)HistoryChartScale.Position(number,low,high)*axes.Height;
                var xy=new PointF(x,yValue);
                bool conditional=point.Conditional || observed.Value.Cell.Conditional;
                if(previous is {} earlier && segment==observed.Segment) e.Graphics.DrawLine(conditional?conditionalStroke:stroke,earlier,xy);
                float radius=u(4);
                var mark=new RectangleF(x-radius,yValue-radius,2*radius,2*radius);
                if(conditional) e.Graphics.DrawEllipse(stroke,mark);
                else e.Graphics.FillEllipse(brush,mark);
                previous=xy;segment=observed.Segment;
            }
            var name=feeds.GetValueOrDefault(series[i].Key,"Feed");
            e.Graphics.DrawString(name,Font,brush,legend,axes.Bottom+u(28));
            legend+=e.Graphics.MeasureString(name,Font).Width+u(19);
        }
        e.Graphics.DrawString("× mezera   ○ podmíněná hodnota",Font,muted,axes.Left,axes.Bottom+u(47));
    }

    private HistoryTimelineValue? Value(HistoryPoint point)=>point.Values.FirstOrDefault(x=>x.Field==field && x.Number!=null && x.Basis==basis);
}
