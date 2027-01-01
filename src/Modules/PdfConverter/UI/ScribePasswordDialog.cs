using RadimHub.Controls;

namespace RadimHub.Modules.PdfConverter.UI;

/// <summary>
/// Scribe 0.4.0: asks the user for the password of a protected PDF.
/// The entered password lives only in memory for the current session and is never stored on disk.
/// </summary>
internal sealed class PdfPasswordDialog : Form
{
    private readonly FluentTextBox _box;
    private readonly Label _error;

    public string EnteredPassword => _box.Text;

    public PdfPasswordDialog(ScribeLook look, string fileName, string? initialError = null)
    {
        Text = "Heslo pro PDF";
        Name = "ScribePasswordDialog";
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;
        Font = new Font("Segoe UI", 9.5f);
        ClientSize = new Size(430, 194);
        BackColor = look.Tokens.Panel;
        ForeColor = look.Tokens.Text;

        var info = new Label
        {
            Text = $"Soubor „{fileName}“ je chráněný heslem.\nHeslo se použije jen pro tuto relaci a nikam se neukládá.",
            Location = new Point(16, 14), Size = new Size(398, 42), AutoSize = false, UseMnemonic = false,
            ForeColor = look.Tokens.Text
        };
        _box = new FluentTextBox
        {
            Name = "ScribePasswordInput", AccessibleName = "Heslo PDF",
            Location = new Point(16, 66), Width = 398, UseSystemPasswordChar = true, MaxLength = 256
        };
        look.Apply(_box);

        _error = new Label
        {
            Text = initialError ?? "", Location = new Point(16, 106), Size = new Size(398, 22), AutoSize = false,
            ForeColor = look.Tokens.Error, Visible = !string.IsNullOrEmpty(initialError)
        };

        var ok = new FluentButton { Text = "Otevřít", Primary = true, DialogResult = DialogResult.OK, Size = new Size(104, 34), Location = new Point(206, 144) };
        var cancel = new FluentButton { Text = "Zrušit", DialogResult = DialogResult.Cancel, Size = new Size(96, 34), Location = new Point(318, 144) };
        look.Apply(ok);
        look.Apply(cancel);

        AcceptButton = ok;
        CancelButton = cancel;
        Controls.AddRange([info, _box, _error, ok, cancel]);
        Shown += (_, _) => { look.TitleBar(this); _box.Focus(); };
    }

    protected override void Dispose(bool disposing)
    {
        Font f = Font;
        base.Dispose(disposing);
        if (disposing) f.Dispose();
    }
}
