using Microsoft.VisualBasic.ApplicationServices;
using RadimHub.Backup;
using RadimHub.Core;
using RadimHub.Integration;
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
        private readonly HubPaths _paths = new();

        public ShellApplication()
        {
            IsSingleInstance = true;
        }

        protected override bool OnStartup(StartupEventArgs e)
        {
            try { RecoveryStartup.CheckInactiveProduction(_paths); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                MessageBox.Show("Blocked · místní stav obnovy nelze bezpečně otevřít. RadimHub neotevřel žádné editory.",
                    "Zotavení RadimHubu", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            return base.OnStartup(e);
        }

        protected override void OnCreateMainForm()
        {
            var tasks = new TaskService();
            // One profile library shared by the module and the central profile management. The restore gate joins in SPB-07E.
            var imageConverter = new ImageConverterServices(_paths.ModuleDirectory(BackupComponentIds.ImageConverter));
            var host = new ModuleHost([new RozcestnikModule(), new ImageConverterModule(imageConverter), new XmlFeedExplorerModule(), new KalendarModule()], _paths, tasks);
            MainForm = new MainForm(host, tasks, new ShellSettingsStore(_paths.ShellDirectory), null, HubComponents.Families(imageConverter));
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
