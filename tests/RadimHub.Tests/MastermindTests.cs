using RadimHub.Mastermind;

internal static class MastermindTests
{
    static void Check(bool condition)
    {
        if (!condition) throw new Exception("Mastermind assertion failed.");
    }

    static void Reject(Action action)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new Exception("Invalid map accepted.");
    }

    internal static Map Sample(int count)
    {
        var map = Map.New();
        for (int i = 1; i < count; i++)
            map = map.Add(map.Nodes[(i - 1) / 4].Id, default, out _);
        map.Validate();
        return map;
    }

    public static void Model()
    {
        var map = Sample(25);
        var a = map.Nodes[1].Id;
        var b = map.Nodes[5].Id;
        Reject(() => map.Attach([a], b));
        Reject(() => map.Change([a], n => n with { ParentId = b, Order = 99 }).Validate());
        Reject(() => map.Change([b], n => n with { ParentId = Guid.NewGuid() }).Validate());
        var h = new History(map);
        h.Apply(map.Move([a, b], 12, 13).Attach([a,b], map.Nodes[2].Id));
        Check(h.Current.Nodes[5].ParentId == a && h.Current.Nodes[1].ParentId == map.Nodes[2].Id);
        h.Apply(h.Current.Delete([a]));
        Check(h.Dirty && !h.Current.Nodes.Any(n => n.Id == b));
        h.Undo();
        h.Undo();
        Check(!h.Dirty && h.Current == map);
        h.Redo();
        Check(h.Dirty && h.Current.Nodes.Length == 25);
    }
}
