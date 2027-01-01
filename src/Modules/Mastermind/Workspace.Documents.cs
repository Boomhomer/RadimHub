using System.Diagnostics;
using RadimHub.Controls;
using RadimHub.Restore;
using RadimHub.VisualIdentity;

namespace RadimHub.Mastermind;

internal sealed partial class Workspace
{
    internal Form Dialog(string caption, Size size)
    {
        var dialog = new Form
        {
            Text = caption, ClientSize = size, StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
            ShowInTaskbar = false, AutoScaleDimensions = new(96, 96), AutoScaleMode = AutoScaleMode.Dpi, Font = Font
        };
        bool dark = BackColor.GetBrightness() < .5f;
        dialog.Load += (_, _) =>
        {
            var accent = ModuleIdentity.For("Mastermind").AccentFor(dark);
            ColorControls(dialog, ControlTokens.For(dark), accent);
            // Text hlavního tlačítka leží na barvě modulu, ne na pozadí dialogu.
            if (dialog.AcceptButton is FluentButton { Primary: true } main) main.ForeColor = accent.GetBrightness() > .6f ? Color.Black : Color.White;
        };
        return dialog;
    }

    internal static FlowLayoutPanel Actions(Form dialog, params Control[] buttons)
    {
        var row = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false };
        row.Controls.AddRange(buttons);
        var cancel = new FluentButton { Text = "Zavřít", AutoSize = true, DialogResult = DialogResult.Cancel };
        row.Controls.Add(cancel);
        dialog.CancelButton = cancel;
        return row;
    }

    internal string? AskName(string caption, string label, string initial = "", IWin32Window? owner = null, int limit = 80, bool allowEmpty = false)
    {
        using var dialog = Dialog(caption, new(390, 118));
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new(10), ColumnCount = 1 };
        var name = new FluentTextBox { Text = initial, MaxLength = limit, Dock = DockStyle.Top, AccessibleName = label };
        var ok = new FluentButton { Text = "Potvrdit", AutoSize = true, Primary = true, DialogResult = DialogResult.OK,
            Enabled = allowEmpty || !string.IsNullOrWhiteSpace(initial) };
        name.TextChanged += (_, _) => ok.Enabled = allowEmpty || !string.IsNullOrWhiteSpace(name.Text);
        grid.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new(0, 0, 0, 4) });
        grid.Controls.Add(name);
        grid.Controls.Add(Actions(dialog, ok));
        dialog.Controls.Add(grid);
        dialog.AcceptButton = ok;
        return dialog.ShowDialog(owner ?? this) == DialogResult.OK ? name.Text.Trim() : null;
    }

    private void NavigateSheet(Guid id, bool focusCanvas = true)
    {
        CommitInspectorContent();
        if (Document.SheetId != id)
        {
            history.Navigate(id);
            selectedRelation = null;
            selectedGraphic = null;
            selected.Clear();
            selected.Add(Document.RootId);
            RefreshMap(true);
        }
        if (focusCanvas) canvas.Focus();
    }

    private sealed record SearchHit(Guid Sheet, Guid Node, string Label)
    {
        public override string ToString() => Label;
    }

    private void FindTopic()
    {
        using var dialog = Dialog("Hledat v mapě", new(540, 340));
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new(8) };
        grid.RowStyles.Add(new(SizeType.AutoSize));
        grid.RowStyles.Add(new(SizeType.Percent, 100));
        grid.RowStyles.Add(new(SizeType.AutoSize));
        var query = new FluentTextBox { Dock = DockStyle.Top, PlaceholderText = "Text, podtitulek, štítky, stav, pole nebo poznámka",
            AccessibleName = "Hledaný text" };
        var results = new ListBox { Dock = DockStyle.Fill, AccessibleName = "Nalezená témata" };
        var go = new FluentButton { Text = "Najít na plátně", AutoSize = true, Enabled = false, DialogResult = DialogResult.OK };
        query.TextChanged += (_, _) =>
        {
            results.Items.Clear();
            if (string.IsNullOrWhiteSpace(query.Text)) return;
            var names = Document.Sheets.ToDictionary(s => s.SheetId, s => s.Name);
            results.Items.AddRange(Document.Find(query.Text.Trim()).Select(hit => new SearchHit(hit.Sheet,
                hit.Node.Id, $"{names[hit.Sheet]}  ·  {hit.Node.Text.Replace('\n', ' ').Replace('\r', ' ')}")).ToArray());
            if (results.Items.Count > 0) results.SelectedIndex = 0;
        };
        results.SelectedIndexChanged += (_, _) => go.Enabled = results.SelectedItem != null;
        results.DoubleClick += (_, _) => go.PerformClick();
        grid.Controls.Add(query);
        grid.Controls.Add(results);
        grid.Controls.Add(Actions(dialog, go));
        dialog.Controls.Add(grid);
        dialog.AcceptButton = go;
        if (dialog.ShowDialog(this) != DialogResult.OK || results.SelectedItem is not SearchHit hit) return;
        NavigateSheet(hit.Sheet);
        if (!scene.Boxes.ContainsKey(hit.Node))
        {
            var byId = Document.Nodes.ToDictionary(n => n.Id);
            var ancestors = new List<Guid>();
            for (var node = byId[hit.Node]; node.ParentId is Guid parent; node = byId[parent])
                if (byId[parent].Folded) ancestors.Add(parent);
            Apply(Document.Change(ancestors, n => n with { Folded = false }), true);
        }
        SelectNodes(hit.Node);
        var b = scene.Boxes[hit.Node];
        view.Pan(Middle.X - b.Center.X * view.Scale - view.Origin.X,
            Middle.Y - b.Center.Y * view.Scale - view.Origin.Y);
        autoFit = false;
        canvas.Invalidate();
    }

    private void ToggleSelectedRelation()
    {
        if (selected.Count != 2) return;
        var pair = selected.ToArray();
        Apply(Document.ToggleRelation(pair[0], pair[1]));
    }

    private void ExportSheet(bool pdf)
    {
        CommitInspectorContent();
        ExportTo(pdf ? "PDF" : "PNG", pdf ? ".pdf" : ".png", path => Export.Write(Document, path, pdf));
    }

    private void ExportSvg()
    {
        CommitInspectorContent();
        ExportTo("SVG", ".svg", path => Export.WriteSvg(Document, path));
    }

    private void EditContent()
    {
        Finish();
        if (selected.Count != 1) return;
        var node = scene.Boxes[Primary].Node;
        var picture = node.Picture;
        using var dialog = Dialog("Obsah tématu", new(535, 330));
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new(8), ColumnCount = 2 };
        grid.ColumnStyles.Add(new(SizeType.Absolute, 100));
        grid.ColumnStyles.Add(new(SizeType.Percent, 100));
        void Row(string caption, Control field)
        {
            grid.Controls.Add(new Label { Text = caption, AutoSize = true });
            field.Dock = DockStyle.Fill;
            field.AccessibleName = caption;
            grid.Controls.Add(field);
        }
        var note = new TextBox { Multiline = true, Height = 108, MaxLength = 32000,
            ScrollBars = ScrollBars.Vertical, Text = node.Note };
        var link = new FluentTextBox { Text = node.Link, MaxLength = 4096,
            PlaceholderText = "https://… nebo místní cesta k souboru" };
        FluentComboBox Choices(string caption, string[] labels, int index)
        {
            var field = new FluentComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
            field.Items.AddRange(labels);
            field.SelectedIndex = index;
            Row(caption, field);
            return field;
        }
        Row("Poznámka", note);
        Row("Odkaz", link);
        var icon = Choices("Ikona", ["Žádná", "Hvězda", "Vlajka", "Nápad", "Srdce", "Otázka", "Varování"], (int)node.Icon);
        var priority = Choices("Priorita", ["Žádná", "1", "2", "3", "4", "5"], node.Priority);
        var done = Choices("Zaškrtávátko", ["Žádné", "Nesplněno", "Splněno"], node.Done switch { true => 2, false => 1, null => 0 });
        var media = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        var add = new FluentButton { Text = picture == null ? "Vložit…" : "Nahradit…", AutoSize = true };
        var remove = new FluentButton { Text = "Odebrat", AutoSize = true, Enabled = picture != null };
        add.Click += (_, _) =>
        {
            using var picker = new OpenFileDialog { Filter = "Obrázky (PNG, JPEG, SVG)|*.png;*.jpg;*.jpeg;*.svg|PNG a JPEG|*.png;*.jpg;*.jpeg|Vektorové SVG|*.svg" };
            if (picker.ShowDialog(dialog) != DialogResult.OK) return;
            try
            {
                LocalStoragePath.Require(picker.FileName);
                using var input = File.OpenRead(picker.FileName);
                if (input.Length is <= 0 or > MapFile.Limit) throw new InvalidDataException("Obrázek překračuje limit 16 MiB.");
                var bytes = new byte[input.Length];
                input.ReadExactly(bytes);
                picture = Picture.Load(bytes);
                add.Text = "Nahradit…";
                remove.Enabled = true;
            }
            catch (Exception e) when (MapFile.Expected(e)) { Warn(e.Message); }
        };
        remove.Click += (_, _) => { picture = null; add.Text = "Vložit…"; remove.Enabled = false; };
        media.Controls.AddRange([add, remove]);
        Row("Obrázek", media);
        var ok = new FluentButton { Text = "Použít", AutoSize = true };
        var actions = Actions(dialog, ok);
        grid.Controls.Add(actions);
        grid.SetColumnSpan(actions, 2);
        dialog.Controls.Add(grid);
        dialog.AcceptButton = ok;
        ok.Click += (_, _) =>
        {
            var updated = node with { Note = note.Text, RichNote = note.Text == node.Note ? node.RichNote : null, Link = link.Text.Trim(),
                Icon = (Symbol)icon.SelectedIndex, Priority = priority.SelectedIndex,
                Done = done.SelectedIndex == 0 ? null : done.SelectedIndex == 2,
                Picture = picture, HasPicture = picture != null };
            var next = Document.Change([node.Id], _ => updated);
            try
            {
                MapFile.CheckContentSize(next, source);
                if (Apply(next)) dialog.DialogResult = DialogResult.OK;
            }
            catch (Exception e) when (MapFile.Expected(e)) { Warn(e.Message); }
        };
        dialog.ShowDialog(this);
    }

    private void OpenLink()
    {
        string link = scene.Boxes[Primary].Node.Link;
        try
        {
            if (Uri.TryCreate(link, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
            {
                Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true })?.Dispose();
                return;
            }
            if (uri?.IsFile == true) link = uri.LocalPath;
            LocalStoragePath.Require(link);
            if (!File.Exists(link)) throw new IOException("Odkazovaný soubor není dostupný.");
            var reveal = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                "explorer.exe")) { UseShellExecute = false };
            reveal.ArgumentList.Add("/select," + link);
            Process.Start(reveal)?.Dispose();
        }
        catch (Exception e) when (MapFile.Expected(e) || e is System.ComponentModel.Win32Exception)
        {
            Warn($"Odkaz lze otevřít jako webovou adresu HTTP(S) nebo zobrazit jako místní soubor.\n{e.Message}");
        }
    }
}
