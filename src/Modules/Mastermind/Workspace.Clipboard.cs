using System.Runtime.InteropServices;

namespace RadimHub.Mastermind;

internal sealed partial class Workspace
{
    private static byte[] ClipboardData()
    {
        var data = Clipboard.GetDataObject()?.GetData(ClipboardContent.Format, false);
        return data switch
        {
            byte[] bytes when bytes.Length <= MapFile.Limit => bytes,
            MemoryStream stream when stream.Length <= MapFile.Limit => stream.ToArray(),
            _ => throw new InvalidDataException("Schránka neobsahuje platný obsah Mastermindu.")
        };
    }

    private void CopySelection(bool cut)
    {
        CommitInspectorContent();
        if (selected.Count == 0 || cut && selected.Contains(Document.RootId)) return;
        try
        {
            bool WriteAndVerify(byte[] bytes)
            {
                var data = new DataObject();
                data.SetData(ClipboardContent.Format, false, bytes);
                Clipboard.SetDataObject(data, true);
                return ClipboardData().AsSpan().SequenceEqual(bytes);
            }
            if (cut) Apply(ClipboardContent.Cut(Document, selected, WriteAndVerify));
            else if (!WriteAndVerify(MapFile.ClipboardBytes(ClipboardContent.Copy(Document, selected))))
                throw new InvalidDataException("Zápis do schránky se nepodařilo ověřit.");
        }
        catch (Exception e) when (MapFile.Expected(e) || e is ExternalException or InvalidOperationException)
        {
            Warn(e.Message);
        }
    }

    private void PasteSelection()
    {
        if (selected.Count > 1 || selectedRelation != null || selectedGraphic != null) return;
        try
        {
            var bytes = ClipboardData();
            using var stream = new MemoryStream(bytes, false);
            var fragment = MapFile.Read(stream).Map;
            var next = ClipboardContent.Paste(Document, fragment, selected.Count == 1 ? Primary : ViewRoot, out var ids);
            MapFile.CheckContentSize(next, source);
            if (Apply(next)) SelectNodes(ids);
        }
        catch (Exception e) when (MapFile.Expected(e) || e is ExternalException or InvalidOperationException)
        {
            Warn(e.Message);
        }
    }

    private void DuplicateSelection()
    {
        CommitInspectorContent();
        // The copy of the shown branch's own root would land outside the view.
        if (selected.Count == 0 || selected.Contains(Document.RootId) || selected.Contains(ViewRoot)) return;
        try
        {
            var next = ClipboardContent.Duplicate(Document, selected, out var ids);
            MapFile.CheckContentSize(next, source);
            if (Apply(next)) SelectNodes(ids);
        }
        catch (Exception e) when (MapFile.Expected(e)) { Warn(e.Message); }
    }
}
