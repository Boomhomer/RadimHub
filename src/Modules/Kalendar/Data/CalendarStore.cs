using System.Security.Cryptography;
using System.Text.Json;

namespace RadimHub.Modules.Kalendar.Data;

public sealed record CalendarLoad(CalendarDocument Document, string? Error, bool CanSave);

/// <summary>
/// Ukládá calendar.json do datové složky modulu. Zápis jde přes dočasný soubor ve stejné
/// složce a bezpečné nahrazení. Před nahrazením ověří, že se soubor od načtení nezměnil.
/// Poškozený, neznámý nebo externě změněný soubor nikdy nepřepíše a zablokuje zápis.
/// Chybové zprávy neobsahují text poznámek.
/// </summary>
public sealed class CalendarStore
{
    public const string FileName = "calendar.json";
    private readonly string _path;
    private byte[]? _hash;
    private bool _missing;
    private string? _blocked = "Kalendář ještě nebyl načten.";

    public CalendarStore(string directory) => _path = Path.Combine(directory, FileName);

    public string FilePath => _path;
    /// <summary>Důvod trvalého zablokování zápisu, nebo null.</summary>
    public string? BlockReason => _blocked;
    public bool CanSave => _blocked == null;

    public CalendarLoad Load()
    {
        _hash = null; _missing = false;
        try
        {
            byte[] bytes = File.ReadAllBytes(_path);
            CalendarDocument document = CalendarDocument.FromJson(bytes);
            _hash = SHA256.HashData(bytes);
            _blocked = null;
            return new(document, null, true);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            _missing = true; _blocked = null;
            return new(CalendarDocument.Empty, null, true);
        }
        catch (UnknownSchemaException exception)
        {
            return Block(exception.Message);
        }
        catch (Exception exception) when (exception is JsonException or InvalidDataException)
        {
            return Block("Soubor kalendáře je poškozený nebo neplatný. Zápis je zablokovaný, aby se data nepřepsala.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException or System.Security.SecurityException)
        {
            return Block("Soubor kalendáře nelze přečíst. Zápis je zablokovaný. " + exception.Message);
        }
    }

    private CalendarLoad Block(string message)
    {
        _blocked = message + " Opravte nebo obnovte soubor " + _path + " a otevřete RadimHub znovu.";
        return new(CalendarDocument.Empty, _blocked, false);
    }

    /// <summary>Uloží dokument. Při chybě vrátí false a původní soubor zůstane beze změny.</summary>
    public bool Save(CalendarDocument document, out string? error)
    {
        error = null;
        if (_blocked != null) { error = _blocked; return false; }
        string temporary = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            byte[] bytes = document.ToJson();
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
            { file.Write(bytes); file.Flush(true); }
            if (_missing ? File.Exists(_path) : !_hash!.AsSpan().SequenceEqual(SHA256.HashData(File.ReadAllBytes(_path))))
            {
                _blocked = "Soubor kalendáře změnil jiný program. Zápis je zablokovaný, aby se jeho změny nepřepsaly. Otevřete RadimHub znovu.";
                error = _blocked;
                return false;
            }
            File.Move(temporary, _path, overwrite: !_missing);
            _hash = SHA256.HashData(bytes); _missing = false;
            return true;
        }
        catch (FileNotFoundException) when (!_missing)
        {
            _blocked = "Soubor kalendáře mezitím zmizel. Zápis je zablokovaný. Otevřete RadimHub znovu.";
            error = _blocked;
            return false;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            error = "Kalendář se nepodařilo uložit. " + exception.Message;
            return false;
        }
        finally
        {
            try { File.Delete(temporary); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
