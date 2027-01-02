using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using RadimHub.Harvester;
using RadimHub.ImageDownloading;

namespace RadimHub.Modules.Harvester.Data;

/// <summary>The browser built into Windows, outside the screen and one page at a time. It starts with the first page that needs it and has
/// an empty profile of its own, deleted in the end. It keeps its real identification and never solves a check meant for people.</summary>
public sealed class WindowsBrowser : IPageBrowser, IAsyncDisposable
{
    internal sealed record Limits(TimeSpan Page, TimeSpan Quiet, TimeSpan Step)
    {
        public static Limits Default { get; } = new(TimeSpan.FromSeconds(35), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(1));
    }

    private const string Prefix = "radimhub-harvester-";
    private const int LongestPage = 16 << 20;
    private readonly SemaphoreSlim _one = new(1, 1);
    private readonly Func<IPAddress, bool> _allowed;
    private readonly Limits _limits;
    private readonly Func<bool> _installed;
    // The browser needs a thread with a message loop. Its own one keeps the windows of the application free.
    private readonly TaskCompletionSource<SynchronizationContext> _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Thread? _thread;
    private View? _view;
    private bool _disposed;

    public WindowsBrowser() : this(DownloadNetwork.PublicAddress, Limits.Default, Installed) { }
    internal WindowsBrowser(Func<IPAddress, bool> allowed, Limits limits, Func<bool>? installed = null) => (_allowed, _limits, _installed) = (allowed, limits, installed ?? Installed);

    private static bool Installed()
    {
        try { return CoreWebView2Environment.GetAvailableBrowserVersionString() is { Length: > 0 }; }
        catch (WebView2RuntimeNotFoundException) { return false; }
    }

    /// <summary>Folder of the running browser, for the tests.</summary>
    internal string? Profile => _view?.Profile;
    internal Process? Process => _view?.Process;

    public async Task<BrowserPage> OpenAsync(Uri page, Func<Uri, string, int> count, CancellationToken cancellation)
    {
        await _one.WaitAsync(cancellation).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!_installed()) return new(null, null, Harvest.BrowserMissing);
            if (_thread == null)
            {
                _thread = new Thread(Loop) { IsBackground = true, Name = "Harvester browser" };
                _thread.SetApartmentState(ApartmentState.STA);
                _thread.Start();
            }
            return await InvokeAsync(async () =>
            {
                try
                {
                    _view ??= await View.StartAsync(_allowed, cancellation);
                    var result = await _view.ReadAsync(page, count, _limits, cancellation);
                    if (_view.Broken) await CloseAsync();
                    return result;
                }
                catch (OperationCanceledException) { await CloseAsync(); throw; }
                catch (Exception error) when (error is not OutOfMemoryException)
                {
                    await CloseAsync();
                    return new BrowserPage(null, null, Harvest.BrowserFailed + ": " + error.Message);
                }
            }).ConfigureAwait(false);
        }
        finally { _one.Release(); }
    }

    public async ValueTask DisposeAsync()
    {
        await _one.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_disposed) return;
            _disposed = true;
            if (_thread == null) return;
            await InvokeAsync(async () => { await CloseAsync(); return true; }).ConfigureAwait(false);
            (await _ready.Task.ConfigureAwait(false)).Post(_ => Application.ExitThread(), null);
        }
        finally { _one.Release(); }
    }

    private async Task CloseAsync()
    {
        if (_view is not { } view) return;
        _view = null;
        await view.CloseAsync();
    }

    private void Loop()
    {
        var context = new WindowsFormsSynchronizationContext();
        SynchronizationContext.SetSynchronizationContext(context);
        context.Post(_ => _ready.TrySetResult(context), null);
        Application.Run();
    }

    private async Task<T> InvokeAsync<T>(Func<Task<T>> action)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        (await _ready.Task.ConfigureAwait(false)).Post(async _ =>
        {
            try { done.TrySetResult(await action()); }
            catch (OperationCanceledException error) { done.TrySetCanceled(error.CancellationToken); }
            catch (Exception error) { done.TrySetException(error); }
        }, null);
        return await done.Task.ConfigureAwait(false);
    }

    /// <summary>One running browser. Everything here belongs to the thread of the browser.</summary>
    private sealed class View
    {
        private readonly QuietForm _form = new();
        private readonly WebView2 _control = new() { Dock = DockStyle.Fill };
        private readonly ConcurrentDictionary<string, Task<bool>> _hosts = new(StringComparer.OrdinalIgnoreCase);
        private readonly Func<IPAddress, bool> _allowed;
        private string? _answer;
        private ulong _navigation;
        private bool _finished;

        public string Profile { get; } = Path.Combine(Path.GetTempPath(), Prefix + Guid.NewGuid().ToString("N"));
        public Process? Process { get; private set; }
        public bool Broken { get; private set; }

        private View(Func<IPAddress, bool> allowed) => _allowed = allowed;

        public static async Task<View> StartAsync(Func<IPAddress, bool> allowed, CancellationToken cancellation)
        {
            DeleteForgotten();
            var view = new View(allowed);
            try
            {
                var environment = await CoreWebView2Environment.CreateAsync(null, view.Profile, new CoreWebView2EnvironmentOptions { Language = "cs" });
                view._form.Controls.Add(view._control);
                view._form.Show();
                await view._control.EnsureCoreWebView2Async(environment).WaitAsync(TimeSpan.FromSeconds(30), cancellation);
                view.Process = Process.GetProcessById((int)view._control.CoreWebView2.BrowserProcessId);
                view.Restrict(view._control.CoreWebView2, environment);
                return view;
            }
            catch { await view.CloseAsync(); throw; }
        }

        private void Restrict(CoreWebView2 browser, CoreWebView2Environment environment)
        {
            var settings = browser.Settings;
            settings.AreDefaultScriptDialogsEnabled = settings.AreDevToolsEnabled = settings.AreHostObjectsAllowed = settings.IsWebMessageEnabled = false;
            settings.IsPasswordAutosaveEnabled = settings.IsGeneralAutofillEnabled = false;
            browser.IsMuted = true;
            browser.NewWindowRequested += (_, e) => e.Handled = true;
            browser.DownloadStarting += (_, e) => e.Cancel = true;
            browser.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
            browser.ProcessFailed += (_, e) => Broken |= e.ProcessFailedKind is CoreWebView2ProcessFailedKind.BrowserProcessExited or
                CoreWebView2ProcessFailedKind.RenderProcessExited or CoreWebView2ProcessFailedKind.RenderProcessUnresponsive;
            browser.NavigationStarting += (_, e) =>
            {
                _navigation = e.Uri == "about:blank" ? 0 : e.NavigationId;
                // Redirects come here too. Names are resolved with the request itself below.
                if (e.Uri != "about:blank" && (!Uri.TryCreate(e.Uri, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") || IPAddress.TryParse(uri.DnsSafeHost, out var ip) && !_allowed(ip))) e.Cancel = true;
            };
            browser.NavigationCompleted += (_, e) =>
            {
                // Late news of the previous page or of a navigation that another one replaced.
                if (_navigation == 0 || e.NavigationId != _navigation) return;
                (_answer, _finished) = (e.HttpStatusCode > 0 ? "HTTP " + e.HttpStatusCode : e.WebErrorStatus switch
                {
                    CoreWebView2WebErrorStatus.Timeout => "Timeout", CoreWebView2WebErrorStatus.HostNameNotResolved => "NameResolutionError",
                    CoreWebView2WebErrorStatus.OperationCanceled => "DestinationAddress", _ => "ConnectionError"
                }, true);
            };
            browser.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
            browser.WebResourceRequested += async (_, e) =>
            {
                if (!Uri.TryCreate(e.Request.Uri, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https")) return;
                using var deferral = e.GetDeferral();
                try { if (!await _hosts.GetOrAdd(uri.DnsSafeHost, PublicAsync)) e.Response = environment.CreateWebResourceResponse(null, 403, "Blocked", ""); }
                catch (Exception error) when (error is InvalidOperationException or System.Runtime.InteropServices.COMException) { } // the page was closed meanwhile
            };
        }

        /// <summary>The same rule as for ordinary downloads: every address of the server has to be public.</summary>
        private async Task<bool> PublicAsync(string host)
        {
            try
            {
                var addresses = IPAddress.TryParse(host, out var ip) ? [ip] : await Dns.GetHostAddressesAsync(host);
                return addresses.Length > 0 && addresses.All(_allowed);
            }
            catch (System.Net.Sockets.SocketException) { return true; } // an unknown name leads nowhere, the browser reports it itself
        }

        public async Task<BrowserPage> ReadAsync(Uri page, Func<Uri, string, int> count, Limits limits, CancellationToken cancellation)
        {
            var browser = _control.CoreWebView2;
            if (!await _hosts.GetOrAdd(page.DnsSafeHost, PublicAsync)) return new(null, null, "DestinationAddress");
            (_answer, _finished) = (null, false);
            browser.Navigate(page.AbsoluteUri);
            string html = "";
            Uri? address = null;
            int before = 0, length = -1;
            var clock = Stopwatch.StartNew();
            var still = Stopwatch.StartNew();
            // A check of the browser reloads the page and scripts draw the gallery later, so the page is read until it stops changing.
            while (clock.Elapsed < limits.Page && !Broken)
            {
                await Task.Delay(limits.Step, cancellation);
                if (!_finished) continue;
                if (_answer is "Timeout" or "NameResolutionError" or "ConnectionError" or "DestinationAddress") break;
                string next;
                try
                {
                    next = JsonSerializer.Deserialize<string>(await browser.ExecuteScriptAsync(
                        $"(() => {{ const text = document.documentElement.outerHTML; return text.length > {LongestPage} ? '' : text; }})()").WaitAsync(TimeSpan.FromSeconds(10), cancellation)) ?? "";
                }
                catch (TimeoutException) { continue; }
                if (!Uri.TryCreate(browser.Source, UriKind.Absolute, out var at) || at.Scheme is not ("http" or "https")) continue;
                (html, address) = (next, at);
                int found = await Task.Run(() => count(at, next), cancellation);
                if (found > 0 && found == before) break;
                // The quiet time starts with the first look at the page. A slow start of the browser or of the web is not a part of it.
                if (length < 0 || found != before || Math.Abs(html.Length - length) > 200) still.Restart();
                (before, length) = (found, html.Length);
                // Nothing moves any more: the page has no gallery, or the web refused the browser too. A check of the browser can stand still longer.
                if (found == 0 && still.Elapsed >= (_answer == "HTTP 200" ? limits.Quiet : 2 * limits.Quiet)) break;
            }
            string? answer = _answer;
            _navigation = 0;
            if (!Broken) { browser.Stop(); browser.Navigate("about:blank"); }
            if (before > 0) return new(address, html, null);
            // A page of a refusal is not a page of the product.
            bool good = answer is "HTTP 200" && html.Length > 0;
            return good ? new(address, html, null) : new(null, null, answer is null or "HTTP 200" ? "Timeout" : answer);
        }

        public async Task CloseAsync()
        {
            try { _control.Dispose(); _form.Dispose(); }
            catch (Exception error) when (error is InvalidOperationException or System.Runtime.InteropServices.COMException) { }
            if (Process is { } process)
            {
                // This process has its own profile, so it never holds a page of anybody else.
                try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)); }
                catch (TimeoutException)
                {
                    try { process.Kill(entireProcessTree: true); await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)); }
                    catch (Exception error) when (error is Win32Exception or InvalidOperationException or TimeoutException or AggregateException) { }
                }
                process.Dispose();
            }
            for (int i = 0; i < 20 && !Delete(Profile); i++) await Task.Delay(250);
        }

        /// <summary>Profiles left by an application that ended by force.</summary>
        private static void DeleteForgotten()
        {
            try
            {
                foreach (string folder in Directory.EnumerateDirectories(Path.GetTempPath(), Prefix + "*"))
                    if (Guid.TryParseExact(Path.GetFileName(folder)[Prefix.Length..], "N", out _) && Directory.GetCreationTimeUtc(folder) < DateTime.UtcNow.AddDays(-1)) Delete(folder);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }

        private static bool Delete(string folder)
        {
            try { if (Directory.Exists(folder)) Directory.Delete(folder, true); return true; }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }
        }
    }

    /// <summary>An ordinary window outside the screens that never takes the focus.</summary>
    private sealed class QuietForm : Form
    {
        public QuietForm()
        {
            ShowInTaskbar = false;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            Location = new(-20000, -20000);
            ClientSize = new(1366, 900);
        }

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                var parameters = base.CreateParams;
                parameters.ExStyle |= 0x80 | 0x08000000; // not in Alt+Tab, never activated
                return parameters;
            }
        }
    }
}
