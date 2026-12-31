namespace RadimHub.Harvester;

/// <summary>A page as a real browser shows it, or the reason why it could not be opened.</summary>
public sealed record BrowserPage(Uri? Address, string? Html, string? Error);

/// <summary>Opens public pages that answer only to a real browser or draw the gallery by a script. It never signs in and never hides what it is.</summary>
public interface IPageBrowser
{
    /// <summary>The page is ready when the count of its pictures is above zero and no longer grows.</summary>
    Task<BrowserPage> OpenAsync(Uri page, Func<Uri, string, int> count, CancellationToken cancellation);
}
