using System.Text.Json;
using RadimHub.Storage;

namespace RadimHub.Modules.XmlFeedExplorer;

internal enum ExplorerSection { Overview, Library, Viewer, Mapping, Search, Analysis, Tasks }

/// <param name="enterWriter">The writer gate of the live module (SPB-07E.2), entered before the document lock; null saves ungated.</param>
internal sealed class ExplorerSettings(string directory, Func<IDisposable>? enterWriter = null)
{
    private const int SchemaVersion = 2;
    private readonly DocumentFile _file = new(Path.Combine(directory, "workspace.json"));
    private bool _canSave, _retired;
    private byte[]? _original;
    public SearchPreferences? Search { get; private set; }
    public WorkLayout? Layout { get; private set; }

    /// <summary>True when the last save was refused by the restore gate (SPB-07E): its values are still unsaved.</summary>
    public bool LastSaveBlocked { get; private set; }

    public (ExplorerSection Section, string? Group, string? Warning) Load()
    {
        try
        {
            using var input = File.OpenRead(_file.FilePath);
            if (input.Length > XmlFeedExplorerBackup.WorkspaceLimit) return (ExplorerSection.Overview, null, "Nastavení pracovní plochy překročilo velikostní limit.");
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
        catch (IOException error) when (error is FileNotFoundException or DirectoryNotFoundException)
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

    /// <summary>
    /// Retires the store after the workspace has stopped (SPB-07D.5): every later save declines silently, so neither a late
    /// timer nor the shutdown of an old instance can publish its values over a restored or newly loaded workspace.
    /// </summary>
    public void Retire() => Volatile.Write(ref _retired, true);

    public string? Save(ExplorerSection section, string? group, SearchPreferences? search = null, WorkLayout? layout = null)
    {
        LastSaveBlocked = false;
        if (!_canSave || Volatile.Read(ref _retired)) return null;
        try
        {
            byte[] bytes = Encode(SchemaVersion, section, group, search, layout);
            if (bytes.Length > XmlFeedExplorerBackup.WorkspaceLimit) return "Předvolby překročily limit 512 KiB nastavení pracovní plochy. Zmenšete počet nebo rozsah profilů; původní soubor zůstal zachovaný.";
            if (_original is byte[] unchanged && unchanged.AsSpan().SequenceEqual(bytes)) return null;
            IDisposable? lease;
            try { lease = enterWriter?.Invoke(); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                System.Diagnostics.Debug.WriteLine(error);
                LastSaveBlocked = true;
                return "Nastavení pracovní plochy teď nelze uložit, zápisy RadimNexusu jsou dočasně zablokované obnovou dat.";
            }
            using (lease)
            {
                if (Volatile.Read(ref _retired)) return null;
                _file.Write(_original is null ? default : DocumentRevision.Of(_original), bytes);
            }
            _original = bytes;
            return null;
        }
        catch (DocumentChangedException)
        {
            return "Nastavení pracovní plochy se změnilo mimo modul.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            System.Diagnostics.Debug.WriteLine(error);
            return "Nastavení pracovní plochy se nepodařilo uložit.";
        }
    }

    internal static byte[] Encode(int schemaVersion, ExplorerSection section, string? group, SearchPreferences? search, WorkLayout? layout) =>
        JsonSerializer.SerializeToUtf8Bytes(new { schemaVersion, section = section.ToString(), group, search, layout });
}
