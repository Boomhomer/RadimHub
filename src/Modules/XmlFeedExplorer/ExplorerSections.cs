using RadimHub.Controls;

namespace RadimHub.Modules.XmlFeedExplorer;

internal abstract class ExplorerSectionView : UserControl
{
    private readonly Font _titleFont = new("Segoe UI", 18, FontStyle.Bold);
    private readonly Font _headingFont = new("Segoe UI", 10, FontStyle.Bold);
    private readonly Label _title;
    private readonly Label _description;
    protected TableLayoutPanel Content { get; } = new() { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, Margin = Padding.Empty };

    protected ExplorerSectionView(string title, string description, bool fill = false)
    {
        Dock = DockStyle.Fill;
        AutoScroll = !fill;
        Padding = new(22, 16, 22, 16);
        AccessibleName = title;
        _title = new Label { Text = title, AutoSize = true, Font = _titleFont, Margin = Padding.Empty };
        _description = new Label { Text = description, AutoSize = true, Margin = new(0, 3, 0, 18) };
        Content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        if (fill)
        {
            Content.Dock = DockStyle.Fill;
            Content.AutoSize = false;
        }
        Append(_title);
        Append(_description);
        Controls.Add(Content);
    }

    protected void Append(Control control, bool fill = false)
    {
        Content.RowStyles.Add(new RowStyle(fill ? SizeType.Percent : SizeType.AutoSize, fill ? 100 : 0));
        Content.Controls.Add(control, 0, Content.RowCount++);
    }

    protected Label Heading(string text) => new()
    {
        Text = text, AutoSize = true, Font = _headingFont, Margin = new(0, 0, 0, 6)
    };

    public virtual void ApplyTheme(ControlTokens colors, bool dark)
    {
        BackColor = colors.Canvas;
        ForeColor = colors.Text;
        _description.ForeColor = colors.Muted;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) { _titleFont.Dispose(); _headingFont.Dispose(); }
    }
}

internal abstract class PlannedSection : ExplorerSectionView
{
    protected PlannedSection(string title, string description) : base(title, description) =>
        Append(Heading("Připravovaná funkce"));
}

internal sealed class ViewerSection() : PlannedSection("Prohlížeč XML", "Struktura dokumentu, záznamy a XML zdroj.");
internal sealed class MappingSection() : PlannedSection("Mapování", "Definice polí a jejich vazby na strukturu XML.");
internal sealed class SearchSection() : PlannedSection("Vyhledávání", "Hledání v indexovaných feedech a podrobnosti záznamů.");
internal sealed class AnalysisSection() : PlannedSection("Analýza", "Porovnání feedů a generací, statistiky a export.");
