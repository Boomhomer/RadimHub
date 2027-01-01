using System.Text.Json;
using RadimHub.Contracts;
using RadimHub.Storage;

namespace RadimHub.Core;

public enum HomeCardStyle { Classic, Watermark, Compact }
public enum HomeCardSize { Compact, Standard, Large }
public sealed record HomeCards(HomeCardStyle Style = HomeCardStyle.Classic, HomeCardSize Size = HomeCardSize.Standard,
    int Transparency = 0, bool HidePlanned = false);

public enum HomeTextSize { Small, Standard, Large }
public sealed record HomeAppearance(bool InfoCenter = false, int PanelWidth = 320, bool LiveCards = false,
    bool Tinted = false, HomeTextSize ClockSize = HomeTextSize.Standard, bool TwelveHour = false, bool Seconds = false,
    HomeTextSize DateSize = HomeTextSize.Standard, bool Week = true, bool NameDays = true, bool Holidays = true,
    // MEM-02B: the pinned Memoir notes on Home. Written only when on, so settings and Shell backups with the board off stay
    // byte-for-byte as before and older builds keep reading them.
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    bool Notes = false);

public sealed record TraySettings(bool Minimize = false, bool Close = false, bool StartHidden = false);

public sealed record ShellSettings
{
    public int SchemaVersion { get; init; } = 1;
    public HubTheme Theme { get; init; } = HubTheme.Dark;
    public int X { get; init; } = 100;
    public int Y { get; init; } = 100;
    public int Width { get; init; } = 1180;
    public int Height { get; init; } = 780;
    public bool Maximized { get; init; }
    /// <summary>
    /// Stable ID of the home screen layout (RH-066 RN-03.1); null is the default Classic Grid. Written only for another
    /// layout, so the settings of a user with the default stay byte-for-byte as before and older builds read them.
    /// A well-formed unknown ID (from a newer build) is kept as is; the Shell shows the default for it.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? HomeLayout { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public HomeCards? Cards { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public HomeAppearance? Appearance { get; init; }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public TraySettings? Tray { get; init; }

    /// <summary>When true, reopens the module tabs that were open on the previous exit (Shell 1.5.0).</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool RestoreTabs { get; init; }

    /// <summary>Ordered IDs of module tabs saved on exit when <see cref="RestoreTabs"/> is enabled.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string[]? LastTabs { get; init; }
}

/// <summary>Stable technical IDs of the home screen layouts (RN-03.1); independent of the shown names.</summary>
public static class HomeLayouts
{
    public const string ClassicGrid = "classic-grid", DashboardWorkspace = "dashboard-workspace",
        ApplicationDock = "application-dock", EditorialWorkspace = "editorial-workspace";
    public static IReadOnlyList<string> All { get; } = [ClassicGrid, DashboardWorkspace, ApplicationDock, EditorialWorkspace];

    /// <summary>Lowercase ASCII letters, digits and hyphens, starting with a letter, at most 64 characters.</summary>
    public static bool IsWellFormed(string id) => id.Length is >= 1 and <= 64 && char.IsAsciiLetterLower(id[0]) &&
        id.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-');

    /// <summary>The layout to show: a known ID, otherwise (missing or unknown) Classic Grid.</summary>
    public static string Resolve(string? id) => id is not null && All.Contains(id) ? id : ClassicGrid;

    /// <summary>The stored form: null for Classic Grid, otherwise the ID itself.</summary>
    public static string? Stored(string? id) => id is null or ClassicGrid ? null : id;
}
public sealed record SettingsLoad(ShellSettings Settings, string? Warning, bool CanSave);
public sealed class ShellSettingsStore
{
    private static readonly JsonSerializerOptions Options = new()
    { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };
    public const string FileName = "settings.json";
    private readonly DocumentFile _file;
    private readonly Func<IDisposable>? _enterWriter;
    private readonly object _gate = new();
    private DocumentRevision _revision;
    private bool _allowed, _retired;

    /// <param name="enterWriter">Volitelná společná brána obnovy. Získává se před zámkem úložiště a nečeká.</param>
    public ShellSettingsStore(string directory, Func<IDisposable>? enterWriter = null)
    {
        _file = new(Path.Combine(directory, FileName));
        _enterWriter = enterWriter;
    }
    public SettingsLoad Load()
    {
        lock (_gate) return LoadCore();
    }

    private SettingsLoad LoadCore()
    {
        _allowed = false;
        try
        {
            var snapshot = _file.Read();
            if (snapshot.Bytes is not { } bytes)
            {
                _revision = snapshot.Revision;
                _allowed = true;
                return new(new(), null, true);
            }
            ShellSettings settings = Parse(bytes);
            _revision = snapshot.Revision;
            _allowed = true;
            return new(settings, null, true);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or NotSupportedException or System.Security.SecurityException)
        { return new(new(), "Nastavení nelze bezpečně načíst. Zápis je zablokován.\n" + exception.Message, false); }
    }
    /// <summary>
    /// Ukládá do souboru, pokud byl úspěšně načten a není vyřazen. Po <see cref="Retire"/> vrací
    /// false bez chybové zprávy, aby řízené zavření po obnově nezapsalo ani nehlásilo staré hodnoty.
    /// </summary>
    public bool Save(ShellSettings settings, out string? error)
    {
        lock (_gate)
            if (_retired) { error = null; return false; }
        IDisposable? lease;
        try { lease = _enterWriter?.Invoke(); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            error = "Zápis nastavení je zablokovaný probíhající nebo dokončenou obnovou dat.";
            return false;
        }
        using (lease)
            lock (_gate) return SaveCore(settings, out error);
    }

    /// <summary>Trvale vyřadí tuto instanci z ukládání, například po dokončené obnově před restartem.</summary>
    public void Retire()
    {
        lock (_gate) _retired = true;
    }

    private bool SaveCore(ShellSettings settings, out string? error)
    {
        error = null;
        if (_retired) return false;
        if (!_allowed) { error = "Zápis nastavení je zablokován. Opravte soubor a restartujte RadimNexus."; return false; }
        try
        {
            _revision = _file.Write(_revision, Serialize(settings));
            return true;
        }
        catch (DocumentChangedException)
        {
            _allowed = false;
            error = "Nastavení byla změněna jiným procesem. Restartujte RadimNexus.";
            return false;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or System.Security.SecurityException)
        { error = exception.Message; return false; }
    }
    /// <summary>
    /// Striktně přečte schéma 1. Neznámé, duplicitní nebo neplatné hodnoty vyvolají výjimku. Volitelný klíč
    /// <c>homeLayout</c> (RN-03.1) se smí vynechat; jeho hodnota musí být formálně platné ID režimu.
    /// </summary>
    public static ShellSettings Parse(ReadOnlyMemory<byte> bytes)
    {
        ReadOnlyMemory<byte> json = bytes;
        if (bytes.Span.StartsWith(new byte[] {239,187,191})) json = json[3..];
        using JsonDocument document = JsonDocument.Parse(json);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (document.RootElement.ValueKind != JsonValueKind.Object ||
            !document.RootElement.TryGetProperty("schemaVersion", out JsonElement version) ||
            version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out int schema) || schema != 1)
            throw new InvalidDataException("Nepodporované nebo neplatné schéma nastavení.");
        string[] known = ["schemaVersion", "theme", "x", "y", "width", "height", "maximized", "homeLayout", "cards", "appearance", "tray", "restoreTabs", "lastTabs"];
        foreach (JsonProperty property in document.RootElement.EnumerateObject())
            if (!names.Add(property.Name) || !known.Contains(property.Name))
                throw new InvalidDataException("Nejednoznačná nebo nepodporovaná nastavení.");
        ShellSettings settings = JsonSerializer.Deserialize<ShellSettings>(json.Span, Options)!;
        Validate(settings);
        return settings;
    }

    /// <summary>Bajty schématu 1 ve stejné podobě, jakou zapisuje běžné uložení.</summary>
    public static byte[] Serialize(ShellSettings settings)
    {
        Validate(settings);
        return JsonSerializer.SerializeToUtf8Bytes(settings, Options);
    }

    public static void Validate(ShellSettings settings)
    {
        if (settings.SchemaVersion != 1 || !Enum.IsDefined(settings.Theme) ||
            settings.Width is < 800 or > 16000 || settings.Height is < 560 or > 16000 ||
            settings.Appearance is { } appearance && (appearance.PanelWidth is < 280 or > 600 ||
                !Enum.IsDefined(appearance.ClockSize) || !Enum.IsDefined(appearance.DateSize)) ||
            settings.Cards is { } cards && (!Enum.IsDefined(cards.Style) || !Enum.IsDefined(cards.Size) ||
                cards.Transparency is not (0 or 25 or 50 or 75)) ||
            settings.HomeLayout is { } layout && !HomeLayouts.IsWellFormed(layout) ||
            settings.LastTabs is { } tabs && (tabs.Length > 32 || tabs.Any(id => string.IsNullOrWhiteSpace(id) || id.Length > 64 || !id.All(char.IsAsciiLetterOrDigit))))
            throw new InvalidDataException("Neplatné hodnoty nastavení Shellu.");
    }
}
