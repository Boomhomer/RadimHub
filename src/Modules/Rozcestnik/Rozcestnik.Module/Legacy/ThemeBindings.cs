using System.Runtime.CompilerServices;

namespace Rozcestnik;

internal static partial class UiTheme
{
    private sealed class Binding(object target, ThemeContext context)
    {
        public object Target { get; } = target;
        public ThemeContext Context { get; } = context;
        public Dictionary<string, Action<ModulePalette>> Colors { get; } = [];
        public bool IsDisposed => Target is Control { IsDisposed: true } or ToolStripItem { IsDisposed: true };
        public void Apply()
        {
            if (IsDisposed) return;
            foreach (Action<ModulePalette> color in Colors.Values) color(Context.Palette);
            if (Target is Control control) control.Invalidate();
            else if (Target is ToolStripItem item) item.Invalidate();
        }
    }
    private sealed class ThemeContext
    {
        private readonly List<WeakReference<Binding>> _bindings = [];
        public ModulePalette Palette { get; private set; } = ModulePalette.Light;
        public event Action? Changed;
        public void Track(Binding binding)
        {
            if (_bindings.Count % 128 == 0) _bindings.RemoveAll(reference => !reference.TryGetTarget(out Binding? b) || b.IsDisposed);
            _bindings.Add(new(binding));
        }
        public void Set(ModulePalette palette)
        {
            if (Palette == palette) return;
            Palette = palette;
            _bindings.RemoveAll(reference => !reference.TryGetTarget(out Binding? b) || b.IsDisposed);
            foreach (var reference in _bindings.ToArray())
                if (reference.TryGetTarget(out Binding? binding)) binding.Apply();
            Changed?.Invoke();
        }
    }
    private static readonly ConditionalWeakTable<Control, ThemeContext> Roots = new();
    private static readonly ConditionalWeakTable<object, Binding> Bindings = new();
    private static ThemeContext Context(Control owner) => Roots.GetValue(owner, _ => new());

    internal static ModulePalette For(Control control)
    {
        for (Control? current = control; current is not null; current = current.Parent)
        {
            if (Bindings.TryGetValue(current, out Binding? binding)) return binding.Context.Palette;
            if (Roots.TryGetValue(current, out ThemeContext? context)) return context.Palette;
        }
        return ModulePalette.Light;
    }
    internal static void SetPalette(Control owner, ModulePalette palette)
    {
        Context(owner).Set(palette);
        owner.Invalidate(true);
    }
    internal static void AfterChange(Control owner, Action refresh) => Context(owner).Changed += refresh;
    internal static void RefreshRole(Control control, string role)
    {
        if (!control.IsDisposed && Bindings.TryGetValue(control, out Binding? binding) &&
            binding.Colors.TryGetValue(role, out Action<ModulePalette>? refresh)) refresh(binding.Context.Palette);
    }

    // Only explicitly registered semantic color properties are updated. No control-tree
    // repaint-by-color matching and no data, layout, focus or async state changes.
    internal static void Bind<T>(Control owner, T target, string role, Action<T, ModulePalette> colors) where T : class
    {
        Binding binding = Bindings.GetValue(target, key =>
        {
            var value = new Binding(key, Context(owner)); value.Context.Track(value); return value;
        });
        binding.Colors[role] = palette => colors(target, palette);
        colors(target, binding.Context.Palette);
    }
    internal static T Bind<T>(Control owner, T control, Action<T, ModulePalette>? colors = null) where T : Control
    {
        Bind(owner, control, "Defaults", (c, p) =>
        {
            switch (c)
            {
                case FieldSurface field:
                    if (field.Content is RadimHub.Controls.IAccentControl editor) editor.Accent = p.Accent;
                    field.BackColor = p.Surface; field.BorderColor = field.ContainsFocus ? p.AccentInk : p.Border;
                    if (!Bindings.TryGetValue(field.Content, out _))
                    { field.Content.BackColor = p.Surface; field.Content.ForeColor = p.Text; }
                    break;
                case NavigationButton navigation:
                    navigation.BackColor = p.Sidebar; navigation.ForeColor = p.SidebarText;
                    break;
                case PillLabel pill:
                    pill.FillColor = p.SurfaceMuted; pill.BorderColor = p.Border; pill.ForeColor = p.TextMuted;
                    break;
                case GroupIndicator group: group.ForeColor = p.TextMuted; break;
                case UiIconControl icon: icon.IconColor = p.Text; break;
            }
        });
        if (colors is not null) Bind(owner, control, "Creation", colors);
        return control;
    }
    internal static T Follow<T>(T dialog, Control owner) where T : Form
    {
        ThemeContext parent = Bindings.TryGetValue(owner, out Binding? binding) ? binding.Context : Context(owner);
        ThemeContext child = Context(dialog);
        void Refresh() => child.Set(parent.Palette);
        Refresh(); parent.Changed += Refresh;
        dialog.Disposed += (_, _) => parent.Changed -= Refresh;
        return dialog;
    }
}
