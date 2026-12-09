using System.ComponentModel;

namespace RadimHub.Controls;

/// <summary>Které panely <see cref="RatioSplitContainer"/> zobrazuje.</summary>
public enum RatioSplitPanels { Both, First, Second }

/// <summary>
/// Dva panely vedle sebe s děličem, který si pamatuje poměr (RH-077 O7). Poměr <see cref="Ratio"/> je uživatelská
/// preference: změní ho jen přetažení, klávesnice nebo dvojklik na dělič a každou takovou změnu ohlásí
/// <see cref="RatioCommitted"/>. Automatické omezení podle minim panelů při změně velikosti nebo DPI mění jen
/// skutečnou šířku, nikdy preferenci. Minima a šířka děliče jsou v logických pixelech.
/// Když se minima nevejdou, rozdělí se plocha v poměru minim; vlastník má v takovém případě přepnout na jeden panel
/// (<see cref="Panels"/>), podle <see cref="Fits"/>. Komponenta nezávisí na žádném modulu.
/// </summary>
public sealed class RatioSplitContainer : Control
{
    private double _ratio = .5, _minimumRatio = .05, _maximumRatio = .95;
    private int _firstMinimum = 100, _secondMinimum = 100, _splitterSize = 7;
    private RatioSplitPanels _panels = RatioSplitPanels.Both;

    public RatioSplitContainer()
    {
        SetStyle(ControlStyles.ContainerControl | ControlStyles.OptimizedDoubleBuffer, true);
        First = new Panel { Name = "First", Margin = Padding.Empty };
        Second = new Panel { Name = "Second", Margin = Padding.Empty };
        Splitter = new RatioSplitter(this) { Name = "Splitter" };
        Controls.Add(First);
        Controls.Add(Splitter);
        Controls.Add(Second);
        First.TabIndex = 0;
        Splitter.TabIndex = 1;
        Second.TabIndex = 2;
    }

    public Panel First { get; }
    public Panel Second { get; }
    /// <summary>Dělič jako samostatný prvek s fokusem; testy a vlastník k němu mají přístup kvůli tooltipu a pořadí.</summary>
    public Control Splitter { get; }

    /// <summary>Uživatelský poměr šířky prvního panelu (0–1), omezený na <see cref="MinimumRatio"/>–<see cref="MaximumRatio"/>.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public double Ratio
    {
        get => _ratio;
        set
        {
            double next = Math.Clamp(double.IsFinite(value) ? value : DefaultRatio, _minimumRatio, _maximumRatio);
            if (next == _ratio) return;
            _ratio = next;
            PerformLayout();
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public double DefaultRatio { get; set; } = .5;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public double MinimumRatio
    {
        get => _minimumRatio;
        set { _minimumRatio = Math.Clamp(value, 0, 1); _maximumRatio = Math.Max(_maximumRatio, _minimumRatio); Ratio = _ratio; }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public double MaximumRatio
    {
        get => _maximumRatio;
        set { _maximumRatio = Math.Clamp(value, 0, 1); _minimumRatio = Math.Min(_minimumRatio, _maximumRatio); Ratio = _ratio; }
    }

    /// <summary>Krok klávesnice (šipky) jako podíl šířky; Shift použije desetinásobek.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public double KeyboardStep { get; set; } = .01;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int FirstMinimum { get => _firstMinimum; set { _firstMinimum = Math.Max(0, value); PerformLayout(); } }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SecondMinimum { get => _secondMinimum; set { _secondMinimum = Math.Max(0, value); PerformLayout(); } }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int SplitterSize { get => _splitterSize; set { _splitterSize = Math.Max(1, value); PerformLayout(); } }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public RatioSplitPanels Panels
    {
        get => _panels;
        set
        {
            if (_panels == value) return;
            _panels = value;
            First.Visible = value != RatioSplitPanels.Second;
            Second.Visible = value != RatioSplitPanels.First;
            Splitter.Visible = value == RatioSplitPanels.Both;
            PerformLayout();
        }
    }

    /// <summary>Přístupný název děliče.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string SplitterName { get => Splitter.AccessibleName ?? ""; set => Splitter.AccessibleName = value; }

    /// <summary>Uživatel změnil poměr (přetažení, klávesnice, dvojklik). Automatický přepočet ji nevyvolá.</summary>
    public event EventHandler? RatioCommitted;

    /// <summary>Šířka pro oba panely bez děliče v pixelech zařízení.</summary>
    public int Available => Math.Max(0, ClientSize.Width - SplitterPixels);
    internal int SplitterPixels => LogicalToDeviceUnits(_splitterSize);
    private int FirstPixels => LogicalToDeviceUnits(_firstMinimum);
    private int SecondPixels => LogicalToDeviceUnits(_secondMinimum);

    /// <summary>Vejdou se minima obou panelů při dané šířce klientské plochy (pixely zařízení)?</summary>
    public bool FitsWidth(int clientWidth) => clientWidth - SplitterPixels >= FirstPixels + SecondPixels;
    public bool Fits => FitsWidth(ClientSize.Width);

    /// <summary>Skutečná šířka prvního panelu pro daný poměr: poměr omezený minimy, bez změny preference.</summary>
    public int FirstWidthFor(double ratio)
    {
        int available = Available, first = FirstPixels, second = SecondPixels;
        if (available <= 0) return 0;
        if (first + second > available)
            return first + second == 0 ? available / 2 : (int)Math.Round(available * (double)first / (first + second));
        return Math.Clamp((int)Math.Round(ratio * available, MidpointRounding.AwayFromZero), first, available - second);
    }

    /// <summary>Skutečný poměr po omezení minimy (pro zobrazení; preference je <see cref="Ratio"/>).</summary>
    public double EffectiveRatio => Available == 0 ? _ratio : FirstWidthFor(_ratio) / (double)Available;

    internal void Commit(double ratio)
    {
        double before = _ratio;
        Ratio = ratio;
        if (_ratio != before) RatioCommitted?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Poměr odpovídající šířce prvního panelu v pixelech; omezí se minimy, pokud se vejdou.</summary>
    internal double RatioForFirstWidth(int width)
    {
        int available = Available;
        if (available <= 0) return _ratio;
        if (Fits) width = Math.Clamp(width, FirstPixels, available - SecondPixels);
        return Math.Clamp(width / (double)available, _minimumRatio, _maximumRatio);
    }

    /// <summary>Krajní poměry dosažitelné při současné šířce (Home a End na děliči).</summary>
    internal (double Low, double High) ReachableRatios()
    {
        int available = Available;
        if (available <= 0 || !Fits) return (_minimumRatio, _maximumRatio);
        return (Math.Clamp(FirstPixels / (double)available, _minimumRatio, _maximumRatio),
            Math.Clamp((available - SecondPixels) / (double)available, _minimumRatio, _maximumRatio));
    }

    public void ApplyTheme(ControlTokens tokens, Color accent)
    {
        BackColor = tokens.Canvas;
        ((RatioSplitter)Splitter).ApplyTheme(tokens, accent);
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        Size client = ClientSize;
        switch (_panels)
        {
            case RatioSplitPanels.First:
                First.SetBounds(0, 0, client.Width, client.Height);
                return;
            case RatioSplitPanels.Second:
                Second.SetBounds(0, 0, client.Width, client.Height);
                return;
        }
        int first = FirstWidthFor(_ratio), splitter = SplitterPixels;
        First.SetBounds(0, 0, first, client.Height);
        Splitter.SetBounds(first, 0, splitter, client.Height);
        Second.SetBounds(first + splitter, 0, Math.Max(0, client.Width - first - splitter), client.Height);
        Splitter.Invalidate();
    }

    protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); PerformLayout(); }

    protected override void OnDpiChangedAfterParent(EventArgs e) { base.OnDpiChangedAfterParent(e); PerformLayout(); }

    protected override void OnBackColorChanged(EventArgs e)
    {
        base.OnBackColorChanged(e);
        Splitter.Invalidate();
    }
}

/// <summary>Dělič: přetažení myší (Esc vrátí původní poměr), šipky, Home, End, dvojklik pro výchozí poměr.</summary>
internal sealed class RatioSplitter : Control
{
    private readonly RatioSplitContainer _owner;
    private bool _hot, _dragging;
    private int _grab;
    private double _before;
    private ControlTokens _tokens = ControlTokens.Dark;
    private Color _accent = SystemColors.Highlight;

    public RatioSplitter(RatioSplitContainer owner)
    {
        _owner = owner;
        SetStyle(ControlStyles.Selectable | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.StandardDoubleClick, true);
        TabStop = true;
        Cursor = Cursors.VSplit;
        AccessibleName = "Dělič panelů";
        AccessibleDescription = "Šipky vlevo a vpravo mění poměr panelů, Shift po větších krocích, Home a End nastaví krajní polohu, dvojklik obnoví výchozí poměr.";
    }

    public bool Dragging => _dragging;

    public void ApplyTheme(ControlTokens tokens, Color accent)
    {
        _tokens = tokens;
        _accent = accent;
        Invalidate();
    }

    protected override AccessibleObject CreateAccessibilityInstance() => new SplitterAccessibleObject(this);

    internal string ValueText => $"{Math.Round(_owner.EffectiveRatio * 100):0} %";

    protected override bool IsInputKey(Keys keyData) =>
        (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Home or Keys.End || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_dragging && e.KeyCode == Keys.Escape) { CancelDrag(); e.Handled = true; return; }
        double step = _owner.KeyboardStep * (e.Shift ? 10 : 1);
        var (low, high) = _owner.ReachableRatios();
        double current = _owner.EffectiveRatio;
        double? next = e.KeyCode switch
        {
            Keys.Left => Math.Max(low, current - step),
            Keys.Right => Math.Min(high, current + step),
            Keys.Home => low,
            Keys.End => high,
            _ => null
        };
        if (next is not double value) return;
        e.Handled = true;
        _owner.Commit(Math.Round(value, 4));
        AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || !_owner.Fits) return;
        Focus();
        _dragging = true;
        _grab = e.X;
        _before = _owner.Ratio;
        Capture = true;
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_dragging) return;
        int first = Left + e.X - _grab;
        double ratio = _owner.RatioForFirstWidth(first);
        // Během tažení se mění jen zobrazení; preference se potvrdí uvolněním tlačítka.
        if (ratio != _owner.Ratio) _owner.Ratio = ratio;
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!_dragging || e.Button != MouseButtons.Left) return;
        _dragging = false;
        Capture = false;
        double ratio = _owner.Ratio;
        if (ratio != _before)
        {
            _owner.Ratio = _before;
            _owner.Commit(ratio);
            AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
        }
        Invalidate();
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture && _dragging) CancelDrag();
    }

    private void CancelDrag()
    {
        _dragging = false;
        Capture = false;
        _owner.Ratio = _before;
        Invalidate();
    }

    protected override void OnDoubleClick(EventArgs e)
    {
        base.OnDoubleClick(e);
        _owner.Commit(_owner.DefaultRatio);
        AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
    }

    protected override void OnMouseEnter(EventArgs e) { _hot = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hot = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        bool contrast = SystemInformation.HighContrast;
        Color back = contrast ? SystemColors.Control : _owner.BackColor;
        Color line = contrast ? SystemColors.ControlText : _tokens.Border;
        Color accent = contrast ? SystemColors.Highlight : _accent;
        g.Clear(back);
        int center = Width / 2;
        bool active = _dragging || Focused;
        // Klidový stav: tenká linka. Myš: linka v akcentu. Fokus a tažení: širší pruh a úchyt; tvar se mění, ne jen barva.
        int thickness = active ? Math.Max(2, LogicalToDeviceUnits(3)) : Math.Max(1, LogicalToDeviceUnits(1));
        using (var brush = new SolidBrush(active || _hot ? accent : line))
            g.FillRectangle(brush, center - thickness / 2, 0, thickness, Height);
        if (active || _hot)
        {
            int dot = Math.Max(2, LogicalToDeviceUnits(3)), gap = LogicalToDeviceUnits(5), middle = Height / 2;
            using var grip = new SolidBrush(active ? (contrast ? SystemColors.HighlightText : back) : accent);
            for (int i = -1; i <= 1; i++)
                g.FillRectangle(grip, center - dot / 2, middle + i * gap - dot / 2, dot, dot);
        }
        if (Focused && ShowFocusCues)
        {
            using var pen = new Pen(accent, Math.Max(1, LogicalToDeviceUnits(1))) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dot };
            g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }

    private sealed class SplitterAccessibleObject(RatioSplitter owner) : ControlAccessibleObject(owner)
    {
        public override AccessibleRole Role => AccessibleRole.Grip;
        public override string? Value { get => owner.ValueText; set { } }
        public override AccessibleStates State => base.State | AccessibleStates.Focusable;
    }
}
