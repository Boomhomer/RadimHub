namespace RadimHub.Profiles;

/// <summary>
/// Untyped view of one profile family for a host's central management. The content stays owned by its module: a library
/// that cannot edit content shows it as read-only text, and new profiles start from the module's default value.
/// Operations fail with the exceptions of <see cref="ProfileStore{T}"/>.
/// </summary>
public interface IProfileLibrary
{
    /// <summary>False when content is edited only in the module; drafts then show a read-only summary.</summary>
    bool CanEditContent { get; }
    void Reload();
    ProfileSelection Inspect();
    /// <param name="content">Text of the new profile when <see cref="CanEditContent"/>; otherwise ignored.</param>
    ProfileInfo Create(string name, string? content = null);
    ProfileInfo Rename(Guid id, string name);
    ProfileInfo Duplicate(Guid id, string name);
    void Remove(Guid id);
    void SetDefault(Guid? id);
    void SetLastActive(Guid? id);
    IProfileDraft BeginDraft(Guid id);
    byte[] Export(Guid id);
    ProfileInfo Import(ReadOnlyMemory<byte> json, ProfileImportMode mode = ProfileImportMode.RejectConflicts, string? name = null);
}

/// <summary>Editor-owned working copy of one profile, as text.</summary>
public interface IProfileDraft
{
    Guid Id { get; }
    /// <summary>Text of the working copy. Setting it fails with InvalidOperationException for read-only content.</summary>
    string Content { get; set; }
    bool IsDirty { get; }
    void Save();
    void Discard();
}

/// <summary>
/// <see cref="IProfileLibrary"/> over a typed store. The store is asked for on every operation, so a host can share the
/// one instance its module uses and report why it is unavailable by throwing. <c>describe</c> gives the text of a value:
/// with <c>parse</c> its exact inverse, otherwise a read-only summary. <c>create</c> gives the value of a profile created
/// without content.
/// </summary>
public sealed class ProfileLibrary<T> : IProfileLibrary where T : notnull
{
    private readonly Func<ProfileStore<T>> _store;
    private readonly Func<T, string> _describe;
    private readonly Func<T> _create;
    private readonly Func<string, T>? _parse;

    public ProfileLibrary(Func<ProfileStore<T>> store, Func<T, string> describe, Func<T> create, Func<string, T>? parse = null)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _describe = describe ?? throw new ArgumentNullException(nameof(describe));
        _create = create ?? throw new ArgumentNullException(nameof(create));
        _parse = parse;
    }

    public bool CanEditContent => _parse is not null;
    private ProfileStore<T> Store => _store();

    public void Reload() => Store.Reload();
    public ProfileSelection Inspect() => Store.Inspect();
    public ProfileInfo Create(string name, string? content = null) =>
        Store.Create(name, content is not null && _parse is not null ? _parse(content) : _create());
    public ProfileInfo Rename(Guid id, string name) => Store.Rename(id, name);
    public ProfileInfo Duplicate(Guid id, string name) => Store.Duplicate(id, name);
    public void Remove(Guid id) => Store.Remove(id);
    public void SetDefault(Guid? id) => Store.SetDefault(id);
    public void SetLastActive(Guid? id) => Store.SetLastActive(id);
    public IProfileDraft BeginDraft(Guid id) => new Draft(this, Store.BeginDraft(id));
    public byte[] Export(Guid id) => Store.Export(id);
    public ProfileInfo Import(ReadOnlyMemory<byte> json, ProfileImportMode mode = ProfileImportMode.RejectConflicts, string? name = null) =>
        Store.Import(json, mode, name);

    private sealed class Draft(ProfileLibrary<T> owner, ProfileStore<T>.Draft draft) : IProfileDraft
    {
        public Guid Id => draft.Id;
        public string Content
        {
            get => owner._describe(draft.Value);
            set => draft.Value = (owner._parse ?? throw new InvalidOperationException("Obsah tohoto profilu se upravuje v modulu."))(value);
        }
        public bool IsDirty => draft.IsDirty;
        public void Save() => draft.Save();
        public void Discard() => draft.Discard();
    }
}
