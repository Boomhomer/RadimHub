using System.Globalization;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

namespace RadimHub.Modules.XmlFeedExplorer;

internal static class FeedText
{
    public const string Never = "Dosud neprovedeno";
    public const string Unknown = "Neznámé";
    public const string Unavailable = "Nedostupné";
    public const string CompletedWithWarnings = "Dokončeno s upozorněním";

    public static string AttemptState(UpdateAttempt attempt) =>
        attempt.Overflow is {Length:>0} && attempt.State is UpdateState.Current or UpdateState.Unchanged
            ? CompletedWithWarnings : State(attempt.State);

    public static string GenerationState(GenerationStatus generation) =>
        Generation(generation.State) + (generation.HasWarnings ? " · s upozorněním" : "");

    public static string Overflow(ValueOverflowDiagnostic item)
    {
        string field=$"{item.Field} · {item.Selector} · limit {item.Limit:N0} (UTF-16)";
        if (item.First is not { } first)
            return $"{field} · vynecháno {item.Count:N0} · záznamů {item.Records:N0} · maximum {item.Maximum:N0}";
        string stage=first.Stage switch
        {
            OverflowStage.Source=>"zdrojová hodnota", OverflowStage.Join=>"spojená hodnota", _=>"hodnota po transformaci"
        };
        string length=first.Partial?$"nejméně {first.Length:N0}":$"{first.Length:N0}";
        return $"{field} · záznam {first.Record:N0}, {stage} {first.Ordinal+1:N0} · délka {length}";
    }

    public static string State(UpdateState? state) => state switch
    {
        UpdateState.Current => "Aktualizováno",
        UpdateState.Unchanged => "Beze změny",
        UpdateState.PendingIndex => "Čeká na indexaci",
        UpdateState.Review => "Ke kontrole",
        UpdateState.Stale => "Zastaralé",
        UpdateState.Unavailable => Unavailable,
        UpdateState.Failed => "Selhalo",
        UpdateState.Canceled => "Zrušeno",
        UpdateState.Queued => "Ve frontě",
        UpdateState.Running => "Probíhá",
        null => "Dosud neaktualizováno",
        _ => Unknown
    };

    public static Color? StateInk(UpdateState? state, bool dark)
    {
        int? color = state switch
        {
            UpdateState.Current or UpdateState.Unchanged => dark ? 0x86EFAC : 0x166534,
            UpdateState.Unavailable or UpdateState.Failed => dark ? 0xFCA5A5 : 0xB42318,
            UpdateState.Stale or UpdateState.Review or UpdateState.PendingIndex => dark ? 0xFDE68A : 0x854D0E,
            UpdateState.Running or UpdateState.Queued => dark ? 0x93C5FD : 0x1E40AF,
            _ => null
        };
        return color is int rgb ? Color.FromArgb(255, Color.FromArgb(rgb)) : null;
    }

    public static string Operation(UpdateOperation operation) => operation switch
    {
        UpdateOperation.Check => "Zkontrolovat zdroj",
        UpdateOperation.IfChanged => "Aktualizovat při změně",
        UpdateOperation.Fetch => "Vynutit získání zdroje",
        UpdateOperation.Reindex => "Přeindexovat snapshot",
        UpdateOperation.Full => "Vytvořit celý index",
        UpdateOperation.Automatic => "Automatická aktualizace",
        _ => Unknown
    };

    public static string OperationHint(UpdateOperation operation) => operation switch
    {
        UpdateOperation.Check => "Ověří zdroj a uloží dostupný snapshot pro případnou indexaci.",
        UpdateOperation.IfChanged => "Ověří zdroj a aktualizuje index při změně dat nebo politiky.",
        UpdateOperation.Fetch => "Získá data bez použití podmíněného přenosu. Index upraví podle výsledku.",
        UpdateOperation.Reindex => "Znovu zpracuje uložený snapshot podle aktuální politiky indexace.",
        UpdateOperation.Full => "Z uloženého snapshotu vytvoří celý index. Potřebuje místo pro kandidátní generaci.",
        _ => ""
    };

    public static string Stage(string? stage) => stage switch
    {
        "SourceCheck" => "Kontrola zdroje",
        "Acquisition" => "Získávání a ověřování XML",
        "Index" => "Vytváření indexu",
        "Analysis" => "Ověřování kandidáta",
        "Activation" => "Aktivace generace",
        "Maintenance" or "MaintenanceBatch" => "Retenční údržba",
        _ => "Příprava operace"
    };

    public static string SourceType(Source source)
    {
        string medium = source.Kind switch
        {
            SourceKind.Folder => "Složka",
            SourceKind.Http => Uri.TryCreate(source.Location, UriKind.Absolute, out var uri) && uri.Scheme == "http" ? "HTTP" : "HTTPS",
            SourceKind.File when source.Location.StartsWith(@"\\", StringComparison.Ordinal) => "UNC soubor",
            _ => "Soubor"
        };
        return source.Archive == ArchiveKind.None ? medium : medium + " · " + source.Archive.ToString().ToUpperInvariant();
    }

    public static string Location(Source source)
    {
        if (source.Kind != SourceKind.Http) return source.Location;
        if (!Uri.TryCreate(source.Location, UriKind.Absolute, out var uri) || uri.Scheme is not ("https" or "http")) return Unavailable;
        return uri.GetComponents(UriComponents.SchemeAndServer | UriComponents.Path, UriFormat.UriEscaped);
    }

    public static string ShortLocation(Source source)
    {
        if (source.Kind == SourceKind.Http)
            return Uri.TryCreate(source.Location, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" ? uri.IdnHost : Unavailable;
        string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(source.Location));
        return name.Length == 0 ? source.Location : name;
    }

    public static bool HasUsableSource(IEnumerable<Source> sources, bool fallback) => (fallback ? sources : sources.Take(1)).Any(source =>
        !source.ApprovalRequired && ((source.Auth == Authentication.None && !source.PrivateQuery) || source.SecretId is not null));

    /// <summary>Čitelný název režimu indexu pro stavové a detailní texty.</summary>
    public static string Index(IndexMode mode) => mode switch
    {
        IndexMode.Structural => "Jen struktura",
        IndexMode.Selective => "Vybrané cesty",
        IndexMode.Semantic => "Podle mapování",
        IndexMode.Full => "Úplný",
        _ => Unknown
    };

    public static string Date(DateTimeOffset? value, string fallback = Never) =>
        value?.ToLocalTime().ToString("g", CultureInfo.CurrentCulture) ?? fallback;

    public static string Bytes(long? value) => value switch
    {
        null => Unknown,
        >= 1L << 30 => $"{value / (double)(1L << 30):N1} GiB",
        >= 1L << 20 => $"{value / (double)(1L << 20):N1} MiB",
        >= 1024 => $"{value / 1024d:N1} KiB",
        _ => $"{value:N0} B"
    };

    public static string Snapshot(string? state) => state switch
    {
        "Available" => "Dostupný", "Missing" => Unavailable, "Deleting" => "V úklidu", _ => Unknown
    };

    public static string Generation(string state) => state switch
    {
        "Active" => "Aktivní", "Retired" => "Nahrazená", "Ready" => "Připravená", "Building" => "Vytváří se",
        "Failed" => "Selhala", "Canceled" => "Zrušena", "Deleting" => "Odstraňuje se", "Deleted" => "Odstraněna", _ => Unknown
    };

    public static string Triggers(UpdateTrigger triggers)
    {
        var names = new List<string>();
        if (triggers.HasFlag(UpdateTrigger.Open)) names.Add("Otevření modulu");
        if (triggers.HasFlag(UpdateTrigger.Interval)) names.Add("Interval");
        if (triggers.HasFlag(UpdateTrigger.FileChanged)) names.Add("Změna souboru");
        if (triggers.HasFlag(UpdateTrigger.FolderChanged)) names.Add("Změna složky");
        return names.Count == 0 ? "Ruční" : string.Join(" · ", names);
    }

    public static string ModeHint(IndexMode mode) => mode switch
    {
        IndexMode.Structural => "Structural · uloží strukturu XML a lokátory. Vhodný pro prohlížení.",
        IndexMode.Selective => "Selective · indexuje hodnoty z vybraných kanonických cest. Vyžaduje alespoň jednu cestu.",
        IndexMode.Semantic => "Semantic · indexuje mapovaná pole. Vyžaduje potvrzenou revizi mapování tohoto feedu.",
        IndexMode.Full => "Full · indexuje všechny dostupné hodnoty. Počítejte s větší spotřebou místa a času.",
        _ => Unknown
    };

    public static string? Diagnostic(string? code) => code switch
    {
        null => null,
        "Review" => "Změna struktury vyžaduje rozhodnutí.",
        "Incompatible" or "IncompatibleMapping" => "Změna je nekompatibilní s použitým mapováním.",
        "ReviewAccepted" => "Kandidát byl schválen.",
        "ReviewRejected" => "Kandidát byl odmítnut. Platná generace zůstala aktivní.",
        "NoSnapshot" => "Chybí dostupný snapshot.",
        "SourceMissing" => "Soubor zdroje je nedostupný.",
        "ApprovalRequired" or "SourceApprovalRequired" => "Zdroj vyžaduje místní schválení.",
        "SecretRequired" => "Chybí uložené přihlašovací údaje.",
        "Timeout" => "Zdroj nebo worker nedokončil práci v časovém limitu.",
        "XmlRejected" => "Worker odmítl XML.",
        "MappedValueLimit" => "Mapovaná hodnota překročila limit vazby. Upravte limit hodnoty v mapování a ověřte nový koncept.",
        FeedCatalog.ValuesOmitted => "Při indexaci byly vynechány hodnoty překračující limit vazby.",
        "MappingOverflowPolicy" => "Při překročení limitu klíčového nebo povinného pole musí indexace zastavit.",
        "MappedRecordLimit" or "MappedFieldLimit" or "MappedAttributeLimit" or "SubtreeBudget" =>
            "Mapování překročilo limit záznamu, pole, atributu nebo vyhodnocovaného výřezu.",
        "IndexValueLimit" or "IndexRecordLimit" or "IndexCountLimit" or "InputBudget" or "OutputBudget" =>
            "Zpracování překročilo kapacitní limit indexace.",
        "IndexIntegrity" or "SnapshotCorrupt" or "SnapshotMismatch" => "Kontrola integrity indexu nebo snapshotu selhala.",
        "ConfirmedMappingRequired" => "Pro indexaci vyberte potvrzenou revizi tohoto feedu.",
        "UpdateConflict" or "ActivationConflict" or "DefinitionChanged" => "Mezitím se změnila konfigurace nebo aktivní generace.",
        "CanceledOrDeadline" => "Operace byla přerušena nebo dosáhla časového limitu.",
        "Interrupted" => "Pokus byl přerušen při ukončení.",
        "WriterBusy" => "Úložiště právě používá jiná operace.",
        "TransferDiskBudget" or "IndexDiskBudget" or "AuditStorageFull" => "Operace překročila diskový rozpočet nebo chybí místo.",
        "AuditPending" => "Zápis auditu čeká na obnovení.",
        "HttpUnavailable" or "IO" => "Zdroj je nedostupný.",
        "Unexpected" or "UpdateFailed" => "Aktualizace skončila neočekávanou chybou. Technický kontext je v podrobnostech pokusu.",
        _ when UpdateDiagnostics.SafeCode(code)?.StartsWith("Sqlite",StringComparison.Ordinal)==true =>
            "Katalog nebo index ohlásil chybu úložiště.",
        _ when UpdateDiagnostics.SafeCode(code)?.StartsWith("HTTP",StringComparison.Ordinal)==true =>
            "Zdroj vrátil chybový stav HTTP.",
        _ => "Backend zaznamenal technický stav."
    };

    public static string? Phase(UpdateFailurePhase? phase) => phase switch
    {
        UpdateFailurePhase.Preparation => "Příprava pokusu",
        UpdateFailurePhase.Source => "Kontrola nebo načtení zdroje",
        UpdateFailurePhase.Xml => "Zpracování XML",
        UpdateFailurePhase.Mapping => "Vyhodnocení mapování",
        UpdateFailurePhase.Index => "Vytvoření indexu",
        UpdateFailurePhase.Analysis => "Analýza změn a kompatibility",
        UpdateFailurePhase.Activation => "Aktivace generace",
        _ => null
    };

    public static string Error(Exception error) => error.Message switch
    {
        "CatalogNotReady" => "Katalog se ještě načítá.",
        "InvalidConfiguration" or "IndexRequest" => "Zkontrolujte zdroj, skupiny, cesty a hodnoty politiky.",
        "ConfirmedMappingRequired" or "MappingRevision" => "Vyberte potvrzenou revizi mapování tohoto feedu.",
        "DefinitionChanged" or "UpdateConflict" or "ActivationConflict" => "Feed se mezitím změnil. Znovu otevřete jeho detail.",
        "FeedBusy" => "Feed má čekající nebo probíhající aktualizaci.",
        "RegistrationHasGenerations" => "Registrace stále obsahuje generace. Aktivní ani chráněné generace nelze odstranit.",
        "GenerationInUseOrMissing" => "Generace je používaná, chráněná nebo už chybí.",
        "QueueFull" => "Fronta je plná. Zkuste menší výběr nebo počkejte na dokončení úloh.",
        "UpdateFailed" => "Aktualizace selhala. Výsledek je dostupný v Úlohách.",
        "ReviewRequired" or "IncompatibleCandidate" => "Kandidát už není dostupný ke schválení.",
        "NoPendingApproval" => "Zdroj nečeká na schválení.",
        "FeedMissing" or "GroupMissing" => "Vybraný feed nebo skupina už v katalogu není.",
        "CannotPinNetworkShare" => "Mapovaný disk se nepodařilo převést na ověřitelnou UNC cestu.",
        _ => Diagnostic(error.Message) is string message && message != "Backend zaznamenal technický stav."
            ? message : "Operaci se nepodařilo provést. Zkontrolujte nastavení a dostupnost katalogu."
    };
}
