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
    private readonly ModuleNavigationItem _navCompress = new("Komprimovat", (g, box, ink) => ArchiveIcons.Draw(g, ArchiveIcons.Compress, box, ink, ink)) { Name = "SingularityNavCompress" };
    private readonly ModuleNavigationItem _navExtract = new("Rozbalit", (g, box, ink) => ArchiveIcons.Draw(g, ArchiveIcons.Extract, box, ink, ink)) { Name = "SingularityNavExtract" };
    private readonly ModuleNavigationItem _navBrowse = new("Prohlížet", (g, box, ink) => ArchiveIcons.Draw(g, ArchiveIcons.Browse, box, ink, ink)) { Name = "SingularityNavBrowse" };
    private readonly ModuleNavigationItem _navVerify = new("Ověřit", (g, box, ink) => ArchiveIcons.Draw(g, ArchiveIcons.Verify, box, ink, ink)) { Name = "SingularityNavVerify" };
    private readonly Label _sidebarFooter = new() { Text = "ZIP / ZIP64 · Store & Deflate", Font = new Font("Segoe UI", 8.5f), UseMnemonic = false };

    private readonly RecoveryBanner _recoveryBanner = new();
    private readonly Panel _pageHost = new() { Dock = DockStyle.Fill, Margin = Padding.Empty };
    private ArchivePage _compressPage = null!, _extractPage = null!, _browsePage = null!, _verifyPage = null!;
    private ArchivePage[] Pages => [_compressPage, _extractPage, _browsePage, _verifyPage];

    private PageKind _page = PageKind.Compress;
    private ArchiveLook _look = new(true);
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

        BuildCompressPage();
        BuildExtractPage();
        BuildBrowsePage();
        BuildVerifyPage();

        _pageHost.Controls.AddRange([.. Pages]);
        RefreshCompressUi();
        RefreshExtractUi();
        RefreshVerifyUi();
        RefreshBrowseRows();

        _root.ColumnStyles.Add(new(SizeType.Absolute, ModuleLayoutTokens.SidebarWidth));
        _root.ColumnStyles.Add(new(SizeType.Percent, 100));
        _root.RowStyles.Add(new(SizeType.Percent, 100));
        _root.Controls.Add(_sidebar, 0, 0);
        _root.Controls.Add(_pageHost, 1, 0);
        Controls.Add(_root);

        _navCompress.Click += (_, _) => Navigate(PageKind.Compress);
        _navExtract.Click += (_, _) => Navigate(PageKind.Extract);
        _navBrowse.Click += (_, _) => Navigate(PageKind.Browse);
        _navVerify.Click += (_, _) => Navigate(PageKind.Verify);
        _recoveryBanner.Open.Click += (_, _) => OpenRecoveryDialog();
        foreach (var page in Pages) page.Cancel.Click += (_, _) => CancelActiveJob();

        ApplyTheme(dark: true);
        Navigate(PageKind.Compress);
        ResumeLayout(true);
        _ = RefreshRecoveryBannerAsync();
    }

    internal bool IsRunning => _running;
    internal PageKind CurrentPage => _page;
    internal bool RecoveryBannerVisible => _recoveryBanner.Visible;
    internal string RecoveryBannerText => _recoveryBanner.Text;
    /// <summary>The visible page and the parts of it (tests).</summary>
    internal ArchivePage Page => PageOf(_page);
    private ArchivePage PageOf(PageKind page) => page switch
    {
        PageKind.Extract => _extractPage, PageKind.Browse => _browsePage, PageKind.Verify => _verifyPage, _ => _compressPage
    };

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
        PageOf(page).BannerShown = _bannerShown;
        PageOf(page).TakeBanner(_recoveryBanner);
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

    private bool _bannerShown;

    private void ApplyRecoveryBanner(RecoveryInspection inspection)
    {
        if (inspection.HasError)
            _recoveryBanner.Say($"Chyba kontroly úložiště zotavení: {inspection.StoreError}", "Zkontrolovat…", error: true);
        else if (!inspection.IsClean)
        {
            int acl = inspection.Entries.Count(p => p.Kind == RecoveryKind.PublishedAclPending);
            int stage = inspection.Entries.Count(p => p.Kind == RecoveryKind.UnpublishedStaging);
            int conf = inspection.Entries.Count(p => p.Kind == RecoveryKind.Conflict);
            _recoveryBanner.Say($"Nedokončené zotavení ({inspection.Entries.Length}): publikováno bez práv: {acl}, nepublikovaný staging: {stage}, konflikty: {conf}.", "Zotavit…", error: false);
        }
        _bannerShown = inspection.HasError || !inspection.IsClean;
        Page.BannerShown = _bannerShown;
        Page.PerformLayout();
    }

    internal void RefreshRecoveryBanner() => _ = RefreshRecoveryBannerAsync();

    internal void OpenRecoveryDialog()
    {
        if (_running) return;
        using var dlg = new RecoveryDialog(_recovery, _look.Dark);
        dlg.ShowDialog(FindForm());
        _ = RefreshRecoveryBannerAsync();
    }

    internal void CancelActiveJob()
    {
        if (_activeTaskId is { } id) _tasks.Cancel(id);
        if (!_running) return;
        ShowJob("Ruším úlohu", "Uklízím dočasná data…", null);
        foreach (var page in Pages) page.DisableCancel();
    }

    /// <summary>The job is shown on every page, because it blocks the actions of all of them and can be cancelled from each.</summary>
    private void ShowJob(string title, string detail, double? value)
    {
        foreach (var page in Pages) page.Card.ShowJob(title, detail, value);
    }

    /// <summary>Runs at most one archive operation at a time off the UI thread through <see cref="ITaskService.StartTracked"/>.</summary>
    internal async Task<T?> RunJobAsync<T>(string title, long knownTotalBytes,
        Func<CancellationToken, Action<Phase, long, int, string?>, T> work,
        Func<T, WorkResult>? classify = null, ArchivePage? owner = null)
    {
        if (_running) return default;
        var page = owner ?? Page; // its card says how the job ended
        _running = true;
        foreach (var p in Pages) { p.Cancel.Enabled = true; p.SetRunning(true); }
        ShowJob(title, "Připravuje se…", knownTotalBytes > 0 ? 0 : null);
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
                        // A late report must not replace the result or the message about cancelling.
                        if (!IsDisposed && _running && !ct.IsCancellationRequested) ShowJob(title, detail, pct);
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
            if (!IsDisposed) page.Card.Show(new(CardState.Cancelled, "Operace byla zrušena", "Dočasná data jsou uklizená."));
            return default;
        }
        catch (Exception ex)
        {
            if (!IsDisposed) page.Card.Show(new(CardState.Failed, $"{title}: chyba", ex.Message));
            return default;
        }
        finally
        {
            _running = false;
            _activeTaskId = null;
            if (!IsDisposed)
            {
                UpdateActionButtons(); // first, because a disabled main button cannot take the focus back
                foreach (var p in Pages) { p.SetRunning(false); p.Card.EndJob(); }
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
        _compressPage.Main.Enabled = ready && _compressInputs.Count > 0;
        _extractPage.Main.Enabled = ready && _extractInputs.Count > 0;
        _verifyPage.Main.Enabled = ready && _verifyInputs.Count > 0;
        _compClear.Enabled = _compressInputs.Count > 0;
        _extClear.Enabled = _extractInputs.Count > 0;
        _verClear.Enabled = _verifyInputs.Count > 0;
        _compRemove.Enabled = _compressTable.List.SelectedIndices.Count > 0;
        _extRemove.Enabled = _extractTable.List.SelectedIndices.Count > 0;
        _verRemove.Enabled = _verifyTable.List.SelectedIndices.Count > 0;
        bool open = ready && _browseSessionInfo != null;
        _browseOpenBtn.Enabled = _browsePrompt.Enabled = ready;
        _browseReveal.Enabled = _browseSessionInfo != null;
        _browseExtractAll.Enabled = _browseVerify.Enabled = open;
        _browsePage.Main.Enabled = open && _browseTable.List.SelectedIndices.Count > 0;
        _recoveryBanner.Open.Enabled = ready;
    }

    internal int? AskCodePageForArchive(string archivePath)
    {
        if (AskCodePageOverride != null) return AskCodePageOverride(archivePath);
        using var dlg = new CodePageDialog(archivePath, _look.Dark);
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
        var look = _look = new ArchiveLook(dark);
        BackColor = _pageHost.BackColor = look.Tokens.Canvas;
        ForeColor = look.Tokens.Text;
        _sidebar.ApplyTheme(dark);
        var side = ControlTokens.For(dark); // the shared sidebar keeps its panel colour in every mode
        _nav.BackColor = _sidebarFooter.BackColor = side.Panel;
        _sidebarFooter.ForeColor = side.Muted;
        foreach (var item in (ModuleNavigationItem[])[_navCompress, _navExtract, _navBrowse, _navVerify])
            item.ApplyTheme(ArchiveToolModule.Id, dark);

        _recoveryBanner.ApplyTheme(look);
        foreach (var page in Pages) page.ApplyTheme(look);
        _compressProfiles.ApplyTheme(look);
        _extractProfiles.ApplyTheme(look);
        ThemeBrowsePage();
        Invalidate(true);
    }

    /// <summary>High contrast can be switched while the module is open; the Shell announces only its own themes.</summary>
    protected override void OnSystemColorsChanged(EventArgs e)
    {
        base.OnSystemColorsChanged(e);
        if (IsHandleCreated) BeginInvoke(() => { if (!IsDisposed) ApplyTheme(_look.Dark); });
    }

    // ---- Shared by the pages that keep a list of inputs --------------------------------------------------------------

    /// <summary>Adds paths that are not in the list yet.</summary>
    private static void AddPaths(List<string> inputs, IEnumerable<string> paths)
    {
        foreach (string p in paths)
        {
            string full = Path.GetFullPath(p);
            if (!inputs.Any(x => x.Equals(full, StringComparison.OrdinalIgnoreCase))) inputs.Add(full);
        }
    }

    private static void RemoveSelected(ArchiveTable table, List<string> inputs)
    {
        foreach (int idx in table.List.SelectedIndices.Cast<int>().OrderByDescending(i => i).ToArray())
            if (idx >= 0 && idx < inputs.Count) inputs.RemoveAt(idx);
    }

    /// <summary>The whole page accepts files; the parts of the page have no drop target of their own.</summary>
    private static void AcceptDrop(ArchivePage page, Action<IDataObject?> drop)
    {
        page.AllowDrop = true;
        page.DragEnter += (_, e) => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true ? DragDropEffects.Copy : DragDropEffects.None;
        page.DragDrop += (_, e) => drop(e.Data);
    }

    /// <summary>Archives from a drop; the rest is reported, also folders, which are not archives.</summary>
    private static (string[] Archives, List<string> Rejected) DroppedArchives(IDataObject? data)
    {
        var (accepted, rejected) = ArchiveNaming.FilterDrop(data);
        return ([.. accepted.Where(File.Exists)], [.. rejected, .. accepted.Where(p => !File.Exists(p)).Select(p => $"Složka není archiv ZIP: {p}")]);
    }

    /// <summary>Puts refused items in front of what the card says now.</summary>
    private static void ShowRejected(ArchiveCard card, IReadOnlyList<string> rejected)
    {
        if (rejected.Count == 0) return;
        var now = card.Content;
        card.Show(now with
        {
            Lines = [.. rejected.Select(r => new CardLine("Odmítnuto při přetažení: " + r, ArchiveIcons.Attention, Tone.Warning)), .. now.Lines]
        });
    }

    private string[] PickArchives(string title, bool many = true)
    {
        using var dlg = new OpenFileDialog { Title = title, Filter = "ZIP archivy (*.zip)|*.zip|Všechny soubory (*.*)|*.*", Multiselect = many, CheckFileExists = true };
        return dlg.ShowDialog(FindForm()) == DialogResult.OK ? dlg.FileNames : [];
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

/// <summary>The message about an unfinished recovery with the button that opens it.</summary>
internal sealed class RecoveryBanner : Control
{
    private ArchiveLook _look = new(true);
    private bool _error;
    public FluentButton Open { get; } = new() { Name = "SingularityRecoveryOpen", UseMnemonic = false };

    public RecoveryBanner()
    {
        Name = "SingularityRecoveryBanner";
        Visible = false;
        DoubleBuffered = true;
        ResizeRedraw = true;
        SetStyle(ControlStyles.Selectable, false);
        AccessibleRole = AccessibleRole.Alert;
        Controls.Add(Open);
    }

    public void Say(string text, string action, bool error)
    {
        Text = AccessibleName = text;
        Open.Text = action;
        _error = error;
        PerformLayout();
        Invalidate();
    }

    private int Px(int value) => LogicalToDeviceUnits(value);
    private int ButtonWidth => TextRenderer.MeasureText(Open.Text, Open.Font).Width + Px(28);
    private Rectangle TextArea(int width) => new(Px(44), Px(10), Math.Max(1, width - Px(44) - ButtonWidth - Px(26)), 0);
    private const TextFormatFlags Flags = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

    public override Size GetPreferredSize(Size proposed) => new(proposed.Width,
        Math.Max(Px(ControlTokens.Height), TextRenderer.MeasureText(Text, Font, new(TextArea(proposed.Width).Width, 0), Flags).Height) + Px(20));

    public void ApplyTheme(ArchiveLook look)
    {
        _look = look;
        BackColor = look.Tokens.Panel;
        ForeColor = look.Tokens.Text;
        look.Apply(Open);
        Invalidate(true);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (Open is not null) Open.SetBounds(Width - ButtonWidth - Px(12), (Height - Px(ControlTokens.Height)) / 2, ButtonWidth, Px(ControlTokens.Height));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Color ink = _look.Of(_error ? Tone.Error : Tone.Warning);
        using var pen = new Pen(ink);
        e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        ArchiveIcons.Draw(e.Graphics, ArchiveIcons.Attention, new RectangleF(Px(14), (Height - Px(18)) / 2f, Px(18), Px(18)), ink, BackColor);
        var area = TextArea(Width);
        int height = TextRenderer.MeasureText(Text, Font, new(area.Width, 0), Flags).Height;
        TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(area.X, (Height - height) / 2, area.Width, height + Px(2)), _look.Tokens.Text, Flags);
    }
}
