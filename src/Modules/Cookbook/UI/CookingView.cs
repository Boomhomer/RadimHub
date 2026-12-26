using RadimHub.Controls;
using RadimHub.Modules.Cookbook.Data;

namespace RadimHub.Modules.Cookbook.UI;

/// <summary>
/// The cooking mode over the whole module: one step in large text, the ingredients in the servings chosen in the detail and the
/// marks of the finished steps. It never changes the recipe; the marks live until the recipe is closed or edited.
/// </summary>
internal sealed class CookingView : Panel, ICookbookSurface
{
    private readonly FluentButton _close = new() { Name = "CookingClose", Text = "←  Ukončit vaření", AccessibleName = "Ukončit vaření", Font = new("Segoe UI", 9.5f) };
    private readonly Label _title = new() { Name = "CookingTitle", Font = new("Segoe UI", 14, FontStyle.Bold), UseMnemonic = false, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly Label _state = new() { Name = "CookingState", Font = new("Segoe UI", 10.5f), UseMnemonic = false, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly StepProgress _progress = new() { Name = "CookingProgress" };
    private readonly CookingStep _step = new() { Name = "CookingStep" };
    private readonly CookingIngredients _ingredients = new() { Name = "CookingIngredients" };
    private readonly PageBody _page, _side;
    private readonly FluentButton _previous = new() { Name = "CookingPrevious", Text = "←  Předchozí", AccessibleName = "Předchozí krok", Font = new("Segoe UI", 11) },
        _next = new() { Name = "CookingNext", Text = "Další  →", AccessibleName = "Další krok", Font = new("Segoe UI", 11) };
    private readonly IconButton _done = new("status-check", "Hotovo") { Name = "CookingDone", Primary = true, Font = new("Segoe UI", 11, FontStyle.Bold) };
    private CookbookLook _look = new(true);
    private Recipe _recipe = new();
    private bool[] _finished = [];

    public CookingView()
    {
        Name = "CookingView";
        _page = new PageBody(980, _step) { Name = "CookingPage" };
        _side = new PageBody(460, _ingredients) { Name = "CookingSide" };
        Controls.AddRange([_close, _title, _state, _progress, _page, _side, _previous, _done, _next]);
        for (int i = 0; i < Controls.Count; i++) Controls[i].TabIndex = i;
        _close.Click += (_, _) => Closed?.Invoke();
        _previous.Click += (_, _) => Go(Current - 1);
        _next.Click += (_, _) => Go(Current + 1);
        _done.Click += (_, _) => ToggleDone();
        _progress.Chosen += Go;
    }

    public event Action? Closed;
    internal int Current { get; private set; }
    internal IReadOnlyList<bool> Finished => _finished;
    internal string State => _state.Text;

    /// <summary>The same loaded recipe continues where the cooking was left.</summary>
    public void Show(Recipe recipe, Portions portions)
    {
        if (!ReferenceEquals(recipe, _recipe))
        {
            _recipe = recipe;
            _finished = new bool[recipe.Steps.Count];
            Current = 0;
        }
        _title.Text = recipe.Title;
        _ingredients.Show(recipe.Ingredients, portions);
        _side.ScrollToTop();
        ShowStep();
    }

    public void FocusFirst() => _done.Focus();

    private void Go(int step)
    {
        if (step < 0 || step >= _finished.Length || step == Current) return;
        Current = step;
        ShowStep();
    }

    /// <summary>A finished step goes on to the next one that is not; the last one stays.</summary>
    private void ToggleDone()
    {
        _finished[Current] = !_finished[Current];
        if (_finished[Current])
        {
            int next = Array.IndexOf(_finished, false, Current);
            if (next < 0) next = Array.IndexOf(_finished, false);
            if (next >= 0) Current = next;
        }
        ShowStep();
    }

    private void ShowStep()
    {
        bool done = _finished[Current], focused = _previous.Focused || _next.Focused;
        int finished = _finished.Count(item => item);
        _state.Text = finished == _finished.Length ? "Všechny kroky jsou hotové. Dobrou chuť!"
            : $"Krok {Current + 1} z {_finished.Length}" + (finished == 0 ? "" : $"  ·  hotovo {finished}");
        _progress.Show(_finished, Current);
        _step.Show(_recipe.Steps[Current], done);
        _previous.Enabled = Current > 0;
        _next.Enabled = Current < _finished.Length - 1;
        _done.Text = _done.AccessibleName = done ? "Vrátit krok" : "Hotovo";
        _done.Primary = !done;
        _done.ApplyLook(_look);
        // A button that has just been switched off would lose the keyboard.
        if (focused && !_previous.Focused && !_next.Focused) _done.Focus();
        _page.ScrollToTop();
        PerformLayout();
    }

    public void ApplyLook(CookbookLook look)
    {
        _look = look;
        BackColor = _title.BackColor = _state.BackColor = look.Tokens.Canvas;
        _title.ForeColor = look.Tokens.Text;
        _state.ForeColor = look.Tokens.Muted;
        foreach (Control control in new Control[] { _close, _progress, _page, _side, _previous, _done, _next }) look.Apply(control);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_side is null || Width <= 0) return;
        int Px(int value) => LogicalToDeviceUnits(value);
        int side = Px(24), line = Px(ControlTokens.Height), gap = Px(12), width = Math.Max(1, Width - 2 * side), y = Px(16);
        _close.SetBounds(side, y, Px(150), line);
        // A low window has the state beside the title, so more of the step is seen.
        bool low = Height < Px(420);
        int state = low ? Math.Min(width / 2, _state.PreferredWidth) + Px(4) : 0;
        _title.SetBounds(_close.Right + gap, y - Px(3), Math.Max(1, Width - side - state - _close.Right - gap), line + Px(6));
        if (low) _state.SetBounds(Width - side - state, y, state, line);
        y += line + (low ? Px(6) : gap);
        if (!low)
        {
            _state.SetBounds(side, y, width, _state.Font.Height + Px(6));
            y = _state.Bottom + Px(4);
        }
        _progress.SetBounds(side, y, width, Px(14));
        y = _progress.Bottom + Px(low ? 4 : 10);

        int button = Px(44), bottom = Height - Px(low ? 10 : 20) - button, third = Math.Min(Px(200), (width - 2 * gap) / 3);
        // The buttons stay at one place for every step, so the hand does not have to look for them.
        int left = (Width - 3 * third - 2 * gap) / 2;
        _previous.SetBounds(left, bottom, third, button);
        _done.SetBounds(left + third + gap, bottom, third, button);
        _next.SetBounds(left + 2 * (third + gap), bottom, third, button);

        // Wide: the ingredients beside the step with their own scrolling. Narrow: under the step.
        bool wide = Width >= Px(900);
        PageBody home = wide ? _side : _page;
        if (_ingredients.Parent != home)
        {
            home.Controls.Add(_ingredients);
            if (!wide) _page.Controls.SetChildIndex(_ingredients, 1);
        }
        int area = Math.Max(1, bottom - gap - y), panel = wide ? Math.Clamp(Width * 34 / 100, Px(320), Px(480)) : 0;
        _side.Visible = wide;
        _side.SetBounds(0, y, Math.Max(1, panel), area);
        _page.SetBounds(panel, y, Width - panel, area);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Left or Keys.PageUp: Go(Current - 1); return true;
            case Keys.Right or Keys.PageDown: Go(Current + 1); return true;
            case Keys.Escape: Closed?.Invoke(); return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }
}

/// <summary>One step in large text.</summary>
internal sealed class CookingStep : DrawnPage
{
    private readonly Font _large = new("Segoe UI", 21);
    private RecipeStep _content = new();
    private bool _finished;

    public CookingStep() : base(1.3f) { }

    public void Show(RecipeStep step, bool finished)
    {
        (_content, _finished) = (step, finished);
        AccessibleName = "Krok";
        Recompose();
    }

    protected internal override string PlainText() =>
        string.Join(Environment.NewLine, new[] { _content.Section, _content.Text, _content.Tip.Length > 0 ? "Tip: " + _content.Tip : "", _finished ? "Hotovo" : "" }.Where(line => line.Length > 0));

    protected override int Compose(int width)
    {
        return Card(new(0, 0, width, 0), (x, y, inner) =>
        {
            int section = Write(_content.Section, _section, _look.Ink, x, y, inner);
            if (section > 0) y += section + Px(8);
            y += Write(_content.Text, _large, _finished ? _look.Tokens.Muted : _look.Tokens.Text, x, y, inner);
            int tip = Tip(_content.Tip, _text, x, y + Px(16), inner);
            return y + (tip > 0 ? Px(16) + tip : 0);
        }) + 1;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) _large.Dispose();
    }
}

/// <summary>The ingredients in the chosen servings.</summary>
internal sealed class CookingIngredients : DrawnPage
{
    private IReadOnlyList<Ingredient> _list = [];
    private Portions _portions;

    public CookingIngredients() : base(1.1f) => AccessibleName = "Suroviny";

    public void Show(IReadOnlyList<Ingredient> ingredients, Portions portions)
    {
        (_list, _portions) = (ingredients, portions);
        Recompose();
    }

    private string Servings => !_portions.CanScale ? "" : Czech.Servings(_portions.Target) + (_portions.Target == _portions.Original ? "" : ", přepočteno z " + _portions.Original);

    protected internal override string PlainText() => string.Join(Environment.NewLine, _list.Select(_portions.Format).Prepend(Servings).Where(line => line.Length > 0));

    protected override int Compose(int width) => Card(new(0, 0, width, 0), (x, y, inner) =>
    {
        y += Write("Suroviny", _heading, _look.Tokens.Text, x, y, inner) + Px(4);
        int servings = Write(Servings, _small, _look.Tokens.Muted, x, y, inner);
        y += servings + Px(10);
        return _list.Count == 0 ? y + Write("Suroviny nejsou vyplněné.", _text, _look.Tokens.Muted, x, y, inner) : IngredientLines(_list, _portions, x, y, inner);
    }) + 1;
}

/// <summary>The steps as one bar: finished ones are filled, the current one is marked, a click goes to a step.</summary>
internal sealed class StepProgress : Control, ICookbookSurface
{
    private CookbookLook _look = new(true);
    private bool[] _finished = [];
    private int _current;

    public StepProgress()
    {
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
        SetStyle(ControlStyles.Selectable, false);
        AccessibleRole = AccessibleRole.ProgressBar;
        AccessibleName = "Postup vaření";
        Cursor = Cursors.Hand;
    }

    public event Action<int>? Chosen;

    public void Show(bool[] finished, int current)
    {
        (_finished, _current) = (finished, current);
        AccessibleDescription = $"Hotovo {finished.Count(item => item)} z {finished.Length}";
        Invalidate();
    }

    public void ApplyLook(CookbookLook look)
    {
        _look = look;
        BackColor = look.Tokens.Canvas;
        Invalidate();
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (_finished.Length > 0 && Width > 0) Chosen?.Invoke(Math.Clamp(e.X * _finished.Length / Width, 0, _finished.Length - 1));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        if (_finished.Length == 0) return;
        float slot = Width / (float)_finished.Length, gap = Math.Min(LogicalToDeviceUnits(4), slot / 4);
        for (int i = 0; i < _finished.Length; i++)
        {
            float height = LogicalToDeviceUnits(i == _current ? 10 : 6);
            var box = new RectangleF(i * slot, (Height - height) / 2, Math.Max(1, slot - gap), height);
            bool current = i == _current;
            Color fill = _finished[i] ? _look.Accent : current ? _look.Tint : _look.Tokens.Border;
            Paint2.Round(e.Graphics, box, Math.Min(height, box.Width) / 2, fill, current ? _look.Ink : null);
        }
    }
}
