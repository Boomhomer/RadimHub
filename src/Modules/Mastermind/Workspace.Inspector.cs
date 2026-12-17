using RadimHub.Controls;

namespace RadimHub.Mastermind;

internal sealed partial class Workspace
{
    private readonly List<Action<Style>> bindings = [];

    private void SyncInspector()
    {
        syncing = true;
        try
        {
            modes.SelectedIndex = (int)Document.Layout;
            var style = scene.Boxes[Primary].Node.Style;
            foreach (var bind in bindings) bind(style);
        }
        finally { syncing = false; }
    }

    private void BuildInspector()
    {
        var grid = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2,
            Padding = new(8,0,8,14) };
        grid.ColumnStyles.Add(new(SizeType.Absolute, 94));
        grid.ColumnStyles.Add(new(SizeType.Percent,100));
        inspector.Controls.Add(grid);
        var heading = new Label { Dock = DockStyle.Fill, Height = 36, TextAlign = ContentAlignment.MiddleLeft };
        grid.Controls.Add(heading);
        grid.SetColumnSpan(heading,2);
        bindings.Add(_ => heading.Text = selected.Count switch
        {
            0 => "Plátno", 1 => "Vlastnosti tématu", _ => $"Společné úpravy  ·  {selected.Count} uzlů"
        });
        void Command(string caption, Func<bool> enabled, Action action)
        {
            var button = new FluentButton { Text = caption, Dock = DockStyle.Fill, Height = 30 };
            button.Click += (_, _) => action();
            bindings.Add(_ => button.Enabled = enabled());
            grid.Controls.Add(button);
            grid.SetColumnSpan(button, 2);
        }
        Command("Obsah tématu…", () => selected.Count == 1, EditContent);
        Command("Přidat / odstranit vztah", () => selected.Count == 2, ToggleSelectedRelation);

        void Row(string label, Control field, bool global = false)
        {
            field.Dock = DockStyle.Fill;
            field.AccessibleName = label;
            field.Margin = new(2,2,2,2);
            var name = new Label { Text = label, TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill };
            grid.Controls.Add(name);
            grid.Controls.Add(field);
            if (!global) bindings.Add(_ => field.Enabled = name.Enabled = selected.Count > 0);
        }

        void Set(Func<Style,Style> change)
        {
            if (!syncing) Apply(Document.Change(selected, n => n with { Style = change(n.Style) }));
        }

        void Choice(string name, string[] names, Func<Style,int> read, Func<Style,int,Style> write)
        {
            var c = new FluentComboBox { DropDownStyle = ComboBoxStyle.DropDownList, DropDownWidth = 210 };
            c.Items.AddRange(names);
            c.SelectionChangeCommitted += (_,_) => Set(s => write(s,c.SelectedIndex));
            bindings.Add(s => c.SelectedIndex = read(s));
            Row(name,c);
        }

        void Number(string name, int min, int max, Func<Style,int> read, Func<Style,int,Style> write)
        {
            var c = new NumericUpDown { Minimum = min, Maximum = max, BorderStyle = BorderStyle.FixedSingle };
            c.ValueChanged += (_,_) => Set(s => write(s,(int)c.Value));
            bindings.Add(s => c.Value = read(s));
            Row(name,c);
        }

        void Flag(string name, Func<Style,bool> read, Func<Style,bool,Style> write)
        {
            var c = new FluentCheckBox { Text = name, Height = 25 };
            c.CheckedChanged += (_,_) => Set(s => write(s,c.Checked));
            bindings.Add(s => c.Checked = read(s));
            Row("",c);
            c.AccessibleName = name;
        }

        void Swatch(string label, Func<Style,int> read, Func<Style,int,Style>? write)
        {
            var button = new Button { Height = 27, FlatStyle = FlatStyle.Flat };
            button.FlatAppearance.BorderSize = 0;
            bindings.Add(s =>
            {
                var rgb = read(s);
                button.Text = $"#{rgb:X6}";
                button.BackColor = Color.FromArgb(255,Color.FromArgb(rgb));
                button.ForeColor = button.BackColor.GetBrightness() < .53 ? Color.White : Color.Black;
            });
            button.Click += (_,_) =>
            {
                using var picker = new ColorDialog { Color = button.BackColor, FullOpen = true };
                if (picker.ShowDialog(this) != DialogResult.OK) return;
                int rgb = picker.Color.ToArgb() & 0xffffff;
                if (write == null) Apply(Document with { Background = rgb });
                else Set(s => write(s,rgb));
            };
            Row(label,button,write == null);
        }

        Swatch("Plátno", _ => Document.Background, null);
        Choice("Tvar", ["Zaoblený","Obdélník","Kapsle","Elipsa"], s => (int)s.Shape, (s,i) => s with { Shape = (Shape)i });
        Swatch("Výplň", s => s.Fill, (s,v) => s with { Fill = v });
        Number("Krytí (%)",0,100,s => s.Opacity,(s,v) => s with { Opacity = v });
        Swatch("Obrys",s => s.Border,(s,v) => s with { Border = v });
        Number("Síla obrysu",0,12,s => s.Weight,(s,v) => s with { Weight = v });
        Choice("Čára",["Plná","Čárkovaná","Tečkovaná"],s => (int)s.Stroke,(s,v) => s with { Stroke = (Stroke)v });
        var fonts = FontFamily.Families.Select(f => f.Name).Order().ToArray();
        Choice("Písmo",fonts,s => Array.IndexOf(fonts,s.Family),(s,v) => s with { Family = fonts[v] });
        Number("Velikost",8,96,s => s.Size,(s,v) => s with { Size = v });
        Swatch("Text",s => s.Ink,(s,v) => s with { Ink = v });
        Flag("Tučně",s => s.Bold,(s,v) => s with { Bold = v });
        Flag("Kurzíva",s => s.Italic,(s,v) => s with { Italic = v });
        Choice("Zarovnání",["Vlevo","Na střed","Vpravo"],s => (int)s.Align,(s,v) => s with { Align = (Alignment)v });
        Flag("Zalamovat",s => s.Wrap,(s,v) => s with { Wrap = v });
        Number("Odsazení",0,64,s => s.Padding,(s,v) => s with { Padding = v });
        Choice("Spojnice",["Křivka","Přímá","Lomená"],s => (int)s.Link,(s,v) => s with { Link = (Link)v });
        Swatch("Barva linky",s => s.Line,(s,v) => s with { Line = v });
        Number("Síla linky",1,12,s => s.Thickness,(s,v) => s with { Thickness = v });
    }
}
