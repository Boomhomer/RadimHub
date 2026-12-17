using System.Text.Json;
using RadimHub.Restore;
using RadimHub.Storage;

namespace RadimHub.Modules.Kalendar.Data;

public sealed record CalendarLoad(CalendarDocument Document, string? Error, bool CanSave);

/// <summary>
/// Ukládá calendar.json do datové složky modulu. Zápis jde přes dočasný soubor ve stejné
/// složce a bezpečné nahrazení. Před nahrazením ověří, že se soubor od načtení nezměnil.
/// Poškozený nebo neznámý soubor a zjištěná externí změna zablokují zápis.
/// Chybové zprávy neobsahují text poznámek.
/// <para>
/// RH-077: první zápis, který existující soubor schématu 1 převede na schéma 2, jde přes
/// <see cref="DocumentFile.WriteMigration"/>: kandidát se nejdřív ověří, pak vznikne a ověří se přesná
/// kopie právě převáděného originálu v podsložce <see cref="MigrationDirectoryName"/> a teprve potom se
/// kandidát publikuje pod kontrolou revize a zámku. Po zápisu se soubor přečte zpět. Nejistý výsledek
/// publikace zápis zablokuje. Pouhé načtení nikdy nic nepřevádí ani nezapisuje.
/// </para>
/// </summary>
public sealed class CalendarStore
{
    public const string FileName = "calendar.json";
    public const string MigrationDirectoryName = "migration";
    private readonly DocumentFile _file;
    private readonly Func<IDisposable>? _enterWriter;
    private readonly object _gate = new();
    private DocumentRevision _revision;
    /// <summary>Schéma souboru na disku pro <see cref="_revision"/>; null, pokud soubor neexistuje.</summary>
    private int? _diskSchema;
    private string? _blocked = "Calendar ještě nebyl načten.";

    /// <param name="enterWriter">Volitelná společná brána obnovy. Získává se před zámkem úložiště,
    /// nečeká a obsazená brána odmítne jen aktuální zápis bez trvalého zablokování.</param>
    public CalendarStore(string directory, Func<IDisposable>? enterWriter = null)
    {
        _file = new(Path.Combine(directory, FileName));
        MigrationDirectory = Path.Combine(directory, MigrationDirectoryName);
        _enterWriter = enterWriter;
    }

    public string FilePath => _file.FilePath;
    /// <summary>Složka ochranných kopií před převodem na schéma 2.</summary>
    public string MigrationDirectory { get; }
    /// <summary>Důvod trvalého zablokování zápisu, nebo null.</summary>
    public string? BlockReason { get { lock (_gate) return _blocked; } }
    public bool CanSave => BlockReason == null;
    /// <summary>Cesta k ochranné kopii z posledního převodu v této relaci (pro zprávy a testy).</summary>
    public string? LastMigrationCopy { get; private set; }

    /// <summary>Testovací bod převodu: „before-write“ a „after-write“ (po atomickém zápisu, před kontrolou).</summary>
    internal Action<string>? MigrationStepForTest { get; set; }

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
            _diskSchema = snapshot.Bytes is null ? null : document.Schema;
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
        if (_diskSchema > document.Schema) { error = "Snížení schématu Calendaru není povoleno."; return false; }
        bool migrate = _diskSchema < document.Schema;
        byte[] candidate;
        // Dokument je validovaný už při vytvoření. Převod schématu navíc ověří, že se z bajtů načte týž dokument.
        try { candidate = migrate ? Verified(document) : document.ToJson(); }
        catch (Exception exception) when (exception is JsonException or InvalidDataException)
        {
            error = "Calendar se nepodařilo uložit: připravená data neprošla kontrolou. Soubor zůstal beze změny.";
            return false;
        }
        try
        {
            if (!migrate)
            {
                _revision = _file.Write(_revision, candidate);
                _diskSchema = document.Schema;
                return true;
            }
            return Migrate(document, candidate, out error);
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
            // Běžný zápis publikuje atomickým nahrazením: při chybě zůstává původní soubor (dosavadní chování).
            // U převodu schématu se to ověří: pokud soubor neobsahuje přesně původní revizi, výsledek je nejistý.
            if (!migrate || Holds(_revision)) { error = "Calendar se nepodařilo uložit. " + exception.Message; return false; }
            _blocked = "Výsledek uložení kalendáře nelze ověřit. Zápis je zablokovaný, aby se nic nepřepsalo. " +
                "Otevřete RadimNexus znovu" + (migrate ? CopyHint() : ".");
            error = _blocked;
            return false;
        }
    }

    /// <summary>Serializuje dokument a ověří, že se z bajtů načte přesně týž dokument (validace před publikací).</summary>
    private static byte[] Verified(CalendarDocument document)
    {
        byte[] candidate = document.ToJson();
        if (!CalendarDocument.FromJson(candidate).SameAs(document))
            throw new InvalidDataException("Serializovaný kalendář neodpovídá dokumentu.");
        return candidate;
    }

    private bool Migrate(CalendarDocument document, byte[] candidate, out string? error)
    {
        error = null;
        LocalStoragePath.Require(FilePath, ".write.lock");
        LocalStoragePath.Require(Path.Combine(MigrationDirectory, FileName));
        MigrationStepForTest?.Invoke("before-write");
        (DocumentRevision written, string copy) = _file.WriteMigration(_revision, candidate, MigrationDirectory);
        LastMigrationCopy = copy;
        _revision = written;
        _diskSchema = document.Schema;
        // Po atomickém zápisu: soubor musí obsahovat přesně kandidáta. Jinak nic neobnovujeme automaticky
        // (mohlo by to přepsat cizí změnu) a zápis zablokujeme s odkazem na ochrannou kopii.
        try
        {
            MigrationStepForTest?.Invoke("after-write");
            DocumentSnapshot check = _file.Read();
            if (check.Revision != written || check.Bytes is not { } bytes || !bytes.AsSpan().SequenceEqual(candidate))
                throw new IOException("Převedený soubor neodpovídá zapsaným datům.");
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        {
            _blocked = "Kalendář byl převeden na novou verzi formátu, ale kontrolu zapsaného souboru se nepodařilo dokončit. " +
                "Zápis je zablokovaný. Otevřete RadimNexus znovu" + CopyHint() + " " + exception.Message;
            error = _blocked;
            return false;
        }
    }

    private string CopyHint() => LastMigrationCopy is { } copy
        ? "; kopie souboru před převodem je " + copy + "."
        : "; případná kopie souboru před převodem je ve složce " + MigrationDirectory + ".";

    private bool Holds(DocumentRevision revision)
    {
        try { return _file.Read().Revision == revision; }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { return false; }
    }
}
