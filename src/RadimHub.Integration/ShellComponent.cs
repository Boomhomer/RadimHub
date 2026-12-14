using System.Globalization;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Text.Json.Serialization;
using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Restore;
using RadimHub.Storage;

namespace RadimHub.Integration;

public sealed record ShellPortableWindow(int X, int Y, int Width, int Height, bool Maximized,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] TraySettings? Tray = null);

/// <summary>Portable backup preferences. The local confirmation of the external target is never part of it.</summary>
public sealed record ShellPortableSchedule(bool Enabled, int IntervalDays, int Retention, string? ExternalDirectory,
    string[]? Components);

/// <summary>
/// Shell payload version 1, built from an explicit allowlist of functional groups. <see cref="HomeLayout"/> (RN-03.1) is
/// optional and written only for a layout other than Classic Grid, so backups of the default stay readable by older builds
/// and every earlier backup restores here (a new payload version would make them unsupported).
/// </summary>
public sealed record ShellPortable(string Theme, ShellPortableWindow Window, ShellPortableSchedule Backups,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? HomeLayout = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] HomeCards? Cards = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] HomeAppearance? Appearance = null);

/// <summary>Registers the Shell settings, backup and restore participants without constructing any UI.</summary>
[SupportedOSPlatform("windows")]
public sealed class ShellComponentProvider(HubPaths paths) : IComponentDataProvider
{
    public string ComponentId => BackupComponentIds.Shell;

    public void Register(ComponentData registration)
    {
        registration.AddSettings(new ComponentSettings<ShellSettings>(() => ShellTransfer.ReadSettings(paths) ?? new(),
            ShellSettingsStore.Validate));
        registration.AddBackup(ShellTransfer.Backup(paths));
        registration.AddRestore(new ShellSettingsTarget(paths));
        registration.AddRestore(new ShellScheduleTarget(paths));
    }
}

[SupportedOSPlatform("windows")]
public static class ShellTransfer
{
    public const int PayloadVersion = 1;
    public const string SettingsTargetId = "shell.settings";
    public const string ScheduleTargetId = "shell.backup-schedule";
    /// <summary>Stable identities of the functional groups used by preview and conflicts.</summary>
    public static readonly Guid Appearance = new("3c7a1f52-6d0e-4b8a-9a51-0e6f7d1c2a01");
    public static readonly Guid Window = new("3c7a1f52-6d0e-4b8a-9a51-0e6f7d1c2a02");
    public static readonly Guid Backups = new("3c7a1f52-6d0e-4b8a-9a51-0e6f7d1c2a03");

    internal static readonly JsonSerializerOptions PayloadJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true
    };

    internal static string SettingsPath(HubPaths paths) => Path.Combine(paths.ShellDirectory, ShellSettingsStore.FileName);

    public static BackupAdapter Backup(HubPaths paths) => BackupAdapter.Create(BackupComponentIds.Shell, PayloadVersion,
        _ => ValueTask.FromResult(Capture(paths)), portable =>
        {
            ToSettings(portable);
            ToSchedule(portable, null);
        });

    /// <summary>Read-only. A missing document returns null, invalid data throws.</summary>
    public static ShellSettings? ReadSettings(HubPaths paths)
    {
        string path = SettingsPath(paths);
        LocalStoragePath.Require(path, ".write.lock");
        var snapshot = new DocumentFile(path).Read();
        return snapshot.Bytes is { } bytes ? ParseLocal(bytes) : null;
    }

    public static ShellPortable Capture(HubPaths paths)
    {
        ShellSettings settings = ReadSettings(paths) ?? new();
        SchedulePreferences schedule = new BackupScheduleStore(paths).Load().Preferences;
        return new(ThemeName(settings.Theme),
            new(settings.X, settings.Y, settings.Width, settings.Height, settings.Maximized, settings.Tray),
            new(schedule.Enabled, schedule.IntervalDays, schedule.Retention, schedule.ExternalDirectory,
                schedule.Components?.ToArray()), HomeLayouts.Stored(settings.HomeLayout), settings.Cards, settings.Appearance);
    }

    public static ShellSettings ToSettings(ShellPortable portable)
    {
        if (portable.Window is null || portable.Backups is null) throw new InvalidDataException("Záloha Shellu je neúplná.");
        var settings = new ShellSettings
        {
            Theme = portable.Theme switch
            {
                "dark" => HubTheme.Dark,
                "light" => HubTheme.Light,
                _ => throw new InvalidDataException("Záloha Shellu obsahuje neznámý motiv.")
            },
            X = portable.Window.X, Y = portable.Window.Y,
            Width = portable.Window.Width, Height = portable.Window.Height, Maximized = portable.Window.Maximized, Tray = portable.Window.Tray,
            HomeLayout = HomeLayouts.Stored(portable.HomeLayout), Cards = portable.Cards, Appearance = portable.Appearance
        };
        ShellSettingsStore.Validate(settings);
        return settings;
    }

    public static SchedulePreferences ToSchedule(ShellPortable portable, PathRemapper? paths)
    {
        var backups = portable.Backups ?? throw new InvalidDataException("Záloha Shellu je neúplná.");
        try
        {
            string? external = backups.ExternalDirectory;
            if (external is not null && paths is not null) external = paths.Remap(new WindowsAbsolutePath(external)).Value;
            return BackupScheduleStore.Validate(new()
            {
                Enabled = backups.Enabled, IntervalDays = backups.IntervalDays, Retention = backups.Retention,
                ExternalDirectory = external, Components = backups.Components
            });
        }
        catch (ArgumentException error)
        {
            throw new InvalidDataException("Záloha Shellu obsahuje neplatnou konfiguraci automatických záloh.", error);
        }
    }

    internal static ShellSettings ParseLocal(byte[] bytes)
    {
        try { return ShellSettingsStore.Parse(bytes); }
        catch (JsonException error) { throw new InvalidDataException("Místní nastavení Shellu nelze bezpečně přečíst.", error); }
    }

    internal static string ThemeName(HubTheme theme) => theme == HubTheme.Light ? "light" : "dark";

    internal static ShellPortable Incoming(BackupComponent input) =>
        input.Payload.Deserialize<ShellPortable>(PayloadJson) ?? throw new InvalidDataException("Záloha Shellu neobsahuje data.");

    /// <summary>Group-level choice. Null keeps the local value, otherwise adopt the incoming one.</summary>
    internal static bool? Decide(string targetId, Guid group, RestoreMode mode, bool localExists, bool same,
        IReadOnlyList<RestoreResolution> resolutions, List<RestoreConflict> conflicts, string description)
    {
        if (mode == RestoreMode.Replace || !localExists) return true;
        if (same) return false;
        var key = new ConflictKey(targetId, group, RestoreConflictKind.Identity);
        switch (resolutions.FirstOrDefault(resolution => resolution.Key == key)?.Choice)
        {
            case RestoreChoice.KeepLocal: return false;
            case RestoreChoice.UseIncoming: return true;
            default:
                conflicts.Add(new(key, description));
                return null;
        }
    }

    internal static RestoreChange Change(Guid group, string? before, string after) =>
        new(group, before is null ? RestoreChangeKind.Added : before == after ? RestoreChangeKind.Preserved : RestoreChangeKind.Changed,
            before, after);

    /// <summary>Appearance group: the theme and, for another layout than the default, the home layout ID (RN-03.1).</summary>
    internal static string Describe(HubTheme theme, string? layout = null) =>
        "Vzhled · " + (theme == HubTheme.Light ? "světlý motiv" : "tmavý motiv") +
        (HomeLayouts.Stored(layout) is { } stored ? " · domovská obrazovka " + stored : "");

    internal static string DescribeAppearance(ShellSettings settings)
    {
        string text = Describe(settings.Theme, settings.HomeLayout);
        if (settings.Cards is { } cards)
            text += $" · karty {cards.Style}, {cards.Size}, průhlednost {cards.Transparency} %, připravované {(cards.HidePlanned ? "skrýt" : "zobrazit")}";
        if (settings.Appearance is { } a)
        {
            static string On(bool enabled) => enabled ? "ano" : "ne";
            text += $" · InfoCenter {On(a.InfoCenter)} ({a.PanelWidth} px), živé údaje {On(a.LiveCards)}, tónování {On(a.Tinted)}" +
                $" · hodiny {a.ClockSize}, {(a.TwelveHour ? 12 : 24)} h, sekundy {On(a.Seconds)}, datum {a.DateSize}" +
                $", týden {On(a.Week)}, jmeniny {On(a.NameDays)}, svátky {On(a.Holidays)}" +
                (a.Notes ? " · připnuté poznámky na Domů ano" : "");
        }
        return text;
    }

    internal static string Describe(ShellSettings window) => string.Create(CultureInfo.InvariantCulture,
        $"Okno · {window.Width}×{window.Height} na {window.X}, {window.Y}{(window.Maximized ? ", maximalizované" : "")}") +
        (window.Tray is { } tray ? $" · systémová oblast (minimalizace {(tray.Minimize ? "ano" : "ne")}, zavření {(tray.Close ? "ano" : "ne")}, skrytý start {(tray.StartHidden ? "ano" : "ne")})" : "");

    internal static string Describe(SchedulePreferences schedule, bool confirmed) =>
        "Automatické zálohy · " + (schedule.Enabled ? "zapnuto" : "vypnuto") +
        $" · každých {schedule.IntervalDays} d · retence {schedule.Retention}" +
        (schedule.Components is null ? " · všechny komponenty" : " · " + string.Join(", ", schedule.Components)) +
        (schedule.ExternalDirectory is null ? "" : " · externí cíl " + schedule.ExternalDirectory +
            (confirmed ? " (potvrzený)" : " (vyžaduje místní potvrzení)"));

    internal static bool Same(SchedulePreferences a, SchedulePreferences b) =>
        a.Enabled == b.Enabled && a.IntervalDays == b.IntervalDays && a.Retention == b.Retention &&
        string.Equals(a.ExternalDirectory, b.ExternalDirectory, StringComparison.Ordinal) &&
        (a.Components is null ? b.Components is null : b.Components is not null && a.Components.SequenceEqual(b.Components));
}

/// <summary>Shell/settings.json: groups Appearance and Window. Window reachability is still checked at Shell start.</summary>
[SupportedOSPlatform("windows")]
internal sealed class ShellSettingsTarget(HubPaths paths)
    : DocumentRestoreTarget(BackupComponentIds.Shell, ShellTransfer.SettingsTargetId, ShellTransfer.SettingsPath(paths))
{
    public override TargetPreview Plan(BackupComponent input, RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions,
        PathRemapper paths)
    {
        var (revision, bytes) = ReadCurrent();
        ShellSettings? local = bytes is null ? null : ShellTransfer.ParseLocal(bytes);
        ShellSettings incoming = ShellTransfer.ToSettings(ShellTransfer.Incoming(input));
        ShellSettings current = local ?? new();
        var conflicts = new List<RestoreConflict>();
        ShellSettings result = current;

        bool? theme = ShellTransfer.Decide(TargetId, ShellTransfer.Appearance, mode, local is not null,
            current.Cards == incoming.Cards && current.Appearance == incoming.Appearance &&
            current.Theme == incoming.Theme && HomeLayouts.Stored(current.HomeLayout) == HomeLayouts.Stored(incoming.HomeLayout),
            resolutions, conflicts, "Nastavení vzhledu se liší od místního nastavení.");
        if (theme == true) result = result with { Theme = incoming.Theme, HomeLayout = HomeLayouts.Stored(incoming.HomeLayout),
            Cards = incoming.Cards, Appearance = incoming.Appearance };
        bool? window = ShellTransfer.Decide(TargetId, ShellTransfer.Window, mode, local is not null,
            ShellTransfer.Describe(current) == ShellTransfer.Describe(incoming), resolutions, conflicts,
            "Nastavení okna se liší od místního nastavení.");
        if (window == true)
            result = result with { X = incoming.X, Y = incoming.Y, Width = incoming.Width, Height = incoming.Height, Maximized = incoming.Maximized, Tray = incoming.Tray };

        RestoreChange[] changes =
        [
            ShellTransfer.Change(ShellTransfer.Appearance, local is null ? null : ShellTransfer.DescribeAppearance(local),
                ShellTransfer.DescribeAppearance(result)),
            ShellTransfer.Change(ShellTransfer.Window, local is null ? null : ShellTransfer.Describe(local), ShellTransfer.Describe(result))
        ];
        return new(revision, ShellSettingsStore.Serialize(result), changes, conflicts);
    }

    protected override void ValidateCandidate(ReadOnlySpan<byte> candidate) => ShellTransfer.ParseLocal(candidate.ToArray());
}

/// <summary>Shell/backup-schedule.json: group Backups. Adopted preferences always revoke the local external confirmation.</summary>
[SupportedOSPlatform("windows")]
internal sealed class ShellScheduleTarget(HubPaths paths)
    : DocumentRestoreTarget(BackupComponentIds.Shell, ShellTransfer.ScheduleTargetId, BackupScheduleStore.PathOf(paths))
{
    public override TargetPreview Plan(BackupComponent input, RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions,
        PathRemapper paths)
    {
        var (revision, bytes) = ReadCurrent();
        (SchedulePreferences Preferences, bool Confirmed)? local = bytes is null ? null : BackupScheduleStore.Decode(bytes);
        SchedulePreferences incoming = ShellTransfer.ToSchedule(ShellTransfer.Incoming(input), paths);
        var current = local ?? (new SchedulePreferences(), false);
        var conflicts = new List<RestoreConflict>();
        bool? adopt = ShellTransfer.Decide(TargetId, ShellTransfer.Backups, mode, local is not null,
            ShellTransfer.Same(current.Preferences, incoming), resolutions, conflicts,
            "Konfigurace automatických záloh se liší od místní.");
        var result = adopt == true ? (incoming, false) : current;
        RestoreChange[] changes =
        [
            ShellTransfer.Change(ShellTransfer.Backups, local is { } before ? ShellTransfer.Describe(before.Preferences, before.Confirmed) : null,
                ShellTransfer.Describe(result.Item1, result.Item2))
        ];
        return new(revision, BackupScheduleStore.Encode(result.Item1, result.Item2), changes, conflicts);
    }

    protected override void ValidateCandidate(ReadOnlySpan<byte> candidate) => BackupScheduleStore.Decode(candidate.ToArray());
}
