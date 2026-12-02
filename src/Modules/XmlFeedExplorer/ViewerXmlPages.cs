using System.Text;
using RadimHub.Controls;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed partial class ViewerSection
{
    private const int XmlCharacterLimit = 256 << 10;
    private readonly FluentComboBox _xmlCount = ViewerChoice("ViewerXmlCount", "Záznamů v XML náhledu");
    private readonly FluentButton _xmlPrevious = ExplorerUi.Button("‹", "ViewerXmlPrevious", 36);
    private readonly FluentButton _xmlNext = ExplorerUi.Button("›", "ViewerXmlNext", 36);
    private readonly List<long> _xmlBack = [];
    private Task _xmlReading = Task.CompletedTask;
    private CancellationTokenSource? _xmlCancel;
    private long? _xmlFirst, _xmlNextOrdinal;
    private (ViewerDocument Document, string Path, long First, int Size)? _xmlRequest;
    private sealed record XmlPage(string Text, int Count, bool Limited, bool BudgetReached);

    private void ResetXmlPage()
    {
        _xmlCancel?.Cancel();
        _xmlRequest = null;
        _xmlBack.Clear();
        _xmlFirst = _xmlNextOrdinal = null;
    }

    private void RenderXmlPage(ViewerDocument document, PathStatistics record, long first, int size)
    {
        var request = (document, record.Path.Canonical, first, size);
        if (_xmlRequest == request && _xmlCancel?.IsCancellationRequested != true)
        {
            _xmlPrevious.Enabled = _xmlBack.Count > 0;
            _xmlNext.Enabled = _xmlNextOrdinal != null;
            return;
        }
        _xmlCancel?.Cancel();
        _xmlRequest = request;
        _xmlNextOrdinal = null;
        var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime);
        _xmlCancel = cancellation;
        _xmlLabel.Text = "Načítám rekonstruované záznamy…";
        _xml.SetXml("");
        EnableNavigation();
        _xmlReading = Load(_xmlReading);

        async Task Load(Task previous)
        {
            bool Current() => !_stopping && !IsDisposed && ReferenceEquals(_xmlCancel, cancellation) &&
                _current == document && _tabs.SelectedIndex == 2 && _xmlMode.SelectedIndex == 0 && _xmlRequest == request;
            try
            {
                await previous;
                cancellation.Token.ThrowIfCancellationRequested();
                cancellation.CancelAfter(TimeSpan.FromSeconds(8));
                var page = await Task.Run(() => FormatXmlPage(document, record, first, size, cancellation.Token), cancellation.Token);
                if (!Current() || cancellation.IsCancellationRequested) return;
                long last = first + page.Count - 1;
                _xmlNextOrdinal = last < record.Occurrences ? last + 1 : null;
                _xmlLabel.Text = $"Rekonstruované záznamy · {first:N0}–{last:N0} z {record.Occurrences:N0}" +
                    (page.Limited ? " · omezené výřezy" : "") + (page.BudgetReached ? " · limit textu stránky" : "");
                _xml.SetXml(page.Text, page.Limited || page.BudgetReached ? "Rekonstruované záznamy · omezený náhled" : "Rekonstruované záznamy");
                _xmlPrevious.Enabled = _xmlBack.Count > 0;
                _xmlNext.Enabled = _xmlNextOrdinal != null;
            }
            catch (OperationCanceledException) { if (Current()) { _xmlLabel.Text = "Načítání XML bylo přerušeno."; _xmlRequest = null; } }
            catch (Exception error) { if (Current()) { _xmlLabel.Text = ViewerError(error); _xmlRequest = null; } }
            finally
            {
                if (ReferenceEquals(_xmlCancel, cancellation))
                {
                    if (cancellation.IsCancellationRequested) _xmlRequest = null;
                    _xmlCancel = null;
                }
                cancellation.Dispose();
                if (!_stopping && !IsDisposed) EnableNavigation();
            }
        }
    }

    private static XmlPage FormatXmlPage(ViewerDocument document, PathStatistics record, long first, int size, CancellationToken token)
    {
        var text = new StringBuilder();
        bool limited = false, budget = false;
        int count = 0;
        for (long ordinal = first; count < size && ordinal <= record.Occurrences; ordinal++, count++)
        {
            token.ThrowIfCancellationRequested();
            var fragment = document.ReadPage(record.Path.Canonical, ordinal, 1, token)[0];
            string content;
            try { content = ViewerPresentation.Reconstruct(fragment); }
            catch (Exception error) when (error is InvalidOperationException or ArgumentException or System.Xml.XmlException)
            {
                fragment = fragment with { Limited = true };
                content = "<!-- Výřez nelze sestavit. Hodnoty jsou dostupné v detailu. -->";
            }
            string caption = $"<!-- Záznam {ordinal:N0}{(fragment.Limited ? " · omezený výřez" : "")} -->";
            if (text.Length + caption.Length + content.Length + 8 > XmlCharacterLimit)
            {
                budget = true;
                if (count == 0)
                {
                    text.AppendLine($"<!-- Záznam {ordinal:N0} překročil rozpočet XML náhledu. -->");
                    count++;
                    limited = true;
                }
                break;
            }
            limited |= fragment.Limited;
            text.AppendLine(caption).AppendLine(content).AppendLine();
        }
        return new(text.ToString(), count, limited, budget);
    }
}
