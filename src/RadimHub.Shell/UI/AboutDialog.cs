using RadimHub.Controls;
using RadimHub.Contracts;
using RadimHub.Core;

namespace RadimHub.Shell.UI;

internal sealed class AboutDialog : Form
{
    private readonly Bitmap _logo;
    private readonly Icon _applicationIcon = BrandingAssets.CreateIcon(32);
    private readonly Font _bodyFont = new("Segoe UI", 10);
    public AboutDialog(IReadOnlyList<ModuleInfo> modules, HubTheme theme)
    {
        ShellPalette palette = ShellPalette.For(theme);
        _logo = BrandingAssets.CreateLogo(palette.IsDark);
        Name = "AboutRadimHub"; Text = "O aplikaci " + BrandingAssets.ProductName; Icon = _applicationIcon;
        StartPosition = FormStartPosition.CenterParent; FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false; MinimizeBox = false; ShowInTaskbar = false;
        AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
        Font = _bodyFont; ClientSize = new Size(600, 492);
        BackColor = palette.Canvas; ForeColor = palette.Text;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(24), ColumnCount = 1, RowCount = 3 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 190));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        var brand = new LogoPlate(_logo, palette) { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 20),
            Name = "AboutBrandLogo", AccessibleName = "Oficiální logo " + BrandingAssets.ProductName, AccessibleRole = AccessibleRole.Graphic, TabStop = false };
        var details = new FluentTextBox { Name = "AboutVersions", Dock = DockStyle.Fill, Multiline = true,
            ReadOnly = true, BorderStyle = BorderStyle.None, ScrollBars = ScrollBars.Vertical, WordWrap = true,
            BackColor = palette.Canvas, ForeColor = palette.Text, Margin = new Padding(0, 0, 0, 12),
            AccessibleName = "Verze RadimNexusu a jeho součástí", TabIndex = 1,
            Text = VersionDetails(modules) };
        var close = new HubButton { Text = "Zavřít", Name = "CloseAbout", DialogResult = DialogResult.OK,
            Palette = palette, Primary = true, BackColor = palette.Canvas, Anchor = AnchorStyles.Right,
            Size = new Size(112, 36), TabIndex = 0, AccessibleName = "Zavřít informace o aplikaci" };
        layout.Controls.Add(brand, 0, 0); layout.Controls.Add(details, 0, 1); layout.Controls.Add(close, 0, 2);
        Controls.Add(layout); AcceptButton = close; CancelButton = close;
        ActiveControl = close;
    }
    internal static string ComponentDetails =>
        BrandingAssets.ProductName + " Shell  " + ComponentVersion.Of(typeof(MainForm)) + "\r\n" +
        "Core  " + ComponentVersion.Of(typeof(ModuleHost)) + "\r\nContracts  " + ComponentVersion.Of(typeof(IModule)) +
        "\r\nSpolečné API: " + ModuleApi.Version;

    internal static string VersionDetails(IReadOnlyList<ModuleInfo> modules) =>
        ComponentDetails + "\r\n\r\n" + string.Join("\r\n", modules.Select(module => module.Name + "  " + module.Version));

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) { _logo.Dispose(); _applicationIcon.Dispose(); _bodyFont.Dispose(); }
    }
    private sealed class LogoPlate(Image logo, ShellPalette palette) : Control
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(palette.Canvas); e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            float scale = DeviceDpi / 96f;
            using var shape = HubDrawing.Rounded(new(1, 1, Width - 2, Height - 2), 12 * scale);
            // Each theme uses its own logo variant (white wordmark on dark, derived navy wordmark on light),
            // so the plate follows the theme surface instead of forcing a fixed background.
            using var border = new Pen(palette.Border);
            using var fill = new SolidBrush(palette.Surface);
            e.Graphics.FillPath(fill, shape); e.Graphics.DrawPath(border, shape);
            BrandingAssets.DrawImage(e.Graphics, logo, RectangleF.Inflate(ClientRectangle, -28 * scale, -28 * scale));
        }
    }
}
