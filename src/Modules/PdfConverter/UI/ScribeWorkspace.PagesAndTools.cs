using System.ComponentModel;
using RadimHub.Controls;
using RadimHub.Modules.PdfConverter.Data;
using RadimHub.PdfProcessing;

namespace RadimHub.Modules.PdfConverter.UI;

/// <summary>
/// Scribe 0.3.0 &amp; 0.4.0 extensions: interactive page editor (reorder, rotate, remove, extract, split),
/// PDF compression presets, PDF-to-text extraction, and in-memory session password support (never saved).
/// </summary>
internal sealed partial class ScribeWorkspace
{
    private readonly ScribePageEditorView _pageEditor = new() { Visible = false };
    private readonly FluentComboBox _splitMode = Choice("ScribeSplitMode", "Rozdělit", "Nerozdělovat", "Po jedné stránce", "Po N stránkách", "Podle rozsahů");
    private readonly FluentTextBox _splitCount = Field("ScribeSplitCount", "Stránek v souboru", 4);
    private readonly Label _splitCountError = Note($"Zadejte 1 až {PdfLimits.MaxPages}.");
    private readonly FluentTextBox _splitRanges = Field("ScribeSplitRanges", "Rozsahy rozdělení", 400);
    private readonly Label _splitRangesError = Note("Např. 1-3, 4-6 nebo 1-2, 5; 3-4.");
    private readonly FluentComboBox _compressPreset = Choice("ScribeCompressPreset", "Úroveň zmenšení",
        "Na e-mail (96 DPI)", "Na čtení (150 DPI)", "Na tisk (220 DPI)");
    private readonly FluentComboBox _textHeaders = Choice("ScribeTextHeaders", "Záhlaví stránek",
        "Oddělovače stránek", "Souvislý text");
    private readonly FluentButton _passwordBtn = new() { Name = "ScribePassword", Text = "Zadat heslo PDF…", AccessibleName = "Zadat heslo pro chráněné PDF", Height = 34, Margin = new(0, 0, 0, 8), Visible = false };

    // Passwords live strictly in memory for this session and are never persisted to settings, profiles or logs.
    private readonly Dictionary<string, string> _passwords = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Test seam: returns a password for the given PDF file name instead of showing the modal dialog.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<string, string?>? PasswordOverride { get; set; }

    /// <summary>Test seam: returns the destination path for direct Save / Extract instead of showing SaveFileDialog.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<string, string?>? SaveFileOverride { get; set; }

    internal ScribePageEditorView PageEditor => _pageEditor;
    internal bool EditingPages => _state.Mode == ScribeMode.EditPages;

    private PdfSplitMode CurrentSplitMode => _splitMode.SelectedIndex switch
    {
        1 => PdfSplitMode.EveryPage,
        2 => PdfSplitMode.EveryNPages,
        3 => PdfSplitMode.ByRanges,
        _ => PdfSplitMode.None
    };

    private bool SplitOptionsValid => CurrentSplitMode switch
    {
        PdfSplitMode.EveryNPages => Number(_splitCount.Text, 1, PdfLimits.MaxPages) is not null,
        PdfSplitMode.ByRanges => PdfSplitRanges.TryParse(_splitRanges.Text, out _),
        _ => true
    };

    private void WirePagesAndTools()
    {
        _splitCount.Text = "2";
        _splitRanges.PlaceholderText = "1-3, 4-6 nebo 1-2, 5; 3-4";
        _compressPreset.SelectedIndex = 1; // Reading default

        _pageEditor.OpenRequested += PickPageEditorPdf;
        _pageEditor.SaveDirectRequested += () => _ = SaveEditedDirectAsync(selectedOnly: false);
        _pageEditor.ExtractSelectedRequested += () => _ = SaveEditedDirectAsync(selectedOnly: true);
        _pageEditor.StateChanged += () => { if (EditingPages) UpdateState(); };
        _pageEditor.FileDropped += paths =>
        {
            string? firstPdf = paths.FirstOrDefault(PdfComposition.IsPdf);
            if (firstPdf is not null) _ = OpenPdfInPageEditorAsync(firstPdf);
            else ShowStatus("Přetáhněte soubor PDF.", true);
        };
        _passwordBtn.Click += (_, _) => _ = PromptPasswordForListAsync();
        _tips.SetToolTip(_passwordBtn, "Zadat heslo pro chráněné PDF (nikam se neukládá)");
    }

    private void PickPageEditorPdf()
    {
        if (IsRunning) return;
        using var dialog = new OpenFileDialog { Title = "Otevřít PDF k úpravě stránek", Filter = "PDF (*.pdf)|*.pdf", Multiselect = false };
        if (dialog.ShowDialog(FindForm()) == DialogResult.OK)
            _ = OpenPdfInPageEditorAsync(dialog.FileName);
    }

    /// <summary>Opens one PDF in the interactive page editor; prompts for password in memory when protected.</summary>
    internal async Task<bool> OpenPdfInPageEditorAsync(string path, string? initialPassword = null)
    {
        if (IsRunning) return false;
        string full = Path.GetFullPath(path);
        string? password = initialPassword;
        if (password is null && _passwords.TryGetValue(full, out string? cached)) password = cached;

        while (true)
        {
            var result = await Task.Run<(bool Ok, int PageCount, (float W, float H)[] Sizes, bool Unlocked, PdfException? Error)>(() =>
            {
                try
                {
                    using var pdf = new PdfDocument(full, password);
                    var sizes = new (float W, float H)[pdf.PageCount];
                    for (int i = 0; i < pdf.PageCount; i++) sizes[i] = pdf.PageSizePt(i);
                    return (true, pdf.PageCount, sizes, pdf.WasPasswordProtected, null);
                }
                catch (PdfException ex) { return (false, 0, Array.Empty<(float, float)>(), false, ex); }
                catch (Exception ex) { return (false, 0, Array.Empty<(float, float)>(), false, new PdfException(PdfErrorCode.Unexpected, $"Neočekávaná chyba: {ex.Message}", ex)); }
            });

            if (IsDisposed) return false;
            if (result.Ok)
            {
                if (!string.IsNullOrEmpty(password)) _passwords[full] = password;
                _pageEditor.LoadDocument(full, password, result.PageCount, result.Sizes, result.Unlocked);
                _state.ShowLastOutput = false;
                _progress.Visible = false;
                ShowStatus(result.Unlocked ? "PDF otevřeno heslem (při uložení vznikne kopie bez hesla)." : "");
                UpdateState();
                return true;
            }
            if (result.Error?.Code == PdfErrorCode.Password)
            {
                string? entered = AskPassword(Path.GetFileName(full), password is not null ? result.Error.Message : null);
                if (string.IsNullOrEmpty(entered))
                {
                    ShowStatus(result.Error.Message, true);
                    return false;
                }
                password = entered;
                continue;
            }
            ShowStatus(result.Error?.Message ?? "PDF nelze otevřít.", true);
            return false;
        }
    }

    /// <summary>Saves the whole edited sequence or only selected pages directly to a user-chosen new PDF file.</summary>
    internal async Task<string?> SaveEditedDirectAsync(bool selectedOnly)
    {
        if (IsRunning || _pageEditor.SourcePath is not { } source) return null;
        IReadOnlyList<PdfPageSpec> pages = selectedOnly ? _pageEditor.SelectedPages : _pageEditor.Pages;
        if (pages.Count == 0)
        {
            ShowStatus(selectedOnly ? "Vyberte alespoň jednu stránku k vytažení." : "V dokumentu nezůstala žádná stránka.", true);
            return null;
        }

        string stem = Path.GetFileNameWithoutExtension(source);
        string suggested = selectedOnly ? $"{stem}_vybrane.pdf" : $"{stem}_upraveno.pdf";
        string? target = AskSaveFile(suggested, Path.GetDirectoryName(source));
        if (string.IsNullOrWhiteSpace(target)) return null;

        if (string.Equals(Path.GetFullPath(source), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase))
        {
            ShowStatus("Původní PDF se nikdy nepřepisuje. Zvolte jiný název souboru.", true);
            return null;
        }

        _pageEditor.Busy = true;
        ShowStatus(selectedOnly ? "Ukládají se vybrané stránky…" : "Ukládá se nové PDF…");
        try
        {
            await PdfPageEditor.SaveDirectAsync(source, target, pages, _pageEditor.SourcePassword);
            if (IsDisposed) return null;
            _state.LastFolder = Path.GetDirectoryName(target);
            _state.LastOutput = target;
            _state.ShowLastOutput = true;
            string extra = _pageEditor.UnlockedByPassword ? " (bez hesla)" : "";
            ShowStatus($"Hotovo: uloženo {Czech.Pages(pages.Count)} do „{Path.GetFileName(target)}“{extra}.");
            UpdateState();
            return target;
        }
        catch (PdfException error)
        {
            if (!IsDisposed) ShowStatus(error.Message, true);
            return null;
        }
        catch (Exception error)
        {
            if (!IsDisposed) ShowStatus($"Neočekávaná chyba: {error.Message}", true);
            return null;
        }
        finally
        {
            if (!IsDisposed) _pageEditor.Busy = false;
        }
    }

    private string? AskSaveFile(string suggestedName, string? initialDir)
    {
        if (SaveFileOverride is { } custom) return custom(suggestedName);
        using var dialog = new SaveFileDialog
        {
            Title = "Uložit jako nové PDF",
            Filter = "PDF (*.pdf)|*.pdf",
            FileName = suggestedName,
            InitialDirectory = initialDir ?? _outputDirectory ?? "",
            OverwritePrompt = true
        };
        return dialog.ShowDialog(FindForm()) == DialogResult.OK ? dialog.FileName : null;
    }

    private string? AskPassword(string fileName, string? error)
    {
        if (PasswordOverride is { } custom) return custom(fileName);
        using var dialog = new PdfPasswordDialog(_look, fileName, error);
        return dialog.ShowDialog(FindForm()) == DialogResult.OK ? dialog.EnteredPassword : null;
    }

    /// <summary>Asks for the password of a password-protected PDF in the batch list and re-inspects it.</summary>
    internal async Task<bool> PromptPasswordForListAsync(PdfItem? targetItem = null)
    {
        if (IsRunning) return false;
        PdfItem? item = targetItem
            ?? SelectedItems.FirstOrDefault(i => i.NeedsPassword)
            ?? _items.FirstOrDefault(i => i.NeedsPassword);
        if (item is null) return false;

        string? error = null;
        while (true)
        {
            string? entered = AskPassword(Path.GetFileName(item.Path), error);
            if (string.IsNullOrEmpty(entered)) return false;

            var check = await Task.Run<(bool Ok, int Pages, string Info, string? Error)>(() =>
            {
                try
                {
                    if (item.Mode == ScribeMode.Compose)
                    {
                        var (pages, details) = PdfComposition.Inspect(item.Path, entered);
                        return (true, pages, string.IsNullOrEmpty(details) ? "otevřeno heslem" : $"otevřeno heslem, {details}", null);
                    }
                    using var pdf = new PdfDocument(item.Path, entered);
                    return (true, pdf.PageCount, "otevřeno heslem", null);
                }
                catch (PdfException ex) { return (false, 0, "", ex.Message); }
                catch (Exception ex) { return (false, 0, "", ex.Message); }
            });

            if (IsDisposed) return false;
            if (check.Ok)
            {
                _passwords[item.Path] = entered;
                item.NeedsPassword = false;
                item.Error = null;
                item.State = null;
                item.Pages = check.Pages;
                item.Info = check.Info;
                item.Inspected = true;
                if (_items.IndexOf(item) is >= 0 and var idx) _table.Update(idx);
                ShowStatus($"Soubor „{Path.GetFileName(item.Path)}“ je pro tuto relaci odemčený.");
                UpdateState();
                return true;
            }
            error = check.Error;
            if (PasswordOverride is not null)
            {
                ShowStatus(error ?? "Zadané heslo pro PDF není správné.", true);
                return false;
            }
        }
    }

    private IReadOnlyDictionary<string, string>? SnapshotPasswords() =>
        _passwords.Count == 0 ? null : new Dictionary<string, string>(_passwords, StringComparer.OrdinalIgnoreCase);

    /// <summary>Runs the EditPages save/split action via the standard Scribe output folder + batch log pipeline.</summary>
    private async Task RunPageEditorBatchAsync()
    {
        if (IsRunning || _pageEditor.SourcePath is not { } source || _pageEditor.Pages.Count == 0 || !SplitOptionsValid || !NameIsValid)
            return;

        string parent = _outputDirectory ?? Path.GetDirectoryName(source)!;
        string customName = _name.Text.Trim();
        var options = new PdfPageEditOptions
        {
            Pages = [.. _pageEditor.Pages],
            SplitMode = CurrentSplitMode,
            PagesPerFile = Number(_splitCount.Text, 1, PdfLimits.MaxPages) ?? 1,
            Ranges = _splitRanges.Text.Trim(),
            OutputName = customName.Length > 0 ? customName : null,
            Password = _pageEditor.SourcePassword
        };
        string splitDesc = options.SplitMode switch
        {
            PdfSplitMode.EveryPage => "rozdělit po jedné stránce",
            PdfSplitMode.EveryNPages => $"rozdělit po {options.PagesPerFile} stránkách",
            PdfSplitMode.ByRanges => $"rozdělit dle rozsahů ({options.Ranges})",
            _ => "jedno upravené PDF"
        };
        var job = new Job(ScribeMode.EditPages, $"Upravit stránky · {splitDesc}", options.SplitMode == PdfSplitMode.None,
            (folder, progress, token) => PdfPageEditor.RunAsync(source, folder, options, progress, token));

        var finished = new TaskCompletionSource<Outcome>(TaskCreationOptions.RunContinuationsAsynchronously);
        var batch = new BatchProgress(1);
        try
        {
            _taskId = _tasks.StartTracked(ScribeModule.Id, $"{job.Name} ({Path.GetFileName(source)})", async (token, progress) =>
            {
                batch.Overall = progress;
                var outcome = await RunAsync(job, parent, batch, token).ConfigureAwait(false);
                finished.SetResult(outcome);
                return Classify(job, outcome);
            });
        }
        catch (InvalidOperationException error) { ShowStatus($"{job.Name} nelze spustit. " + error.Message, true); return; }

        _batch = batch;
        _job = job;
        _work = finished.Task;
        _canceling = false;
        _pageEditor.Busy = true;
        _progress.Value = 0;
        _progress.Visible = true;
        ShowStatus($"{job.Name} začíná…");
        UpdateState();
        _timer.Start();

        var end = await finished.Task;
        if (IsDisposed) return;
        _timer.Stop();
        _progress.Value = 1;
        _batch = null;
        _pageEditor.Busy = false;
        if (end.Result is not null && batch.Folder is not null)
        {
            _state.LastFolder = batch.Folder;
            _state.LastOutput = CommonPdf(job, end.Result) ?? batch.Folder;
            _state.ShowLastOutput = true;
        }
        Finish(job, end);
        UpdateState();
    }
}
