using RadimHub.Contracts;

namespace RadimHub.Mastermind;

public sealed class MastermindModule : IModule, IModuleWorkspaceClose
{
    private Workspace? workspace;
    private HubTheme theme;
    public ModuleInfo Info { get; } = new("Mastermind", "Mastermind", "Tvorba a úprava myšlenkových map.", "◇",
        ComponentVersion.Of(typeof(MastermindModule)), ModuleApi.Version);
    public UserControl Screen => workspace ?? throw new InvalidOperationException();

    public void Initialize(ModuleContext context)
    {
        workspace ??= new(context.DataDirectory);
        ApplyTheme(theme);
    }

    public void ApplyTheme(HubTheme value)
    {
        theme = value;
        workspace?.Theme(value == HubTheme.Dark);
    }

    public Task<string?> PrepareCloseAsync() => Task.FromResult(workspace?.PrepareClose() == false
        ? "Mastermind má neuložené změny." : null);

    public Task ShutdownAsync(CancellationToken cancellationToken)
    {
        workspace?.WriteDraft();
        return Task.CompletedTask;
    }

    public Task CloseAsync() { Dispose(); return Task.CompletedTask; }
    public void Dispose() { workspace?.Dispose(); workspace = null; }
}
