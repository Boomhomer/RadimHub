namespace RadimHub.XmlFeeds;

public static class SourceQuery
{
    /// <summary>A bounded, already escaped query that can be sent without URI normalization.</summary>
    public static bool IsEscaped(string query)
    {
        if (query.Length is < 1 or > 8192) return false;
        for (int i = 0; i < query.Length; i++)
        {
            char c = query[i];
            if (c == '%')
            {
                if (i + 2 >= query.Length || !char.IsAsciiHexDigit(query[i + 1]) || !char.IsAsciiHexDigit(query[i + 2])) return false;
                i += 2;
            }
            else if (!char.IsAsciiLetterOrDigit(c) && !"-._~!$&'()*+,;=:@/?".Contains(c)) return false;
        }
        return true;
    }
}
