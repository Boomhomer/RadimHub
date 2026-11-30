using System.Globalization;

namespace RadimHub.XmlProcessing;

/// <summary>Reads the length-prefixed segments of namespace-aware canonical XML paths.</summary>
public static class CanonicalXmlPath
{
    public static bool TryReadSegment(ref ReadOnlySpan<char> remaining,out ReadOnlySpan<char> kind,
        out ReadOnlySpan<char> uri,out ReadOnlySpan<char> name)
    {
        kind=uri=name=default;
        if(remaining.IsEmpty || remaining[0]!='/') return false;
        int end=remaining.IndexOf(':');
        if(end<2) return false;
        kind=remaining[1..end];
        int next=end+1;
        if(!ReadPart(remaining,ref next,out int uriStart,out int uriSize) ||
            !ReadPart(remaining,ref next,out int nameStart,out int nameSize)) return false;
        uri=remaining.Slice(uriStart,uriSize);
        name=remaining.Slice(nameStart,nameSize);
        remaining=remaining[next..];
        return true;
    }

    private static bool ReadPart(ReadOnlySpan<char> path,ref int offset,out int start,out int size)
    {
        var remaining=path[offset..];
        int colon=remaining.IndexOf(':');
        start=offset+colon+1;
        size=0;
        if(colon<=0 || !int.TryParse(remaining[..colon],NumberStyles.None,CultureInfo.InvariantCulture,out size) ||
            size>remaining.Length-colon-1) return false;
        offset=start+size;
        return true;
    }

    public static string Display(string path,bool includeNamespace=false)
    {
        var rest=path.AsSpan();
        var segments=new List<string>();
        while(!rest.IsEmpty)
        {
            if(!TryReadSegment(ref rest,out var kind,out var uri,out var name)) return path;
            string prefix=kind.SequenceEqual("Attribute")?"@":"";
            string ns=includeNamespace && !uri.IsEmpty?"{"+uri.ToString()+"}":"";
            segments.Add(prefix+ns+name.ToString());
        }
        return "/"+string.Join('/',segments);
    }
}
