using System.Text;
using RadimHub.ArchiveProcessing;
using RadimHub.Controls;

namespace RadimHub.Modules.ArchiveTool.UI;

/// <summary>
/// Explicit code page selection dialog for legacy non-UTF8 ZIP archives (AT-C-02 / AT-C-03).
/// Shows a live preview of decoded entry names before confirmation; applies only to the current archive operation.
/// </summary>
internal sealed class CodePageDialog : Form
{
    private readonly string _archivePath;
    private readonly FluentComboBox _combo = new() { Name = "SingularityCodePageCombo", DropDownStyle = ComboBoxStyle.DropDownList, Width = 320 };
    private readonly ListBox _preview = new() { Name = "SingularityCodePagePreview", Dock = DockStyle.Fill, IntegralHeight = false };
    private readonly Label _status = new() { AutoSize = true, UseMnemonic = false };
    private readonly FluentButton _ok = new() { Name = "SingularityCodePageOk", Text = "Potvrdit kódování", Primary = true, Size = new(156, 34) };
    private readonly FluentButton _cancel = new() { Name = "SingularityCodePageCancel", Text = "Zrušit", Size = new(90, 34), DialogResult = DialogResult.Cancel };
    private static readonly (int CodePage, string Label)[] Choices =
    [
        (852, "CP852 – Středoevropská (české Windows / DOS)"),
        (437, "CP437 – OEM USA (základní DOS)")
    ];

    public int SelectedCodePage { get; private set; } = 852;

    public CodePageDialog(string archivePath, bool dark)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        _archivePath = archivePath;
        Name = "SingularityCodePageDialog";
        Text = "Volba kódování názvů v archivu";
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimizeBox = false; MaximizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(560, 420);
        MinimumSize = new Size(460, 340);
        Font = new Font("Segoe UI", 9.5f);

        var tokens = dark ? ControlTokens.Dark : ControlTokens.Light;
        var accent = RadimHub.VisualIdentity.ModuleIdentity.For("ArchiveTool").AccentFor(dark);
        BackColor = tokens.Canvas;
        ForeColor = tokens.Text;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16), ColumnCount = 1, RowCount = 5 };
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.AutoSize));
        layout.RowStyles.Add(new(SizeType.AutoSize));

        var info = new Label
        {
            AutoSize = true, MaximumSize = new Size(510, 0), UseMnemonic = false, ForeColor = tokens.Text,
            Text = $"Archiv „{Path.GetFileName(archivePath)}“ obsahuje názvy bez příznaku UTF-8. Zvolte kódovou stránku a zkontrolujte náhled před potvrzením. Volba platí pouze pro tuto operaci.",
            Margin = new Padding(0, 0, 0, 10)
        };

        var row = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0, 0, 0, 8) };
        row.Controls.Add(new Label { Text = "Kódová stránka:", AutoSize = true, ForeColor = tokens.Muted, Margin = new Padding(0, 7, 8, 0) });
        foreach (var (_, label) in Choices) _combo.Items.Add(label);
        _combo.SelectedIndex = 0; // CP852 default preselection, requires explicit user confirmation
        _combo.BackColor = tokens.Raised; _combo.ForeColor = tokens.Text; _combo.Accent = accent;
        row.Controls.Add(_combo);

        _preview.BackColor = tokens.Raised;
        _preview.ForeColor = tokens.Text;
        _status.ForeColor = tokens.Muted;
        _status.Margin = new Padding(0, 6, 0, 6);

        var actions = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, Margin = new Padding(0, 6, 0, 0) };
        _ok.ApplyTheme(tokens, accent);
        _cancel.ApplyTheme(tokens, accent);
        actions.Controls.AddRange([_cancel, _ok]);

        layout.Controls.Add(info, 0, 0);
        layout.Controls.Add(row, 0, 1);
        layout.Controls.Add(_preview, 0, 2);
        layout.Controls.Add(_status, 0, 3);
        layout.Controls.Add(actions, 0, 4);
        Controls.Add(layout);

        _combo.SelectedIndexChanged += (_, _) => RefreshPreview();
        _ok.Click += (_, _) => { SelectedCodePage = Choices[Math.Max(0, _combo.SelectedIndex)].CodePage; DialogResult = DialogResult.OK; Close(); };
        AcceptButton = _ok;
        CancelButton = _cancel;
        RefreshPreview();
    }

    private void RefreshPreview()
    {
        _preview.Items.Clear();
        int cp = Choices[Math.Max(0, _combo.SelectedIndex)].CodePage;
        try
        {
            using var session = ZipSession.Open(_archivePath, codePage: cp);
            foreach (var e in session.Entries.Take(200))
                _preview.Items.Add(e.Directory ? $"[Složka] {e.Name}" : e.Name);
            _status.Text = session.Entries.Length > 200
                ? $"Zobrazeno prvních 200 z {session.Entries.Length:N0} položek."
                : $"Celkem položek: {session.Entries.Length:N0}.";
            _ok.Enabled = true;
        }
        catch (Exception ex)
        {
            _status.Text = $"Nelze dekódovat s CP{cp}: {ex.Message}";
            _ok.Enabled = false;
        }
    }
}
