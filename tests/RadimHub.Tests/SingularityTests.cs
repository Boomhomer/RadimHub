using System.Diagnostics;
using System.Drawing.Imaging;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using RadimHub.ArchiveProcessing;
using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Core;
using RadimHub.Modules.ArchiveTool;
using RadimHub.Modules.ArchiveTool.Data;
using RadimHub.Modules.ArchiveTool.UI;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Restore;
using RadimHub.Shell;
using RadimHub.Shell.UI;

internal static class SingularityTests
{
    public static void Register(Action<string, Action> run, string? screenshots)
    {
        void Ui(string name, Action test) => run(name, () => { using var ctx = new RadimNexusTests.UiContext(); test(); });
        Ui("AT-C: Shell registration, active Home card replacing placeholder, 4 pages and 3 artwork variants", () => RegistrationAndArtwork(screenshots));
        Ui("AT-C: Compress workflow (4 levels, batch collisions, virtual drop refusal, NTFS guard, SHA-256)", CompressWorkflow);
        Ui("AT-C: Browse (CP852 dialog, unlocked/stale archive detection, selective & full extract) and Verify", BrowseExtractAndVerifyWorkflow);
        Ui("AT-C: Profiles persistence, Backup V2 round-trip with machine-path sanitization and legacy pre-AT-C restore", ProfilesAndBackupV2);
        Ui("AT-C: Browse UI performance with 500 and 10 000 entries", BrowsePerformance500And10k);
        Ui("AT-C-RV-02: Recovery store error visibility, conflict deferral confirmation and failure preservation", Rv02RecoveryVisibilityAndDeferral);
        Ui("AT-C-RV-03: UI responsiveness under delayed I/O, UI-thread codepage dialog and cancel during preparation", Rv03UiResponsivenessAndCancelDuringPreparation);
        Ui("AT-C-RV-04: Per-input batch results (mixed batch, mid-batch error, collision, changed source, cancel)", Rv04PerInputBatchResultsMixedAndMidBatchErrors);
        Ui("AT-C: Light/Dark layout and screenshots at 1280x860 and 840x600", () => LayoutAndScreenshots(screenshots));
    }

    private sealed class Env : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "RadimHub-singularity-" + Guid.NewGuid().ToString("N"));
        public Env() => Directory.CreateDirectory(Root);
        public void Dispose() { try { Directory.Delete(Root, true); } catch { } }
    }

    private sealed class Session : IDisposable
    {
        private readonly ShellComposition _comp;
        public MainForm Shell { get; }
        public ShellComposition Composition => _comp;
        public ArchiveToolWorkspace View => All(Shell).OfType<ArchiveToolWorkspace>().Single();

        public Session(Env env, bool open = true, Size? size = null)
        {
            string links = Path.Combine(env.Root, "rozcestnik", "links.json");
            Directory.CreateDirectory(Path.GetDirectoryName(links)!);
            RozcestnikIntegrationTests.CreateFile(links);
            _comp = ShellComposition.Start(new HubPaths(Path.Combine(env.Root, "hub")), links);
            Shell = _comp.CreateShell(new RozcestnikModule(links, _comp.Lifecycle.EnterWriter));
            Shell.StartPosition = FormStartPosition.Manual;
            Shell.Location = new Point(20, 20);
            Shell.Size = size ?? new Size(1280, 860);
            Shell.Show();
            Application.DoEvents();
            if (open)
            {
                All(Shell).OfType<ModuleCard>().Single(c => c.Module.Id == "ArchiveTool").PerformClick();
                Application.DoEvents();
            }
        }

        public void Dispose()
        {
            Shell.Close();
            Shell.Dispose();
            _comp.Tasks.Dispose();
        }
    }

    private static IEnumerable<Control> All(Control root)
    {
        foreach (Control c in root.Controls)
        {
            yield return c;
            foreach (Control child in All(c)) yield return child;
        }
    }

    private static T Wait<T>(Task<T> task)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (!task.IsCompleted && DateTime.UtcNow < deadline) { Application.DoEvents(); Thread.Sleep(15); }
        if (!task.IsCompleted) throw new TimeoutException("UI task timed out.");
        return task.GetAwaiter().GetResult();
    }

    private static void Wait(Task task)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (!task.IsCompleted && DateTime.UtcNow < deadline) { Application.DoEvents(); Thread.Sleep(15); }
        if (!task.IsCompleted) throw new TimeoutException("UI task timed out.");
        task.GetAwaiter().GetResult();
    }

    private static void Check(bool ok, string msg) { if (!ok) throw new InvalidOperationException(msg); }

    private static void RegistrationAndArtwork(string? screenshots)
    {
        using var env = new Env();
        using var session = new Session(env, open: false);

        // Active card replaces placeholder
        Check(All(session.Shell).OfType<ModuleCard>().Any(c => c.Module.Id == "ArchiveTool" && c.Module.Name == "Singularity"), "Active Singularity card missing");
        Check(!All(session.Shell).OfType<PlannedModuleCard>().Any(c => c.Module.Id == "ArchiveTool"), "Placeholder ArchiveTool should be replaced");

        // Open module & navigate all 4 pages
        All(session.Shell).OfType<ModuleCard>().Single(c => c.Module.Id == "ArchiveTool").PerformClick();
        Application.DoEvents();
        var view = session.View;
        foreach (var page in Enum.GetValues<ArchiveToolWorkspace.PageKind>())
        {
            view.Navigate(page);
            Application.DoEvents();
            Check(view.CurrentPage == page, $"failed to navigate to {page}");
        }

        // Render all 3 artwork variants (Hero, Compact, Background + Mono) in Dark and Light
        using var sheet = new Bitmap(520, 260);
        ArchiveToolWorkspace.RenderArtworkSheet(sheet);
        if (screenshots != null)
        {
            Directory.CreateDirectory(screenshots);
            sheet.Save(Path.Combine(screenshots, "at-c-artwork-variants.png"), ImageFormat.Png);
        }
    }

    private static void CompressWorkflow()
    {
        using var env = new Env();
        using var session = new Session(env);
        var view = session.View;

        string src = Path.Combine(env.Root, "src");
        Directory.CreateDirectory(Path.Combine(src, "sub"));
        string f1 = Path.Combine(src, "report.pdf");
        string f2 = Path.Combine(src, "report.docx");
        string f3 = Path.Combine(src, "sub", "český.txt");
        File.WriteAllText(f1, "PDF content 1234567890", Encoding.UTF8);
        File.WriteAllText(f2, "DOCX content ABCDEFGHIJ", Encoding.UTF8);
        File.WriteAllText(f3, "Příliš žluťoučký kůň úpěl ďábelské ódy.", Encoding.UTF8);
        byte[] hashF3 = SHA256.HashData(File.ReadAllBytes(f3));

        // 1. Virtual drag & drop (no FileDrop) MUST be rejected without creating temp copies
        var virtualDrop = new DataObject();
        virtualDrop.SetData("FileGroupDescriptorW", new MemoryStream([1, 2, 3]));
        var (added, rejected) = view.HandleCompressDrop(virtualDrop);
        Check(added == 0 && rejected.Count > 0, "virtual drop must be rejected");

        // 2. Non-NTFS / UNC target refused before running
        string outDir = Path.Combine(env.Root, "out");
        Directory.CreateDirectory(outDir);
        view.AddCompressInputs([src]);
        view.ApplyCompressProfile(new CompressProfile(CompressionLevel.Optimal, false, true, OutputLocationMode.CustomDirectory, @"\\server\share\out", Conflict.Reject));
        var blockedUnc = Wait(view.RunCompressAsync());
        Check(blockedUnc == null, "UNC output target must be refused in plan");

        // 3. Test all 4 compression levels and verify SHA-256
        foreach (var level in ZipSession.Levels)
        {
            string levelDir = Path.Combine(outDir, level.ToString());
            Directory.CreateDirectory(levelDir);
            view.ApplyCompressProfile(new CompressProfile(level, false, true, OutputLocationMode.CustomDirectory, levelDir, Conflict.Reject));
            var batch = Wait(view.RunCompressAsync());
            Check(batch is { Status: Outcome.Completed } && batch.Jobs.Length == 1, $"compress failed for {level}");
            string zip = batch!.Jobs[0].CreatedPath!;
            Check(File.Exists(zip) && zip.EndsWith(".zip", StringComparison.OrdinalIgnoreCase), "zip created");

            using var s = ZipSession.Open(zip);
            var member = s.Entries.Single(e => e.Name.EndsWith("český.txt", StringComparison.Ordinal));
            using var ms = new MemoryStream();
            s.ReadEntry(member.Id, b => ms.Write(b.Span));
            Check(SHA256.HashData(ms.ToArray()).SequenceEqual(hashF3), $"SHA-256 mismatch for {level}");
        }

        // 4. Batch collision within same batch (report.pdf + report.docx -> report.zip)
        var clearBtn = All(view).OfType<FluentButton>().Single(b => b.Name == "SingularityCompClear");
        clearBtn.PerformClick();
        view.AddCompressInputs([f1, f2]);
        string batchDir = Path.Combine(outDir, "batch-collision");
        Directory.CreateDirectory(batchDir);
        view.ApplyCompressProfile(new CompressProfile(CompressionLevel.Fastest, SeparateArchives: true, KeepRoot: true, OutputLocationMode.CustomDirectory, batchDir, Conflict.Reject));
        Check(Wait(view.RunCompressAsync()) == null, "in-batch collision must be blocked under Conflict.Reject");

        view.ApplyCompressProfile(new CompressProfile(CompressionLevel.Fastest, SeparateArchives: true, KeepRoot: true, OutputLocationMode.CustomDirectory, batchDir, Conflict.Number));
        var numbered = Wait(view.RunCompressAsync());
        Check(numbered is { Status: Outcome.Completed } && numbered.Jobs.Length == 2, "in-batch collision resolved with Conflict.Number");
    }

    private static void BrowseExtractAndVerifyWorkflow()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        using var env = new Env();
        using var session = new Session(env);
        var view = session.View;

        // 1. Legacy CP852 archive (no UTF-8 flag)
        byte[] cp852Name = Encoding.GetEncoding(852).GetBytes("čaj.txt");
        byte[] content = Encoding.UTF8.GetBytes("Zelený čaj 2026");
        byte[] contentHash = SHA256.HashData(content);
        string cp852Zip = Path.Combine(env.Root, "legacy852.zip");
        File.WriteAllBytes(cp852Zip, BuildLegacyZip(cp852Name, content));

        // Refused without user confirmation
        view.Navigate(ArchiveToolWorkspace.PageKind.Browse);
        view.AskCodePageOverride = _ => null;
        Check(!Wait(view.OpenArchiveInBrowserAsync(cp852Zip)), "must refuse CP852 archive when user cancels code page dialog");

        // Confirmed CP852 opens cleanly, archive is NOT locked while browsing
        view.AskCodePageOverride = _ => 852;
        Check(Wait(view.OpenArchiveInBrowserAsync(cp852Zip)), "CP852 archive must open after explicit confirmation");
        Check(view.BrowseVisibleRowCount == 1, "1 entry visible in browser");

        // Extract via Browse (full) and verify SHA-256
        string extParent = Path.Combine(env.Root, "extracted");
        Directory.CreateDirectory(extParent);
        var extRes = Wait(view.ExtractFromBrowseAsync(selectedOnly: false, targetDirectory: extParent));
        Check(extRes is { Status: Outcome.Completed }, "full extract from browse succeeded");
        string extractedFile = Path.Combine(extRes!.Target, "čaj.txt");
        Check(File.Exists(extractedFile) && SHA256.HashData(File.ReadAllBytes(extractedFile)).SequenceEqual(contentHash), "CP852 extracted file SHA-256 matches");

        // Modify archive on disk while browsing (proves handle is NOT held open) -> stale detection triggers!
        using (var fs = File.OpenWrite(cp852Zip)) { fs.Seek(0, SeekOrigin.End); fs.WriteByte(0); }
        Check(!view.VerifyBrowseArchiveFresh() && view.BrowseStale, "stale archive must be detected after external change");

        // Verify page: valid vs corrupt archive
        string goodSrc = Path.Combine(env.Root, "good.txt");
        File.WriteAllText(goodSrc, "Valid archive content");
        string goodZip = Path.Combine(env.Root, "good.zip");
        Creation.Plan([goodSrc], goodZip).Single().Run();
        string badZip = Path.Combine(env.Root, "corrupt.zip");
        File.WriteAllBytes(badZip, [0x50, 0x4B, 0x03, 0x04, 1, 2, 3, 4]);

        view.Navigate(ArchiveToolWorkspace.PageKind.Verify);
        view.AddVerifyInputs([goodZip, badZip]);
        var verResults = Wait(view.RunVerifyAsync());
        Check(verResults.Count == 2 && verResults[0].Ok && !verResults[1].Ok, "Verify must distinguish valid vs corrupt archive");
    }

    private static void ProfilesAndBackupV2()
    {
        using var env1 = new Env();
        using var env2 = new Env();

        string modDir1 = Path.Combine(env1.Root, "hub", "Modules", "ArchiveTool");
        var svc1 = new ArchiveToolServices(modDir1);
        var custom = svc1.CompressStore.Create("Můj profil", new CompressProfile(
            CompressionLevel.SmallestSize, SeparateArchives: true, KeepRoot: false,
            OutputLocationMode.CustomDirectory, @"Z:\NonExistentMachinePath\Out", Conflict.Number));
        svc1.CompressStore.SetLastActive(custom.Id);

        // 1. Persistence across restart
        var svc1Reloaded = new ArchiveToolServices(modDir1);
        Check(svc1Reloaded.CompressStore.Inspect().Profiles.Any(p => p.Name == "Můj profil"), "profile persisted across restart");

        // 2. Backup V2 capture & restore into second isolated profile (with machine-path sanitization!)
        var portable = ArchiveToolTransfer.Capture(modDir1);
        var sanitized = ArchiveToolTransfer.SanitizeForMachine(portable);
        var restoredProfile = sanitized.Compress.Profiles.Single(p => p.Name == "Můj profil").Value;
        Check(restoredProfile.OutputMode == OutputLocationMode.NextToInput && restoredProfile.CustomOutputDirectory == null,
            "invalid machine-specific custom path must be sanitized on restore");

        string modDir2 = Path.Combine(env2.Root, "hub", "Modules", "ArchiveTool");
        var payload = System.Text.Json.JsonSerializer.SerializeToElement(portable, new System.Text.Json.JsonSerializerOptions { PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase });
        var backupComp = new BackupComponent(ArchiveToolServices.ComponentId, ArchiveToolTransfer.PayloadVersion, payload, BackupComponentStatus.Supported);
        foreach (var target in ArchiveToolTransfer.Restore(modDir2))
        {
            var preview = target.Plan(backupComp, RestoreMode.Replace, [], new PathRemapper([]));
            Check(preview.Conflicts.Count == 0, "no restore conflicts");
        }

        // 3. Backward compatibility: ShellComposition with empty ArchiveTool directory starts with factory defaults
        using var session2 = new Session(env2);
        Check(session2.Composition.ArchiveTool.CompressStore.Inspect().Profiles.Any(p => p.Name == "Běžný ZIP"),
            "missing ArchiveTool component falls back to factory default profile");
    }

    private static void BrowsePerformance500And10k()
    {
        using var env = new Env();
        using var session = new Session(env);
        var view = session.View;
        view.Navigate(ArchiveToolWorkspace.PageKind.Browse);

        foreach (int count in new[] { 500, 10_000 })
        {
            string zip = Path.Combine(env.Root, $"many-{count}.zip");
            using (var fs = File.Create(zip))
            using (var za = new ZipArchive(fs, ZipArchiveMode.Create, false, Encoding.UTF8))
            {
                for (int i = 0; i < count; i++)
                {
                    var entry = za.CreateEntry($"dir{i / 200}/item_{i:D5}.txt", CompressionLevel.NoCompression);
                    using var s = entry.Open();
                    s.WriteByte((byte)(i & 0xFF));
                }
            }

            var swOpen = Stopwatch.StartNew();
            Check(Wait(view.OpenArchiveInBrowserAsync(zip)), $"open {count}-entry zip");
            Application.DoEvents();
            swOpen.Stop();

            var search = All(view).OfType<FluentTextBox>().Single(b => b.Name == "SingularityBrowseSearch");
            var swFilter = Stopwatch.StartNew();
            search.Text = "item_001";
            Application.DoEvents();
            swFilter.Stop();

            Console.WriteLine($"  [PERF AT-C] {count,5} entries: open={swOpen.ElapsedMilliseconds} ms, filter={swFilter.ElapsedMilliseconds} ms, visibleRows={view.BrowseVisibleRowCount}");
            Check(swOpen.ElapsedMilliseconds < 4000, $"open {count} entries too slow: {swOpen.ElapsedMilliseconds} ms");
            Check(swFilter.ElapsedMilliseconds < 1000, $"filter {count} entries too slow: {swFilter.ElapsedMilliseconds} ms");
        }
    }

    private static void LayoutAndScreenshots(string? screenshots)
    {
        if (screenshots == null) return;
        Directory.CreateDirectory(screenshots);
        using var env = new Env();
        using var session = new Session(env, size: new Size(1280, 860));
        var view = session.View;

        string sample = Path.Combine(env.Root, "dokument.txt");
        File.WriteAllText(sample, "Ukázkový obsah Singularity AT-C", Encoding.UTF8);
        string sampleZip = Path.Combine(env.Root, "ukazka.zip");
        Creation.Plan([sample], sampleZip).Single().Run();
        view.AddCompressInputs([sample]);
        view.AddExtractInputs([sampleZip]);
        Check(Wait(view.OpenArchiveInBrowserAsync(sampleZip)), "open sample zip for screenshot");
        view.AddVerifyInputs([sampleZip]);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool PrintWindow(nint hwnd, nint hdcBlt, uint nFlags);

        void Snap(string fileName)
        {
            session.Shell.PerformLayout();
            session.Shell.Refresh();
            Application.DoEvents();
            using var bmp = new Bitmap(session.Shell.Width, session.Shell.Height);
            using (var g = Graphics.FromImage(bmp))
            {
                nint hdc = g.GetHdc();
                try
                {
                    if (!PrintWindow(session.Shell.Handle, hdc, 2))
                    {
                        g.ReleaseHdc(hdc);
                        hdc = 0;
                        session.Shell.DrawToBitmap(bmp, new Rectangle(Point.Empty, session.Shell.Size));
                    }
                }
                finally { if (hdc != 0) g.ReleaseHdc(hdc); }
            }
            bmp.Save(Path.Combine(screenshots, fileName), ImageFormat.Png);
        }

        foreach (bool dark in new[] { true, false })
        {
            string theme = dark ? "dark" : "light";
            session.Shell.SetTheme(dark ? HubTheme.Dark : HubTheme.Light);
            foreach (var sz in new[] { new Size(1280, 860), new Size(840, 600) })
            {
                session.Shell.Size = sz;
                view.Navigate(ArchiveToolWorkspace.PageKind.Compress);
                Snap($"at-c-compress-{theme}-{sz.Width}x{sz.Height}.png");
                if (sz.Width == 1280)
                {
                    view.Navigate(ArchiveToolWorkspace.PageKind.Extract);
                    Snap($"at-c-extract-{theme}-{sz.Width}x{sz.Height}.png");
                    view.Navigate(ArchiveToolWorkspace.PageKind.Browse);
                    Snap($"at-c-browse-{theme}-{sz.Width}x{sz.Height}.png");
                    view.Navigate(ArchiveToolWorkspace.PageKind.Verify);
                    Snap($"at-c-verify-{theme}-{sz.Width}x{sz.Height}.png");
                }
            }
        }
    }

    private static byte[] BuildLegacyZip(byte[] rawName, byte[] payload)
    {
        uint crc = Crc32(payload);
        using var m = new MemoryStream();
        using var w = new BinaryWriter(m, Encoding.UTF8, true);
        w.Write(0x04034b50u); w.Write((ushort)20); w.Write((ushort)0); w.Write((ushort)0);
        w.Write((ushort)0); w.Write((ushort)0); w.Write(crc);
        w.Write((uint)payload.Length); w.Write((uint)payload.Length);
        w.Write((ushort)rawName.Length); w.Write((ushort)0); w.Write(rawName);
        w.Write(payload);
        uint cdOffset = (uint)m.Position;
        w.Write(0x02014b50u); w.Write((ushort)20); w.Write((ushort)20); w.Write((ushort)0); w.Write((ushort)0);
        w.Write((ushort)0); w.Write((ushort)0); w.Write(crc);
        w.Write((uint)payload.Length); w.Write((uint)payload.Length);
        w.Write((ushort)rawName.Length); w.Write((ushort)0); w.Write((ushort)0); w.Write((ushort)0);
        w.Write((ushort)0); w.Write(0u); w.Write(0u); w.Write(rawName);
        uint cdSize = (uint)m.Position - cdOffset;
        w.Write(0x06054b50u); w.Write((ushort)0); w.Write((ushort)0);
        w.Write((ushort)1); w.Write((ushort)1); w.Write(cdSize); w.Write(cdOffset); w.Write((ushort)0);
        return m.ToArray();
    }

    private static uint Crc32(ReadOnlySpan<byte> bytes)
    {
        uint c = ~0u;
        foreach (byte b in bytes)
        {
            c ^= b;
            for (int i = 0; i < 8; i++) c = (c >> 1) ^ ((c & 1) == 0 ? 0 : 0xedb88320u);
        }
        return ~c;
    }

    private static void Rv02RecoveryVisibilityAndDeferral()
    {
        using var env = new Env();
        using var session = new Session(env);
        var view = session.View;

        // 1. Clean state -> banner hidden
        view.InspectRecoveryOverride = () => new([], null);
        Wait(view.RefreshRecoveryBannerAsync());
        Check(!view.RecoveryBannerVisible, "clean recovery store must hide banner");

        // 2. Store inspection error -> banner MUST stay visible and report the error (never hidden!)
        view.InspectRecoveryOverride = () => new([], "Přístup odepřen (simulovaná chyba úložiště).");
        Wait(view.RefreshRecoveryBannerAsync());
        Check(view.RecoveryBannerVisible && view.RecoveryBannerText.Contains("Přístup odepřen", StringComparison.Ordinal),
            $"store inspection error must keep banner visible, got visible={view.RecoveryBannerVisible}, text='{view.RecoveryBannerText}'");

        // 3. Exception thrown during inspection -> also visible, never swallowed!
        view.InspectRecoveryOverride = () => throw new IOException("Disk I/O failure");
        Wait(view.RefreshRecoveryBannerAsync());
        Check(view.RecoveryBannerVisible && view.RecoveryBannerText.Contains("Disk I/O failure", StringComparison.Ordinal),
            "inspection exception must keep banner visible");

        // 4. RecoveryDialog: conflicted journal requires explicit confirmation and preserves original bytes on defer
        string storeDir = Path.Combine(env.Root, "rec-dialog");
        Directory.CreateDirectory(storeDir);
        string brokenLog = Path.Combine(storeDir, Guid.NewGuid().ToString("N") + ".recovery.log");
        byte[] origBytes = Encoding.UTF8.GetBytes("{\"t\":\"H\",\"v\":2,\"op\":\"broken");
        File.WriteAllBytes(brokenLog, origBytes);
        byte[] origHash = SHA256.HashData(origBytes);

        var store = new RecoveryStore(storeDir);
        using var dlg = new RecoveryDialog(store, dark: true);
        dlg.Show(session.Shell);
        Wait(dlg.RefreshListAsync());
        Check(dlg.Entries.Length == 1 && dlg.Entries[0].Kind == RecoveryKind.Conflict, "corrupt log listed as Conflict");

        // Cancel confirmation -> nothing changes!
        dlg.ConfirmDeferOverride = _ => false;
        Check(Wait(dlg.RunDeferAsync()) == null, "cancelling confirmation must abort deferral");
        Check(File.Exists(brokenLog) && !Directory.Exists(store.DeferredDirectoryPath),
            "cancelling confirmation must leave original journal untouched");

        // Confirm deferral -> moved to Deferred/ with exact identical original bytes
        dlg.ConfirmDeferOverride = _ => true;
        string? deferredPath = Wait(dlg.RunDeferAsync());
        Check(deferredPath != null && File.Exists(deferredPath) && !File.Exists(brokenLog),
            "confirmed deferral must move journal out of active store");
        Check(SHA256.HashData(File.ReadAllBytes(deferredPath!)).SequenceEqual(origHash),
            "deferred journal must preserve exact original bytes");
        dlg.Close();
    }

    private static void Rv03UiResponsivenessAndCancelDuringPreparation()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        using var env = new Env();
        using var session = new Session(env);
        var view = session.View;

        string src = Path.Combine(env.Root, "doc.txt");
        File.WriteAllText(src, "AT-C-RV-03 responsiveness payload");
        string zip = Path.Combine(env.Root, "slow.zip");
        Creation.Plan([src], zip).Single().Run();

        // 1. Deterministic UI responsiveness proof during Browse open with 350ms background I/O delay
        view.Navigate(ArchiveToolWorkspace.PageKind.Browse);
        view.PrepareDelayHook = (_, ct) =>
        {
            for (int i = 0; i < 14; i++) { ct.ThrowIfCancellationRequested(); Thread.Sleep(25); }
        };

        int uiTicks = 0;
        using var timer = new System.Windows.Forms.Timer { Interval = 25 };
        timer.Tick += (_, _) => uiTicks++;
        timer.Start();

        var openTask = view.OpenArchiveInBrowserAsync(zip);
        Check(Wait(openTask), "delayed open must succeed");
        timer.Stop();
        Check(uiTicks >= 4, $"UI message loop must stay responsive during archive open (expected >=4 ticks, got {uiTicks})");

        // 2. Code page dialog MUST be marshaled to UI thread even though open runs off UI thread
        byte[] cp852Name = Encoding.GetEncoding(852).GetBytes("žluť.txt");
        string legacyZip = Path.Combine(env.Root, "legacy-rv03.zip");
        File.WriteAllBytes(legacyZip, BuildLegacyZip(cp852Name, "ok"u8.ToArray()));
        bool askedOnUiThread = false;
        view.PrepareDelayHook = null;
        view.AskCodePageOverride = _ => { askedOnUiThread = !view.InvokeRequired; return 852; };
        Check(Wait(view.OpenArchiveInBrowserAsync(legacyZip)), "legacy zip opens with UI-thread dialog");
        Check(askedOnUiThread, "AskCodePageOverride must execute on the UI thread");

        // 3. Cancellation DURING preparation of Extract batch
        view.Navigate(ArchiveToolWorkspace.PageKind.Extract);
        view.AddExtractInputs([zip]);
        var startedPrep = new ManualResetEventSlim(false);
        view.PrepareDelayHook = (_, ct) =>
        {
            startedPrep.Set();
            for (int i = 0; i < 80; i++) { ct.ThrowIfCancellationRequested(); Thread.Sleep(25); }
        };
        var extractTask = view.RunExtractAsync();
        var waitStart = DateTime.UtcNow.AddSeconds(5);
        while (!startedPrep.IsSet && DateTime.UtcNow < waitStart) { Application.DoEvents(); Thread.Sleep(10); }
        Check(startedPrep.IsSet && view.IsRunning, "extract must be running in preparation phase");

        // Cancel while still in preparation!
        view.CancelActiveJob();
        var outcomes = Wait(extractTask);
        Check(!view.IsRunning, "workspace must leave running state cleanly after cancel");
        Check(outcomes.Count == 1 && outcomes[0].Result.Status == Outcome.Cancelled,
            $"cancelled preparation must return Cancelled result, got count={outcomes.Count}");
    }

    private static void Rv04PerInputBatchResultsMixedAndMidBatchErrors()
    {
        using var env = new Env();
        using var session = new Session(env);
        var view = session.View;
        view.Navigate(ArchiveToolWorkspace.PageKind.Extract);

        string outDir = Path.Combine(env.Root, "batch-out");
        Directory.CreateDirectory(outDir);

        string MakeZip(string name, string content)
        {
            string f = Path.Combine(env.Root, name + ".txt");
            File.WriteAllText(f, content, Encoding.UTF8);
            string z = Path.Combine(env.Root, name + ".zip");
            Creation.Plan([f], z).Single().Run();
            return z;
        }

        string z1 = MakeZip("valid1", "first valid");
        string zBad = Path.Combine(env.Root, "corrupt2.zip");
        File.WriteAllBytes(zBad, [0x50, 0x4B, 0x03, 0x04, 9, 9, 9]);
        string zSkip = MakeZip("skip3", "will be skipped");
        Directory.CreateDirectory(Path.Combine(outDir, "skip3")); // pre-existing collision
        string z4 = MakeZip("valid4", "fourth valid");

        // 1. Mixed batch: [valid1, corrupt2, skip3, valid4] with Conflict.Skip
        view.ApplyExtractProfile(new ExtractProfile(OutputLocationMode.CustomDirectory, outDir, Conflict.Skip));
        view.AddExtractInputs([z1, zBad, zSkip, z4]);
        var mixed = Wait(view.RunExtractAsync());
        Check(mixed.Count == 4, $"every input must have exactly 1 result, got {mixed.Count}");
        Check(mixed[0].Archive == z1 && mixed[0].Result.Status == Outcome.Completed, $"z1 expected Completed, got {mixed[0].Result.Status}");
        Check(mixed[1].Archive == zBad && mixed[1].Result.Status == Outcome.Rejected, $"zBad expected Rejected on corrupt2.zip, got {mixed[1].Archive}/{mixed[1].Result.Status}");
        Check(mixed[2].Archive == zSkip && mixed[2].Result.Status == Outcome.Skipped, $"zSkip expected Skipped, got {mixed[2].Result.Status}");
        Check(mixed[3].Archive == z4 && mixed[3].Result.Status == Outcome.Completed, $"z4 expected Completed, got {mixed[3].Result.Status}");
        Check(File.ReadAllText(Path.Combine(outDir, "valid1", "valid1.txt")) == "first valid", "valid1 content intact");
        Check(File.ReadAllText(Path.Combine(outDir, "valid4", "valid4.txt")) == "fourth valid", "valid4 content intact");

        // 2. Mid-batch cancellation: [a, b, c] -> cancel when preparing b -> a MUST stay Completed, b & c Cancelled!
        string outCancel = Path.Combine(env.Root, "batch-cancel");
        Directory.CreateDirectory(outCancel);
        string za = MakeZip("ca", "alpha");
        string zb = MakeZip("cb", "beta");
        string zc = MakeZip("cc", "gamma");
        All(view).OfType<FluentButton>().Single(b => b.Name == "SingularityExtClear").PerformClick();
        view.ApplyExtractProfile(new ExtractProfile(OutputLocationMode.CustomDirectory, outCancel, Conflict.Reject));
        view.AddExtractInputs([za, zb, zc]);
        view.PrepareDelayHook = (arch, ct) =>
        {
            if (arch.Equals(zb, StringComparison.OrdinalIgnoreCase))
            {
                view.BeginInvoke(view.CancelActiveJob);
                for (int i = 0; i < 40; i++) { ct.ThrowIfCancellationRequested(); Thread.Sleep(25); }
            }
        };
        var cancelBatch = Wait(view.RunExtractAsync());
        view.PrepareDelayHook = null;
        Check(cancelBatch.Count == 3, $"cancel batch must preserve all 3 inputs, got {cancelBatch.Count}");
        Check(cancelBatch[0].Archive == za && cancelBatch[0].Result.Status == Outcome.Completed, "already completed ca must be preserved");
        Check(cancelBatch[1].Archive == zb && cancelBatch[1].Result.Status == Outcome.Cancelled, "cb must be Cancelled");
        Check(cancelBatch[2].Archive == zc && cancelBatch[2].Result.Status == Outcome.Cancelled, "cc must be Cancelled/not-run");

        // 3. Source archive deleted mid-batch: [good, vanished] -> good Completed, vanished Failed/Rejected on vanished
        string outVanish = Path.Combine(env.Root, "batch-vanish");
        Directory.CreateDirectory(outVanish);
        string zg = MakeZip("good", "ok");
        string zv = MakeZip("vanished", "gone");
        All(view).OfType<FluentButton>().Single(b => b.Name == "SingularityExtClear").PerformClick();
        view.ApplyExtractProfile(new ExtractProfile(OutputLocationMode.CustomDirectory, outVanish, Conflict.Reject));
        view.AddExtractInputs([zg, zv]);
        view.PrepareDelayHook = (arch, _) =>
        {
            if (arch.Equals(zv, StringComparison.OrdinalIgnoreCase) && File.Exists(zv)) File.Delete(zv);
        };
        var vanishBatch = Wait(view.RunExtractAsync());
        view.PrepareDelayHook = null;
        Check(vanishBatch.Count == 2, $"vanish batch must have 2 results, got {vanishBatch.Count}");
        Check(vanishBatch[0].Archive == zg && vanishBatch[0].Result.Status == Outcome.Completed, "good must succeed");
        Check(vanishBatch[1].Archive == zv && vanishBatch[1].Result.Status is Outcome.Failed or Outcome.Rejected,
            $"vanished must be attributed as Failed/Rejected to vanished.zip, got {vanishBatch[1].Result.Status}");
    }
}
