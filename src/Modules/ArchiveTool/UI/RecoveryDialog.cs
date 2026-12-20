using System.Collections.Immutable;
using RadimHub.ArchiveProcessing;
using RadimHub.Controls;

namespace RadimHub.Modules.ArchiveTool.UI;

/// <summary>
/// Explicit user recovery dialog for pending AT-B-RV-01 extraction journals (PublishedAclPending / UnpublishedStaging / Conflict).
/// Never deletes published user data and never modifies foreign directories.
/// </summary>
internal sealed class RecoveryDialog : Form
{
    private readonly RecoveryStore _store;
    private readonly ListView _list = new() { Name = "SingularityRecoveryList", Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false };
    private readonly Label _detail = new() { Name = "SingularityRecoveryDetail", AutoSize = true, MaximumSize = new Size(640, 0), UseMnemonic = false };
    private readonly FluentButton _recover = new() { Name = "SingularityRecoveryRun", Text = "Dokončit zotavení", Primary = true, Size = new(156, 34) };
    private readonly FluentButton _dismiss = new() { Name = "SingularityRecoveryDismiss", Text = "Zahodit konfliktní záznam", Size = new(190, 34) };
    private readonly FluentButton _close = new() { Name = "SingularityRecoveryClose", Text = "Zavřít", Size = new(90, 34), DialogResult = DialogResult.OK };
    private ImmutableArray<RecoveryEntry> _entries = [];

    public RecoveryDialog(RecoveryStore store, bool dark)
    {
        _store = store;
        Name = "SingularityRecoveryDialog";
        Text = "Zotavení nedokončených operací extrakce";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(720, 420);
        MinimumSize = new Size(560, 320);
        Font = new Font("Segoe UI", 9.5f);

        var tokens = dark ? ControlTokens.Dark : ControlTokens.Light;
        var accent = RadimHub.VisualIdentity.ModuleIdentity.For("ArchiveTool").AccentFor(dark);
        BackColor = tokens.Canvas;
        ForeColor = tokens.Text;

        _list.BackColor = tokens.Raised;
        _list.ForeColor = tokens.Text;
        _list.Columns.Add("Stav", 180);
        _list.Columns.Add("Cílová složka", 300);
        _list.Columns.Add("Vytvořeno", 160);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16), ColumnCount = 1, RowCount = 4 };
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.AutoSize));

        var intro = new Label
        {
            AutoSize = true, MaximumSize = new Size(670, 0), UseMnemonic = false, ForeColor = tokens.Muted,
            Text = "Následující operace byly přerušeny. Zotavení dokončí přístupová práva k publikovaným složkám nebo bezpečně uklidí nepublikovaný dočasný staging. Publikované soubory se nikdy nemažou.",
            Margin = new Padding(0, 0, 0, 10)
        };
        _detail.ForeColor = tokens.Text;
        _detail.Margin = new Padding(0, 8, 0, 8);

        var actions = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill };
        _recover.ApplyTheme(tokens, accent);
        _dismiss.ApplyTheme(tokens, accent);
        _close.ApplyTheme(tokens, accent);
        actions.Controls.AddRange([_close, _dismiss, _recover]);

        layout.Controls.Add(intro, 0, 0);
        layout.Controls.Add(_list, 0, 1);
        layout.Controls.Add(_detail, 0, 2);
        layout.Controls.Add(actions, 0, 3);
        Controls.Add(layout);

        _list.SelectedIndexChanged += (_, _) => UpdateSelection();
        _recover.Click += (_, _) => RunRecover();
        _dismiss.Click += (_, _) => RunDismiss();
        CancelButton = _close;
        RefreshList();
    }

    private void RefreshList()
    {
        _entries = _store.Inspect();
        _list.Items.Clear();
        foreach (var e in _entries)
        {
            string kind = e.Kind switch
            {
                RecoveryKind.PublishedAclPending => "Publikováno (dokončit práva)",
                RecoveryKind.UnpublishedStaging => "Nepublikovaný staging",
                _ => "Konflikt"
            };
            var item = new ListViewItem([kind, e.Journal.TargetPath, e.Journal.CreatedUtc.ToLocalTime().ToString("g")]);
            _list.Items.Add(item);
        }
        if (_list.Items.Count > 0) _list.Items[0].Selected = true;
        UpdateSelection();
    }

    private RecoveryEntry? SelectedEntry =>
        _list.SelectedIndices.Count > 0 && _list.SelectedIndices[0] < _entries.Length
            ? _entries[_list.SelectedIndices[0]]
            : null;

    private void UpdateSelection()
    {
        var sel = SelectedEntry;
        if (sel == null)
        {
            _detail.Text = _entries.Length == 0 ? "Žádné nedokončené záznamy zotavení." : "Vyberte záznam.";
            _recover.Enabled = false;
            _dismiss.Enabled = false;
            return;
        }
        _detail.Text = sel.Summary;
        _recover.Enabled = sel.Kind != RecoveryKind.Conflict;
        _dismiss.Enabled = sel.Kind == RecoveryKind.Conflict;
    }

    private void RunRecover()
    {
        if (SelectedEntry is not { } sel) return;
        var outcome = _store.Recover(sel);
        _detail.Text = outcome.Detail;
        RefreshList();
        if (!outcome.Resolved) _detail.Text = outcome.Detail;
    }

    private void RunDismiss()
    {
        if (SelectedEntry is not { Kind: RecoveryKind.Conflict } sel) return;
        _store.DismissConflict(sel);
        RefreshList();
    }
}
