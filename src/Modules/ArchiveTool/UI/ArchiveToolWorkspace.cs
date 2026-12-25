using System.ComponentModel;
using System.Diagnostics;
using RadimHub.ArchiveProcessing;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Modules.ArchiveTool.Data;

namespace RadimHub.Modules.ArchiveTool.UI;

/// <summary>
/// Main workspace of Singularity (AT-C-01..AT-C-04):
/// four focused pages (Komprimovat, Rozbalit, Prohlížet, Ověřit), unified single-job ITaskService execution,
/// cooperative cancellation, AT-B-RV-01 recovery banner and Fluent Light/Dark styling.
/// </summary>
internal sealed partial class ArchiveToolWorkspace : UserControl
{
    internal enum PageKind { Compress, Extract, Browse, Verify }

    private readonly ArchiveToolServices _services;
    private readonly RecoveryStore _recovery;
    private readonly ITaskService _tasks;

    private readonly TableLayoutPanel _root = new() { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
    private readonly ModuleSidebar _sidebar;
    private readonly ModuleSidebarStack _nav = new() { Padding = new(0, 4, 0, 0) };
    private readonly ModuleNavigationItem _navCompress = new("Komprimovat", "\uE8B7") { Name = "SingularityNavCompress" };
    private readonly ModuleNavigationItem _navExtract = new("Rozbalit", "\uE8DE") { Name = "SingularityNavExtract" };
    private readonly ModuleNavigationItem _navBrowse = new("Prohlížet", "\uE8A5") { Name = "SingularityNavBrowse" };
    private readonly ModuleNavigationItem _navVerify = new("Ověřit", "\uE73E") { Name = "SingularityNavVerify" };
    private readonly Label _sidebarFooter = new() { Text = "ZIP / ZIP64 · Store & Deflate", Font = new Font("Segoe UI", 8.5f), UseMnemonic = false };

    private readonly TableLayoutPanel _main = new() { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = Padding.Empty };
    private readonly TableLayoutPanel _recoveryBanner = new() { Name = "SingularityRecoveryBanner", Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Visible = false, Padding = new(14, 8, 14, 8), Margin = new(14, 10, 14, 0) };
    private readonly Label _recoveryText = new() { Name = "SingularityRecoveryText", AutoSize = true, UseMnemonic = false, Anchor = AnchorStyles.Left };
    private readonly FluentButton _recoveryBtn = new() { Name = "SingularityRecoveryOpen", Text = "Zotavit…", Primary = true, Size = new(104, 30) };

    private readonly Panel _pageHost = new() { Dock = DockStyle.Fill, Padding = new(14, 10, 14, 8) };
    private readonly TableLayoutPanel _jobBar = new() { Name = "SingularityJobBar", Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 3, Padding = new(14, 8, 14, 10), Margin = Padding.Empty };
    private readonly Label _jobStatus = new() { Name = "SingularityJobStatus", Text = "Připraveno.", AutoSize = true, UseMnemonic = false, Anchor = AnchorStyles.Left };
    private readonly ProgressBar _jobProgress = new() { Name = "SingularityJobProgress", Width = 220, Height = 16, Visible = false, Anchor = AnchorStyles.Right, Margin = new(8, 4, 8, 0) };
    private readonly FluentButton _jobCancel = new() { Name = "SingularityJobCancel", Text = "Zrušit úlohu", Size = new(118, 30), Visible = false };

    private readonly Panel _compressPage = new() { Name = "SingularityCompressPage", Dock = DockStyle.Fill };
    private readonly Panel _extractPage = new() { Name = "SingularityExtractPage", Dock = DockStyle.Fill, Visible = false };
    private readonly Panel _browsePage = new() { Name = "SingularityBrowsePage", Dock = DockStyle.Fill, Visible = false };
    private readonly Panel _verifyPage = new() { Name = "SingularityVerifyPage", Dock = DockStyle.Fill, Visible = false };

    private PageKind _page = PageKind.Compress;
    private ControlTokens _tokens = ControlTokens.Dark;
    private Color _accent = RadimHub.VisualIdentity.ModuleIdentity.For("ArchiveTool").AccentFor(true);
    private bool _dark = true;
    private Guid? _activeTaskId;
    private bool _running;
    private int _recoveryInspectSeq;
    private readonly CancellationTokenSource _lifetimeCts = new();

    public ArchiveToolWorkspace(ArchiveToolServices services, RecoveryStore recovery, ITaskService tasks)
    {
        _services = services;
        _recovery = recovery;
        _tasks = tasks;

        Name = "SingularityWorkspace";
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 9.5f);
        MinimumSize = new Size(ModuleLayoutTokens.SidebarWidth + 520, 460);

        _nav.Controls.AddRange([_navCompress, _navExtract, _navBrowse, _navVerify]);
        _sidebar = new ModuleSidebar(
            new ModuleBrandHeader("ArchiveTool", "Singularity", "Komprese a správa archivů"),
            _nav,
            _sidebarFooter);

        _recoveryBanner.ColumnStyles.Add(new(SizeType.Percent, 100));
        _recoveryBanner.ColumnStyles.Add(new(SizeType.AutoSize));
        _recoveryBanner.Controls.Add(_recoveryText, 0, 0);
        _recoveryBanner.Controls.Add(_recoveryBtn, 1, 0);

        _jobBar.ColumnStyles.Add(new(SizeType.Percent, 100));
        _jobBar.ColumnStyles.Add(new(SizeType.AutoSize));
        _jobBar.ColumnStyles.Add(new(SizeType.AutoSize));
        _jobBar.Controls.Add(_jobStatus, 0, 0);
        _jobBar.Controls.Add(_jobProgress, 1, 0);
        _jobBar.Controls.Add(_jobCancel, 2, 0);

        BuildCompressPage();
        BuildExtractPage();
        BuildBrowsePage();
        BuildVerifyPage();

        _pageHost.Controls.AddRange([_compressPage, _extractPage, _browsePage, _verifyPage]);

        _main.ColumnStyles.Add(new(SizeType.Percent, 100));
        _main.RowStyles.Add(new(SizeType.AutoSize));
        _main.RowStyles.Add(new(SizeType.Percent, 100));
        _main.RowStyles.Add(new(SizeType.AutoSize));
        _main.Controls.Add(_recoveryBanner, 0, 0);
        _main.Controls.Add(_pageHost, 0, 1);
        _main.Controls.Add(_jobBar, 0, 2);

        _root.ColumnStyles.Add(new(SizeType.Absolute, ModuleLayoutTokens.SidebarWidth));
        _root.ColumnStyles.Add(new(SizeType.Percent, 100));
        _root.RowStyles.Add(new(SizeType.Percent, 100));
        _root.Controls.Add(_sidebar, 0, 0);
        _root.Controls.Add(_main, 1, 0);
        Controls.Add(_root);

        _navCompress.Click += (_, _) => Navigate(PageKind.Compress);
        _navExtract.Click += (_, _) => Navigate(PageKind.Extract);
        _navBrowse.Click += (_, _) => Navigate(PageKind.Browse);
        _navVerify.Click += (_, _) => Navigate(PageKind.Verify);
        _recoveryBtn.Click += (_, _) => OpenRecoveryDialog();
        _jobCancel.Click += (_, _) => CancelActiveJob();

        ApplyTheme(dark: true);
        Navigate(PageKind.Compress);
        ResumeLayout(true);
        _ = RefreshRecoveryBannerAsync();
    }

    internal bool IsRunning => _running;
    internal PageKind CurrentPage => _page;
    internal string JobStatusText => _jobStatus.Text;
    internal bool RecoveryBannerVisible => _recoveryBanner.Visible;
    internal string RecoveryBannerText => _recoveryText.Text;

    /// <summary>Test seam for code page selection without opening a modal dialog.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<string, int?>? AskCodePageOverride { get; set; }

    /// <summary>Test seam for injecting deterministic I/O delay off the UI thread during archive preparation/opening.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Action<string, CancellationToken>? PrepareDelayHook { get; set; }

    /// <summary>Test seam for simulating recovery store inspection outcomes (including store errors).</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<RecoveryInspection>? InspectRecoveryOverride { get; set; }

    internal void Navigate(PageKind page)
    {
        _page = page;
        _compressPage.Visible = page == PageKind.Compress;
        _extractPage.Visible = page == PageKind.Extract;
        _browsePage.Visible = page == PageKind.Browse;
        _verifyPage.Visible = page == PageKind.Verify;
        _navCompress.IsSelected = page == PageKind.Compress;
        _navExtract.IsSelected = page == PageKind.Extract;
        _navBrowse.IsSelected = page == PageKind.Browse;
        _navVerify.IsSelected = page == PageKind.Verify;
    }

    internal async Task<RecoveryInspection> RefreshRecoveryBannerAsync()
    {
        int seq = Interlocked.Increment(ref _recoveryInspectSeq);
        CancellationToken ct = _lifetimeCts.Token;
        RecoveryInspection inspection;
        try
        {
            inspection = await Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                return InspectRecoveryOverride != null ? InspectRecoveryOverride() : _recovery.InspectDetailed();
            }, ct);
        }
        catch (OperationCanceledException)
        {
            return new([], null);
        }
        catch (Exception ex)
        {
            inspection = new([], $"Chyba při kontrole úložiště zotavení: {ex.Message}");
        }

        if (IsDisposed || seq != Volatile.Read(ref _recoveryInspectSeq)) return inspection;
        ApplyRecoveryBanner(inspection);
        return inspection;
    }

    private void ApplyRecoveryBanner(RecoveryInspection inspection)
    {
        if (inspection.HasError)
        {
            _recoveryText.Text = $"Chyba kontroly úložiště zotavení: {inspection.StoreError}";
            _recoveryText.ForeColor = Color.IndianRed;
            _recoveryBtn.Text = "Zkontrolovat…";
            _recoveryBanner.Visible = true;
            return;
        }
        if (inspection.IsClean)
        {
            _recoveryBanner.Visible = false;
            return;
        }
        int acl = inspection.Entries.Count(p => p.Kind == RecoveryKind.PublishedAclPending);
        int stage = inspection.Entries.Count(p => p.Kind == RecoveryKind.UnpublishedStaging);
        int conf = inspection.Entries.Count(p => p.Kind == RecoveryKind.Conflict);
        _recoveryText.Text = $"Nedokončené zotavení ({inspection.Entries.Length}): publikováno bez práv: {acl}, nepublikovaný staging: {stage}, konflikty: {conf}.";
        _recoveryText.ForeColor = _tokens.Text;
        _recoveryBtn.Text = "Zotavit…";
        _recoveryBanner.Visible = true;
    }

    internal void RefreshRecoveryBanner() => _ = RefreshRecoveryBannerAsync();

    internal void OpenRecoveryDialog()
    {
        if (_running) return;
        using var dlg = new RecoveryDialog(_recovery, _dark);
        dlg.ShowDialog(FindForm());
        _ = RefreshRecoveryBannerAsync();
    }

    internal void CancelActiveJob()
    {
        if (_activeTaskId is { } id) _tasks.Cancel(id);
        _jobStatus.Text = "Ruším operaci a uklízím dočasná data…";
        _jobCancel.Enabled = false;
    }

    /// <summary>Runs at most one archive operation at a time off the UI thread through <see cref="ITaskService.StartTracked"/>.</summary>
    internal async Task<T?> RunJobAsync<T>(string title, long knownTotalBytes,
        Func<CancellationToken, Action<Phase, long, int, string?>, T> work,
        Func<T, WorkResult>? classify = null)
    {
        if (_running) return default;
        _running = true;
        _jobCancel.Visible = true;
        _jobCancel.Enabled = true;
        _jobProgress.Visible = true;
        _jobProgress.Style = knownTotalBytes > 0 ? ProgressBarStyle.Continuous : ProgressBarStyle.Marquee;
        _jobProgress.Value = 0;
        _jobStatus.Text = $"{title}…";
        UpdateActionButtons();

        var tcs = new TaskCompletionSource<T?>(TaskCreationOptions.RunContinuationsAsynchronously);
        // TaskService.StartCore already executes on a background thread; no nested Task.Run needed (PLAT-F04).
        _activeTaskId = _tasks.StartTracked("ArchiveTool", title, (ct, taskProgress) =>
        {
            void Report(Phase phase, long bytes, int entries, string? note)
            {
                double? pct = knownTotalBytes > 0 ? Math.Clamp((double)bytes / knownTotalBytes, 0, 1) : null;
                if (pct is { } pv) taskProgress.Report(pv);
                string detail = $"{ArchiveNaming.PhaseLabel(phase)} · {entries:N0} pol. · {ArchiveNaming.FormatBytes(bytes)}"
                    + (string.IsNullOrEmpty(note) ? "" : $" · {note}");
                if (!IsDisposed && IsHandleCreated)
                {
                    BeginInvoke(() =>
                    {
                        if (IsDisposed) return;
                        _jobStatus.Text = detail;
                        if (pct is { } p)
                        {
                            _jobProgress.Style = ProgressBarStyle.Continuous;
                            _jobProgress.Value = Math.Clamp((int)(p * 100), 0, 100);
                        }
                        else _jobProgress.Style = ProgressBarStyle.Marquee;
                    });
                }
            }

            try
            {
                T result = work(ct, Report);
                WorkResult tracked = classify is not null
                    ? classify(result)
                    : new WorkResult(WorkState.Completed, "Dokončeno.");
                tcs.TrySetResult(result);
                return Task.FromResult(tracked);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                tcs.TrySetCanceled(ct);
                return Task.FromResult(new WorkResult(WorkState.Canceled, "Operace byla zrušena před dokončením."));
            }
            catch (Exception ex)
            {
                tcs.TrySetException(ex);
                return Task.FromResult(new WorkResult(WorkState.Failed, ex.Message));
            }
        });

        try
        {
            return await tcs.Task;
        }
        catch (OperationCanceledException)
        {
            if (!IsDisposed) _jobStatus.Text = "Operace byla zrušena a dočasná data uklizena.";
            return default;
        }
        catch (Exception ex)
        {
            if (!IsDisposed) _jobStatus.Text = $"Chyba: {ex.Message}";
            return default;
        }
        finally
        {
            _running = false;
            _activeTaskId = null;
            if (!IsDisposed)
            {
                _jobCancel.Visible = false;
                _jobProgress.Visible = false;
                UpdateActionButtons();
                _ = RefreshRecoveryBannerAsync();
            }
        }
    }

    internal static WorkResult ClassifySingleResult(Result r) => r.Status switch
    {
        Outcome.Completed => new(WorkState.Completed, $"Dokončeno ({r.Entries:N0} pol.)."),
        Outcome.Partial => new(WorkState.Completed, string.IsNullOrWhiteSpace(r.Detail) ? "Částečně dokončeno." : r.Detail),
        Outcome.Skipped => new(WorkState.Completed, string.IsNullOrWhiteSpace(r.Detail) ? "Přeskočeno." : r.Detail),
        Outcome.Cancelled => new(WorkState.Canceled, string.IsNullOrWhiteSpace(r.Detail) ? "Operace byla zrušena." : r.Detail),
        _ => new(WorkState.Failed, string.IsNullOrWhiteSpace(r.Detail) ? "Operace selhala." : r.Detail)
    };

    internal static WorkResult ClassifyBatchResults(IReadOnlyList<Result> results)
    {
        if (results.Count == 0) return new(WorkState.Completed, "Žádné položky ke zpracování.");
        int completed = results.Count(r => r.Status is Outcome.Completed or Outcome.Partial);
        int skipped = results.Count(r => r.Status == Outcome.Skipped);
        int cancelled = results.Count(r => r.Status == Outcome.Cancelled);
        int failed = results.Count(r => r.Status is Outcome.Failed or Outcome.Rejected);
        if (failed > 0)
            return new(WorkState.Failed, completed > 0
                ? $"Částečně dokončeno: {completed} z {results.Count}, chyby: {failed}{(cancelled > 0 ? $", zrušeno: {cancelled}" : "")}."
                : $"Selhalo ({failed} z {results.Count}).");
        if (completed > 0 && cancelled > 0)
            return new(WorkState.Completed, $"Částečně dokončeno: {completed} z {results.Count} (zrušeno: {cancelled}).");
        if (completed == 0 && skipped == 0 && cancelled > 0)
            return new(WorkState.Canceled, "Operace byla zrušena před publikováním výstupu.");
        return new(WorkState.Completed, skipped > 0
            ? $"Dokončeno: {completed}, přeskočeno: {skipped}."
            : $"Dokončeno ({completed}).");
    }

    internal static WorkResult ClassifyVerifyResults(IReadOnlyList<(string Archive, bool Ok, string Summary)> results)
    {
        if (results.Count == 0) return new(WorkState.Completed, "Žádné archivy k ověření.");
        int ok = results.Count(r => r.Ok);
        int cancelled = results.Count(r => !r.Ok && r.Summary.StartsWith("Zrušeno", StringComparison.OrdinalIgnoreCase));
        int failed = results.Count - ok - cancelled;
        if (failed > 0)
            return new(WorkState.Failed, $"Ověřeno {ok} z {results.Count}, chyby: {failed}{(cancelled > 0 ? $", zrušeno: {cancelled}" : "")}.");
        if (ok > 0 && cancelled > 0)
            return new(WorkState.Completed, $"Částečně ověřeno: {ok} z {results.Count} (zrušeno: {cancelled}).");
        if (ok == 0 && cancelled > 0)
            return new(WorkState.Canceled, "Ověření bylo zrušeno.");
        return new(WorkState.Completed, $"Ověřeno bez chyby ({ok}).");
    }

    private void UpdateActionButtons()
    {
        bool ready = !_running;
        _compressRun.Enabled = ready && _compressInputs.Count > 0;
        _extractRun.Enabled = ready && _extractInputs.Count > 0;
        _verifyRun.Enabled = ready && _verifyInputs.Count > 0;
        _browseOpenBtn.Enabled = ready;
        _browseExtractAll.Enabled = ready && _browseSessionInfo != null;
        _browseExtractSel.Enabled = ready && _browseSessionInfo != null && _browseList.SelectedIndices.Count > 0;
        _browseVerify.Enabled = ready && _browseSessionInfo != null;
        _recoveryBtn.Enabled = ready;
    }

    internal int? AskCodePageForArchive(string archivePath)
    {
        if (AskCodePageOverride != null) return AskCodePageOverride(archivePath);
        using var dlg = new CodePageDialog(archivePath, _dark);
        return dlg.ShowDialog(FindForm()) == DialogResult.OK ? dlg.SelectedCodePage : null;
    }

    /// <summary>Marshals code page selection onto the UI thread when invoked from a background ITaskService worker (AT-C-RV-03).</summary>
    internal int? AskCodePageOnUiThread(string archivePath, CancellationToken ct)
    {
        if (ct.IsCancellationRequested || IsDisposed) return null;
        if (!InvokeRequired) return AskCodePageForArchive(archivePath);
        if (!IsHandleCreated) return AskCodePageOverride?.Invoke(archivePath);
        return (int?)Invoke(new Func<int?>(() => ct.IsCancellationRequested || IsDisposed ? null : AskCodePageForArchive(archivePath)));
    }

    internal static void RenderArtworkSheet(Bitmap sheet)
    {
        var id = RadimHub.VisualIdentity.ModuleIdentity.For("ArchiveTool");
        if (id.Motif != RadimHub.VisualIdentity.ModuleMotif.Singularity)
            throw new InvalidOperationException("ArchiveTool motif must be Singularity.");
        using var g = Graphics.FromImage(sheet);
        g.Clear(Color.FromArgb(24, 28, 36));
        RadimHub.VisualIdentity.ModuleArtworkDrawing.Draw(g, new RectangleF(16, 16, 120, 92), id.Motif, id.Ink(true), id.AccentFor(true), RadimHub.VisualIdentity.ArtworkMode.Hero);
        RadimHub.VisualIdentity.ModuleArtworkDrawing.Draw(g, new RectangleF(160, 24, 64, 64), id.Motif, id.Ink(true), id.AccentFor(true), RadimHub.VisualIdentity.ArtworkMode.Compact);
        RadimHub.VisualIdentity.ModuleArtworkDrawing.Draw(g, new RectangleF(248, 44, 20, 20), id.Motif, id.Ink(true), id.AccentFor(true), RadimHub.VisualIdentity.ArtworkMode.Compact);
        RadimHub.VisualIdentity.ModuleArtworkDrawing.Draw(g, new RectangleF(290, 16, 120, 92), id.Motif, id.Ink(true), id.AccentFor(true), RadimHub.VisualIdentity.ArtworkMode.Background);
        RadimHub.VisualIdentity.ModuleArtworkDrawing.DrawMono(g, new RectangleF(430, 32, 48, 48), id.Motif, Color.White, Color.Black);

        using var lightBg = new SolidBrush(Color.FromArgb(245, 247, 250));
        g.FillRectangle(lightBg, 0, 130, sheet.Width, sheet.Height - 130);
        RadimHub.VisualIdentity.ModuleArtworkDrawing.Draw(g, new RectangleF(16, 146, 120, 92), id.Motif, id.Ink(false), id.AccentFor(false), RadimHub.VisualIdentity.ArtworkMode.Hero);
        RadimHub.VisualIdentity.ModuleArtworkDrawing.Draw(g, new RectangleF(160, 154, 64, 64), id.Motif, id.Ink(false), id.AccentFor(false), RadimHub.VisualIdentity.ArtworkMode.Compact);
        RadimHub.VisualIdentity.ModuleArtworkDrawing.Draw(g, new RectangleF(248, 174, 20, 20), id.Motif, id.Ink(false), id.AccentFor(false), RadimHub.VisualIdentity.ArtworkMode.Compact);
        RadimHub.VisualIdentity.ModuleArtworkDrawing.Draw(g, new RectangleF(290, 146, 120, 92), id.Motif, id.Ink(false), id.AccentFor(false), RadimHub.VisualIdentity.ArtworkMode.Background);
    }

    internal static void OpenInExplorer(string path)
    {
        try
        {
            if (File.Exists(path))
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true })?.Dispose();
            else if (Directory.Exists(path))
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true })?.Dispose();
        }
        catch { }
    }

    public void ApplyTheme(bool dark)
    {
        _dark = dark;
        _tokens = dark ? ControlTokens.Dark : ControlTokens.Light;
        _accent = RadimHub.VisualIdentity.ModuleIdentity.For("ArchiveTool").AccentFor(dark);

        BackColor = _tokens.Canvas;
        ForeColor = _tokens.Text;
        _sidebar.ApplyTheme(dark);
        _nav.BackColor = _sidebarFooter.BackColor = _tokens.Panel;
        _sidebarFooter.ForeColor = _tokens.Muted;
        foreach (var item in (ModuleNavigationItem[])[_navCompress, _navExtract, _navBrowse, _navVerify])
            item.ApplyTheme("ArchiveTool", dark);

        _main.BackColor = _pageHost.BackColor = _tokens.Canvas;
        _recoveryBanner.BackColor = _tokens.Panel;
        _recoveryText.ForeColor = _tokens.Text;
        _recoveryBtn.ApplyTheme(_tokens, _accent);
        _jobBar.BackColor = _tokens.Panel;
        _jobStatus.ForeColor = _tokens.Text;
        _jobCancel.ApplyTheme(_tokens, _accent);

        ThemeCompressPage();
        ThemeExtractPage();
        ThemeBrowsePage();
        ThemeVerifyPage();
        Invalidate(true);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _lifetimeCts.Cancel();
            if (_activeTaskId is { } id) _tasks.Cancel(id);
            _activeTaskId = null;
            _lifetimeCts.Dispose();
        }
        base.Dispose(disposing);
    }
}

internal static class ArchiveToolButtonExtensions
{
    public static void ApplyTheme(this FluentButton button, ControlTokens tokens, Color accent)
    {
        button.Accent = accent;
        button.BackColor = button.Primary ? accent : tokens.Raised;
        button.ForeColor = button.Primary ? Color.White : tokens.Text;
        button.FlatAppearance.BorderColor = button.Primary ? accent : tokens.Border;
        button.Invalidate();
    }
}
