using RadimHub.Controls;
using RadimHub.VisualIdentity;
using SkiaSharp;

namespace RadimHub.Mastermind;

internal sealed partial class Workspace
{
    /// <summary>Vybere cíl a zapíše do něj, chybu jen oznámí. Bez výběru se nic nestane.</summary>
    private void ExportTo(string label, string extension, Action<string> write)
    {
        using var dialog = new SaveFileDialog { Filter = $"{label} (*{extension})|*{extension}", DefaultExt = extension[1..],
            FileName = Path.GetFileNameWithoutExtension(source?.Path) ?? "Mapa" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try { write(dialog.FileName); }
        catch (Exception e) when (MapFile.Expected(e)) { Warn(e.Message); }
    }

    private void ExportExchange(ExchangeFormat format)
    {
        CommitInspectorContent();
        if (!ConfirmOmitted(format)) return;
        ExportTo(Exchange.Name(format), Exchange.Extension(format), path => Exchange.Write(Document, path, format));
    }

    internal bool ConfirmOmitted(ExchangeFormat format) => Ask(
        $"Export do formátu {Exchange.Name(format)} nepřenese:\n\n• {string.Join("\n• ", Exchange.Omitted(Document, format))}"
        + "\n\nÚplnou kopií mapy zůstává soubor .mmind.", MessageBoxButtons.OKCancel, MessageBoxIcon.Information) == DialogResult.OK;

    private void ImportExchange()
    {
        using var dialog = new OpenFileDialog { Filter = Exchange.ImportFilter };
        if (dialog.ShowDialog(this) == DialogResult.OK) Import(dialog.FileName, ConfirmImport);
    }

    /// <summary>Načte výměnný soubor a po potvrzení ho otevře jako novou neuloženou mapu. Otevřená mapa se nemění.</summary>
    internal bool Import(string path, Func<ImportedMap, string, bool> confirm)
    {
        try
        {
            var imported = Exchange.Read(path);
            return confirm(imported, Path.GetFileName(path)) && OpenSession(imported.Map, null, true);
        }
        catch (Exception e) when (MapFile.Expected(e)) { Warn(e.Message); return false; }
    }

    private bool ConfirmImport(ImportedMap imported, string file)
    {
        using var dialog = ImportDialog(imported, file);
        return dialog.ShowDialog(this) == DialogResult.OK;
    }

    internal Form ImportDialog(ImportedMap imported, string file)
    {
        var dialog = Dialog("Import mapy", new(620, 400));
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new(12), ColumnCount = 2 };
        grid.ColumnStyles.Add(new(SizeType.Absolute, LogicalToDeviceUnits(270)));
        grid.ColumnStyles.Add(new(SizeType.Percent, 100));
        grid.RowStyles.Add(new(SizeType.Percent, 100));
        grid.RowStyles.Add(new(SizeType.AutoSize));
        var picture = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, Margin = new(0, 0, 12, 8), AccessibleName = "Náhled prvního listu" };
        picture.Image = Exchange.Picture(imported.Map, new(LogicalToDeviceUnits(516), LogicalToDeviceUnits(640)));
        dialog.Disposed += (_, _) => picture.Image?.Dispose();

        var facts = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Margin = new(0, 0, 0, 8) };
        facts.RowStyles.Add(new(SizeType.AutoSize));
        facts.RowStyles.Add(new(SizeType.AutoSize));
        facts.RowStyles.Add(new(SizeType.Percent, 100));
        var sheets = imported.Map.Sheets.ToArray();
        facts.Controls.Add(new Label { Text = file, AutoSize = true, UseMnemonic = false, AutoEllipsis = true, MaximumSize = new(LogicalToDeviceUnits(310), LogicalToDeviceUnits(40)), Margin = new(0, 0, 0, 6),
            Font = new Font(dialog.Font, FontStyle.Bold) });
        facts.Controls.Add(new Label { AutoSize = true, UseMnemonic = false, Margin = new(0, 0, 0, 10), MaximumSize = new(LogicalToDeviceUnits(310), 0),
            Text = $"Formát: {Exchange.Name(imported.Format)}\nPočet listů: {sheets.Length}\nPočet témat: {sheets.Sum(s => s.Nodes.Length)}\n\nVznikne nová neuložená mapa, otevřená zůstane beze změny." });
        var notes = new TextBox
        {
            Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.FixedSingle, Margin = Padding.Empty,
            AccessibleName = "Co se nepřevezme", TabStop = true,
            Text = imported.Notes.Length == 0 ? "Ze souboru se převezme všechno." : "Upozornění:\r\n• " + string.Join("\r\n• ", imported.Notes)
        };
        UiChrome.ThemeScrollBars(notes, darkTheme);
        facts.Controls.Add(notes);
        var create = new FluentButton { Text = "Vytvořit mapu", AutoSize = true, Primary = true, DialogResult = DialogResult.OK };
        var actions = Actions(dialog, create);
        ((FluentButton)dialog.CancelButton!).Text = "Zrušit";
        grid.Controls.Add(picture, 0, 0);
        grid.Controls.Add(facts, 1, 0);
        grid.Controls.Add(actions, 0, 1);
        grid.SetColumnSpan(actions, 2);
        dialog.Controls.Add(grid);
        dialog.AcceptButton = create;
        dialog.Shown += (_, _) => create.Focus();
        return dialog;
    }

    private void PrintSheet()
    {
        CommitInspectorContent();
        string[] printers;
        try { printers = PrintJob.Printers(); }
        catch (InvalidDataException e) { Warn(e.Message); return; }
        using var dialog = PrintDialog(printers, PrintJob.Target);
        dialog.ShowDialog(this);
    }

    internal Form PrintDialog(string[] printers, Func<string, PrintTarget> resolve)
    {
        var dialog = Dialog("Tisk listu", new(860, 600));
        dialog.FormBorderStyle = FormBorderStyle.Sizable;
        dialog.MaximizeBox = true;
        dialog.MinimumSize = new(LogicalToDeviceUnits(780), LogicalToDeviceUnits(540));
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new(12), ColumnCount = 1 };
        grid.RowStyles.Add(new(SizeType.Percent, 100));
        grid.RowStyles.Add(new(SizeType.AutoSize));
        var panel = new PrintPanel(Document, printers, resolve) { Margin = new(0, 0, 0, 8) };
        var print = new FluentButton { Text = "Vytisknout", AutoSize = true, Primary = true, Enabled = panel.Plan != null };
        panel.PlanChanged += () => print.Enabled = panel.Plan != null;
        print.Click += (_, _) =>
        {
            print.Enabled = false;
            dialog.UseWaitCursor = true;
            try { if (panel.Print(DisplayName(active))) dialog.DialogResult = DialogResult.OK; }
            catch (Exception e) when (MapFile.Expected(e)) { Warn(e.Message); }
            finally { dialog.UseWaitCursor = false; print.Enabled = panel.Plan != null; }
        };
        grid.Controls.Add(panel);
        grid.Controls.Add(Actions(dialog, print));
        dialog.Controls.Add(grid);
        dialog.AcceptButton = print;
        bool dark = darkTheme;
        dialog.Load += (_, _) => panel.ApplyTheme(ControlTokens.For(dark), ModuleIdentity.For("Mastermind").AccentFor(dark));
        return dialog;
    }
}
