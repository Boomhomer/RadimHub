using Microsoft.VisualBasic.ApplicationServices;
using RadimHub.Core;

namespace RadimHub.Shell;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        string[] args = Environment.GetCommandLineArgs()[1..];
        // SPB-07E.4: a successor started after a committed restore claims the single instance only after its predecessor ended.
        if (!ShellRestart.WaitForPredecessor(ref args, TimeSpan.FromSeconds(60)))
        {
            MessageBox.Show("Předchozí okno RadimHubu se po obnově dat stále ukončuje. Spusťte RadimHub znovu za chvíli.",
                "Restart RadimHubu", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        var application = new ShellApplication();
        application.Run(args);
        // The message loop has ended and the old Shell has closed without saving; only now may the successor start.
        if (application.RestartRequested) ShellRestart.StartSuccessor();
    }

    private sealed class ShellApplication : WindowsFormsApplicationBase
    {
        private readonly HubPaths _paths = new();
        private ShellComposition? _composition;

        public ShellApplication()
        {
            IsSingleInstance = true;
        }

        public bool RestartRequested => _composition?.RestartRequested == true;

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
            var form = composition.CreateShell();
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
