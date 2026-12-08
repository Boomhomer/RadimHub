using System.Globalization;
using RadimHub.Controls;
using RadimHub.ImageProcessing;

namespace RadimHub.Modules.ImageConverter;

/// <summary>Which settings or file the result side of the preview shows (IC-E, RH-023).</summary>
internal enum PreviewResultSource { Applied, Draft, Published }

// IC-E1 (RH-023): the result preview. The original and the result are rendered by the engine (ImagePreviewRenderer) through
// the same conversion as a batch; the workspace only decides what to render, when, and shows it. Work runs as internal
// tracked jobs of the workspace (IC-B F-06): debounced, one at a time, older generations are cancelled and never shown.
internal sealed partial class ConverterWorkspace
{
    private readonly FlowLayoutPanel _viewerBar = new() { Name = "PreviewToolbar", Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
        WrapContents = true, Padding = new(0, 0, 0, 4), Margin = Padding.Empty };
    private readonly Panel _viewerHost = new() { Name = "PreviewHost", Dock = DockStyle.Fill, Margin = Padding.Empty };
    private readonly FluentComboBox _viewMode = new() { Name = "PreviewMode", DropDownStyle = ComboBoxStyle.DropDownList, Width = 120, AccessibleName = "Režim náhledu",
        Margin = new(0, 0, 6, 4) };
    private readonly FluentComboBox _resultSource = new() { Name = "PreviewResultSource", DropDownStyle = ComboBoxStyle.DropDownList, Width = 150,
        AccessibleName = "Co ukazuje výsledek", Margin = new(0, 0, 6, 4) };
    private readonly FluentButton _fitView = PreviewButton("PreviewFit", "Přizpůsobit", "Přizpůsobit náhled ploše (0)");
    private readonly FluentButton _actualView = PreviewButton("PreviewActual", "1:1", "Skutečné pixely obrázku (1)");
    private readonly FluentButton _exactResult = PreviewButton("PreviewExact", "Přesně", "Vyhodnotí cílovou velikost souboru celým hledáním kvality jako konverze");
    private readonly FluentButton _expandPreview = PreviewButton("PreviewExpand", "Zvětšit", "Skrýt seznam a použít celou plochu pro náhled");
    private readonly Label _zoomText = new() { Name = "PreviewZoom", AutoSize = true, Margin = new(2, 7, 6, 4), UseMnemonic = false, AccessibleName = "Přiblížení" };
    private readonly ImagePreviewRenderer _renderer = new();
    private WorkspaceJobs.Job<ResultContent>? _resultJob;
    private long _resultGeneration, _resultJobGeneration;
    private long? _resultDue;
    private ResultKey? _resultShown, _resultRunning;
    private bool _exactRequested;
    private ImageRenderedPreview? _originalInfo, _resultInfo;
    private string? _resultProblem;
    private PreviewResultSource _resultShownSource;
    private bool _previewExpanded;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<CancellationToken, Task>? ResultGateForTest { get; set; }

    internal PrismCompareView PreviewView => _preview;
    internal ImageRenderedPreview? ResultPreview => _resultInfo;
    internal ImageRenderedPreview? OriginalPreview => _originalInfo;
    internal string? ResultProblem => _resultProblem;
    internal PreviewResultSource ResultSource => _resultShownSource;
    internal bool ResultPending => _resultJob is not null || _resultDue is not null;
    internal string PreviewInfoText => _details.Text;
    internal string? ResultPathForTest => _resultShown?.Path;

    // Step: the input of this crop step is rendered instead of the result (IC-E2); its settings hold only the steps before it.
    private sealed record ResultKey(string Path, PreviewResultSource Source, ImageBatchSettings? Settings, bool Exact, string? Output, Guid Step = default);

    private sealed class ResultContent(ResultKey key, CompareLayer? layer, ImageRenderedPreview? preview, string? problem) : IDisposable
    {
        private CompareLayer? _layer = layer;
        internal ResultKey Key { get; } = key;
        internal ImageRenderedPreview? Preview { get; } = preview;
        internal string? Problem { get; } = problem;
        internal CompareLayer? TakeLayer() { var value = _layer; _layer = null; return value; }
        public void Dispose() { _layer?.Dispose(); _layer = null; }
    }

    private static FluentButton PreviewButton(string name, string text, string description) => new()
    {
        Name = name, Text = text, AccessibleName = description, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
        Padding = new(5, 1, 5, 1), Margin = new(0, 0, 6, 4)
    };

    private void InitializePreview()
    {
        _viewMode.Items.AddRange(["Originál", "Výsledek", "Vedle sebe", "Posuvník"]);
        _viewMode.SelectedIndex = 0;
        _resultSource.Items.AddRange(["Použité nastavení", "Rozpracované", "Publikovaný soubor"]);
        _resultSource.SelectedIndex = 0;
        _viewerBar.Controls.AddRange([_viewMode, _resultSource, _fitView, _actualView, _zoomText, _exactResult, _expandPreview]);
        _viewerHost.Controls.Add(_preview);
        _viewerHost.Controls.Add(_viewerBar);
        _tips.SetToolTip(_viewMode, "Originál, výsledek podle nastavení, obojí vedle sebe nebo jeden obraz s posuvnou dělicí čarou (posuvník).");
        _tips.SetToolTip(_resultSource, "Co ukazuje strana výsledku. Použité nastavení spouští dávky. Rozpracované nastavení jsou nepoužité změny rozšířených nastavení. " +
            "Publikovaný soubor je skutečný výsledek poslední konverze.");
        foreach (var button in new[] { _fitView, _actualView, _exactResult, _expandPreview }) _tips.SetToolTip(button, button.AccessibleName);
        _viewMode.SelectedIndexChanged += (_, _) =>
        {
            _preview.SetMode((CompareMode)_viewMode.SelectedIndex);
            UpdatePreviewBar(); RequestResult(0);
        };
        _resultSource.SelectedIndexChanged += (_, _) => { if (!_syncingSource) { _exactRequested = false; RequestResult(0); UpdatePreviewBar(); } };
        _fitView.Click += (_, _) => _preview.Fit();
        _actualView.Click += (_, _) => _preview.ActualSize();
        _exactResult.Click += (_, _) => { _exactRequested = true; RequestResult(0); };
        _expandPreview.Click += (_, _) => ExpandPreview(!_previewExpanded);
        _preview.ViewChanged += (_, _) => UpdateZoomText();
        _settings.SettingsChanged += (_, _) => SettingsAffectPreview();
        _settings.DraftChanged += (_, _) => { SettingsAffectPreview(); SyncCropFromDraft(); };
        InitializeCrop();
        UpdatePreviewBar();
    }

    private bool _syncingSource;

    /// <summary>The result source the user chose, limited to what exists: a draft only while the panel is open, a file only when published.</summary>
    private PreviewResultSource WantedSource(ImageSourceItem? item)
    {
        var wanted = (PreviewResultSource)Math.Max(0, _resultSource.SelectedIndex);
        if (wanted == PreviewResultSource.Draft && !_advancedOpen) return PreviewResultSource.Applied;
        if (wanted == PreviewResultSource.Published && (item is null || PublishedOutput(item) is null)) return PreviewResultSource.Applied;
        return wanted;
    }

    /// <summary>The published single-file output of the last conversion of the item, when it still claims one.</summary>
    private string? PublishedOutput(ImageSourceItem item) => _outcomes.TryGetValue(item.Path, out var row) && row.Result.State == BatchItemState.Completed &&
        row.Result.PageOutputs.Length <= 1 ? row.Result.Image?.OutputPath : null;

    /// <summary>Opening the panel shows the draft, closing it the applied settings (the draft no longer exists).</summary>
    private void SyncResultSource()
    {
        if (!_advancedOpen) EndCropEdit();
        int wanted = _advancedOpen ? (int)PreviewResultSource.Draft : _resultSource.SelectedIndex == (int)PreviewResultSource.Draft ? 0 : _resultSource.SelectedIndex;
        if (_resultSource.SelectedIndex != wanted)
        {
            _syncingSource = true;
            try { _resultSource.SelectedIndex = wanted; } finally { _syncingSource = false; }
        }
        _exactRequested = false;
        RequestResult(0); UpdatePreviewBar();
    }

    private void SettingsAffectPreview()
    {
        if (_stopping) return;
        _exactRequested = false;
        // Quick edits (a quality slider) are debounced; only the last value is rendered.
        RequestResult(450);
    }

    private bool ResultNeeded => _previewSettings.Visible && !_stopping && _preview.Mode != CompareMode.Original;

    /// <summary>Asks for a result after <paramref name="delay"/> ms; a running older render is cancelled now.</summary>
    private void RequestResult(int delay)
    {
        if (_stopping) return;
        if (!ResultNeeded) { _resultDue = null; UpdatePreviewInfo(); return; }
        _resultDue = Environment.TickCount64 + delay;
        Kick();
    }

    private ImageSourceItem? PreviewItem => _previewPath is null ? null : _items.FirstOrDefault(i => i.Path == _previewPath);

    private ResultKey? CurrentResultKey(ImageSourceItem item)
    {
        if (_cropStep is { } step)
            return CropInputSettings(step) is { } input ? new(item.Path, PreviewResultSource.Draft, input, false, null, step) : null;
        var source = WantedSource(item);
        return source switch
        {
            PreviewResultSource.Published => new(item.Path, source, null, false, PublishedOutput(item)),
            PreviewResultSource.Draft => new(item.Path, source, _settings.Settings, _exactRequested, null),
            _ => new(item.Path, source, Settings, _exactRequested, null),
        };
    }

    private void PollResult()
    {
        if (_resultJob is { Finished.IsCompleted: true } job)
        {
            if (job.HasValue && job.Error is not OperationCanceledException)
            {
                using var content = job.Take();
                if (_resultJobGeneration == _resultGeneration && !_stopping) ShowResult(content);
            }
            else if (_resultJobGeneration == _resultGeneration && job.Error is not OperationCanceledException)
            { _resultProblem = "Náhled výsledku selhal: " + job.Error?.Message; _preview.ResultMessage = _resultProblem; _preview.SetResult(null); }
            _jobs.Release(job); _resultJob = null; _resultRunning = null;
            UpdatePreviewInfo(); UpdatePreviewBar();
        }
        if (_resultJob is null && _resultDue is long due && Environment.TickCount64 >= due)
        {
            _resultDue = null;
            StartResult();
        }
    }

    private void ShowResult(ResultContent content)
    {
        _resultShown = content.Key; _resultShownSource = content.Key.Source;
        _resultInfo = content.Preview; _resultProblem = content.Problem;
        _preview.ResultLabel = content.Key.Step != default ? "Vstup kroku ořezu" : content.Key.Source switch
        {
            PreviewResultSource.Published => "Publikovaný soubor",
            PreviewResultSource.Draft => "Výsledek · rozpracované",
            _ => "Výsledek",
        } + (content.Preview is { Estimated: true } ? " · odhad" : "");
        _preview.ResultMessage = content.Problem;
        _preview.SetResult(content.TakeLayer());
        if (content.Key.Step != default) CropInputShown(content.Preview);
    }

    private void StartResult()
    {
        var item = PreviewItem;
        if (item is null || item.Error is not null || !ResultNeeded) { ClearResult(item is null ? null : "Náhled výsledku není pro tuto položku dostupný."); return; }
        if (CurrentResultKey(item) is not { } key) { ClearResult("Upravovaný krok ořezu v nastavení úprav neexistuje."); return; }
        if (key == _resultShown && _resultJob is null) { UpdatePreviewInfo(); return; }
        if (key == _resultRunning) return;
        _resultGeneration++;
        _jobs.Cancel(_resultJob);
        if (_resultJob is not null) { _resultDue = Environment.TickCount64; return; }
        if (key.Settings is { } settings && Validate(settings) is { } invalid)
        {
            ClearResult("Neplatná konfigurace – náhled nelze vytvořit: " + Describe(invalid));
            _resultShown = key;
            return;
        }
        _preview.ResultLabel = (key.Step != default ? "Vstup kroku ořezu" : key.Source == PreviewResultSource.Draft ? "Výsledek · rozpracované"
            : key.Source == PreviewResultSource.Published ? "Publikovaný soubor" : "Výsledek") + " · přepočítává se…";
        _preview.ResultMessage = key.Step != default ? "Vytvářím vstup kroku ořezu předchozími kroky…" : "Vytvářím náhled výsledku skutečnou konverzí…";
        _preview.Invalidate();
        _resultJobGeneration = _resultGeneration; _resultRunning = key;
        var renderer = _renderer; var conversions = _conversions; var gate = ResultGateForTest;
        try { _resultJob = _jobs.StartInternal(ct => RenderResult(renderer, conversions, key, gate, ct), content => content.Dispose()); }
        catch (InvalidOperationException e) { _resultRunning = null; ClearResult(e.Message); }
        UpdatePreviewInfo(); Kick();
    }

    /// <summary>A new item or a hidden preview: older result work is cancelled and its result is never shown.</summary>
    private void ResetResult()
    {
        _resultGeneration++; _jobs.Cancel(_resultJob); _resultDue = null;
        _resultInfo = null; _resultProblem = null; _resultShown = null; _exactRequested = false;
        _preview.ResultMessage = null; _preview.SetResult(null);
    }

    private void ClearResult(string? problem)
    {
        _resultInfo = null; _resultProblem = problem; _resultShown = null;
        _preview.ResultMessage = problem; _preview.SetResult(null);
        if (_cropStep is not null) _preview.Overlay = null;
        UpdatePreviewInfo(); UpdatePreviewBar();
    }

    private static async Task<ResultContent> RenderResult(ImagePreviewRenderer renderer, PrismConversionService conversions, ResultKey key,
        Func<CancellationToken, Task>? gate, CancellationToken token)
    {
        ImageRenderedPreview preview;
        if (key.Source == PreviewResultSource.Published)
            preview = await renderer.RenderAsync(key.Output!, new(ImagePreviewKind.Original), token).ConfigureAwait(false);
        else
        {
            ImageBatchSettings resolved;
            // Graphic steps read their assets from the library as a batch does: integrity, the decoded budget, a snapshot.
            try { resolved = await conversions.ResolveAssetsAsync(key.Settings!, token).ConfigureAwait(false); }
            catch (InvalidOperationException missing) { return new(key, null, null, "Chybí grafický podklad – " + missing.Message); }
            if (key.Step != default)
            {
                // The renderer cuts the pipeline before the step; the step itself never decides its own input.
                var before = resolved.Pipeline ?? new ImageEditPipeline([]);
                var pipeline = new ImageEditPipeline([.. before.Operations, new CropOperation(key.Step)]).WithAssets(before.Assets);
                preview = await renderer.RenderAsync(key.Path, new(ImagePreviewKind.StepInput) { Pipeline = pipeline, StepId = key.Step }, token).ConfigureAwait(false);
            }
            else preview = await renderer.RenderAsync(key.Path, new(ImagePreviewKind.Result)
            {
                Conversion = resolved.Conversion, Pipeline = resolved.Pipeline, TargetSize = resolved.TargetSize, ExactTargetSize = key.Exact
            }, token).ConfigureAwait(false);
        }
        if (gate is not null) await gate(token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (preview.Error is { } error)
            return new(key, null, preview, (key.Source == PreviewResultSource.Published ? "Publikovaný soubor nelze zobrazit: " : ResultErrorPrefix(error)) + Describe(error));
        return new(key, Layer(preview), preview, null);
    }

    private static string ResultErrorPrefix(ImageProcessingError error) => error.Code switch
    {
        ImageErrorCode.InvalidOptions => "Neplatná konfigurace – ",
        ImageErrorCode.Io => "Originál není dostupný – ",
        ImageErrorCode.InvalidImage or ImageErrorCode.InvalidStream or ImageErrorCode.UnsupportedFormat => "Obrázek nelze dekódovat – ",
        _ => "Náhled výsledku nelze vytvořit – ",
    };

    /// <summary>The display bitmap of a rendered preview. GDI+ sees only the engine's bounded PNG.</summary>
    internal static CompareLayer? Layer(ImageRenderedPreview preview)
    {
        if (preview.Png is null) return null;
        using var bytes = new MemoryStream(preview.Png, writable: false);
        using var decoded = new Bitmap(bytes);
        return new(new Bitmap(decoded), preview.Width, preview.Height);
    }

    private void ExpandPreview(bool expand)
    {
        if (!_previewSettings.Visible && expand) TogglePreview();
        _previewExpanded = expand;
        _body.Panel1Collapsed = expand;
        _expandPreview.Text = expand ? "Zobrazit seznam" : "Zvětšit";
        _expandPreview.AccessibleName = expand ? "Zobrazit znovu seznam obrázků" : "Skrýt seznam a použít celou plochu pro náhled";
        _tips.SetToolTip(_expandPreview, _expandPreview.AccessibleName);
        if (!expand) ArrangeWorkspace();
    }

    private void UpdateZoomText()
    {
        string text = _preview.ZoomPercent.ToString("0", CultureInfo.InvariantCulture) + " %";
        if (_zoomText.Text != text) { _zoomText.Text = text; _zoomText.AccessibleDescription = text; }
    }

    private void UpdatePreviewBar()
    {
        var item = PreviewItem;
        bool result = _preview.Mode != CompareMode.Original, cropping = _cropStep is not null;
        _cropBar.Visible = cropping;
        _viewMode.Visible = !cropping; _viewMode.Enabled = !_stopping;
        _resultSource.Visible = result && !cropping;
        _exactResult.Visible = result && !cropping && _resultInfo is { Estimated: true };
        _exactResult.Enabled = !_stopping && _resultJob is null;
        UpdateZoomText();
    }

    /// <summary>The information below the preview: what each side shows and which values are measured or only predicted.</summary>
    private void UpdatePreviewInfo()
    {
        var item = PreviewItem;
        if (item is null || !_previewSettings.Visible) return;
        var culture = CultureInfo.GetCultureInfo("cs-CZ");
        var lines = new List<string> { Path.GetFileName(item.Path), item.Path };
        string original = item.Image is { } image
            ? $"Originál · {ImageFormats.Label(image.Format)} · {image.OrientedWidth:N0} × {image.OrientedHeight:N0} px · {ImageConverterServices.SizeText(item.Bytes, culture)}" +
                (image.FrameCount > 1 ? $" · {image.FrameCount} stránek (náhled první)" : "")
            : "Originál · " + (item.Error is { } error ? Describe(error) : "údaje nejsou dostupné");
        lines.Add(original);
        if (_cropStep is not null)
        {
            bool current = _resultShown is { } shown && shown == CurrentResultKey(item) && _resultJob is null;
            if (_resultProblem is { } problem && current) lines.Add("Vstup kroku ořezu · " + problem);
            else if (!current) lines.Add("Vstup kroku ořezu · počítá se");
            CropInfo(lines);
        }
        else if (_preview.Mode != CompareMode.Original)
        {
            var source = WantedSource(item);
            string what = source switch
            {
                PreviewResultSource.Draft => "rozpracované nastavení (nepoužité)",
                PreviewResultSource.Published => "publikovaný soubor poslední konverze",
                _ => "použité nastavení",
            };
            bool current = _resultShown is { } shown && shown == CurrentResultKey(item) && _resultJob is null;
            if (_resultProblem is { } problem && current) lines.Add("Výsledek (" + what + ") · " + problem);
            else if (_resultInfo is { } info && current)
            {
                string size = info.EncodedBytes is long bytes ? ImageConverterServices.SizeText(bytes, culture) +
                    (item.Bytes > 0 ? $" ({(bytes - item.Bytes) * 100.0 / item.Bytes:+0;-0;0} %)" : "") : "";
                if (source == PreviewResultSource.Published)
                {
                    long published = _outcomes.TryGetValue(item.Path, out var row) ? row.Result.Image?.BytesWritten ?? 0 : 0;
                    lines.Add($"Publikovaný soubor · {ImageFormats.Label(info.Format ?? ImageFileFormat.Png)} · {info.Width:N0} × {info.Height:N0} px · " +
                        $"{ImageConverterServices.SizeText(published, culture)} (skutečné údaje souboru)");
                }
                else
                {
                    string quality = info.Quality is int q ? $" · kvalita {q}" : "";
                    lines.Add($"Výsledek ({what}) · {ImageFormats.Label(info.Format!.Value)} · {info.Width:N0} × {info.Height:N0} px · {size}{quality}" +
                        (info.Estimated ? "" : " · velikost přesně zakódovaná pro toto nastavení"));
                    if (info.Estimated)
                        lines.Add("Cílová velikost: odhad – zakódováno jednou nejvyšší povolenou kvalitou, cíl nevyhodnocen. Přesnou velikost spočítá tlačítko Přesně.");
                    else if (info.TargetSize is { } target) lines.Add(TargetText(target).TrimEnd());
                }
                if (info.Warnings.Length > 0) lines.Add("Varování: " + string.Join(" ", info.Warnings));
                if (info.Reduced) lines.Add($"Zobrazení zmenšeno na {info.DisplayWidth:N0} × {info.DisplayHeight:N0} px; 1:1 není pixelově přesné.");
            }
            else
            {
                var settings = source == PreviewResultSource.Draft ? _settings.Settings : Settings;
                string predicted = item.Image is { } im && source != PreviewResultSource.Published
                    ? (settings.Pipeline is null ? _validation.PredictSize(im, settings.Conversion) : _validation.PredictSize(im, settings.Conversion, settings.Pipeline)) is { } p
                        ? $"předpokládané rozměry {p.Width:N0} × {p.Height:N0} px" : "rozměry určí až obsah obrázku" : "";
                lines.Add($"Výsledek ({what}) · " + (_resultJob is not null || _resultDue is not null ? "počítá se" : "zatím nevytvořen") +
                    (predicted.Length > 0 ? " · " + predicted : ""));
            }
        }
        else if (_originalInfo is { Reduced: true } shown) lines.Add($"Zobrazení zmenšeno na {shown.DisplayWidth:N0} × {shown.DisplayHeight:N0} px; 1:1 není pixelově přesné.");
        if (_outcomes.TryGetValue(item.Path, out var outcome)) lines.Add("Poslední konverze · " + StateText(item) + (OutputPath(item.Path) is { Length: > 0 } output ? " · " + output : ""));
        string text = string.Join("\n", lines);
        if (_details.Text != text) { _details.Text = text; _details.AccessibleDescription = text; }
    }
}
