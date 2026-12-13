using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using RadimHub.Backup;
using RadimHub.ImageProcessing;
using RadimHub.Profiles;
using RadimHub.Restore;
using RadimHub.Storage;

namespace RadimHub.Modules.ImageConverter;

// Payload version 3 of the Image Converter backup component (IC-D: library of graphic assets): the working draft with its
// profile association and the preview layout, the profile library and its selection preferences, and the asset library
// with its content. Engine batch parameters, migration copies, input files, images, previews, caches and batch history stay
// local. Backups with payload version 1 and 2 are still restored: they carry no assets and leave the asset library as it
// is; version 1 drafts and profiles are upgraded like stored profiles. An older build refuses version 3 as a whole.

internal sealed record ImageConverterPortableWorkspace(ConverterProfile Draft, PreviewLayout PreviewLayout, Guid? ProfileId);

internal sealed record ImageConverterPortableProfile(Guid Id, string Name, ConverterProfile Settings);

internal sealed record ImageConverterPortable(ImageConverterPortableWorkspace Workspace, ImageConverterPortableProfile[] Profiles,
    Guid? DefaultProfileId, Guid? LastActiveProfileId, PrismPortableAsset[]? Assets = null);

/// <summary>Validated and normalized content of a backup: profile names normalized as the library stores them.</summary>
internal sealed record ImageConverterContent(ConverterProfile Draft, PreviewLayout Layout, Guid? ProfileId,
    ProfileLibraryContent<ConverterProfile> Library, IReadOnlyList<PrismPortableAsset>? Assets = null);

/// <summary>
/// Backup and restore of Image Converter without opening its UI. Reading never creates a folder or file. A missing
/// <c>workspace.json</c> is read as the module would start: the read-only interpretation of the unversioned settings file
/// or factory values, without inventing profiles. Damaged or unknown data refuses the component.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public static class ImageConverterTransfer
{
    public const string WorkspaceTargetId = "imageconverter.workspace";
    public const string ProfilesTargetId = "imageconverter.profiles";
    public const string AssetsTargetId = "imageconverter.assets";
    public const int PayloadVersion = 3;
    public const int MinimumPayloadVersion = 1;

    /// <summary>Stable change and conflict groups of the workspace document.</summary>
    internal static readonly Guid DraftGroup = new("7b0f3c1e-5a52-4f4e-9a57-2f6d6a1c3e01");
    internal static readonly Guid LayoutGroup = new("7b0f3c1e-5a52-4f4e-9a57-2f6d6a1c3e02");
    /// <summary>Stable change and conflict group of the library's default and last active profile.</summary>
    internal static readonly Guid SelectionGroup = new("7b0f3c1e-5a52-4f4e-9a57-2f6d6a1c3e03");

    internal static readonly JsonSerializerOptions PayloadJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true
    };

    public static BackupAdapter Backup(string directory) => BackupAdapter.Create(BackupComponentIds.ImageConverter, PayloadVersion,
        _ => ValueTask.FromResult(Capture(directory)), portable => Normalize(portable), MinimumPayloadVersion, UpgradePayload);

    /// <summary>A backup payload of an older version as a current one: every contained profile is upgraded.</summary>
    internal static JsonElement UpgradePayload(int version, JsonElement payload)
    {
        if (version == PayloadVersion) return payload;
        // Version 2 differs only by the missing asset library, which version 3 reads as absent. A version 2 payload that
        // claims assets is not one an earlier build wrote, so it is refused.
        if (version == 2)
            return payload.ValueKind == JsonValueKind.Object && !payload.TryGetProperty("assets", out _) ? payload
                : throw new InvalidDataException("Záloha Prismu verze 2 nemůže obsahovat grafické podklady.");
        if (version != 1) throw new InvalidDataException("Nepodporovaná verze zálohy Prismu.");
        try
        {
            if (JsonNode.Parse(payload.GetRawText()) is not JsonObject root || root["workspace"] is not JsonObject workspace ||
                root["profiles"] is not JsonArray profiles)
                throw new InvalidDataException("Záloha Prismu nemá úplné pracovní nastavení a seznam profilů.");
            workspace["draft"] = Upgrade(workspace["draft"]);
            foreach (var profile in profiles)
            {
                if (profile is not JsonObject entry) throw new InvalidDataException("Záloha Prismu obsahuje neplatný profil.");
                entry["settings"] = Upgrade(entry["settings"]);
            }
            return JsonSerializer.SerializeToElement(root);
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or FormatException)
        {
            throw new InvalidDataException("Zálohu Prismu verze 1 nelze převést.", error);
        }

        static JsonNode Upgrade(JsonNode? profile) => profile is JsonObject
            ? JsonNode.Parse(ConverterRules.UpgradeProfile(1, JsonSerializer.SerializeToElement(profile)).GetRawText())!
            : throw new InvalidDataException("Záloha Prismu obsahuje neúplné nastavení.");
    }

    /// <summary>The workspace document, the profile library and the asset library; all take part in a restore of the component.</summary>
    public static IRestoreTarget[] Restore(string directory) =>
        [new ImageConverterWorkspaceTarget(directory), new ImageConverterProfilesTarget(directory), new ImageConverterAssetsTarget(directory)];

    /// <summary>
    /// SPB-V2-07B-CLOSE (FIN-6): the four participants of one complete Prism set (blob collection, manifest, profiles,
    /// workspace) over an already provisioned private store, for the internal synthetic composition only. They plan only a
    /// complete payload v3 Replace (see <see cref="PrismRestoreSet"/>); no other entry writes through them.
    /// </summary>
    public static IRestoreTarget[] RestoreSet(string directory) => new PrismRestoreSet(directory).Targets();

    internal static string WorkspacePath(string directory) => Path.Combine(Path.GetFullPath(directory), ConverterSettingsStore.FileName);

    internal static string ProfilesPath(string directory) =>
        ProfileStore<ConverterProfile>.PathOf(Path.GetFullPath(directory), ConverterRules.Family);

    internal static ImageConverterPortable Capture(string directory)
    {
        var (state, _) = ReadWorkspace(directory);
        var library = ReadLibrary(directory) ?? Empty;
        Guid? active = state.ProfileId is Guid id && library.Profiles.Any(profile => profile.Id == id) ? id : null;
        var assets = new PrismAssetLibrary(directory);
        // Every asset with its checked content; a missing or damaged one fails the backup instead of being left out.
        var portable = ReadAssets(directory).Assets.Select(asset => PrismPortableAsset.Of(asset, assets.ReadContent(asset))).ToArray();
        return new(new(state.Draft, state.Layout, active),
            library.Profiles.Select(profile => new ImageConverterPortableProfile(profile.Id, profile.Name, profile.Value)).ToArray(),
            library.DefaultId, library.LastActiveId, portable);
    }

    /// <summary>The stored asset library, or an empty one when it does not exist yet. Reading never creates anything.</summary>
    internal static PrismAssetManifest ReadAssets(string directory)
    {
        var library = new PrismAssetLibrary(directory);
        ConverterSettingsStore.RequireLocal(library.ManifestPath);
        return new DocumentFile(library.ManifestPath).Read().Bytes is { } bytes ? PrismAssetLibrary.Decode(bytes) : PrismAssetManifest.Empty;
    }

    /// <summary>Workspace as the module would start with it. <c>Exists</c> is false only for a new installation.</summary>
    internal static (ConverterState State, bool Exists) ReadWorkspace(string directory)
    {
        string path = WorkspacePath(directory);
        ConverterSettingsStore.RequireLocal(path);
        return Interpret(directory, new DocumentFile(path).Read().Bytes);
    }

    /// <summary>Interprets the bytes of <c>workspace.json</c>; null falls back to the unversioned file or factory values.</summary>
    internal static (ConverterState State, bool Exists) Interpret(string directory, byte[]? bytes)
    {
        if (bytes is not null) return (ConverterSettingsStore.Decode(bytes), true);
        string legacy = Path.Combine(Path.GetFullPath(directory), ConverterSettingsStore.LegacyFileName);
        ConverterSettingsStore.RequireLocal(legacy);
        if (!File.Exists(legacy)) return (ConverterState.Factory, false);
        return (ConverterSettingsStore.ReadLegacy(File.ReadAllBytes(legacy)).State, true);
    }

    /// <summary>The stored library, or null when it does not exist yet.</summary>
    internal static ProfileLibraryContent<ConverterProfile>? ReadLibrary(string directory)
    {
        string path = ProfilesPath(directory);
        ConverterSettingsStore.RequireLocal(path);
        return new DocumentFile(path).Read().Bytes is { } bytes ? ProfileStore<ConverterProfile>.DecodeLibrary(ConverterRules.Family, bytes) : null;
    }

    internal static ProfileLibraryContent<ConverterProfile> Empty { get; } = new([], null, null);

    /// <summary>Full validation of a payload with the rules of the workspace and the library.</summary>
    internal static ImageConverterContent Normalize(ImageConverterPortable portable)
    {
        if (portable.Workspace is not { } workspace || portable.Profiles is null || portable.Profiles.Any(profile => profile is null))
            throw new InvalidDataException("Záloha Prismu nemá úplné pracovní nastavení a seznam profilů.");
        ConverterRules.ValidateDraft(workspace.Draft);
        ConverterRules.ValidateLayout(workspace.PreviewLayout);
        var library = ProfileStore<ConverterProfile>.DecodeLibrary(ConverterRules.Family,
            ProfileStore<ConverterProfile>.EncodeLibrary(ConverterRules.Family, new(
                portable.Profiles.Select(profile => new ProfileContent<ConverterProfile>(profile.Id, profile.Name, profile.Settings)).ToArray(),
                portable.DefaultProfileId, portable.LastActiveProfileId)));
        if (workspace.ProfileId is Guid id && library.Profiles.All(profile => profile.Id != id))
            throw new InvalidDataException("Pracovní nastavení v záloze odkazuje na profil, který záloha neobsahuje.");
        if (portable.Assets is not null) PrismPortableAsset.Validate(portable.Assets);
        return new(workspace.Draft, workspace.PreviewLayout, workspace.ProfileId, library, portable.Assets);
    }

    /// <summary>
    /// The incoming content with its graphic steps pointing at the assets of the resulting library, and that library: the one
    /// merge shared by the targets of assets, profiles and workspace (see <see cref="PrismAssetMerge"/>).
    /// </summary>
    internal static (ImageConverterContent Content, PrismAssetMergeResult Assets) Prepare(BackupComponent input, PathRemapper paths,
        string directory, RestoreMode mode, Func<PrismAsset, bool>? intact = null)
    {
        var content = Incoming(input, paths);
        PrismAssetManifest local;
        try { local = ReadAssets(directory); }
        catch (InvalidDataException error)
        {
            throw new InvalidDataException("Místní knihovnu grafických podkladů Prismu nelze bezpečně přečíst. Obnova ji nepřepíše.", error);
        }
        var merge = PrismAssetMerge.Plan(local, content.Assets, mode, intact);
        content = content with
        {
            Draft = PrismAssetMerge.Remap(content.Draft, merge.Remap),
            Library = content.Library with
            {
                Profiles = content.Library.Profiles.Select(profile => profile with { Value = PrismAssetMerge.Remap(profile.Value, merge.Remap) }).ToArray()
            }
        };
        // A restore never creates a reference to an asset the resulting library lacks.
        PrismAssetMerge.RequireAssets("Pracovní nastavení Prismu v záloze", content.Draft, merge.Manifest);
        foreach (var profile in content.Library.Profiles)
            PrismAssetMerge.RequireAssets($"Profil „{profile.Name}“ v záloze", profile.Value, merge.Manifest);
        return (content, merge);
    }

    internal static ImageConverterContent Incoming(BackupComponent input, PathRemapper paths)
    {
        ImageConverterPortable portable;
        try
        {
            portable = UpgradePayload(input.PayloadVersion, input.Payload).Deserialize<ImageConverterPortable>(PayloadJson)
                ?? throw new InvalidDataException("Záloha Prismu neobsahuje data.");
        }
        catch (JsonException error) { throw new InvalidDataException("Záloha Prismu je poškozená.", error); }
        var content = Normalize(portable);
        return content with
        {
            Draft = Remap(content.Draft, paths),
            Library = content.Library with
            {
                Profiles = content.Library.Profiles.Select(profile => profile with { Value = Remap(profile.Value, paths) }).ToArray()
            }
        };
    }

    /// <summary>Typed remapping of an absolute Windows output folder. Other values stay unchanged.</summary>
    internal static ConverterProfile Remap(ConverterProfile profile, PathRemapper paths)
    {
        if (profile.Output.Directory is not { } directory || paths.Rules.Count == 0) return profile;
        WindowsAbsolutePath typed;
        try { typed = new(directory.Trim()); }
        catch (ArgumentException) { return profile; }
        var mapped = paths.Remap(typed);
        return mapped == typed ? profile : profile with { Output = profile.Output with { Directory = mapped.Value } };
    }

    internal static string Describe(ConverterProfile profile)
    {
        var c = profile.Conversion;
        var o = profile.Output;
        string output = o.Mode switch
        {
            BatchOutputMode.BesideSource => "u zdrojů",
            BatchOutputMode.ConvertedBesideSource => "podsložka " + o.Subfolder,
            _ => o.Directory ?? "složka nevybraná"
        };
        var pipeline = profile.Pipeline();
        // The default sequence keeps the description of earlier versions; another order of editing steps is listed.
        string edits = ConverterRules.IsDefaultOrder(pipeline) ? "" : pipeline.Operations.IsEmpty ? " · bez úprav" : " · úpravy " + pipeline.Describe();
        string target = c.TargetSize is { } t ? " · nejvýše " + ImageConverterServices.SizeText(t.MaxBytes, CultureInfo.GetCultureInfo("cs-CZ")) : "";
        return $"{c.Format.ToString().ToUpperInvariant()} · kvalita {c.Quality}{target} · výstup {output}{edits}";
    }

    internal static string? CleanName(string? name)
    {
        name = name?.Trim().Normalize();
        return name is { Length: > 0 and <= 100 } && !name.Any(char.IsControl) ? name : null;
    }

    /// <summary>Group-level choice. Null keeps the local value after recording an unresolved conflict.</summary>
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

    internal static RestoreChange Change(Guid item, string? before, string? after) =>
        new(item, before is null ? RestoreChangeKind.Added : after is null ? RestoreChangeKind.Removed :
            before == after ? RestoreChangeKind.Preserved : RestoreChangeKind.Changed, before, after);
}

/// <summary>Result of planning one of the two documents.</summary>
internal sealed record ImageConverterLibraryPlan(ProfileLibraryContent<ConverterProfile> Candidate, IReadOnlyList<RestoreChange> Changes,
    IReadOnlyList<RestoreConflict> Conflicts);

internal sealed record ImageConverterWorkspacePlan(ConverterState Candidate, IReadOnlyList<RestoreChange> Changes,
    IReadOnlyList<RestoreConflict> Conflicts);

/// <summary>
/// Replace and merge rules. Replacing adopts the backup's library and workspace. Merging never removes a profile, keeps the
/// local order and appends new profiles in their backup order. A profile with the same ID and other content or name is an
/// identity conflict (keep local, use incoming in place, or copy under a new name and ID); a new profile whose name is taken
/// is a name conflict (skip it or rename it). Draft, preview layout and the selection preferences are groups with their own
/// conflicts. Output folders are remapped in the draft and in every profile before any comparison.
/// </summary>
internal static class ImageConverterRestorePlanner
{
    internal static ImageConverterLibraryPlan PlanLibrary(string targetId, ProfileLibraryContent<ConverterProfile> local,
        ProfileLibraryContent<ConverterProfile> incoming, RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions)
    {
        var conflicts = new List<RestoreConflict>();
        ProfileLibraryContent<ConverterProfile> candidate;
        if (mode == RestoreMode.Replace) candidate = incoming;
        else
        {
            var decisions = resolutions.ToDictionary(resolution => resolution.Key);
            var result = local.Profiles.ToList();
            var copies = new Dictionary<Guid, Guid>();
            var used = local.Profiles.Select(profile => profile.Id).Concat(incoming.Profiles.Select(profile => profile.Id)).ToHashSet();
            bool NameTaken(string name, Guid except) =>
                result.Any(profile => profile.Id != except && profile.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

            foreach (var profile in incoming.Profiles)
            {
                int index = result.FindIndex(item => item.Id == profile.Id);
                if (index >= 0)
                {
                    var existing = result[index];
                    if (existing.Name == profile.Name && existing.Value == profile.Value) continue;
                    var key = new ConflictKey(targetId, profile.Id, RestoreConflictKind.Identity);
                    var resolution = decisions.GetValueOrDefault(key);
                    switch (resolution?.Choice)
                    {
                        case RestoreChoice.KeepLocal:
                            break;
                        case RestoreChoice.UseIncoming when !NameTaken(profile.Name, profile.Id):
                            result[index] = profile;
                            break;
                        case RestoreChoice.UseIncoming:
                            conflicts.Add(new(key, $"Název „{profile.Name}“ ze zálohy už má jiný místní profil. Zvolte kopii s novým názvem."));
                            break;
                        case RestoreChoice.CopyIncoming when resolution.Id is Guid copy && copy != Guid.Empty && !used.Contains(copy) &&
                            ImageConverterTransfer.CleanName(resolution.Name) is { } name && !NameTaken(name, copy):
                            used.Add(copy);
                            copies[profile.Id] = copy;
                            result.Add(new(copy, name, profile.Value));
                            break;
                        case RestoreChoice.CopyIncoming:
                            conflicts.Add(new(key, $"Kopie profilu „{profile.Name}“ potřebuje platný, dosud nepoužitý název."));
                            break;
                        default:
                            conflicts.Add(new(key, $"Profil „{existing.Name}“ má v záloze jiný obsah nebo název."));
                            break;
                    }
                    continue;
                }
                if (!NameTaken(profile.Name, profile.Id)) { result.Add(profile); continue; }
                var nameKey = new ConflictKey(targetId, profile.Id, RestoreConflictKind.Name);
                var rename = decisions.GetValueOrDefault(nameKey);
                switch (rename?.Choice)
                {
                    case RestoreChoice.KeepLocal:
                        break;
                    case RestoreChoice.RenameIncoming when ImageConverterTransfer.CleanName(rename.Name) is { } name && !NameTaken(name, profile.Id):
                        result.Add(profile with { Name = name });
                        break;
                    default:
                        conflicts.Add(new(nameKey, rename is null
                            ? $"Profil „{profile.Name}“ ze zálohy má stejný název jako jiný místní profil."
                            : $"Nový název profilu „{profile.Name}“ je neplatný nebo obsazený."));
                        break;
                }
            }

            Guid? Map(Guid? id) => id is not Guid value ? null
                : result.Any(profile => profile.Id == value) ? value
                : copies.TryGetValue(value, out Guid copy) ? copy : null;
            Guid? defaultId = Map(incoming.DefaultId) ?? local.DefaultId, lastId = Map(incoming.LastActiveId) ?? local.LastActiveId;
            bool hasLocal = local.DefaultId is not null || local.LastActiveId is not null;
            bool? adopt = ImageConverterTransfer.Decide(targetId, ImageConverterTransfer.SelectionGroup, mode, hasLocal,
                defaultId == local.DefaultId && lastId == local.LastActiveId, resolutions, conflicts,
                "Výchozí nebo naposledy použitý profil se liší od místní volby.");
            candidate = adopt == true ? new(result, defaultId, lastId) : new(result, local.DefaultId, local.LastActiveId);
        }

        var before = local.Profiles.ToDictionary(profile => profile.Id);
        var after = candidate.Profiles.ToDictionary(profile => profile.Id);
        var changes = local.Profiles.Select(profile => profile.Id).Union(candidate.Profiles.Select(profile => profile.Id))
            .Select(id => ImageConverterTransfer.Change(id, Describe(before.GetValueOrDefault(id)), Describe(after.GetValueOrDefault(id))))
            .Append(ImageConverterTransfer.Change(ImageConverterTransfer.SelectionGroup,
                local.Profiles.Count == 0 && local.DefaultId is null && local.LastActiveId is null ? null : Selection(local),
                Selection(candidate)))
            .ToArray();
        return new(candidate, changes, conflicts.ToArray());
    }

    /// <summary>
    /// Plans the workspace. Batch parameters always stay local. An adopted draft keeps the profile it belongs to only when
    /// that profile surely ends up in the library with the backup's content: replacing adopts the backup's library, merging
    /// keeps it when the local library holds the same profile with the same content, or lacks both its ID and its name.
    /// Otherwise the draft is adopted without a profile, so it can never be attached to another one.
    /// </summary>
    internal static ImageConverterWorkspacePlan PlanWorkspace(string targetId, ConverterState local, bool localExists,
        ProfileLibraryContent<ConverterProfile>? localLibrary, ImageConverterContent incoming, RestoreMode mode,
        IReadOnlyList<RestoreResolution> resolutions)
    {
        var conflicts = new List<RestoreConflict>();
        var result = local;
        bool? draft = ImageConverterTransfer.Decide(targetId, ImageConverterTransfer.DraftGroup, mode, localExists,
            local.Draft == incoming.Draft, resolutions, conflicts, "Pracovní nastavení konverze se liší od místního.");
        if (draft == true)
            result = result with { Draft = incoming.Draft, ProfileId = Associate(incoming, localLibrary, mode) };
        bool? layout = ImageConverterTransfer.Decide(targetId, ImageConverterTransfer.LayoutGroup, mode, localExists,
            local.Layout == incoming.Layout, resolutions, conflicts, "Rozložení náhledu se liší od místního.");
        if (layout == true) result = result with { Layout = incoming.Layout };

        RestoreChange[] changes =
        [
            ImageConverterTransfer.Change(ImageConverterTransfer.DraftGroup, localExists ? DescribeDraft(local) : null, DescribeDraft(result)),
            ImageConverterTransfer.Change(ImageConverterTransfer.LayoutGroup, localExists ? DescribeLayout(local.Layout) : null,
                DescribeLayout(result.Layout))
        ];
        return new(result, changes, conflicts.ToArray());
    }

    private static Guid? Associate(ImageConverterContent incoming, ProfileLibraryContent<ConverterProfile>? localLibrary, RestoreMode mode)
    {
        if (incoming.ProfileId is not Guid id || incoming.Library.Profiles.FirstOrDefault(profile => profile.Id == id) is not { } profile)
            return null;
        if (mode == RestoreMode.Replace) return id;
        if (localLibrary is null) return null;
        if (localLibrary.Profiles.FirstOrDefault(item => item.Id == id) is { } existing) return existing.Value == profile.Value ? id : null;
        return localLibrary.Profiles.Any(item => item.Name.Equals(profile.Name, StringComparison.OrdinalIgnoreCase)) ? null : id;
    }

    private static string? Describe(ProfileContent<ConverterProfile>? profile) =>
        profile is null ? null : $"Profil „{profile.Name}“ · " + ImageConverterTransfer.Describe(profile.Value);

    private static string Selection(ProfileLibraryContent<ConverterProfile> library)
    {
        string Name(Guid? id) => id is Guid value && library.Profiles.FirstOrDefault(profile => profile.Id == value) is { } profile
            ? "„" + profile.Name + "“" : "žádný";
        return $"Volba profilů · výchozí {Name(library.DefaultId)} · naposledy použitý {Name(library.LastActiveId)}";
    }

    private static string DescribeDraft(ConverterState state) => "Pracovní nastavení · " + ImageConverterTransfer.Describe(state.Draft) +
        (state.ProfileId is null ? " · bez profilu" : " · patří k profilu");

    private static string DescribeLayout(PreviewLayout layout) => "Náhled · " + (layout.Visible ? "zobrazený" : "skrytý") +
        (layout.Width is { } width ? FormattableString.Invariant($" · šířka {width:0}") : "") +
        (layout.Height is { } height ? FormattableString.Invariant($" · výška {height:0}") : "");
}

/// <summary>Image Converter/workspace.json: groups Draft (with its profile association) and Layout.</summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
internal sealed class ImageConverterWorkspaceTarget(string directory)
    : DocumentRestoreTarget(BackupComponentIds.ImageConverter, ImageConverterTransfer.WorkspaceTargetId,
        ImageConverterTransfer.WorkspacePath(directory))
{
    public override TargetPreview Plan(BackupComponent input, RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions,
        PathRemapper paths)
    {
        var (revision, bytes) = ReadCurrent();
        ConverterState local;
        bool exists;
        try { (local, exists) = ImageConverterTransfer.Interpret(directory, bytes); }
        catch (InvalidDataException error)
        {
            throw new InvalidDataException("Místní nastavení Prismu nelze bezpečně přečíst. Obnova ho nepřepíše.", error);
        }
        ProfileLibraryContent<ConverterProfile>? library;
        try { library = ImageConverterTransfer.ReadLibrary(directory) ?? ImageConverterTransfer.Empty; }
        catch (InvalidDataException) { library = null; } // The library target refuses the restore with its own message.
        var plan = ImageConverterRestorePlanner.PlanWorkspace(TargetId, local, exists, library,
            ImageConverterTransfer.Prepare(input, paths, directory, mode).Content, mode, resolutions);
        return new(revision, ConverterSettingsStore.Encode(plan.Candidate), plan.Changes, plan.Conflicts);
    }

    protected override void ValidateCandidate(ReadOnlySpan<byte> candidate) => ConverterSettingsStore.Decode(candidate);
}

/// <summary>Image Converter profile library: one item per profile and the selection group.</summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
internal sealed class ImageConverterProfilesTarget(string directory)
    : DocumentRestoreTarget(BackupComponentIds.ImageConverter, ImageConverterTransfer.ProfilesTargetId,
        ImageConverterTransfer.ProfilesPath(directory))
{
    public override TargetPreview Plan(BackupComponent input, RestoreMode mode, IReadOnlyList<RestoreResolution> resolutions,
        PathRemapper paths)
    {
        var (revision, bytes) = ReadCurrent();
        ProfileLibraryContent<ConverterProfile> local;
        try { local = bytes is null ? ImageConverterTransfer.Empty : ProfileStore<ConverterProfile>.DecodeLibrary(ConverterRules.Family, bytes); }
        catch (InvalidDataException error)
        {
            throw new InvalidDataException("Místní knihovnu profilů Prismu nelze bezpečně přečíst. Obnova ji nepřepíše.", error);
        }
        var plan = ImageConverterRestorePlanner.PlanLibrary(TargetId, local, ImageConverterTransfer.Prepare(input, paths, directory, mode).Content.Library,
            mode, resolutions);
        return new(revision, ProfileStore<ConverterProfile>.EncodeLibrary(ConverterRules.Family, plan.Candidate), plan.Changes,
            plan.Conflicts);
    }

    protected override void ValidateCandidate(ReadOnlySpan<byte> candidate) =>
        ProfileStore<ConverterProfile>.DecodeLibrary(ConverterRules.Family, candidate.ToArray());
}
