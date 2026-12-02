using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed partial class ViewerSection
{
    private Task _sampleReading = Task.CompletedTask;
    private CancellationTokenSource? _sampleCancel;
    private string? _sampleCopy;

    private void ReadSample(PathStatistics? stats)
    {
        _sampleCancel?.Cancel();
        _sampleCopy = null;
        _sample.Clear();
        if (_current is not {} document || stats == null) return;
        var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime);
        _sampleCancel = cancellation;
        _sample.Text = "Načítám ukázku…";
        _sampleReading = Read(_sampleReading);
        EnableNavigation();

        async Task Read(Task previous)
        {
            bool Current() => !_stopping && !IsDisposed && _current == document && ReferenceEquals(_sampleCancel, cancellation);
            try
            {
                await previous;
                var token = cancellation.Token;
                var sample = await Task.Run(() =>
                {
                    var fragment = document.ReadPage(stats.Path.Canonical, 1, 1, token).FirstOrDefault();
                    if (fragment?.Values is not { Count: > 0 } values) return ((string?)null, false);
                    if (stats.Path.Kind != NodeKind.Element) return (values[0].Text, fragment.Limited);
                    var cell = ViewerPresentation.Values(fragment, new HashSet<string>(StringComparer.Ordinal) { stats.Path.Canonical })
                        .GetValueOrDefault(stats.Path.Canonical);
                    return (cell?.Values.FirstOrDefault(), fragment.Limited || cell?.Truncated == true);
                }, token);
                if (!Current() || token.IsCancellationRequested) return;
                if (sample.Item1 is not string value) { _sample.Text = "Ukázková hodnota není dostupná."; return; }
                _sampleCopy = (sample.Item2 || value.Length > 240 ? ViewerPresentation.TruncatedMark : "") +
                    ViewerPresentation.Short(value, 240);
                _sample.Text = _sampleCopy.Replace("\r", "␍").Replace("\n", "↵");
            }
            catch (OperationCanceledException) { if (Current()) _sample.Text = "Načtení ukázky zrušeno."; }
            catch (Exception) { if (Current()) _sample.Text = "Ukázková hodnota není dostupná."; }
            finally
            {
                if (ReferenceEquals(_sampleCancel, cancellation)) _sampleCancel = null;
                cancellation.Dispose();
                if (!_stopping && !IsDisposed) EnableNavigation();
            }
        }
    }
}
