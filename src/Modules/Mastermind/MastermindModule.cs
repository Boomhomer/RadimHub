using RadimHub.Contracts;

namespace RadimHub.Mastermind;

public sealed class MastermindModule(Func<IDisposable>? enterWriter = null) : IModule, IModuleWorkspaceClose
{
    public const string Id = "Mastermind";
    private Workspace? workspace;
    private HubTheme theme;
    private bool frozen;
    public ModuleInfo Info { get; } = new(Id, Id, "Tvorba a úprava myšlenkových map.", "◇",
        ComponentVersion.Of(typeof(MastermindModule)), ModuleApi.Version);
    public UserControl Screen => workspace ?? throw new InvalidOperationException();

    public void Initialize(ModuleContext context)
    {
        workspace ??= new(context.DataDirectory, enterWriter, frozen);
        ApplyTheme(theme);
    }

    public void ApplyTheme(HubTheme value)
    {
        theme = value;
        workspace?.Theme(value == HubTheme.Dark);
    }

    public bool HasUnsavedChanges => workspace is { HasUnsavedChanges: true };

    public bool SaveForAppClose() => workspace is null || workspace.SaveForAppClose();

    public void DiscardForAppClose() => workspace?.DiscardForAppClose();

    public Task<string?> PrepareCloseAsync() => Task.FromResult(workspace?.PrepareClose() == false
        ? "Mastermind má neuložené změny." : null);

    public Task ShutdownAsync(CancellationToken cancellationToken)
    {
        workspace?.WriteDraft();
        return Task.CompletedTask;
    }

    public IDisposable? TryFreezeForRestore()
    {
        if (frozen || workspace?.TryFreeze() == false) return null;
        frozen = true;
        return new RestoreFreeze(this);
    }

    private sealed class RestoreFreeze(MastermindModule module) : IDisposable
    {
        public void Dispose()
        {
            module.frozen = false;
            module.workspace?.Thaw();
        }
    }

    public Task CloseAsync() { Dispose(); return Task.CompletedTask; }
    public void Dispose() { workspace?.Dispose(); workspace = null; }
}
