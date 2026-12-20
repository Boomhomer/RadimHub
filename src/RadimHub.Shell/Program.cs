using Microsoft.VisualBasic.ApplicationServices;
using RadimHub.Core;
using RadimHub.Modules.Rozcestnik;

#if MM01_CANDIDATE
[assembly: System.Runtime.InteropServices.Guid("142ea890-5211-4af7-896b-21bd21da5a35")]
#endif

namespace RadimHub.Shell;

internal static class Program
{
    // Managed acceptance hosts may provide a synthetic data root before Main runs.
    internal const string IsolatedDataRoot = "RadimHub.IsolatedDataRoot";

    [STAThread]
    private static void Main()
    {
#if CAL_EVT_CANDIDATE
        if (!CalendarCandidate.Configure()) { Environment.ExitCode = 64; return; }
#endif
#if PRISM_PC_CANDIDATE
        if (!PrismCandidate.Configure()) { Environment.ExitCode = 64; return; }
#endif
#if MM_DS_CANDIDATE
        if (!MastermindDsCandidate.Configure()) { Environment.ExitCode = 64; return; }
#endif
#if MM_NC_CANDIDATE
        if (!MastermindNcCandidate.Configure()) { Environment.ExitCode = 64; return; }
#endif
#if SINGULARITY_CANDIDATE
        if (!SingularityCandidate.Configure()) { Environment.ExitCode = 64; return; }
#endif
#if ARCHIVIST_CANDIDATE
        if (!ArchivistCandidate.Configure()) { Environment.ExitCode = 64; return; }
#endif
#if MM01_CANDIDATE
        AppContext.SetData(IsolatedDataRoot, new HubPaths(Path.Combine(AppContext.BaseDirectory, "..", "data")));
#endif
        ApplicationConfiguration.Initialize();
        string[] args = Environment.GetCommandLineArgs()[1..];
        // SPB-07E.4: a successor started after a committed restore claims the single instance only after its predecessor ended.
        if (!ShellRestart.WaitForPredecessor(ref args, TimeSpan.FromSeconds(60)))
        {
            MessageBox.Show("RadimNexus neověřil ukončení předchozího procesu po obnově. Spusťte RadimNexus znovu za chvíli.",
                "Restart RadimNexusu", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        var application = new ShellApplication();
        application.Run(args);
#if CAL_EVT_CANDIDATE
        CalendarCandidate.Release();
#endif
#if PRISM_PC_CANDIDATE
        PrismCandidate.Release();
#endif
#if MM_DS_CANDIDATE
        MastermindDsCandidate.Release();
#endif
#if MM_NC_CANDIDATE
        MastermindNcCandidate.Release();
#endif
#if SINGULARITY_CANDIDATE
        SingularityCandidate.Release();
#endif
#if ARCHIVIST_CANDIDATE
        ArchivistCandidate.Release();
#endif
        // The message loop has ended and the old Shell has closed without saving; only now may the successor start.
        if (application.RestartRequested && !ShellRestart.TryStartSuccessor())
        {
            MessageBox.Show(ShellRestart.StartFailureMessage, "Restart RadimNexusu", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            Environment.ExitCode = 1;
        }
    }

    private sealed class ShellApplication : WindowsFormsApplicationBase
    {
        private ShellComposition? _composition;
        private string? _isolatedRozcestnikFile;

        public ShellApplication()
        {
            IsSingleInstance = true;
        }

        public bool RestartRequested => _composition?.RestartRequested == true;

        protected override bool OnStartup(StartupEventArgs e)
        {
#if CAL_EVT_CANDIDATE
            if (!CalendarCandidate.Lock()) { Environment.ExitCode = 73; return false; }
#endif
#if PRISM_PC_CANDIDATE
            if (!PrismCandidate.Lock()) { Environment.ExitCode = 73; return false; }
#endif
#if MM_DS_CANDIDATE
            if (!MastermindDsCandidate.Lock()) { Environment.ExitCode = 73; return false; }
#endif
#if MM_NC_CANDIDATE
            if (!MastermindNcCandidate.Lock()) { Environment.ExitCode = 73; return false; }
#endif
#if SINGULARITY_CANDIDATE
            if (!SingularityCandidate.Lock()) { Environment.ExitCode = 73; return false; }
#endif
#if ARCHIVIST_CANDIDATE
            if (!ArchivistCandidate.Lock()) { Environment.ExitCode = 73; return false; }
#endif
            // SPB-07E.3: the startup recovery runs before any editor, profile library or settings store exists.
            try
            {
                var isolatedPaths = AppContext.GetData(IsolatedDataRoot) as HubPaths;
                var paths = isolatedPaths ?? new HubPaths();
                _isolatedRozcestnikFile = isolatedPaths is null ? null : Path.Combine(paths.ModuleDirectory("Rozcestnik"), "links.json");
                _composition = ShellComposition.Start(paths, _isolatedRozcestnikFile);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                var paths = AppContext.GetData(IsolatedDataRoot) as HubPaths ?? new HubPaths();
                MessageBox.Show(ShellComposition.UnusableRecoveryRootMessage(paths, error),
                    "Zotavení RadimNexusu", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            if (!_composition.CanOpenEditors)
            {
                MessageBox.Show(_composition.StartupMessage, "Zotavení RadimNexusu", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _composition.Tasks.Dispose();
                return false;
            }
            return base.OnStartup(e);
        }

        protected override void OnCreateMainForm()
        {
            var composition = _composition ?? throw new InvalidOperationException("Chybí produkční kompozice Shellu.");
            var form = composition.CreateShell(_isolatedRozcestnikFile is { } file
                ? new RozcestnikModule(composition.Lifecycle.EnterWriter, file)
                : null);
            if (_isolatedRozcestnikFile is null) form.LoginStartup = LoginStartup.CurrentUser();
            if (composition.StartupMessage is { } message)
            {
                form.RequireVisibleStartup();
                form.Shown += (_, _) => MessageBox.Show(form, message, "Zotavení RadimNexusu", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
#if CAL_EVT_CANDIDATE
            form.Text += " · CAL-EVT · izolovaný profil";
#endif
#if MM01_CANDIDATE
            form.Text += " · Mastermind · izolovaný profil";
#endif
#if PRISM_PC_CANDIDATE
            form.Text += " · PRISM-PC · izolovaný profil";
#endif
#if MM_DS_CANDIDATE
            form.Text += " · MM-DS · izolovaný profil";
#endif
#if MM_NC_CANDIDATE
            form.Text += " · MM-NC · izolovaný profil";
#endif
#if ARCHIVIST_CANDIDATE
            form.Text += " · Archivist AR-09-REVIEW-FIX · izolovaný profil";
#endif
            MainForm = form;
        }

        protected override void OnStartupNextInstance(StartupNextInstanceEventArgs e)
        {
            e.BringToForeground = false;
            if (MainForm is MainForm window) window.RestoreWindow();
            base.OnStartupNextInstance(e);
        }
    }
}
