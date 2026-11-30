using System.Text.Json;

namespace RadimHub.Modules.XmlFeedExplorer;

internal enum ExplorerSection { Overview, Library, Viewer, Mapping, Search, Analysis, Tasks }

internal sealed class ExplorerSettings(string directory)
{
    private const int SchemaVersion = 2;
    private readonly string _path = Path.Combine(directory, "workspace.json");
    private bool _canSave;
    private byte[]? _original;
    public SearchPreferences? Search { get; private set; }
    public WorkLayout? Layout { get; private set; }

    public (ExplorerSection Section, string? Group, string? Warning) Load()
    {
        try
        {
            using var input = File.OpenRead(_path);
            if (input.Length > 512 * 1024) return (ExplorerSection.Overview, null, "Nastavení pracovní plochy překročilo velikostní limit.");
            byte[] bytes = new byte[input.Length];
            input.ReadExactly(bytes);
            using var document = JsonDocument.Parse(bytes);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("schemaVersion", out var version) ||
                version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out int schema) || schema is < 1 or > SchemaVersion ||
                !root.TryGetProperty("section", out var section) || section.ValueKind != JsonValueKind.String ||
                !Enum.TryParse(section.GetString(), out ExplorerSection value) || Enum.GetName(value) != section.GetString())
                return (ExplorerSection.Overview, null, "Nastavení pracovní plochy používá neznámý nebo neplatný formát.");
            string? group = root.TryGetProperty("group", out JsonElement entry) && entry.ValueKind == JsonValueKind.String
                ? entry.GetString() : null;
            _original = bytes;
            _canSave = true;
            if (root.TryGetProperty("search", out var search))
            {
                try { Search = search.Deserialize<SearchPreferences>(); }
                catch (JsonException) { Search = null; }
            }
            if (schema == SchemaVersion && root.TryGetProperty("layout", out var layout))
            {
                try { Layout = layout.Deserialize<WorkLayout>(); }
                catch (JsonException) { Layout = null; }
            }
            return (value, group is "ungrouped" || Guid.TryParseExact(group, "D", out _) ? group : null, null);
        }
        catch (FileNotFoundException)
        {
            _canSave = true;
            return (ExplorerSection.Overview, null, null);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            System.Diagnostics.Debug.WriteLine(error);
            return (ExplorerSection.Overview, null, "Nastavení pracovní plochy se nepodařilo načíst.");
        }
    }

    public string? Save(ExplorerSection section, string? group, SearchPreferences? search = null, WorkLayout? layout = null)
    {
        if (!_canSave) return null;
        string temporary = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new { schemaVersion = SchemaVersion, section = section.ToString(), group, search, layout });
            if(bytes.Length>512*1024) return "Předvolby překročily limit 512 KiB nastavení pracovní plochy. Zmenšete počet nebo rozsah profilů; původní soubor zůstal zachovaný.";
            if (_original is byte[] unchanged && unchanged.AsSpan().SequenceEqual(bytes)) return null;
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            if (_original is byte[] original && !original.AsSpan().SequenceEqual(File.ReadAllBytes(_path)))
                return "Nastavení pracovní plochy se změnilo mimo modul.";
            File.Move(temporary, _path, overwrite: _original is not null);
            _original = bytes;
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine(error);
            return "Nastavení pracovní plochy se nepodařilo uložit.";
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { System.Diagnostics.Debug.WriteLine(error); }
        }
    }
}
