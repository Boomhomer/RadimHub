using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Modules.ImageConverter;

namespace RadimHub.Shell;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        using var tasks = new TaskService();
        var paths = new HubPaths();
        // Explicit registration. No assembly discovery or runtime DLL replacement.
        using var host = new ModuleHost([new RozcestnikModule(), new ImageConverterModule()], paths, tasks);
        using var window = new MainForm(host, tasks, new ShellSettingsStore(paths.ShellDirectory));
        Application.Run(window);
    }
}
