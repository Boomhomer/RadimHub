using System.Reflection;

namespace RadimHub.Contracts;

public enum HubTheme { Dark, Light }
public enum WorkState { Running, Completed, Canceled, Failed }
public sealed record ModuleInfo(string Id, string Name, string Description, string Icon, string Version, int ApiVersion);
public sealed record WorkInfo(Guid Id, string Name, string ModuleId, WorkState State, double? Progress, string? Error);
public interface ITaskService
{
    IReadOnlyList<WorkInfo> Snapshot { get; }
    Guid Start(string moduleId, string name, Func<CancellationToken, IProgress<double>, Task> operation);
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
