using System.Text.RegularExpressions;
using RadimHub.Controls;
using RadimHub.Modules.Cookbook.Data;

namespace RadimHub.Modules.Cookbook.UI;

/// <summary>A form over the main area. It changes nothing in the cookbook until it is saved.</summary>
internal abstract class FormPage : Panel, ICookbookSurface
{
    private PageBody? _page;
    private string _opened = "";

    public abstract string Heading { get; }
    /// <summary>The question before unsaved changes would be lost.</summary>
    public abstract string Question { get; }
    /// <summary>The item is stored already and the form can delete it.</summary>
    public virtual bool CanDelete => false;
    /// <summary>Everything written in the form, to recognise a change.</summary>
    protected abstract string State { get; }
    public virtual bool Changed => State != _opened;
    /// <summary>Saves the form; the first problem when it cannot be saved.</summary>
    public abstract string? Save(CookbookStore store);
    public abstract void FocusFirst();

    /// <summary>Esc closes an open list first.</summary>
    public bool ContainsOpenList => Open(this);
    private static bool Open(Control parent) => parent.Controls.Cast<Control>().Any(child => child is ComboBox { DroppedDown: true } || Open(child));

    /// <summary>Shows the filled form; what it holds now is not a change.</summary>
    protected void Show(params Control[] sections)
    {
        _page = new PageBody(920, sections) { Dock = DockStyle.Fill };
        Controls.Add(_page);
        _opened = State;
    }

    public void ApplyLook(CookbookLook look)
    {
        BackColor = look.Tokens.Canvas;
        if (_page is not null) look.Apply(_page);
    }

    protected static FluentTextBox Box(string name, string label, int length) =>
        new() { Name = name, AccessibleName = label, MaxLength = length, Font = new("Segoe UI", 10) };

    internal static FluentComboBox Combo(string name, string label) =>
        new() { Name = name, AccessibleName = label, DropDownStyle = ComboBoxStyle.DropDownList, Font = new("Segoe UI", 10) };

    /// <summary>Names separated by commas or semicolons; a decimal comma as in "mléko 1,5 %" stays.</summary>
    protected static List<string> Names(string text) => [.. Regex.Split(text, "(?<![0-9]),|,(?![0-9])|;").Select(name => name.Trim()).Where(name => name.Length > 0)];
}
