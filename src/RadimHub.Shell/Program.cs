using Microsoft.VisualBasic.ApplicationServices;
using RadimHub.Core;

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
        private ShellComposition? _composition;

        public ShellApplication()
        {
            IsSingleInstance = true;
        }

        protected override bool OnStartup(StartupEventArgs e)
        {
            // SPB-07E.3: the startup recovery runs before any editor, profile library or settings store exists.
            try { _composition = ShellComposition.Start(_paths); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                MessageBox.Show("Blocked · místní stav obnovy nelze bezpečně otevřít. RadimHub neotevřel žádné editory.",
                    "Zotavení RadimHubu", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            if (!_composition.CanOpenEditors)
            {
                MessageBox.Show(_composition.StartupMessage, "Zotavení RadimHubu", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _composition.Tasks.Dispose();
                return false;
            }
            return base.OnStartup(e);
        }

        protected override void OnCreateMainForm()
        {
            var composition = _composition ?? throw new InvalidOperationException("Chybí produkční kompozice Shellu.");
            var form = new MainForm(composition.CreateHost(), composition.Tasks, composition.CreateSettingsStore(), null,
                HubComponents.Families(composition.ImageConverter));
            if (composition.StartupMessage is { } message)
                form.Shown += (_, _) => MessageBox.Show(form, message, "Zotavení RadimHubu", MessageBoxButtons.OK, MessageBoxIcon.Information);
            MainForm = form;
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
