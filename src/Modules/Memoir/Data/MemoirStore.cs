using System.Text.Json;
using RadimHub.Storage;

namespace RadimHub.Modules.Memoir.Data;

public sealed record MemoirLoad(MemoirDocument Document, string? Error, bool CanSave);

/// <summary>
/// memoir.json in the module's data directory, written like calendar.json: a staged file in the same folder, the shared
/// writer gate, a revision check against the loaded bytes and an atomic replace. A damaged, unknown or newer file, or a
/// change by another program, blocks writing so the last valid data are never replaced. Messages contain no note text.
/// </summary>
public sealed class MemoirStore
{
    public const string FileName = "memoir.json";
    private readonly DocumentFile _file;
    private readonly Func<IDisposable>? _enterWriter;
    private readonly object _gate = new();
    private DocumentRevision _revision;
    private string? _blocked = "Memoir ještě nebyl načten.";

    /// <param name="enterWriter">The shared restore gate; a busy gate refuses only the current write.</param>
    public MemoirStore(string directory, Func<IDisposable>? enterWriter = null)
    {
        _file = new(Path.Combine(directory, FileName));
        _enterWriter = enterWriter;
    }

    public string FilePath => _file.FilePath;
    /// <summary>Why writing is blocked for this session, or null.</summary>
    public string? BlockReason { get { lock (_gate) return _blocked; } }
    public bool CanSave => BlockReason is null;

    /// <summary>Test seam: throws before the publish to simulate a failing disk.</summary>
    internal Func<Exception?>? FailNextWrite { get; set; }

    public MemoirLoad Load()
    {
        lock (_gate)
        {
            try
            {
                DocumentSnapshot snapshot = _file.Read();
                MemoirDocument document = snapshot.Bytes is { } bytes ? MemoirDocument.FromJson(bytes) : new();
                _revision = snapshot.Revision;
                _blocked = null;
                return new(document, null, true);
            }
            catch (MemoirSchemaException exception) { return Block(exception.Message); }
            catch (Exception exception) when (exception is JsonException or InvalidDataException)
            {
                return Block("Soubor poznámek je poškozený nebo neplatný. Zápis je zablokovaný, aby se data nepřepsala.");
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                return Block("Soubor poznámek nelze přečíst. Zápis je zablokovaný. " + exception.Message);
            }
        }
    }

    private MemoirLoad Block(string message)
    {
        _blocked = message + " Opravte nebo obnovte soubor " + FilePath + " a otevřete Memoir znovu.";
        return new(new MemoirDocument(), _blocked, false);
    }

    /// <summary>Saves the document. On failure returns false with a reason; the file on disk stays as it was.</summary>
    public bool Save(MemoirDocument document, out string? error)
    {
        IDisposable? lease;
        try { lease = _enterWriter?.Invoke(); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            error = "Zápis poznámek je zablokovaný probíhající nebo dokončenou obnovou dat. Změny se neuložily.";
            return false;
        }
        using (lease)
        lock (_gate)
        {
            error = null;
            if (_blocked is not null) { error = _blocked; return false; }
            byte[] candidate;
            try { candidate = document.ToJson(); }
            catch (Exception exception) when (exception is InvalidDataException or JsonException)
            {
                error = "Poznámky se nepodařilo uložit: data neprošla kontrolou (" + exception.Message + "). Soubor zůstal beze změny.";
                return false;
            }
            try
            {
                if (FailNextWrite?.Invoke() is { } failure) { FailNextWrite = null; throw failure; }
                _revision = _file.Write(_revision, candidate);
                return true;
            }
            catch (DocumentChangedException exception)
            {
                _blocked = exception.Deleted
                    ? "Soubor poznámek mezitím zmizel. Zápis je zablokovaný. Otevřete Memoir znovu."
                    : "Soubor poznámek změnil jiný program. Zápis je zablokovaný, aby se jeho změny nepřepsaly. Otevřete Memoir znovu.";
                error = _blocked;
                return false;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                error = "Poznámky se nepodařilo uložit. " + exception.Message;
                return false;
            }
        }
    }
}
