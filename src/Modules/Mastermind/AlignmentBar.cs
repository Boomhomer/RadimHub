using System.ComponentModel;
using RadimHub.Controls;

namespace RadimHub.Mastermind;

/// <summary>
/// Plovoucí lišta zarovnání, rozložení a přichytávání k mřížce (Síť a Volné rozložení, 2+ vybrané uzly).
/// </summary>
internal sealed class AlignmentBar : Panel
{
    private readonly BarButton[] alignButtons;
    private readonly BarButton[] distributeButtons;
    private readonly BarButton snapButton;
    private bool dark;
    private Color accent = Color.FromArgb(47, 111, 235);

    public event Action<AlignKind>? AlignRequested;
    public event Action<DistributeKind>? DistributeRequested;
    public event Action? SnapToggled;

    public AlignmentBar(ToolTip? tips = null)
    {
        AccessibleName = "Lišta zarovnání";
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        Height = 36;
        Padding = new(6, 4, 6, 4);
        Visible = false;

        var flow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            WrapContents = false,
            AutoSize = false,
            Margin = new(0),
            Padding = new(0),
            BackColor = Color.Transparent
        };

        BarButton MakeBtn(string kind, string name, Action click)
        {
            var b = new BarButton(kind)
            {
                Size = new(28, 28),
                Margin = new(1, 0, 1, 0),
                AccessibleName = name
            };
            tips?.SetToolTip(b, name);
            b.Click += (_, _) => click();
            return b;
        }

        alignButtons =
        [
            MakeBtn("left", "Zarovnat vlevo", () => AlignRequested?.Invoke(AlignKind.Left)),
            MakeBtn("cx", "Zarovnat vodorovně na střed", () => AlignRequested?.Invoke(AlignKind.CenterX)),
            MakeBtn("right", "Zarovnat vpravo", () => AlignRequested?.Invoke(AlignKind.Right)),
            MakeBtn("top", "Zarovnat nahoru", () => AlignRequested?.Invoke(AlignKind.Top)),
            MakeBtn("cy", "Zarovnat svisle na střed", () => AlignRequested?.Invoke(AlignKind.CenterY)),
            MakeBtn("bottom", "Zarovnat dolů", () => AlignRequested?.Invoke(AlignKind.Bottom))
        ];

        distributeButtons =
        [
            MakeBtn("disth", "Rozložit vodorovně", () => DistributeRequested?.Invoke(DistributeKind.Horizontal)),
            MakeBtn("distv", "Rozložit svisle", () => DistributeRequested?.Invoke(DistributeKind.Vertical))
        ];

        snapButton = MakeBtn("snap", "Přichytávat k mřížce (Alt dočasně vypne)", () => SnapToggled?.Invoke());

        foreach (var b in alignButtons) flow.Controls.Add(b);
        flow.Controls.Add(MakeDivider());
        foreach (var b in distributeButtons) flow.Controls.Add(b);
        flow.Controls.Add(MakeDivider());
        flow.Controls.Add(snapButton);

        Controls.Add(flow);
        Width = 6 * 30 + 2 * 30 + 30 + 2 * 10 + 14;
    }

    private static Panel MakeDivider() => new() { Size = new(1, 20), Margin = new(4, 4, 4, 4), Tag = "div" };

    public void UpdateState(int selectedCount, bool snapEnabled)
    {
        bool canAlign = selectedCount >= 2;
        bool canDistribute = selectedCount >= 3;
        foreach (var b in alignButtons) b.Enabled = canAlign;
        foreach (var b in distributeButtons) b.Enabled = canDistribute;
        snapButton.Active = snapEnabled;
        Invalidate(true);
    }

    public void ApplyTheme(bool isDark, Color accentColor)
    {
        dark = isDark;
        accent = accentColor;
        var t = ControlTokens.For(dark);
        BackColor = t.Raised;
        foreach (Control c in Controls[0].Controls)
        {
            if (c is BarButton bb) bb.ApplyTheme(dark, accent);
            else if (c.Tag as string == "div") c.BackColor = t.Border;
        }
        Invalidate(true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var t = ControlTokens.For(dark);
        var card = new Rectangle(0, 0, Width - 1, Height - 1);
        using (var bg = new SolidBrush(t.Raised)) g.FillRoundedRectangle(bg, card, new Size(8, 8));
        using (var pen = new Pen(t.Border, 1f)) g.DrawRoundedRectangle(pen, card, new Size(8, 8));
    }

    private sealed class BarButton : Button
    {
        private readonly string iconKind;
        private bool hovered, active, dark;
        private Color accent = Color.FromArgb(47, 111, 235);

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool Active
        {
            get => active;
            set { if (active != value) { active = value; Invalidate(); } }
        }

        public BarButton(string kind)
        {
            iconKind = kind;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            TabStop = false;
            Cursor = Cursors.Hand;
            MouseEnter += (_, _) => { hovered = true; Invalidate(); };
            MouseLeave += (_, _) => { hovered = false; Invalidate(); };
        }

        public void ApplyTheme(bool isDark, Color accentColor)
        {
            dark = isDark;
            accent = accentColor;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var t = ControlTokens.For(dark);
            using (var bg = new SolidBrush(t.Raised)) g.FillRectangle(bg, ClientRectangle);

            if (Enabled && (active || hovered))
            {
                using var hi = new SolidBrush(UiChrome.Blend(t.Raised, accent, active ? 28 : 14));
                g.FillRoundedRectangle(hi, new Rectangle(1, 1, Width - 3, Height - 3), new Size(5, 5));
            }

            Color fg = !Enabled ? Color.FromArgb(95, t.Muted) : active ? accent : t.Text;
            using var pen = new Pen(fg, 1.5f);
            using var brush = new SolidBrush(fg);
            int cx = Width / 2, cy = Height / 2;

            switch (iconKind)
            {
                case "left":
                    g.DrawLine(pen, 6, 5, 6, Height - 6);
                    g.FillRectangle(brush, 9, 8, 12, 4);
                    g.FillRectangle(brush, 9, 15, 8, 4);
                    break;
                case "cx":
                    g.DrawLine(pen, cx, 5, cx, Height - 6);
                    g.FillRectangle(brush, cx - 7, 8, 14, 4);
                    g.FillRectangle(brush, cx - 5, 15, 10, 4);
                    break;
                case "right":
                    g.DrawLine(pen, Width - 7, 5, Width - 7, Height - 6);
                    g.FillRectangle(brush, Width - 21, 8, 12, 4);
                    g.FillRectangle(brush, Width - 17, 15, 8, 4);
                    break;
                case "top":
                    g.DrawLine(pen, 5, 6, Width - 6, 6);
                    g.FillRectangle(brush, 8, 9, 4, 12);
                    g.FillRectangle(brush, 15, 9, 4, 8);
                    break;
                case "cy":
                    g.DrawLine(pen, 5, cy, Width - 6, cy);
                    g.FillRectangle(brush, 8, cy - 7, 4, 14);
                    g.FillRectangle(brush, 15, cy - 5, 4, 10);
                    break;
                case "bottom":
                    g.DrawLine(pen, 5, Height - 7, Width - 6, Height - 7);
                    g.FillRectangle(brush, 8, Height - 21, 4, 12);
                    g.FillRectangle(brush, 15, Height - 17, 4, 8);
                    break;
                case "disth":
                    g.DrawLine(pen, 5, 6, 5, Height - 7);
                    g.DrawLine(pen, Width - 6, 6, Width - 6, Height - 7);
                    g.FillRectangle(brush, cx - 3, 8, 6, 12);
                    break;
                case "distv":
                    g.DrawLine(pen, 6, 5, Width - 7, 5);
                    g.DrawLine(pen, 6, Height - 6, Width - 7, Height - 6);
                    g.FillRectangle(brush, 8, cy - 3, 12, 6);
                    break;
                case "snap":
                    for (int gx = 7; gx <= 19; gx += 6)
                        for (int gy = 7; gy <= 19; gy += 6)
                            g.FillEllipse(brush, gx, gy, 2.6f, 2.6f);
                    break;
            }
        }
    }
}
