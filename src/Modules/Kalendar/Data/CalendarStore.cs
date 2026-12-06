using System.Text.Json;
using RadimHub.Storage;

namespace RadimHub.Modules.Kalendar.Data;

public sealed record CalendarLoad(CalendarDocument Document, string? Error, bool CanSave);

/// <summary>
/// Ukládá calendar.json do datové složky modulu. Zápis jde přes dočasný soubor ve stejné
/// složce a bezpečné nahrazení. Před nahrazením ověří, že se soubor od načtení nezměnil.
/// Poškozený nebo neznámý soubor a zjištěná externí změna zablokují zápis.
/// Chybové zprávy neobsahují text poznámek.
/// </summary>
public sealed class CalendarStore
{
    public const string FileName = "calendar.json";
    private readonly DocumentFile _file;
    private readonly Func<IDisposable>? _enterWriter;
    private readonly object _gate = new();
    private DocumentRevision _revision;
    private string? _blocked = "Calendar ještě nebyl načten.";

    /// <param name="enterWriter">Volitelná společná brána obnovy. Získává se před zámkem úložiště,
    /// nečeká a obsazená brána odmítne jen aktuální zápis bez trvalého zablokování.</param>
    public CalendarStore(string directory, Func<IDisposable>? enterWriter = null)
    {
        _file = new(Path.Combine(directory, FileName));
        _enterWriter = enterWriter;
    }

    public string FilePath => _file.FilePath;
    /// <summary>Důvod trvalého zablokování zápisu, nebo null.</summary>
    public string? BlockReason { get { lock (_gate) return _blocked; } }
    public bool CanSave => BlockReason == null;

    public CalendarLoad Load()
    {
        lock (_gate) return LoadCore();
    }

    private CalendarLoad LoadCore()
    {
        try
        {
            var snapshot = _file.Read();
            CalendarDocument document = snapshot.Bytes is { } bytes
                ? CalendarDocument.FromJson(bytes) : CalendarDocument.Empty;
            _revision = snapshot.Revision;
            _blocked = null;
            return new(document, null, true);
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
        _blocked = message + " Opravte nebo obnovte soubor " + FilePath + " a otevřete RadimNexus znovu.";
        return new(CalendarDocument.Empty, _blocked, false);
    }

    /// <summary>Uloží dokument. Při chybě vrátí false a původní soubor zůstane beze změny.</summary>
    public bool Save(CalendarDocument document, out string? error)
    {
        IDisposable? lease;
        try { lease = _enterWriter?.Invoke(); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            error = "Zápis kalendáře je zablokovaný probíhající nebo dokončenou obnovou dat. Změna se neuložila.";
            return false;
        }
        using (lease)
            lock (_gate) return SaveCore(document, out error);
    }

    private bool SaveCore(CalendarDocument document, out string? error)
    {
        error = null;
        if (_blocked != null) { error = _blocked; return false; }
        try
        {
            _revision = _file.Write(_revision, document.ToJson());
            return true;
        }
        catch (DocumentChangedException exception)
        {
            _blocked = exception.Deleted
                ? "Soubor kalendáře mezitím zmizel. Zápis je zablokovaný. Otevřete RadimNexus znovu."
                : "Soubor kalendáře změnil jiný program. Zápis je zablokovaný, aby se jeho změny nepřepsaly. Otevřete RadimNexus znovu.";
            error = _blocked;
            return false;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            error = "Calendar se nepodařilo uložit. " + exception.Message;
            return false;
        }
    }
}
