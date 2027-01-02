using System.Diagnostics;
using System.Text;
using System.Text.Json;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Shell;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Modules.ImageConverter;

// Both WinForms executable projects generate an internal ApplicationConfiguration.
#pragma warning disable CS0436
internal static class Program
{
    private static int _passed, _failed;
    // --only "a|b" runs only tests whose name contains one of the parts (targeted regression runs).
    private static string[]? _only;
    [STAThread]
    private static int Main(string[] args)
    {
        if (args is ["--backup-v2-lab", var scenario])
        {
            ApplicationConfiguration.Initialize();
            return BackupLab.Run(scenario);
        }
        // A short-lived process of this program, the predecessor of the SPB-07E.4 restart test.
        if (args is ["--sleep", var milliseconds]) { Thread.Sleep(int.Parse(milliseconds, System.Globalization.CultureInfo.InvariantCulture)); return 0; }
        int only = Array.IndexOf(args, "--only");
        if (only >= 0)
        {
            _only = args[only + 1].Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            args = [.. args[..only], .. args[(only + 2)..]];
        }
        if (args is ["--harvester-trial", _, ..]) return HarvesterTrial.Run(args[1], args.Length > 2 ? args[2] : null);
        if (args.Length == 3 && args[0] == "--xml-catalog-apply-kill")
        {
            XmlRestorePlanTests.CatalogApplyChild(args[1], args[2]);
            return 2;
        }
        if (args.Length == 3 && args[0] == "--xml-catalog-rollback-kill")
        {
            XmlRestorePlanTests.CatalogRollbackChild(args[1], args[2]);
            return 2;
        }
        if (args.Length == 3 && args[0] == "--xml-file-rollback-kill")
        {
            XmlRestorePlanTests.FileRollbackChild(args[1], args[2]);
            return 2;
        }
        if (args.Length == 3 && args[0] == "--xml-catalog-publish-kill")
        {
            XmlRestorePlanTests.CatalogPublishChild(args[1], args[2]);
            return 2;
        }
        if (args.Length == 3 && args[0] == "--xml-workspace-publish-kill")
        {
            XmlRestorePlanTests.WorkspacePublishChild(args[1], args[2]);
            return 2;
        }
        if (args.Length == 3 && args[0] == "--xml-recovery-copy-kill")
            return XmlRestorePlanTests.RecoveryCopyChild(args[1], args[2]);
        if (args.Length == 2 && args[0] == "--hold-rozcestnik-lease")
            return RozcestnikIntegrationTests.HoldLease(args[1]);
        if (args.Length == 2 && args[0] == "--cleanup-failure")
        {
            ApplicationConfiguration.Initialize();
            Run("UI child: " + args[1], () => LifecycleTests.FailedCleanupChild(args[1]));
        }
        else if (args.Length == 2 && args[0] == "--fluent-tabs")
        {
            ApplicationConfiguration.Initialize();
            Run("Fluent settings tabs in both themes", () => ImageRedesignTests.FluentTabs(args[1]));
        }
        else if (args.SequenceEqual(["--preview-panel"]))
        {
            ApplicationConfiguration.Initialize();
            Run("Preview visibility, selection, preferred sizes, scale and restart", ImageRedesignTests.Adaptive);
        }
        else if (args.Length == 2 && args[0] == "--converter-workspace-release")
        {
            ApplicationConfiguration.Initialize();
            Run("Workspace layout, sorted multiselection, themes and About versions", () => FileListTests.VerifyWorkspace(args[1]));
        }
        else if (args.Length == 2 && args[0] == "--file-list")
        {
            ApplicationConfiguration.Initialize();
            Run("Virtual file list in both themes", () => FileListTests.Verify(args[1]));
        }
        else if (args.Contains("--ratio-split"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            int index = Array.IndexOf(args, "--screenshots");
            RatioSplitContainerTests.Register(Run, index >= 0 ? args[index + 1] : null);
        }
        else if (args.Contains("--fluent-controls"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            Run("Shared controls in both module themes", () => ModuleDesignTests.ControlSurfaces(args[1]));
            ImageRedesignTests.CheckControlLayout(Run);
        }
        else if (args.Contains("--fluent-combo"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            int index = Array.IndexOf(args, "--screenshots");
            FluentComboBoxTests.Register(Run, index >= 0 ? args[index + 1] : null);
        }
        else if (args.Contains("--image-final-captures"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            int index = Array.IndexOf(args, "--screenshots");
            if (index < 0) throw new ArgumentException("--screenshots directory is required");
            Run("E1: final live UI captures", () => ImageRedesignTests.FinalCaptures(args[index + 1]));
        }
        else if (args.Contains("--image-redesign"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            int index = Array.IndexOf(args, "--screenshots");
            ImageRedesignTests.Register(Run, index >= 0 ? args[index + 1] : null);
        }
        else if (args.Contains("--prism-conversion"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            PrismConversionTests.Register(Run);
        }
        else if (args.Contains("--prism-ice"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            int iceShots = Array.IndexOf(args, "--screenshots");
            IcePreviewUiTests.Register(Run, iceShots >= 0 ? args[iceShots + 1] : null);
            IceCropUiTests.Register(Run, iceShots >= 0 ? args[iceShots + 1] : null);
            IceNamingUiTests.Register(Run, iceShots >= 0 ? args[iceShots + 1] : null);
            IcePlanUiTests.Register(Run, iceShots >= 0 ? args[iceShots + 1] : null);
            IceUrlUiTests.Register(Run, iceShots >= 0 ? args[iceShots + 1] : null);
            IceWorklistUiTests.Register(Run, iceShots >= 0 ? args[iceShots + 1] : null);
            IceFilterUiTests.Register(Run, iceShots >= 0 ? args[iceShots + 1] : null);
            IceQualificationTests.Register(Run, iceShots >= 0 ? args[iceShots + 1] : null);
        }
        else if (args.Contains("--prism-icf-measure"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            IcfMeasureTests.Register(Run, null);
        }
        else if (args.Contains("--prism-icf-security"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            IcfSecurityTests.Register(Run);
        }
        else if (args.Contains("--prism-shell-live"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            IceShellLiveTests.Register(Run);
        }
        else if (args.Contains("--prism-icd"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            IcdPrismTests.Register(Run);
            int icdShots = Array.IndexOf(args, "--screenshots");
            if (args.Contains("--ui")) IcdPanelTests.Register(Run, icdShots >= 0 ? args[icdShots + 1] : null);
        }
        else if (args.Contains("--prism-icc"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            IccPrismTests.Register(Run);
            int iccShots = Array.IndexOf(args, "--screenshots");
            if (args.Contains("--ui")) IccPanelTests.Register(Run, iccShots >= 0 ? args[iccShots + 1] : null);
        }
        else if (args.Contains("--prism-pipeline"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            int index = Array.IndexOf(args, "--screenshots");
            PrismPipelineTests.Register(Run, index >= 0 ? args[index + 1] : null);
        }
        else if (args.Contains("--image-batch-retry"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            ImageBatchRetryTests.Register(Run);
        }
        else if (args.Contains("--csv-excel-probe"))
        {
            Run("E1a: guarded CSV export and private Excel arithmetic comparison", ExcelCsvProbe.Run);
        }
        else if (args.Contains("--image-batch-layout"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            Run("D2: minimum workspace layout", ImageBatchUiTests.MinimumLayout);
        }
        else if (args.Contains("--image-batch-ui"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            int index = Array.IndexOf(args, "--screenshots");
            ImageBatchUiTests.Register(Run, index >= 0 ? args[index + 1] : null);
        }
        else if (args.Contains("--image-workspace"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            int index = Array.IndexOf(args, "--screenshots");
            ImageWorkspaceTests.Register(Run, index >= 0 ? args[index + 1] : null);
        }
        else if (args.Contains("--settings-xml-lifecycle"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            Control.CheckForIllegalCrossThreadCalls = true;
            using var context = new ApplicationContext();
            void BeginLifecycle(object? sender, EventArgs e)
            {
                Application.Idle -= BeginLifecycle;
                int shots = Array.IndexOf(args, "--screenshots");
                try
                {
                    if (!args.Contains("--open-only")) XmlRestorePlanTests.RegisterLifecycle(Run);
                    XmlRestorePlanTests.RegisterOpen(Run, shots >= 0 ? Path.GetFullPath(args[shots + 1]) : null);
                }
                finally { context.ExitThread(); }
            }
            Application.Idle += BeginLifecycle;
            Application.Run(context);
        }
        else if (args is ["--prism-pc-bench"])
        {
            PrismPcBench.Run();
            return 0;
        }
        else if (args is ["--pathfinder-published", var pathfinderExecutable, var pathfinderEvidence])
        {
            XmlRestorePlanTests.RegisterPathfinderPublished(Run, pathfinderExecutable, pathfinderEvidence);
        }
        else if (args is ["--prism-published", var prismExecutable, var prismEvidence])
        {
            XmlRestorePlanTests.RegisterPrismPublished(Run, prismExecutable, prismEvidence);
        }
        else if (args is ["--archivist-published", var arLauncher, var arEvidence])
        {
            ArchivistTests.RegisterPublished(Run, arLauncher, arEvidence);
        }
        else if (args is ["--mastermind-published", var mmExecutable, var mmEvidence])
        {
            XmlRestorePlanTests.RegisterMastermindPublished(Run, mmExecutable, mmEvidence);
        }
        else if (args is ["--settings-published", var shellExecutable, var evidenceRoot])
        {
            XmlRestorePlanTests.RegisterPublishedAcceptance(Run, shellExecutable, evidenceRoot);
        }
        else if (args.Contains("--settings-composition"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            Control.CheckForIllegalCrossThreadCalls = true;
            using var context = new ApplicationContext();
            void BeginComposition(object? sender, EventArgs e)
            {
                Application.Idle -= BeginComposition;
                try
                {
                    XmlRestorePlanTests.RegisterComposition(Run);
                    int shots = Array.IndexOf(args, "--screenshots");
                    XmlRestorePlanTests.RegisterRestore(Run, Environment.ProcessPath!, shots >= 0 ? Path.GetFullPath(args[shots + 1]) : null);
                    XmlRestorePlanTests.RegisterBackups(Run);
                }
                finally { context.ExitThread(); }
            }
            Application.Idle += BeginComposition;
            Application.Run(context);
        }
        else if (args.Contains("--module-layout-f11") || args.Contains("--rozcestnik-group-spacing") || args.Contains("--xml-feed-explorer-f1"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            Control.CheckForIllegalCrossThreadCalls = true;
            using var context = new ApplicationContext();
            void BeginTests(object? sender, EventArgs e)
            {
                Application.Idle -= BeginTests;
                try
                {
                    if (args.Contains("--module-layout-f11")) ModuleLayoutTests.Register(Run);
                    else if (args.Contains("--rozcestnik-group-spacing"))
                        Run("Rozcestnik: group management button fits above navigation", ModuleLayoutTests.GroupSpacing);
                    else XmlFeedExplorerTests.Register(Run);
                }
                finally { context.ExitThread(); }
            }
            Application.Idle += BeginTests;
            Application.Run(context);
        }
        else if (args.Contains("--module-design"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            int index = Array.IndexOf(args, "--screenshots");
            ModuleDesignTests.Register(Run, ui: false);
            ModuleDesignTests.Register(Run, ui: true, index >= 0 ? args[index + 1] : null);
        }
        else if (args.Contains("--branding-packaged"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            Run("UI child: embedded branding without source assets", BrandingTests.PackagedChild);
        }
        else if (args.Contains("--branding"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            int index = Array.IndexOf(args, "--screenshots");
            BrandingTests.Register(Run, ui: false);
            BrandingTests.Register(Run, ui: true, index >= 0 ? args[index + 1] : null);
        }
        else if (args.Contains("--singularity"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            int index = Array.IndexOf(args, "--screenshots");
            SingularityTests.Register(Run, index >= 0 ? Path.GetFullPath(args[index + 1]) : null);
        }
        else if (args.Contains("--harvester-browser")) HarvesterBrowserTests.Register(Run);
        else if (args.Contains("--harvester"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            int index = Array.IndexOf(args, "--screenshots");
            HarvesterWindowTests.Register(Run, index >= 0 ? Path.GetFullPath(args[index + 1]) : null);
        }
        else if (args.Contains("--scribe"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            int index = Array.IndexOf(args, "--screenshots");
            ScribeTests.Register(Run, index >= 0 ? Path.GetFullPath(args[index + 1]) : null);
        }
        else if (args.Contains("--archivist"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            int index = Array.IndexOf(args, "--screenshots"), volume = Array.IndexOf(args, "--volume");
            ArchivistTests.Register(Run, index >= 0 ? Path.GetFullPath(args[index + 1]) : null, volume >= 0 ? Path.GetFullPath(args[volume + 1]) : null);
        }
        else if (args.Contains("--cookbook"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            int index = Array.IndexOf(args, "--screenshots");
            CookbookTests.Register(Run, index >= 0 ? Path.GetFullPath(args[index + 1]) : null);
        }
        else if (args is ["--memoir-052"])
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            Memoir052Tests.Register(Run);
        }
        else if (args is ["--memoir-050", ..])
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            int shotIdx = Array.IndexOf(args, "--screenshots");
            string? shotDir = shotIdx >= 0 && shotIdx + 1 < args.Length ? Path.GetFullPath(args[shotIdx + 1]) : null;
            Run("Memoir 0.5.0: Štítky, oblíbené, interní/zpětné odkazy, šablony, historie verzí a archiv/koš", Memoir050Tests.RunKnowledgeModelAndLifecycle);
            Run("Memoir 0.5.0: Český Markdown round-trip, bezpečnost, vektorový PDF export a Backup V2 payload 4", Memoir050Tests.RunMarkdownPdfAndBackupV4);
            Run("Memoir 0.5.0: UI navigace, zpětné odkazy, pruh štítků/archivu a vizuální snímky", () => Memoir050Tests.RunUiNavigationAndScreenshots(shotDir));
        }
        else if (args.Contains("--memoir"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            int index = Array.IndexOf(args, "--screenshots");
            RadimNexusTests.RegisterMemoirShell(Run, index >= 0 ? Path.GetFullPath(args[index + 1]) : null);
            RadimNexusTests.RegisterMemoir(Run, index >= 0 ? Path.GetFullPath(args[index + 1]) : null);
        }
        else if (args.Contains("--settings-modernization"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            int index = Array.IndexOf(args, "--screenshots");
            RadimNexusTests.RegisterSettingsModernization(Run, index >= 0 ? Path.GetFullPath(args[index + 1]) : null);
        }
        else if (args.Contains("--radimnexus"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            int index = Array.IndexOf(args, "--screenshots");
            RadimNexusTests.Register(Run, ui: false);
            RadimNexusTests.Register(Run, ui: true, index >= 0 ? args[index + 1] : null);
        }
        else if (args.Contains("--rozcestnik-dialogs"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            Run("UI child: Rozcestnik dialogs and menus", RozcestnikThemeTests.Dialogs);
        }
        else if (args.Contains("--rozcestnik-cards"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            Application.EnableVisualStyles();
            string directory = args[Array.IndexOf(args, "--rozcestnik-cards") + 1];
            Run("Rozcestník card captures", () => RozcestnikPerformanceTests.CaptureCards(directory));
        }
        else if (args.Contains("--rozcestnik-perf"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            RozcestnikPerformanceTests.Register(Run);
        }
        else if (args.Contains("--rozcestnik-theme"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            int index = Array.IndexOf(args, "--screenshots");
            RozcestnikThemeTests.Register(Run, index >= 0 ? args[index + 1] : null);
            RozcestnikCardTests.Register(Run);
        }
        else if (args.Contains("--pathfinder-pfd"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            Run("PF-D: otevření síťového cíle mimo UI vlákno", RadimNexusTests.PathfinderPfDOpen);
        }
        else if (args.Contains("--pathfinder-pfc"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            int index = Array.IndexOf(args, "--screenshots");
            string? shots = index >= 0 ? args[index + 1] : null;
            Run("PF-C: dostupnost skutečných cílů", RadimNexusTests.PathfinderPfCRealProbe);
            Run("PF-C: cache, timeout a ukončení dostupnosti", RadimNexusTests.PathfinderPfCProvider);
            Run("PF-C: dostupnost v UI", RadimNexusTests.PathfinderPfCUi);
            Run("PF-C: ikony formátů", () => RadimNexusTests.PathfinderPfCIcons(shots));
            Run("PF-C: vizuální kontrola a vykreslování", () => RadimNexusTests.PathfinderPfCVisual(shots));
        }
        else if (args.Contains("--pathfinder-pfb"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            int index = Array.IndexOf(args, "--screenshots");
            Run("PF-B: pořadí, výběr a hromadné akce", () => RadimNexusTests.PathfinderPfB(index >= 0 ? args[index + 1] : null));
        }
        else if (args.Contains("--settings-shell"))
        {
            ApplicationConfiguration.Initialize();
            ShellComponentTests.Register(Run);
        }
        else if (args.Contains("--settings-rozcestnik-b31"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            int index = Array.IndexOf(args, "--screenshots");
            RozcestnikIncompleteTests.Register(Run, index >= 0 ? args[index + 1] : null);
        }
        else if (args.Contains("--settings-rozcestnik"))
        {
            ApplicationConfiguration.Initialize();
            RozcestnikTransferTests.Register(Run);
        }
        else if (args.Contains("--settings-imageconverter"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            ImageConverterSettingsTests.Register(Run);
            int index = Array.IndexOf(args, "--screenshots");
            ImageConverterProfileTests.Register(Run, index >= 0 ? args[index + 1] : null);
            ImageConverterTransferTests.Register(Run);
            ImageConverterCentralTests.Register(Run, index >= 0 ? args[index + 1] : null);
        }
        else if (args.Contains("--settings-xml-export"))
        {
            XmlBackupExportTests.Register(Run);
        }
        else if (args.Contains("--settings-xml-catalog-apply"))
        {
            XmlRestorePlanTests.RegisterCatalogApplication(Run);
        }
        else if (args.Contains("--settings-xml-catalog-rollback"))
        {
            XmlRestorePlanTests.RegisterCatalogRollback(Run);
        }
        else if (args.Contains("--settings-xml-file-rollback"))
        {
            XmlRestorePlanTests.RegisterFileRollback(Run);
        }
        else if (args.Contains("--settings-xml-catalog-publish"))
        {
            XmlRestorePlanTests.RegisterCatalogPublication(Run);
        }
        else if (args.Contains("--settings-xml-workspace-apply"))
        {
            XmlRestorePlanTests.RegisterWorkspaceApplication(Run);
        }
        else if (args.Contains("--settings-xml-qualification"))
        {
            XmlRestorePlanTests.RegisterQualification(Run, args);
        }
        else if (args.Contains("--settings-xml-live-validation"))
        {
            XmlRestorePlanTests.RegisterLiveValidation(Run);
        }
        else if (args.Contains("--settings-xml-restore"))
        {
            XmlRestoreIdentityTests.Register(Run);
            XmlRestoreMergeTests.Register(Run);
            XmlRestoreReplaceTests.Register(Run);
            XmlRestoreWorkspaceTests.Register(Run);
            XmlRestorePlanTests.Register(Run);
        }
        else if (args.Contains("--settings-integration"))
        {
            ApplicationConfiguration.Initialize();
            SettingsIntegrationTests.Register(Run);
        }
        else if (args.Contains("--settings-ui"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            Control.CheckForIllegalCrossThreadCalls = true;
            int index = Array.IndexOf(args, "--screenshots");
            using var context = new ApplicationContext();
            void BeginSettingsUi(object? sender, EventArgs e)
            {
                Application.Idle -= BeginSettingsUi;
                try
                {
                    string? screenshots = index >= 0 ? args[index + 1] : null;
                    // SPB-V2-CLEANUP: --settings-backup-ui covered the V1 pages; the V2 layout is checked by --backup-v2-lab live-visual.
                    ShellUiTests.RegisterSettings(Run, screenshots);
                }
                finally { context.ExitThread(); }
            }
            Application.Idle += BeginSettingsUi;
            Application.Run(context);
        }
        else if (args.Contains("--shell-ui"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            int index = Array.IndexOf(args, "--screenshots");
            ShellUiTests.Register(Run, index >= 0 ? args[index + 1] : null);
        }
        else if (args.Contains("--review-ui"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            IntegrationReviewTests.Register(Run);
        }
        else if (args is ["--mastermind-clipboard"])
        {
            ApplicationConfiguration.Initialize();
            Run("Mastermind systémová schránka", MastermindTests.SystemClipboard);
        }
        else if (args is ["--mastermind-performance", var perfFolder])
        {
            ApplicationConfiguration.Initialize();
            Run("Mastermind výkon 200 uzlů", () => MastermindTests.Performance(perfFolder));
        }
        else if (args is ["--mastermind-qualify", var qualifyFolder])
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            Run("Mastermind MM-GO-07 kvalifikace a artefakty", () => MastermindTests.Qualify(qualifyFolder));
        }
        else if (args is ["--mastermind-model"])
        {
            Run("Mastermind model", MastermindTests.Model);
        }
        else if (args is ["--mastermind-nc"])
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            Run("Mastermind MM-NC-01 podtitulek, štítky, stav, průběh a vlastní pole", MastermindNodeContentTests.RunBlock01);
            Run("Mastermind MM-NC-02 formátované poznámky", MastermindNodeContentTests.RunBlock02);
            Run("Mastermind MM-NC-03 interní odkazy", MastermindNodeContentTests.RunBlock03);
            Run("Mastermind MM-NC-04 vložené přílohy a Backup V2", MastermindNodeContentTests.RunBlock04);
            Run("Mastermind MM-NC-05 režimy zobrazení a geometrie", MastermindNodeContentTests.RunBlock05);
            Run("Mastermind MM-NC-REVIEW regrese (NC-R01 až NC-R04)", MastermindNodeContentTests.RunReviewRegressions);
        }
        else if (args is ["--icon-catalog"])
        {
            Run("Katalog ikon IK-B tabulka a ID", IconCatalogTests.Table);
            Run("Katalog ikon IK-B shoda se schválenými daty", IconCatalogTests.MatchesApprovedData);
            Run("Katalog ikon IK-B převod path data", IconCatalogTests.PathData);
            Run("Katalog ikon IK-B vykreslení, velikosti a barvy", IconCatalogTests.Rendering);
            Run("Katalog ikon IK-B vysoký kontrast", IconCatalogTests.HighContrast);
            Run("Katalog ikon IK-B shoda 48 ikon s Mastermindem", IconCatalogTests.MatchesMastermind);
            Run("Katalog ikon IK-B GDI+ proti Skia", IconCatalogTests.GdiMatchesSkia);
        }
        else if (args is ["--icon-catalog-review", var iconSheets, var iconSvg])
            return IconCatalogTests.WriteReview(iconSheets, iconSvg);
        else if (args is ["--mastermind-gs"])
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            Run("Mastermind MM-GS-01 ikony, PNG import, v6 a export", MastermindGraphicsStylesTests.RunBlock01Icons);
            Run("Mastermind MM-GS-02 motivy, palety, presety a balíček stylů", MastermindGraphicsStylesTests.RunBlock02ThemesPalettesPresets);
            Run("Mastermind MM-GS-03 dědění stylů, přesun větví, Undo/Redo a v5 kompatibilita", MastermindGraphicsStylesTests.RunBlock03StyleInheritanceAndCompat);
            Run("Mastermind MM-GS-04 šablony a plovoucí paleta", MastermindGraphicsStylesTests.RunBlock04TemplatesAndFloatingPalette);
            Run("Mastermind MM-GS-05 Backup V2 s ikonami/šablonami a 200-uzlový výkon", MastermindGraphicsStylesTests.RunBlock05BackupAndPerformance);
        }
        else if (args.Length >= 1 && args[0] == "--mastermind-gs-rf")
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            Run("MM-RV-01 zachování lokálních stylů při změně motivu", MastermindReviewFixTests.RunRv01PreserveLocalStyles);
            Run("MM-RV-02 integrita knihovny ikon (128/129, duplicita, rollback, Backup V2)", MastermindReviewFixTests.RunRv02IconStoreIntegrityAndBackup);
            Run("MM-RV-03 migrace dědění starších v5 map", MastermindReviewFixTests.RunRv03LegacyV5InheritanceMigration);
            Run("MM-RV-04 a MM-RV-05 vlastní palety/presety a smíšený výběr", MastermindReviewFixTests.RunRv04AndRv05CustomStylesAndMixedSelection);
            int capIdx = Array.IndexOf(args, "--screenshots");
            if (capIdx >= 0 && capIdx + 1 < args.Length)
                Run("MM-RV-06 vizuální snímky editoru (Light/Dark, 1280x860 & 840x600)", () => MastermindReviewFixTests.CaptureVisualEvidence(args[capIdx + 1]));
        }
        else if (args is ["--mastermind-dm", ..])
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            int shots = Array.IndexOf(args, "--screenshots");
            Run("Mastermind MM-DM-01 více otevřených map", MastermindDocumentTests.Sessions);
            Run("Mastermind MM-DM-02 ukládání, konflikt a zotavení", MastermindDocumentTests.SavingAndRecovery);
            Run("Mastermind MM-DM-03 převod knihovny, skupiny a štítky", MastermindDocumentTests.Catalogue);
            Run("Mastermind MM-DM-03 hledání a miniatury", MastermindDocumentTests.SearchAndThumbnails);
            Run("Mastermind MM-DM-04 archiv, koš, kopie a odkazy", MastermindDocumentTests.Documents);
            Run("Mastermind MM-DM-03 dialog knihovny", () => MastermindDocumentTests.Dialog(shots >= 0 && shots + 1 < args.Length ? args[shots + 1] : null));
            Run("Mastermind MM-DM-05 Backup V2", MastermindDocumentTests.Backup);
            Run("Mastermind MM-DM-06 psaní v inspektoru při ukládání kopie", MastermindDocumentTests.TypingDuringDraft);
            Run("Mastermind MM-DM-07 nabídky nástrojové lišty", MastermindDocumentTests.ToolbarMenus);
        }
        else if (args is ["--mastermind-dx", ..])
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            string? shots = args is [_, "--screenshots", var dxFolder] ? Directory.CreateDirectory(dxFolder).FullName : null;
            Run("Mastermind MM-DX ikony lišty", MastermindExchangeTests.Icons);
            Run("Mastermind MM-DX výměna tam a zpět", MastermindExchangeTests.RoundTrips);
            Run("Mastermind MM-DX cizí a vadné soubory", MastermindExchangeTests.ForeignFiles);
            Run("Mastermind MM-DX zápis a čtení souborů", MastermindExchangeTests.Files);
            Run("Mastermind MM-DX SVG", () => MastermindExchangeTests.Svg(shots));
            Run("Mastermind MM-DX rozdělení na strany", MastermindExchangeTests.Pages);
            Run("Mastermind MM-DX import do nové mapy", MastermindExchangeTests.Import);
            Run("Mastermind MM-DX dialogy importu a tisku", () => MastermindExchangeTests.Dialogs(shots));
        }
        else if (args is ["--plat-sb1"])
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            PlatformSbTests.RegisterSb1(Run);
        }
        else if (args is ["--plat-sb2"])
        {
            PlatformSb2Tests.RegisterSb2(Run);
        }
        else if (args is ["--plat-sb2-child", var sb2Mode, var sb2Dir])
        {
            return PlatformSb2Tests.RunChildMode(sb2Mode, sb2Dir);
        }
        else if (args.Contains("--plat-sb3"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            int capIdx = Array.IndexOf(args, "--screenshots");
            PlatformSb3Tests.RegisterSb3(Run, capIdx >= 0 && capIdx + 1 < args.Length ? args[capIdx + 1] : null);
        }
        else if (args.Contains("--plat-sd1"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            int capIdx = Array.IndexOf(args, "--screenshots");
            PlatformSd1Tests.RegisterSd1(Run, capIdx >= 0 && capIdx + 1 < args.Length ? args[capIdx + 1] : null);
        }
        else if (args is ["--mastermind-gs-storage"])
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            Run("Mastermind MM-GS-RF-STORAGE (migrace 0.6.0, zpětná kompatibilita záloh, 63+128+32 Backup V2 round-trip, integrita)", BackupLab.RunMastermindStorageSuite);
        }
        else if (args is ["--mastermind-nc-qualify", var ncQualifyFolder])
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            Run("Mastermind MM-NC-06 kvalifikace, benchmark 200 uzlů a snímky", () => MastermindNodeContentQualify.Run(ncQualifyFolder));
        }
        else if (args is ["--mastermind-0101"])
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            Mastermind0101Tests.Register(Run);
        }
        else if (args is ["--mastermind-0100", ..])
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            int shotIdx = Array.IndexOf(args, "--screenshots");
            string? shotDir = shotIdx >= 0 && shotIdx + 1 < args.Length ? args[shotIdx + 1] : null;
            Run("Mastermind 0.10.0: Rodokmen, Vennův diagram, Soustředné kruhy a Koláčový graf", Mastermind0100Tests.RunLayoutsAndInteractions);
            Run("Mastermind 0.10.0: Formát .mmind v9, JSON v3, validace, 24 šablon a exporty", Mastermind0100Tests.RunStorageExchangeAndTemplates);
            Run("Mastermind 0.10.0: Kontextový inspektor, galerie a vizuální ověření UI", () => Mastermind0100Tests.RunUiAndScreenshots(shotDir));
        }
        else if (args is ["--mastermind-093", ..])
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            int shotIdx = Array.IndexOf(args, "--screenshots");
            string? shotDir = shotIdx >= 0 && shotIdx + 1 < args.Length ? args[shotIdx + 1] : null;
            Run("Mastermind 0.9.3: Filtr témat, focus větve a výkon 200 uzlů", Mastermind093Tests.RunFilterAndFocusBranch);
            Run("Mastermind 0.9.3: Vyčlenění větve do nové mapy, přímý proklik odkazu a tlačítko Zpět", Mastermind093Tests.RunExtractLinkAndBack);
            Run("Mastermind 0.9.3: Živá osnova, ovládání, Undo/Redo a vizuální ověření UI", () => Mastermind093Tests.RunOutlineAndUiScreenshots(shotDir));
        }
        else if (args is ["--mastermind-092", ..])
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            int shotIdx = Array.IndexOf(args, "--screenshots");
            string? shotDir = shotIdx >= 0 && shotIdx + 1 < args.Length ? args[shotIdx + 1] : null;
            Run("Mastermind 0.9.2: Bezpečný SVG parser, tvary, transformace a odmítnutí nebezpečných SVG", Mastermind092Tests.RunSafeSvgValidation);
            Run("Mastermind 0.9.2: SVG ikony a ilustrace, v8, schránka, šablony, Backup V2 a vektorový export", () => Mastermind092Tests.RunSvgIconsPicturesAndExport(shotDir));
            Run("Mastermind 0.9.2: Vektorové značky na tématech a UI galerie ikon", () => Mastermind092Tests.RunVectorBadgesAndUi(shotDir));
        }
        else if (args is ["--mastermind-091", ..])
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            int shotIdx = Array.IndexOf(args, "--screenshots");
            string? shotDir = shotIdx >= 0 && shotIdx + 1 < args.Length ? args[shotIdx + 1] : null;
            Run("Mastermind 0.9.1: 16 motivů, 14 palet, párování a 1 krok Zpět", () => Mastermind091Tests.RunThemesAndPalettes(shotDir));
            Run("Mastermind 0.9.1: Editor motivů s živým náhledem a přenos .mmstyle.json", () => Mastermind091Tests.RunThemeEditorAndTransfer(shotDir));
            Run("Mastermind 0.9.1: 20 šablon, kategorie galerie a vizuální ověření", () => Mastermind091Tests.RunTemplatesAndUi(shotDir));
        }
        else if (args is ["--mastermind-090", ..])
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            int shotIdx = Array.IndexOf(args, "--screenshots");
            string? shotDir = shotIdx >= 0 && shotIdx + 1 < args.Length ? args[shotIdx + 1] : null;
            Run("Mastermind 0.9.0 Blok A (v7, 9 tvarů, spojnice, pořadí, retry knihovny)", Mastermind090Tests.RunBlockA);
            Run("Mastermind 0.9.0 Blok B (Vývojový, řada, síť, tažení spojnic, zarovnání)", () => Mastermind090Tests.RunBlockB(shotDir));
            Run("Mastermind 0.9.0 Blok C (Matice, Cyklus, 13 struktur, 16 šablon, JSON v2/v1)", () => Mastermind090Tests.RunBlockC(shotDir));
            Run("Mastermind 0.9.0 Blok D (PNG/PDF/SVG export, tisk, 200 uzlů)", Mastermind090Tests.RunBlockD);
        }
        else if (args is ["--mastermind-ds"])
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            Run("Mastermind MM-DS minimapa", MastermindDiagramTests.RunMinimap);
            Run("Mastermind MM-DS Timeline", MastermindDiagramTests.RunTimeline);
            Run("Mastermind MM-DS Ishikawa", MastermindDiagramTests.RunIshikawa);
            Run("Mastermind MM-DS Radial", MastermindDiagramTests.RunRadial);
            Run("Mastermind MM-DS kombinované větve", MastermindDiagramTests.RunMixedBranches);
            Run("Mastermind MM-DS-REVIEW regrese", MastermindDiagramTests.RunReviewRegressions);
        }
        else if (args is ["--mastermind-ds-qualify", var dsQualifyFolder])
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            Run("Mastermind MM-DS-06 kvalifikace, benchmarky a snímky", () => MastermindDiagramQualify.Run(dsQualifyFolder));
        }
        else if (args is ["--mastermind", var folder])
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            Run("Mastermind model", MastermindTests.Model);
            Run("Mastermind layout", MastermindTests.Layouts);
            Run("Mastermind storage", MastermindTests.Storage);
            Run("Mastermind MM-02 v Shellu", () => MastermindTests.Editor(folder));
        }
        else if (args is ["--mastermind-backup", var backupFolder])
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            Run("Mastermind Backup V2 v Shellu", () => BackupLab.MastermindRoundTrip(backupFolder));
        }
        else if (args is ["--arcade", ..])
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            int shotIndex = Array.IndexOf(args, "--screenshots");
            string? shots = shotIndex >= 0 && shotIndex + 1 < args.Length ? args[shotIndex + 1] : null;
            ArcadeSudokuTests.Register(Run, shots);
        }
        else if (args is ["--shell-161"])
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            Shell161Tests.Register(Run);
        }
        else if (args is ["--shell-150", ..])
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            int shotIndex = Array.IndexOf(args, "--screenshots");
            string? shots = shotIndex >= 0 && shotIndex + 1 < args.Length ? args[shotIndex + 1] : null;
            Shell150UxTests.Register(Run, shots);
        }
        else if (args is ["--heritage-15", ..])
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            int shotIndex = Array.IndexOf(args, "--screenshots");
            string? shots = shotIndex >= 0 && shotIndex + 1 < args.Length ? args[shotIndex + 1] : null;
            Heritage15Tests.Register(Run, shots);
        }
        else if (args is ["--archivist-backup", var earlierFolder, "--earlier", var earlier])
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            Run("AR-09: profil, zálohy a úložiště médií z doby názvu Archivist", () => BackupLab.ArchivistEarlierData(earlierFolder, earlier));
        }
        else if (args is ["--archivist-backup", var archivistFolder, ..])
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            if (args.Length == 2) Run("AR-07A: zálohy, otisk, odmítnutí, obnova do jiného profilu, návrat a starší záloha v Shellu", () => BackupLab.ArchivistRoundTrip(archivistFolder));
            if (args.Length == 2) Run("AR-07B: záloha médií a společná obnova s katalogy do jiného profilu přes Backup V2", () => BackupLab.ArchivistMediaRoundTrip(archivistFolder));
            foreach (string records in args.Skip(2)) Run($"AR-07A: {records} záznamů", () => BackupLab.ArchivistVolume(archivistFolder, int.Parse(records, System.Globalization.CultureInfo.InvariantCulture)));
        }
        else if (args.Contains("--ui"))
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
            ApplicationConfiguration.Initialize();
            Run("UI: always home, open both modules, preserve search, themes and internal sidebar", Navigation);
            Run("UI: tracked work survives switching and shutdown releases controls", DemoAndClose);
            Run("UI: integrated Rozcestnik sidebar, group dialog, adding links and view preferences", RozcestnikIntegrationTests.Workspace);
            LifecycleTests.Register(Run, ui: true);
            UpstreamUiRegressionTests.Register(Run);
            IntegrationReviewTests.Register(Run);
            ShellUiTests.Register(Run);
            RozcestnikThemeTests.Register(Run);
            RozcestnikCardTests.Register(Run);
            FluentComboBoxTests.Register(Run);
            BrandingTests.Register(Run, ui: true);
            RadimNexusTests.Register(Run, ui: true);
            ModuleDesignTests.Register(Run, ui: true);
        }
        else
        {
            Run("MM-01 model", MastermindTests.Model);
            Run("MM-01 layout", MastermindTests.Layouts);
            Run("MM-01 storage", MastermindTests.Storage);
            Run("Shell settings round trip: theme, geometry and schema", SettingsRoundTrip);
            Run("Corrupt/future/ambiguous/unreadable settings never overwritten", RefusedSettings);
            Run("First creation collision never overwrites another file", Collision);
            Run("External edits block saving without changing original bytes", ExternalEdit);
            Run("Failed write leaves existing file unchanged", WriteFailure);
            Run("Shell settings concurrent writers cannot both publish from the same revision", ConcurrentSettingsWrites);
            Run("Separated paths and traversal rejection", Paths);
            Run("Independent module versions and API compatibility", Versions);
            RozcestnikIntegrationTests.Register(Run);
            Run("ImageConverter workspace: format selection, version and theme", () => Placeholder(new ImageConverterModule()));
            Run("Task progress, completion, failure and cancellation", Tasks);
            Run("Uncooperative task does not block shutdown indefinitely", BoundedStop);
            Run("Module host initializes once, preserves identity and disposes once", HostLifetime);
            LifecycleTests.Register(Run, ui: false);
            UpstreamStoreRegressionTests.Register(Run);
            FolderMetadataRegressionTests.Register(Run);
            GroupPreferencesRegressionTests.Register(Run);
            BrandingTests.Register(Run, ui: false);
            RadimNexusTests.Register(Run, ui: false);
            ModuleDesignTests.Register(Run, ui: false);
        }
        foreach (string root in ModuleTestRoots) Directory.Delete(root, true);
        Console.WriteLine($"RESULT: {_passed} passed, {_failed} failed");
        return _failed == 0 ? 0 : 1;
    }
    private static void Run(string name, Action action)
    {
        if (_only is not null && !_only.Any(part => name.Contains(part, StringComparison.OrdinalIgnoreCase))) return;
        try { action(); _passed++; Console.WriteLine("PASS: " + name); }
        catch (Exception exception) { _failed++; Console.WriteLine("FAIL: " + name + "\n" + exception); }
    }
    private static void Check(bool condition, string message = "Assertion failed")
    { if (!condition) throw new InvalidOperationException(message); }
    private static void Same(byte[] original, string path) =>
        Check(original.AsSpan().SequenceEqual(File.ReadAllBytes(path)), "Original bytes changed");
    private static void SettingsRoundTrip()
    {
        using var temp = new Temp();
        var store = new ShellSettingsStore(temp.Root);
        Check(store.Load().Settings.Theme == HubTheme.Dark);
        var expected = new ShellSettings { Theme = HubTheme.Light, X = 130, Y = 170, Width = 1040, Height = 720, Maximized = true };
        Check(store.Save(expected, out _));
        Check(new ShellSettingsStore(temp.Root).Load().Settings == expected);
        Check(!File.ReadAllText(temp.Path).Contains("module", StringComparison.OrdinalIgnoreCase));
    }
    private static void RefusedSettings()
    {
        foreach (string json in new[] { "{broken", "{}", "null",
            "{\"schemaVersion\":2}", "{\"schemaVersion\":1,\"theme\":99}",
            "{\"schemaVersion\":1,\"width\":1}", "{\"schemaVersion\":1,\"SchemaVersion\":1}",
            "{\"schemaVersion\":1,\"unknown\":42}" })
        {
            using var temp = new Temp();
            byte[] bytes = Encoding.UTF8.GetBytes(json);
            File.WriteAllBytes(temp.Path, bytes);
            var store = new ShellSettingsStore(temp.Root);
            SettingsLoad result = store.Load();
            Check(!result.CanSave && result.Warning is not null);
            Check(!store.Save(new(), out _));
            Same(bytes, temp.Path);
        }
        using var locked = new Temp();
        var initial = new ShellSettingsStore(locked.Root); initial.Load(); Check(initial.Save(new(), out _));
        byte[] original = File.ReadAllBytes(locked.Path);
        var refused = new ShellSettingsStore(locked.Root);
        using (var stream = new FileStream(locked.Path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Check(!refused.Load().CanSave);
            Check(!refused.Save(new(), out _));
        }
        Same(original, locked.Path);
        Check(refused.Load().CanSave);
    }
    private static void Collision()
    {
        using var temp = new Temp();
        var store = new ShellSettingsStore(temp.Root); store.Load();
        byte[] bytes = Encoding.UTF8.GetBytes("competing original");
        File.WriteAllBytes(temp.Path, bytes);
        Check(!store.Save(new(), out _)); Same(bytes, temp.Path);
    }
    private static void ExternalEdit()
    {
        using var temp = new Temp();
        var store = new ShellSettingsStore(temp.Root); store.Load(); Check(store.Save(new(), out _));
        byte[] bytes = Encoding.UTF8.GetBytes("external edit");
        File.WriteAllBytes(temp.Path, bytes);
        Check(!store.Save(new(), out _)); Same(bytes, temp.Path);
        Check(!store.Save(new(), out _)); Same(bytes, temp.Path);
    }
    private static void WriteFailure()
    {
        using var temp = new Temp();
        var store = new ShellSettingsStore(temp.Root); store.Load(); Check(store.Save(new(), out _));
        byte[] bytes = File.ReadAllBytes(temp.Path);
        File.SetAttributes(temp.Path, FileAttributes.ReadOnly);
        try { Check(!store.Save(new() { Theme = HubTheme.Light }, out _)); Same(bytes, temp.Path); }
        finally { File.SetAttributes(temp.Path, FileAttributes.Normal); }
        Check(!Directory.GetFiles(temp.Root, "*.tmp").Any());
    }
    private static void ConcurrentSettingsWrites()
    {
        using var temp = new Temp();
        var first = new ShellSettingsStore(temp.Root);
        first.Load();
        Check(first.Save(new(), out _));
        var second = new ShellSettingsStore(temp.Root);
        Check(second.Load().CanSave);
        var left = new ShellSettings { X = 135 };
        var right = new ShellSettings { X = 145 };
        bool wroteLeft = false, wroteRight = false;
        using var start = new Barrier(2);
        Parallel.Invoke(
            () => { Check(start.SignalAndWait(TimeSpan.FromSeconds(10))); wroteLeft = first.Save(left, out _); },
            () => { Check(start.SignalAndWait(TimeSpan.FromSeconds(10))); wroteRight = second.Save(right, out _); });
        Check(wroteLeft != wroteRight);
        Check(new ShellSettingsStore(temp.Root).Load().Settings == (wroteLeft ? left : right));
        Check(!(wroteLeft ? second : first).Save(new(), out _));
        Check(new ShellSettingsStore(temp.Root).Load().Settings == (wroteLeft ? left : right));
    }

    private static void Paths()
    {
        using var temp = new Temp();
        var paths = new HubPaths(temp.Root);
        Check(paths.ModuleDirectory("Rozcestnik") != paths.ModuleDirectory("ImageConverter"));
        Check(paths.ShellDirectory != paths.ModuleDirectory("Rozcestnik"));
        try { paths.ModuleDirectory("../Rozcestnik"); throw new Exception("Traversal allowed"); }
        catch (ArgumentException) { }
        Check(new HubPaths().Root.EndsWith("RadimHub"));
    }
    /// <summary>The <Version> of a project under src/, found from the test build upwards; a missing tree fails the test.</summary>
    private static string ProjectVersion(string project)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            string path = Path.Combine(dir.FullName, "src", project);
            if (!File.Exists(path)) continue;
            var match = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(path), "<Version>([^<]+)</Version>");
            Check(match.Success, "No <Version> in " + project);
            return match.Groups[1].Value;
        }
        throw new InvalidOperationException("The source tree with " + project + " was not found above the test build.");
    }

    private static void Versions()
    {
        using var a = NewRozcestnik(); using var b = new ImageConverterModule();
        Check(a.Info.Version == ComponentVersion.Of(typeof(RozcestnikModule)) && b.Info.Version == ComponentVersion.Of(typeof(ImageConverterModule)));
        // The single source of a version is <Version> in the component's csproj (AGENTS.md); the built assemblies must carry it.
        Check(ComponentVersion.Of(typeof(MainForm)) == ProjectVersion("RadimHub.Shell/RadimHub.Shell.csproj"), "Shell version differs from its csproj");
        Check(ComponentVersion.Of(typeof(ModuleHost)) == ProjectVersion("RadimHub.Core/RadimHub.Core.csproj"), "Core version differs from its csproj");
        Check(ComponentVersion.Of(typeof(IModule)) == ProjectVersion("RadimHub.Contracts/RadimHub.Contracts.csproj"), "Contracts version differs from its csproj");
        Check(ComponentVersion.Of(typeof(RadimHub.Modules.Memoir.MemoirModule)) == ProjectVersion("Modules/Memoir/RadimHub.Memoir.csproj"), "Memoir version differs from its csproj");
        Check(a.Info.ApiVersion == ModuleApi.Version && b.Info.ApiVersion == ModuleApi.Version);
        using var temp = new Temp(); using var tasks = new TaskService();
        using var incompatible = new FakeModule(99);
        try { using var host = new ModuleHost([incompatible], new(temp.Root), tasks); throw new Exception("Bad API accepted"); }
        catch (InvalidOperationException) { }
    }
    private static void Tasks()
    {
        using var service = new TaskService();
        Guid done = service.Start("test", "complete", async (_, progress) => { progress.Report(.5); await Task.Yield(); });
        Guid failed = service.Start("test", "fail", (_, _) => throw new IOException("Expected error"));
        using var started = new ManualResetEventSlim();
        Guid canceled = service.Start("test", "cancel", async (token, _) =>
        { started.Set(); await Task.Delay(Timeout.InfiniteTimeSpan, token); });
        Check(started.Wait(TimeSpan.FromSeconds(3)));
        Check(service.Cancel(canceled));
        SpinWait.SpinUntil(() => service.Snapshot.All(item => item.State != WorkState.Running), 3000);
        Check(service.Snapshot.Single(item => item.Id == done) is { State: WorkState.Completed, Progress: .5 });
        Check(service.Snapshot.Single(item => item.Id == failed) is { State: WorkState.Failed, Error: "Expected error" });
        Check(service.Snapshot.Single(item => item.Id == canceled).State == WorkState.Canceled);
        service.StopAsync(TimeSpan.FromSeconds(1)).GetAwaiter().GetResult();
    }
    private static void Placeholder(IModule module)
    {
        using (module)
        using (var temp = new Temp())
        using (var tasks = new TaskService())
        {
            module.Initialize(new(temp.Root, tasks, CancellationToken.None));
            UserControl screen = module.Screen;
            Format(screen).SelectedIndex = 1;
            module.ApplyTheme(HubTheme.Light);
            Check(screen.BackColor == RadimHub.Controls.ControlTokens.Light.Canvas);
            module.Initialize(new(temp.Root, tasks, CancellationToken.None));
            Check(ReferenceEquals(screen, module.Screen) && Format(screen).SelectedIndex == 1);
            Check(module.Info.Version == ComponentVersion.Of(module.GetType()));
            module.ShutdownAsync(CancellationToken.None).GetAwaiter().GetResult();
            module.Dispose(); Check(screen.IsDisposed);
        }
    }
    private static void BoundedStop()
    {
        using var service = new TaskService();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        service.Start("test", "ignores cancellation", async (_, _) => await release.Task);
        var watch = Stopwatch.StartNew();
        service.StopAsync(TimeSpan.FromMilliseconds(30)).GetAwaiter().GetResult();
        Check(watch.Elapsed < TimeSpan.FromSeconds(2));
        release.SetResult();
        service.StopAsync(TimeSpan.FromSeconds(1)).GetAwaiter().GetResult();
    }
    private static void HostLifetime()
    {
        using var temp = new Temp(); using var tasks = new TaskService();
        var module = new FakeModule();
        var host = new ModuleHost([module], new(temp.Root), tasks);
        UserControl first = host.Open("Fake");
        host.Home(); Check(host.ActiveId is null);
        Check(ReferenceEquals(first, host.Open("Fake")) && module.Initialized == 1);
        host.Home(); Check(!first.IsDisposed);
        host.ShutdownAsync(TimeSpan.FromSeconds(1)).GetAwaiter().GetResult();
        host.Dispose(); host.Dispose();
        Check(module.Stopped == 1 && module.Disposed == 1 && first.IsDisposed);
    }
    private static void Pump(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            if (watch.Elapsed > TimeSpan.FromSeconds(12)) throw new TimeoutException("UI test timeout");
            Application.DoEvents(); Thread.Sleep(5);
        }
        Application.DoEvents();
    }
    private static TextBox Draft(Control root) => (TextBox)root.GetType().GetField("_searchBox", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(root)!;
    private static ComboBox Format(Control root) => root.Controls.Find("OutputFormat", true).OfType<ComboBox>().Single();
    private static readonly List<string> ModuleTestRoots = [];
    private static RozcestnikModule NewRozcestnik()
    {
        string root = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "RadimHub-rozcestnik-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root); ModuleTestRoots.Add(root);
        RozcestnikIntegrationTests.CreateFile(System.IO.Path.Combine(root, "links.json"));
        return new RozcestnikModule(System.IO.Path.Combine(root, "links.json"));
    }
    private static void Navigation()
    {
        using var temp = new Temp(); using var tasks = new TaskService();
        using var a = NewRozcestnik(); using var b = new ImageConverterModule();
        using var host = new ModuleHost([a,b], new(temp.Root), tasks);
        using var form = new MainForm(host,tasks,new(temp.Root));
        form.Show(); Check(form.ActiveModuleId is null);
        form.OpenModule("Rozcestnik"); Check(form.ActiveModuleId == "Rozcestnik");
        Draft(a.Screen).Text = "Česká poznámka";
        Check(a.Screen.Controls.OfType<TableLayoutPanel>().Single().ColumnCount == 2, "Module sidebar missing");
        form.ShowHome(); Check(form.ActiveModuleId is null && !a.Screen.IsDisposed);
        form.OpenModule("ImageConverter"); Format(b.Screen).SelectedIndex = 1;
        form.OpenModule("Rozcestnik"); Check(Draft(a.Screen).Text == "Česká poznámka");
        form.OpenModule("ImageConverter"); Check(Format(b.Screen).SelectedIndex == 1);
        form.SetTheme(HubTheme.Light); Check(a.Screen.BackColor == global::Rozcestnik.UiTheme.Canvas);
        form.SetTheme(HubTheme.Dark); Check(b.Screen.BackColor == RadimHub.Controls.ControlTokens.Dark.Canvas);
        form.Close(); Pump(() => form.IsDisposed);
        using var againTasks = new TaskService();
        using var againHost = new ModuleHost([NewRozcestnik(),new ImageConverterModule()],new(temp.Root),againTasks);
        using var again = new MainForm(againHost,againTasks,new(temp.Root));
        again.Show(); Check(again.ActiveModuleId is null);
        again.Close(); Pump(() => again.IsDisposed);
    }
    private static void DemoAndClose()
    {
        using var temp = new Temp(); using var tasks = new TaskService();
        using var a = NewRozcestnik(); using var b = new ImageConverterModule();
        using var host = new ModuleHost([a,b],new(temp.Root),tasks);
        using var form = new MainForm(host,tasks,new(temp.Root));
        form.Show(); form.OpenModule("ImageConverter");
        // The production demo button was removed in D1. Keep the original
        // navigation/shutdown contract with the same synthetic tracked work.
        tasks.Start("ImageConverter", "Navigation lifecycle fixture", async (token, progress) =>
        { for (int step = 1; step <= 40; step++) { await Task.Delay(200, token); progress.Report(step / 40d); } });
        Pump(() => tasks.Snapshot.Any(item => item.Progress > 0));
        double progress = tasks.Snapshot[0].Progress!.Value;
        form.ShowHome(); form.OpenModule("Rozcestnik");
        Pump(() => tasks.Snapshot[0].Progress > progress);
        Check(tasks.Snapshot[0].State == WorkState.Running);
        form.Close(); Pump(() => form.IsDisposed);
        Check(a.Screen.IsDisposed && b.Screen.IsDisposed);
        Check(tasks.Snapshot.All(item => item.State != WorkState.Running));
    }
    private static IEnumerable<Button> FindButtons(Control root) =>
        root.Controls.Cast<Control>().SelectMany(child => FindButtons(child)).Concat(root is Button button ? [button] : []);
    private sealed class Temp : IDisposable
    {
        public string Root { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "RadimHub-tests-" + Guid.NewGuid().ToString("N"));
        public string Path => System.IO.Path.Combine(Root,"settings.json");
        public Temp() => Directory.CreateDirectory(Root);
        public void Dispose() => Directory.Delete(Root,true);
    }
    private sealed class FakeModule(int api = ModuleApi.Version) : IModule
    {
        public int Initialized, Stopped, Disposed;
        public ModuleInfo Info { get; } = new("Fake","Fake","Test","RH","7.2.3",api);
        public UserControl Screen { get; } = new();
        public void Initialize(ModuleContext context) => Initialized++;
        public void ApplyTheme(HubTheme theme) { }
        public Task ShutdownAsync(CancellationToken token) { Stopped++; return Task.CompletedTask; }
        public void Dispose() { if (Disposed > 0) return; Disposed++; Screen.Dispose(); }
    }
}
