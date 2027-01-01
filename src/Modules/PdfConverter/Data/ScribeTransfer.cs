using System.Text.Json;
using System.Text.Json.Serialization;
using RadimHub.Backup;
using RadimHub.Profiles;
using RadimHub.Restore;
using RadimHub.Storage;

namespace RadimHub.Modules.PdfConverter.Data;

/// <summary>Backup payload of Scribe: own profiles and the remembered output folder. PDF files and images are never included.</summary>
public sealed record ScribePortable(int SchemaVersion, ProfileLibraryContent<ScribeProfile> Profiles, string? OutputDirectory);

/// <summary>Backup V2 adapter and restore targets of Scribe.</summary>
public static class ScribeTransfer
{
    /// <summary>Version 3 adds Compress and PdfToText modes/settings; payloads 1 and 2 are read with defaults.</summary>
    public const int PayloadVersion = 3, OldestPayloadVersion = 1, SchemaVersion = 1;
    public const string ProfilesTargetId = "pdfconverter.profiles", SettingsTargetId = "pdfconverter.settings";

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true
    };

    public static string ProfilesPath(string directory) => ProfileStore<ScribeProfile>.PathOf(directory, ScribeServices.Family);

    public static BackupAdapter Backup(string directory) => BackupAdapter.Create<ScribePortable>(ScribeServices.ComponentId, PayloadVersion,
        _ => ValueTask.FromResult(Capture(directory)), Validate, OldestPayloadVersion, (_, payload) => payload);

    public static IReadOnlyList<IRestoreTarget> Restore(string directory) => [new ProfilesTarget(directory), new SettingsTarget(directory)];

    public static ScribePortable Capture(string directory) => new(SchemaVersion, DecodeProfiles(Read(ProfilesPath(directory))),
        DecodeSettings(Read(ScribeServices.SettingsPath(directory))).OutputDirectory);

    public static void Validate(ScribePortable portable)
    {
        if (portable is null) throw new InvalidDataException("Záloha Scribe neobsahuje data.");
        if (portable.SchemaVersion != SchemaVersion) throw new InvalidDataException("Nepodporovaná verze schématu Scribe.");
        if (portable.Profiles?.Profiles is null || portable.Profiles.Profiles.Any(profile => profile?.Value is null))
            throw new InvalidDataException("Záloha Scribe neobsahuje platné profily.");
        ProfileStore<ScribeProfile>.EncodeLibrary(ScribeServices.Family, portable.Profiles); // names, unique IDs, values and the selection
        ScribeSettings.ValidateDirectory(portable.OutputDirectory);
    }

    private static ScribePortable Decode(BackupComponent input)
    {
        if (input.PayloadVersion is < OldestPayloadVersion or > PayloadVersion) throw new InvalidDataException("Nepodporovaná verze zálohy Scribe.");
        ScribePortable portable;
        try { portable = input.Payload.Deserialize<ScribePortable>(Json) ?? throw new InvalidDataException("Záloha Scribe je prázdná."); }
        catch (JsonException error) { throw new InvalidDataException("Zálohu Scribe nelze přečíst.", error); }
        Validate(portable);
        return portable;
    }

    private static byte[]? Read(string path)
    {
        LocalStoragePath.Require(path, ".write.lock");
        return new DocumentFile(path).Read().Bytes;
    }

    private static ProfileLibraryContent<ScribeProfile> DecodeProfiles(byte[]? bytes) =>
        bytes is null ? new([], null, null) : ProfileStore<ScribeProfile>.DecodeLibrary(ScribeServices.Family, bytes);

    private static ScribeSettings DecodeSettings(byte[]? bytes) => bytes is null ? ScribeSettings.Empty : ScribeSettings.Decode(bytes);

    /// <summary>A folder of another computer is dropped. A network folder is dropped without asking the network.</summary>
    private static string? UsableHere(string? path) =>
        path is not null && !path.StartsWith(@"\\", StringComparison.Ordinal) && Directory.Exists(path) ? path : null;

    private sealed class ProfilesTarget(string directory)
        : DocumentRestoreTarget(ScribeServices.ComponentId, ProfilesTargetId, ProfilesPath(directory))
    {
        public override TargetPreview Plan(BackupComponent input, RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions, PathRemapper paths)
        {
            var (revision, bytes) = ReadCurrent();
            var local = DecodeProfiles(bytes);
            var incoming = Decode(input).Profiles;
            var candidate = mode == RestoreMode.Replace ? incoming : Merge(local, incoming);
            return new(revision, ProfileStore<ScribeProfile>.EncodeLibrary(ScribeServices.Family, candidate),
                [new(Guid.Empty, RestoreChangeKind.Changed, $"Profily Scribe: {local.Profiles.Count}", $"Profily Scribe: {candidate.Profiles.Count}")], []);
        }

        protected override void ValidateCandidate(ReadOnlySpan<byte> candidate) => DecodeProfiles(candidate.ToArray());

        /// <summary>Local profiles win; a profile with a known ID or name is not added again.</summary>
        private static ProfileLibraryContent<ScribeProfile> Merge(ProfileLibraryContent<ScribeProfile> local, ProfileLibraryContent<ScribeProfile> incoming) =>
            local with
            {
                Profiles = [.. local.Profiles, .. incoming.Profiles.Where(profile => local.Profiles.All(own =>
                    own.Id != profile.Id && !own.Name.Equals(profile.Name, StringComparison.OrdinalIgnoreCase)))]
            };
    }

    private sealed class SettingsTarget(string directory)
        : DocumentRestoreTarget(ScribeServices.ComponentId, SettingsTargetId, ScribeServices.SettingsPath(directory))
    {
        public override TargetPreview Plan(BackupComponent input, RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions, PathRemapper paths)
        {
            var (revision, bytes) = ReadCurrent();
            var settings = DecodeSettings(bytes);
            string? local = settings.OutputDirectory, incoming = UsableHere(Decode(input).OutputDirectory);
            string? next = mode == RestoreMode.Replace ? incoming : local ?? incoming;
            return new(revision, (settings with { OutputDirectory = next }).Encode(),
                [new(Guid.Empty, RestoreChangeKind.Changed, "Výstup: " + Text(local), "Výstup: " + Text(next))], []);
        }

        protected override void ValidateCandidate(ReadOnlySpan<byte> candidate) => ScribeSettings.Decode(candidate);

        private static string Text(string? path) => path ?? "vedle prvního souboru";
    }
}
