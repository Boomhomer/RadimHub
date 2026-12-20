using System.Reflection;

namespace RadimHub.Contracts;

public enum HubTheme { Dark, Light }
public enum WorkState { Running, Completed, Canceled, Failed }
public sealed record ModuleInfo(string Id, string Name, string Description, string Icon, string Version, int ApiVersion);
public sealed record WorkInfo(Guid Id, string Name, string ModuleId, WorkState State, double? Progress, string? Error);
/// <summary>The final state of a tracked task in the words of its operation; see <see cref="ITaskService.StartTracked"/>.</summary>
public sealed record WorkResult(WorkState State, string Detail);
public interface ITaskService
{
    IReadOnlyList<WorkInfo> Snapshot { get; }
    Guid Start(string moduleId, string name, Func<CancellationToken, IProgress<double>, Task> operation);
    /// <summary>
    /// The operation itself says how it ended. Needed by work with a commit point: a cancellation that comes after it changes
    /// nothing, so the task is completed and not canceled. This default only translates the result for simple
    /// implementations; the Shell overrides it and keeps the state exactly as returned.
    /// </summary>
    Guid StartTracked(string moduleId, string name, Func<CancellationToken, IProgress<double>, Task<WorkResult>> operation) =>
        Start(moduleId, name, async (token, progress) =>
        {
            WorkResult result = await operation(token, progress).ConfigureAwait(false);
            if (result.State == WorkState.Canceled) throw new OperationCanceledException(result.Detail, token);
            if (result.State == WorkState.Failed) throw new InvalidOperationException(result.Detail);
        });
    bool Cancel(Guid id);
}
public sealed record ModuleContext(string DataDirectory, ITaskService Tasks, CancellationToken Lifetime);
public interface IModule : IDisposable
{
    ModuleInfo Info { get; }
    UserControl Screen { get; }
    void Initialize(ModuleContext context);
    void ApplyTheme(HubTheme theme);
    Task ShutdownAsync(CancellationToken cancellationToken);
}
public interface IModuleActivationSource
{
    event EventHandler? ActivationRequested;
}
/// <summary>
/// Optional (RH-066 RN-02.1): a module whose open working context can be closed from its Shell tab. The module object,
/// its services, registrations and restore support stay alive; only the working context ends. Both members run on the UI
/// thread, and the host never calls them while a task of the module is running.
/// </summary>
public interface IModuleWorkspaceClose
{
    /// <summary>
    /// Prepares the close with the module's own safe mechanism, for example saving a draft or refusing while a dialog holds
    /// work. Returns null when the workspace may close, otherwise the reason it stays open; a refusal changes nothing.
    /// </summary>
    Task<string?> PrepareCloseAsync();
    /// <summary>
    /// Closes the prepared working context: stops the work bound to the screen and releases the screen when the module can
    /// create it again. The next <see cref="IModule.Initialize"/> opens a fresh context.
    /// </summary>
    Task CloseAsync();
}
public static class ModuleApi { public const int Version = 1; }
public static class ComponentVersion
{
    public static string Of(Type type) => type.Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];
}
public sealed record ThemeColors(Color Background, Color Surface, Color Text, Color Muted, Color Accent)
{
    public static ThemeColors For(HubTheme theme) => theme == HubTheme.Dark
        ? new(Color.FromArgb(23,42,59), Color.FromArgb(38,68,90), Color.FromArgb(242,245,247), Color.FromArgb(169,193,208), Color.FromArgb(33,183,170))
        : new(Color.FromArgb(235,244,247), Color.White, Color.FromArgb(23,42,59), Color.FromArgb(74,104,120), Color.FromArgb(18,137,129));
}
