using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// Where the originals of one catalogue are on this computer. Only the path is remembered. The disk is asked in the background,
/// so a folder that does not answer holds neither this dialog nor the window, and closing the dialog drops what was not stored yet.
/// </summary>
internal sealed class MediaDialog : ArchivistDialog
{
    private readonly CatalogStore _store;
    private readonly string _catalog;
    private readonly Func<string?, MediaFolderState> _check;
    private readonly CancellationTokenSource _closed = new();
    private readonly FluentTextBox _path;
    private readonly Label _state;
    private readonly FluentButton _browse = new() { Name = "ArchivistMediaBrowse", Text = "Vybrat složku…", Width = 130, Primary = true };
    private readonly FluentButton _forget = new() { Name = "ArchivistMediaForget", Text = "Zrušit nastavení", Width = 136 };
    private int _turn;

    /// <param name="check">Asks the disk about a folder; runs outside the UI thread.</param>
    public MediaDialog(DialogTheme look, CatalogStore store, string catalog, Func<IWin32Window, string?> pick, Func<string?, MediaFolderState> check) : base("ArchivistMedia", "Složka médií", look, new(560, 268), sizable: false)
    {
        (_store, _catalog, _check) = (store, catalog, check);
        Label Line(string text, bool muted = true) { var line = Note(text, muted); line.MaximumSize = new(520, 0); return line; }
        _path = Box("ArchivistMediaPath", "Složka médií", "");
        _path.ReadOnly = true;
        _path.PlaceholderText = "Nenastavena";
        _state = Line("", muted: false);
        _state.Name = "ArchivistMediaState";
        var close = new FluentButton { Name = "ArchivistMediaClose", Text = "Zavřít", DialogResult = DialogResult.Cancel };
        Row(Line($"Složka s originály obrázků pro katalog „{CatalogText.OneLine(catalog, 60)}“", muted: false));
        Row(_path);
        Row(_state);
        Row(Line("Archivist odtud zobrazuje obrázky. Umístění si pamatuje jen na tomto počítači a do exportu katalogu se nepřenáší. Soubory ve složce mění jen na váš pokyn, když připojujete obrázek nebo sjednocujete názvy. Údaj „při importu nenalezen“ se změnou složky nezmění."), fill: true);
        Buttons(close, _browse, _forget);
        CancelButton = close;
        _browse.Click += (_, _) => { if (pick(this) is { } folder) _ = Store(folder); };
        _forget.Click += (_, _) => _ = Store(null);
        Shown += (_, _) => { _browse.Focus(); _ = ShowState(); };
        FormClosed += (_, _) => _closed.Cancel();
        ShowFolder();
        Ready();
    }

    internal bool Working { get; private set; }
    internal string StateText => _state.Text;

    private void ShowFolder()
    {
        _path.Text = _store.MediaFolder(_catalog) ?? "";
        _forget.Enabled = _path.TextLength > 0;
    }

    private void Say(string text, bool error = false) { _state.Text = text; _state.ForeColor = error ? Look.Tokens.Error : Look.Tokens.Text; }

    private async Task ShowState()
    {
        int turn = ++_turn;
        string? folder = _store.MediaFolder(_catalog);
        if (folder == null) { Say(Describe(MediaFolderState.NotSet)); return; }
        Say("Ověřuji dostupnost…");
        Working = true;
        var state = await Task.Run(() => _check(folder));
        if (IsDisposed || turn != _turn) return;
        Working = false;
        Say(Describe(state), state != MediaFolderState.Available);
    }

    private async Task Store(string? folder)
    {
        int turn = ++_turn;
        Working = true;
        _browse.Enabled = _forget.Enabled = false;
        Say(folder == null ? "Ruším nastavení…" : "Ověřuji vybranou složku…");
        string? problem = null;
        try
        {
            await Task.Run(() =>
            {
                if (folder != null) _check(folder); // the answer may take long and meanwhile the dialog can be closed
                _closed.Token.ThrowIfCancellationRequested();
                _store.SetMediaFolder(_catalog, folder);
            });
        }
        catch (OperationCanceledException) { return; }
        catch (MigrationException error) { problem = error.Message; }
        if (IsDisposed || turn != _turn) return;
        Working = false;
        _browse.Enabled = true;
        ShowFolder();
        if (problem == null) { _ = ShowState(); return; }
        Say(problem + (_path.TextLength > 0 && !problem.Contains("dosavadní", StringComparison.Ordinal) ? " Platí dosavadní nastavení." : ""), error: true);
    }

    /// <summary>The state in words, without the path.</summary>
    public static string Describe(MediaFolderState state) => state switch
    {
        MediaFolderState.NotSet => "Složka není nastavená.",
        MediaFolderState.Available => "Složka je dostupná.",
        MediaFolderState.Missing => "Složka teď není dostupná. Může být přesunutá nebo na odpojeném disku; nastavení zůstává.",
        MediaFolderState.Refused => "Složku už nejde použít: není přímo na pevném disku tohoto počítače nebo k ní vede odkaz.",
        _ => "Ke složce teď není přístup; nastavení zůstává."
    };

    protected override void Dispose(bool disposing) { if (disposing) _closed.Cancel(); base.Dispose(disposing); }
}
