using RadimHub.Controls;
using RadimHub.Modules.Cookbook.Data;

namespace RadimHub.Modules.Cookbook.UI;

/// <summary>
/// A page block that draws its wrapped texts and cards itself. The composition for one width is kept until the content, the look
/// or the scale changes; the plain text goes to a screen reader.
/// </summary>
internal abstract class DrawnPage : Control, IPageBlock, ICookbookSurface
{
    private const TextFormatFlags Flow = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
    protected readonly Font _title, _heading, _section, _text, _bold, _small;
    private readonly List<Action<Graphics>> _drawing = [];
    protected CookbookLook _look = new(true);
    private int _composedWidth = -1, _composedHeight;

    /// <param name="zoom">Larger text for reading from a distance.</param>
    protected DrawnPage(float zoom = 1)
    {
        Font Size(float points, FontStyle style = FontStyle.Regular) => new("Segoe UI", points * zoom, style);
        (_title, _heading, _section) = (Size(20, FontStyle.Bold), Size(13, FontStyle.Bold), Size(10.5f, FontStyle.Bold));
        (_text, _bold, _small) = (Size(10.5f), Size(10.5f, FontStyle.Bold), Size(9.5f));
        AccessibleRole = AccessibleRole.Document;
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        SetStyle(ControlStyles.Selectable, false);
    }

    /// <summary>Lays the content out in the width and returns its height.</summary>
    protected abstract int Compose(int width);
    protected internal abstract string PlainText();

    public virtual void ApplyLook(CookbookLook look)
    {
        _look = look;
        BackColor = look.Tokens.Canvas;
        Recompose();
    }

    protected void Recompose()
    {
        _composedWidth = -1;
        AccessibleDescription = PlainText();
        if (Width > 0) HeightFor(Width);
        Invalidate();
        PageBody.Relayout(this);
    }

    protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); _composedWidth = -1; }
    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); Recompose(); }

    public int HeightFor(int width)
    {
        if (width == _composedWidth) return _composedHeight;
        _drawing.Clear();
        _composedWidth = width;
        _composedHeight = Compose(width);
        Invalidate();
        return _composedHeight;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        if (_composedWidth != Width) HeightFor(Width);
        foreach (Action<Graphics> draw in _drawing) draw(e.Graphics);
    }

    protected int Px(int value) => LogicalToDeviceUnits(value);

    protected void Draw(Action<Graphics> draw) => _drawing.Add(draw);

    /// <summary>Adds a wrapped text and returns its height.</summary>
    protected int Write(string text, Font font, Color color, int x, int y, int width)
    {
        text = text.Trim();
        if (text.Length == 0) return 0;
        width = Math.Max(1, width);
        int height = TextRenderer.MeasureText(text, font, new Size(width, int.MaxValue), Flow).Height;
        _drawing.Add(g => TextRenderer.DrawText(g, text, font, new Rectangle(x, y, width, height), color, Flow));
        return height;
    }

    protected static int Measure(string text, Font font) => TextRenderer.MeasureText(text, font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width;

    /// <summary>A rounded card around the content that <paramref name="fill"/> lays out from the given place; returns the bottom.</summary>
    protected int Card(Rectangle place, Func<int, int, int, int> fill)
    {
        int at = _drawing.Count, pad = Px(20);
        int bottom = fill(place.X + pad, place.Y + Px(16), place.Width - 2 * pad) + Px(18);
        CookbookLook look = _look;
        _drawing.Insert(at, g => Paint2.Round(g, new(place.X + .5f, place.Y + .5f, place.Width - 2, bottom - place.Y - 1), Px(10), look.Tokens.Panel, look.Tokens.Border));
        return bottom;
    }

    /// <summary>The heading above a named section of ingredients or steps.</summary>
    protected int SectionName(string name, ref string current, int x, int y, int width, bool first)
    {
        if (name == current) return 0;
        current = name;
        if (name.Length == 0) return 0;
        int top = first ? 0 : Px(8);
        return top + Write(name, _section, _look.Ink, x, y + top, width) + Px(6);
    }

    /// <summary>The quantities in one column and the names beside them; returns the bottom.</summary>
    protected int IngredientLines(IReadOnlyList<Ingredient> ingredients, Portions portions, int x, int y, int width)
    {
        string Amount(Ingredient item) => (portions.FormatQuantity(item) + " " + item.Unit).Trim();
        int amount = Math.Min(width * 45 / 100, ingredients.Max(item => Measure(Amount(item), _bold))), gap = Px(14);
        string section = "";
        for (int i = 0; i < ingredients.Count; i++)
        {
            Ingredient item = ingredients[i];
            y += SectionName(item.Section, ref section, x, y, width, i == 0);
            int name = x + (amount == 0 ? 0 : amount + gap), rest = x + width - name;
            int height = Write(Amount(item), _bold, _look.Ink, x, y, amount), lines = Write(item.Name, _text, _look.Tokens.Text, name, y, rest);
            lines += Write(item.Note, _small, _look.Tokens.Muted, name, y + lines, rest);
            y += Math.Max(height, lines) + Px(7);
        }
        return y - Px(7);
    }

    /// <summary>A tip on a quiet accented surface; returns its height, or zero without a text.</summary>
    protected int Tip(string text, Font font, int x, int y, int width)
    {
        if (text.Trim().Length == 0) return 0;
        int pad = Px(10), icon = Px(16), at = _drawing.Count;
        int height = Write(text, font, _look.Tokens.Text, x + pad + icon + Px(8), y + Px(7), width - 2 * pad - icon - Px(8)) + Px(14);
        var box = new Rectangle(x, y, width, height);
        float top = y + Px(7) + (font.Height - icon) / 2f;
        CookbookLook look = _look;
        _drawing.Insert(at, g =>
        {
            Paint2.Round(g, box, Px(6), look.Tint, CookbookLook.Contrast ? look.Tokens.Border : null);
            look.Icon(g, "idea-bulb", new(box.X + pad, top, icon, icon), look.Ink, look.Tint);
        });
        return height;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) foreach (Font font in new[] { _title, _heading, _section, _text, _bold, _small }) font.Dispose();
    }
}
