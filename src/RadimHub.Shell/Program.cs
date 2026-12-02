using Microsoft.VisualBasic.ApplicationServices;
using RadimHub.Core;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Modules.ImageConverter;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.Modules.Kalendar;

namespace RadimHub.Shell;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        new ShellApplication().Run(Environment.GetCommandLineArgs()[1..]);
    }

    private sealed class ShellApplication : WindowsFormsApplicationBase
    {
        public ShellApplication()
        {
            IsSingleInstance = true;
        }

        protected override void OnCreateMainForm()
        {
            var tasks = new TaskService();
            var paths = new HubPaths();
            var host = new ModuleHost([new RozcestnikModule(), new ImageConverterModule(), new XmlFeedExplorerModule(), new KalendarModule()], paths, tasks);
            MainForm = new MainForm(host, tasks, new ShellSettingsStore(paths.ShellDirectory));
        }

        protected override void OnStartupNextInstance(StartupNextInstanceEventArgs e)
        {
            if (MainForm is { IsDisposed: false } window)
            {
                if (window.WindowState == FormWindowState.Minimized)
                    window.WindowState = FormWindowState.Normal;
                window.Show();
            }
            base.OnStartupNextInstance(e);
        }
    }
}
