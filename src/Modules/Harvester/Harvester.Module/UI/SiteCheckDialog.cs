using RadimHub.Controls;
using RadimHub.Harvester;
using RadimHub.Modules.Harvester.Data;

namespace RadimHub.Modules.Harvester.UI;

/// <summary>Checks the supported webs right after opening. Closing the window cancels the check.</summary>
internal sealed class SiteCheckDialog : Form
{
    private readonly SiteChecker _checker;
    private readonly IReadOnlyDictionary<string, string> _samples;
    private readonly HarvesterLook _look;
    private readonly Dictionary<string, SiteCheckResult> _results = [];
    private readonly CancellationTokenSource _stop = new();
    private readonly HarvestBar _bar = new() { Name = "SiteCheckProgress", AccessibleName = "Průběh kontroly" };
    private readonly ProductTable _table;
    private readonly DetailStrip _detail = new() { Name = "SiteCheckDetail" };
    private readonly FluentButton _again = new() { Name = "SiteCheckAgain", Text = "Zkontrolovat znovu", Primary = true }, _close = new() { Name = "SiteCheckClose", DialogResult = DialogResult.Cancel };
    private string[] _order = [.. Harvest.Checked];
    private bool _loaded;

    public SiteCheckDialog(SiteChecker checker, IReadOnlyDictionary<string, string> samples, bool dark)
    {
        (_checker, _samples, _look) = (checker, samples, new(dark));
        SuspendLayout();
        Name = "HarvesterSiteCheck";
        Text = "Kontrola podporovaných webů";
        AutoScaleDimensions = new(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 9.5f);
        ClientSize = new(860, 640);
        MinimumSize = new(640, 420);
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = ShowInTaskbar = false;
        BackColor = _look.Tokens.Canvas;
        ForeColor = _look.Tokens.Text;
        _table = new ProductTable(index => Cells(_order[index])) { Name = "SiteCheckTable" };
        _table.List.AccessibleName = "Podporované weby";
        _table.List.MultiSelect = false;
        Controls.AddRange([_bar, _table, _detail, _again, _close]);
        CancelButton = _close;
        _bar.ApplyTheme(_look);
        _table.ApplyTheme(_look);
        _detail.ApplyTheme(_look);
        foreach (var button in new[] { _again, _close }) _look.Apply(button);
        _table.SetColumns(("Web", 20), ("Stav", 24), ("Výsledek", 56));
        _table.Show(Harvest.Checked.Count, "");
        _table.List.SelectedIndexChanged += (_, _) => ShowDetail();
        _again.Click += (_, _) => _ = CheckAsync();
        ResumeLayout(true);
        _loaded = true;
        PerformLayout();
    }

    internal bool IsRunning { get; private set; }
    internal string DetailText => _detail.Details;

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); _look.TitleBar(this); }
    protected override void OnShown(EventArgs e) { base.OnShown(e); _ = CheckAsync(); }
    protected override void OnFormClosed(FormClosedEventArgs e) { _stop.Cancel(); base.OnFormClosed(e); }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (!_loaded) return;
        int Px(int value) => LogicalToDeviceUnits(value);
        int left = Px(20), width = ClientSize.Width - 2 * left, end = left + width, bottom = ClientSize.Height - Px(18);
        foreach (var button in new[] { _close, _again })
        {
            if (!button.Visible) continue;
            int size = TextRenderer.MeasureText(button.Text, button.Font).Width + Px(32);
            button.SetBounds(end - size, bottom - Px(38), size, Px(38));
            end -= size + Px(8);
        }
        bottom -= Px(38 + 14);
        int strip = _detail.HeightFor(width);
        _detail.SetBounds(left, bottom - strip, width, strip);
        _bar.SetBounds(left, Px(18), width, Px(7));
        _table.SetBounds(left, Px(38), width, Math.Max(Px(80), bottom - strip - Px(14 + 38)));
    }

    private ProductTable.Cell[] Cells(string name)
    {
        if (!_results.TryGetValue(name, out var result)) return [new(name), new(IsRunning ? "Kontroluje se" : "Nezkontrolováno", Tone.Muted), new("")];
        var (state, tone) = result.State switch
        {
            SiteState.Works => ("Funguje", Tone.Good), SiteState.Changed => ("Web se změnil", Tone.Bad),
            SiteState.Unreachable => ("Nejde stáhnout", Tone.Bad), _ => ("Chybí ukázka", Tone.Warning)
        };
        return [new(name), new(state, tone), new(result.Text)];
    }

    private async Task CheckAsync()
    {
        if (IsRunning) return;
        _results.Clear();
        Running(true);
        string? problem = null;
        try { await _checker(_samples, new Progress<SiteCheckResult>(Show), _stop.Token); }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { }
        catch (Exception error) { problem = "Kontrola skončila neočekávanou chybou. " + error.Message; } // the window must always leave the running state
        if (IsDisposed || _stop.IsCancellationRequested) return;
        Running(false);
        if (problem != null) _detail.Show("", problem);

        void Show(SiteCheckResult result)
        {
            if (IsDisposed) return;
            _results[result.Name] = result;
            _bar.Value = (double)_results.Count / Harvest.Checked.Count;
            _table.Update(Array.IndexOf(_order, result.Name));
            ShowDetail();
        }
    }

    private void Running(bool running)
    {
        IsRunning = running;
        if (running) _bar.Value = 0;
        // What needs attention goes to the top once everything is known.
        _order = [.. Harvest.Checked.OrderBy(name => !running && _results.TryGetValue(name, out var result) && result.State != SiteState.Works ? 0 : 1)];
        _table.List.SelectedIndices.Clear();
        if (_table.List.IsHandleCreated) _table.List.EnsureVisible(0);
        _again.Visible = !running;
        _close.Text = running ? "Zrušit" : "Zavřít";
        _table.List.Invalidate();
        ShowDetail();
        PerformLayout();
    }

    private void ShowDetail()
    {
        if (_table.List.SelectedIndices is { Count: 1 } chosen && _results.TryGetValue(_order[chosen[0]], out var result))
        {
            string advice = result.State switch
            {
                SiteState.Works => "Zkoušeno na: " + result.Sample,
                SiteState.Changed => "Podpora webu potřebuje upravit. Zkoušeno na: " + result.Sample,
                SiteState.Unreachable => "Zkus to později. Když to trvá, web nejspíš stahování omezil. Zkoušeno na: " + result.Sample,
                _ => "Stáhni jakýkoli produkt této značky, příště se zkontroluje na něm."
            };
            _detail.Show(result.Name, advice);
            return;
        }
        int bad = _results.Values.Count(item => item.State != SiteState.Works);
        _detail.Show("", IsRunning ? $"Zkontrolováno {_results.Count} z {Harvest.Checked.Count}. Nic se neukládá do tvých složek."
            : bad == 0 ? "Všechno funguje." : $"V pořádku {_results.Count - bad} z {_results.Count}. Vyber řádek a uvidíš, co s tím.");
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _stop.Cancel(); // not disposed, the check may still be ending with its token
        base.Dispose(disposing);
    }
}
