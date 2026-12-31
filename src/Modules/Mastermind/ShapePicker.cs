using System.ComponentModel;
using RadimHub.Controls;
using SkiaSharp;

namespace RadimHub.Mastermind;

/// <summary>
/// Vizuální 3×3 mřížka pro výběr všech 9 tvarů uzlu v inspektoru (odpovídá návrhu 4-sit.png).
/// </summary>
internal sealed class ShapePicker : TableLayoutPanel
{
    private readonly ShapeTileButton[] tiles;
    private Shape selected = Shape.Rounded;
    private bool dark;
    private Color accent = Color.FromArgb(47, 111, 235);

    public event Action<Shape>? ShapeSelected;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Shape SelectedShape
    {
        get => selected;
        set
        {
            selected = value;
            foreach (var tile in tiles) tile.Selected = tile.Shape == value;
        }
    }

    public ShapePicker(ToolTip? tips = null)
    {
        AccessibleName = "Tvar";
        ColumnCount = 3;
        RowCount = 3;
        Padding = new(0);
        Margin = new(0, 2, 0, 4);
        Height = 96;
        for (int c = 0; c < 3; c++) ColumnStyles.Add(new(SizeType.Percent, 33.33f));
        for (int r = 0; r < 3; r++) RowStyles.Add(new(SizeType.Percent, 33.33f));

        tiles = new ShapeTileButton[NodeShapes.All.Length];
        for (int i = 0; i < NodeShapes.All.Length; i++)
        {
            var shape = NodeShapes.All[i];
            var btn = new ShapeTileButton(shape)
            {
                Dock = DockStyle.Fill,
                Margin = new(2),
                AccessibleName = NodeShapes.DisplayName(shape)
            };
            tips?.SetToolTip(btn, NodeShapes.DisplayName(shape));
            btn.Click += (_, _) =>
            {
                SelectedShape = shape;
                ShapeSelected?.Invoke(shape);
            };
            tiles[i] = btn;
            Controls.Add(btn, i % 3, i / 3);
        }
        SelectedShape = Shape.Rounded;
    }

    public void ApplyTheme(bool isDark, Color accentColor)
    {
        dark = isDark;
        accent = accentColor;
        var t = ControlTokens.For(dark);
        BackColor = t.Panel;
        foreach (var tile in tiles) tile.ApplyTheme(dark, accent);
    }

    private sealed class ShapeTileButton : Button
    {
        private bool hovered, selected, dark;
        private Color accent = Color.FromArgb(47, 111, 235);

        public Shape Shape { get; }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        public bool Selected
        {
            get => selected;
            set { if (selected != value) { selected = value; Invalidate(); } }
        }

        public ShapeTileButton(Shape shape)
        {
            Shape = shape;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            TabStop = true;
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
            using var clearBrush = new SolidBrush(Parent?.BackColor ?? t.Panel);
            g.FillRectangle(clearBrush, ClientRectangle);

            var card = new Rectangle(1, 1, Width - 3, Height - 3);
            Color bg = selected
                ? UiChrome.Blend(t.Raised, accent, dark ? 28 : 16)
                : hovered
                    ? UiChrome.Blend(t.Raised, accent, 10)
                    : t.Raised;
            Color border = selected ? accent : hovered ? UiChrome.Blend(t.Border, accent, 45) : t.Border;
            using (var bgBrush = new SolidBrush(bg)) g.FillRoundedRectangle(bgBrush, card, new Size(5, 5));
            using (var borderPen = new Pen(border, selected ? 1.6f : 1f)) g.DrawRoundedRectangle(borderPen, card, new Size(5, 5));

            // Mini náhled tvaru vykreslený přes Skia (100% shoda s plátnem)
            int w = Math.Max(16, Width - 8);
            int h = Math.Max(12, Height - 8);
            using var bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            var data = bmp.LockBits(new Rectangle(0, 0, w, h), System.Drawing.Imaging.ImageLockMode.WriteOnly, bmp.PixelFormat);
            try
            {
                using var surface = SKSurface.Create(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul), data.Scan0, data.Stride);
                var c = surface.Canvas;
                c.Clear(SKColors.Transparent);
                float padX = MathF.Max(3f, w * 0.14f);
                float padY = MathF.Max(3f, h * 0.16f);
                float sw = MathF.Max(10f, w - 2f * padX);
                float sh = MathF.Max(8f, h - 2f * padY);
                var rect = SKRect.Create((w - sw) * 0.5f, (h - sh) * 0.5f, sw, sh);
                float rad = Shape switch
                {
                    Shape.Rectangle => 0f,
                    Shape.Capsule => sh * 0.5f,
                    _ => MathF.Min(4f, sh * 0.25f)
                };
                var strokeColor = selected
                    ? new SKColor(accent.R, accent.G, accent.B)
                    : new SKColor(t.Text.R, t.Text.G, t.Text.B, 210);
                var fillColor = selected
                    ? new SKColor(accent.R, accent.G, accent.B, dark ? (byte)55 : (byte)32)
                    : new SKColor(t.Text.R, t.Text.G, t.Text.B, dark ? (byte)22 : (byte)14);
                using var fillPaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = fillColor };
                using var strokePaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, Color = strokeColor, StrokeWidth = 1.4f };
                NodeShapes.Draw(c, Shape, rect, rad, fillPaint);
                NodeShapes.Draw(c, Shape, rect, rad, strokePaint);
                NodeShapes.DrawInteriorDetail(c, Shape, rect, strokePaint);
            }
            finally { bmp.UnlockBits(data); }
            g.DrawImageUnscaled(bmp, (Width - w) / 2, (Height - h) / 2);
        }
    }
}
