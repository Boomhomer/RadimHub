using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace RadimHub.Shell.UI;

/// <summary>
/// A module tab of the header (RH-066 RN-02.1): a chrome <see cref="HubButton"/> with its own close area. A click on the
/// body activates the module, a click on the close area or a middle click only raises <see cref="CloseRequested"/>, and
/// a press that moves beyond the system drag distance starts a reorder instead of a click. Escape or a lost capture cancel
/// the drag. Delete closes the focused tab; Shift+F10 and the menu key open the tab's context menu.
/// </summary>
public sealed class HubTab : HubButton
{
    internal const float CloseArea = 22, CloseBox = 18;
    private bool _closeHover, _closePressed, _middlePressed, _bodyPressed, _dragging, _suppressClick;
    private Point _pressPoint;
    public HubTab(string moduleId)
    {
        ModuleId = moduleId;
        Chrome = true;
        Size = new(120, 34);
    }
    /// <summary>The stable module ID; the tab's identity, never its display name.</summary>
    public string ModuleId { get; }
    /// <summary>True while the module's close is in progress; the tab is disabled meanwhile.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Closing { get; internal set; }
    public event EventHandler? CloseRequested;
    /// <summary>The pointer moved during a drag, in screen coordinates.</summary>
    internal event Action<HubTab, Point>? DragMoved;
    /// <summary>The drag ended: true to apply the shown position, false when it was cancelled.</summary>
    internal event Action<HubTab, bool>? DragEnded;
    internal bool Dragging => _dragging;
    internal bool CloseHovered => _closeHover;
    internal override float TrailingWidth => CloseArea;

    /// <summary>Device bounds of the close button, matching the painted area.</summary>
    internal Rectangle CloseBounds
    {
        get
        {
            float s = DpiScale;
            float left = Width / s - CloseArea - ChromePadding / 2f + (CloseArea - CloseBox) / 2;
            float top = (Height / s - CloseBox) / 2;
            return Rectangle.Round(new RectangleF(left * s, top * s, CloseBox * s, CloseBox * s));
        }
    }

    protected override void PaintTrailing(Graphics g, RectangleF area, Color ink, Color back)
    {
        var box = new RectangleF(area.X + (area.Width - CloseBox) / 2, (area.Height - CloseBox) / 2, CloseBox, CloseBox);
        if (Enabled && (_closeHover || _closePressed) && !SystemInformation.HighContrast)
        {
            using var fill = new SolidBrush(Color.FromArgb(_closePressed ? 70 : 38, Palette.Text));
            using var shape = HubDrawing.Rounded(box, 4);
            g.FillPath(fill, shape);
        }
        Color cross = Enabled && (_closeHover || Selected) ? Palette.Text : ink;
        using var pen = new Pen(cross, 1.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        float c = box.X + CloseBox / 2, m = box.Y + CloseBox / 2, r = 3.6f;
        g.DrawLine(pen, c - r, m - r, c + r, m + r);
        g.DrawLine(pen, c + r, m - r, c - r, m + r);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && CloseBounds.Contains(e.Location))
        {
            // The close area never presses, focuses or activates the tab.
            _closePressed = true; Capture = true; Invalidate();
            return;
        }
        if (e.Button == MouseButtons.Middle) { _middlePressed = true; return; }
        if (e.Button == MouseButtons.Left) { _bodyPressed = true; _pressPoint = e.Location; }
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        bool hover = CloseBounds.Contains(e.Location) && !_dragging && !_bodyPressed;
        if (hover != _closeHover) { _closeHover = hover; Invalidate(); }
        // The press state is tracked here: WinForms reports the live mouse buttons, not those of the message.
        if (_bodyPressed && !_dragging)
        {
            Size drag = SystemInformation.DragSize;
            if (Math.Abs(e.X - _pressPoint.X) > drag.Width || Math.Abs(e.Y - _pressPoint.Y) > drag.Height) _dragging = true;
        }
        if (_dragging) DragMoved?.Invoke(this, PointToScreen(e.Location));
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (_closePressed && e.Button == MouseButtons.Left)
        {
            _closePressed = false; Capture = false; Invalidate();
            if (CloseBounds.Contains(e.Location) && Enabled) CloseRequested?.Invoke(this, EventArgs.Empty);
            return;
        }
        if (_middlePressed && e.Button == MouseButtons.Middle)
        {
            _middlePressed = false;
            if (ClientRectangle.Contains(e.Location) && Enabled) CloseRequested?.Invoke(this, EventArgs.Empty);
            return;
        }
        bool dragged = _dragging;
        _bodyPressed = false;
        if (dragged) { _dragging = false; DragEnded?.Invoke(this, true); }
        // A completed drag is not a click: the active tab stays active.
        _suppressClick = dragged;
        try { base.OnMouseUp(e); }
        finally { _suppressClick = false; }
    }

    protected override void OnClick(EventArgs e)
    {
        if (_suppressClick) return;
        base.OnClick(e);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (!Capture)
        {
            if (_dragging) CancelDrag();
            _closePressed = false; _bodyPressed = false;
        }
        base.OnMouseCaptureChanged(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        if (_closeHover) { _closeHover = false; Invalidate(); }
        base.OnMouseLeave(e);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (_dragging && keyData == Keys.Escape) { CancelDrag(); Capture = false; return true; }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyData == Keys.Delete && Enabled) { CloseRequested?.Invoke(this, EventArgs.Empty); e.Handled = true; return; }
        base.OnKeyDown(e);
    }

    private void CancelDrag()
    {
        _dragging = false; _bodyPressed = false;
        DragEnded?.Invoke(this, false);
        Invalidate();
    }
}
