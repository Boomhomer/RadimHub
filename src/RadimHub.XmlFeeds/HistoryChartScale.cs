namespace RadimHub.XmlFeeds;

public static class HistoryChartScale
{
    // Subtract exact fixed-point integers first. Absolute decimal-to-double conversion
    // would erase nearby large observations; decimal subtraction can overflow.
    public static double Position(decimal value,decimal low,decimal high)
    {
        if(high<low || value<low || value>high) throw new ArgumentOutOfRangeException(nameof(value));
        if(high==low) return .5;
        var bottom=ComparisonRules.Scaled(low);
        var span=ComparisonRules.Scaled(high)-bottom;
        return (double)(ComparisonRules.Scaled(value)-bottom)/(double)span;
    }
}
