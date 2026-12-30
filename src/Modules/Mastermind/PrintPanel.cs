using RadimHub.Controls;

namespace RadimHub.Mastermind;

/// <summary>Nastavení tisku s náhledem stran. Seznam tiskáren i jejich vlastnosti dostává zvenku, takže jde ověřit bez tiskárny.</summary>
internal sealed class PrintPanel : TableLayoutPanel
{
    private readonly Map map;
    private readonly Geometry scene;
    private readonly Func<string, PrintTarget> resolve;
    private readonly FluentComboBox printer = List("Tiskárna"), paper = List("Papír"), orientation = List("Orientace"), fit = List("Velikost mapy");
    private readonly ThemedNumberBox margin = new(0, 50, "Okraje v milimetrech"), percent = new(10, 400, "Měřítko v procentech");
    private readonly ThemedNumberBox from = new(1, 1, "Tisknout od strany"), to = new(1, 1, "Tisknout do strany");
    private readonly FluentButton back = new() { Text = "Předchozí", AutoSize = true }, next = new() { Text = "Další", AutoSize = true };
    private readonly Label place = new() { AutoSize = true, Anchor = AnchorStyles.Left, Margin = new(8, 0, 8, 0) };
    private readonly Label message = new() { Dock = DockStyle.Fill, UseMnemonic = false, Margin = new(3, 10, 3, 3) };
    private readonly Preview preview = new() { Dock = DockStyle.Fill, Margin = new(12, 0, 0, 6), AccessibleName = "Náhled tisku", AccessibleRole = AccessibleRole.Graphic };
    private bool loading;
    private int page;

    public PrintTarget? Target { get; private set; }
    /// <summary>Platné rozdělení na strany, nebo null, když nastavení tisk nedovoluje.</summary>
    public PrintLayout? Plan { get; private set; }
    public event Action? PlanChanged;
    public PrintPaper? Paper => Target != null && paper.SelectedIndex >= 0 ? Target.Papers[paper.SelectedIndex] : null;
    public bool Landscape => orientation.SelectedIndex == 1;
    /// <summary>První a poslední tištěná strana, od nuly.</summary>
    public (int From, int To) Range => ((int)from.Input.Value - 1, (int)to.Input.Value - 1);
    internal string Message => message.Text;
    internal int PreviewPage => page;

    public PrintPanel(Map map, string[] printers, Func<string, PrintTarget> resolve)
    {
        this.map = map;
        this.resolve = resolve;
        scene = new(map);
        Dock = DockStyle.Fill;
        ColumnCount = 2;
        ColumnStyles.Add(new(SizeType.Absolute, LogicalToDeviceUnits(250)));
        ColumnStyles.Add(new(SizeType.Percent, 100));
        RowStyles.Add(new(SizeType.Percent, 100));
        RowStyles.Add(new(SizeType.Absolute, LogicalToDeviceUnits(44)));
        Controls.Add(Settings(), 0, 0);
        SetRowSpan(GetControlFromPosition(0, 0)!, 2);
        Controls.Add(preview, 1, 0);
        var turn = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = new(12, 0, 0, 0) };
        turn.Controls.AddRange([back, next, place]);
        Controls.Add(turn, 1, 1);

        orientation.Items.AddRange(["Na výšku", "Na šířku"]);
        fit.Items.AddRange(["Celá mapa na jednu stranu", "Pevné měřítko, i na více stran"]);
        orientation.SelectedIndex = scene.Bounds.Width > scene.Bounds.Height ? 1 : 0;
        fit.SelectedIndex = 0;
        margin.Input.Value = 10;
        percent.Input.Value = 100;
        printer.Items.AddRange(printers);
        printer.SelectedIndexChanged += (_, _) => LoadPrinter();
        foreach (var list in new[] { paper, orientation, fit }) list.SelectedIndexChanged += (_, _) => Recalculate();
        foreach (var number in new[] { margin, percent }) number.Input.ValueChanged += (_, _) => Recalculate();
        // Rozsah zůstává vždy platný, druhá mez se přizpůsobí té právě měněné.
        from.Input.ValueChanged += (_, _) => { if (to.Input.Value < from.Input.Value) to.Input.Value = from.Input.Value; };
        to.Input.ValueChanged += (_, _) => { if (from.Input.Value > to.Input.Value) from.Input.Value = to.Input.Value; };
        back.Click += (_, _) => Show(page - 1);
        next.Click += (_, _) => Show(page + 1);
        preview.Draw = DrawPreview;
        if (printers.Length > 0) printer.SelectedIndex = 0; else Recalculate();
    }

    private static FluentComboBox List(string name) => new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top, AccessibleName = name, Margin = new(3, 2, 3, 8) };

    private TableLayoutPanel Settings()
    {
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, AutoScroll = true, Margin = Padding.Empty };
        grid.ColumnStyles.Add(new(SizeType.Percent, 50));
        grid.ColumnStyles.Add(new(SizeType.Percent, 50));
        int row = 0;
        void Caption(string text, int column) => grid.Controls.Add(new Label { Text = text, AutoSize = true, Margin = new(3, 0, 3, 0) }, column, row);
        void Wide(string text, Control field)
        {
            Caption(text, 0);
            grid.Controls.Add(field, 0, ++row);
            grid.SetColumnSpan(field, 2);
            row++;
        }
        void Pair(string left, Control first, string right, Control second)
        {
            Caption(left, 0);
            Caption(right, 1);
            row++;
            foreach (var (field, column) in new[] { (first, 0), (second, 1) })
            {
                field.Dock = DockStyle.Top;
                field.Height = LogicalToDeviceUnits(30);
                field.Margin = new(3, 2, 3, 8);
                grid.Controls.Add(field, column, row);
            }
            row++;
        }
        Wide("Tiskárna", printer);
        Wide("Papír", paper);
        Wide("Orientace", orientation);
        Wide("Velikost mapy", fit);
        Pair("Měřítko (%)", percent, "Okraje (mm)", margin);
        Pair("Od strany", from, "Do strany", to);
        grid.Controls.Add(message, 0, row);
        grid.SetColumnSpan(message, 2);
        for (int i = 0; i < row; i++) grid.RowStyles.Add(new(SizeType.AutoSize));
        grid.RowStyles.Add(new(SizeType.Percent, 100));
        return grid;
    }

    public void ApplyTheme(ControlTokens tokens, Color accent)
    {
        foreach (var number in new[] { margin, percent, from, to }) number.ApplyTheme(tokens, accent);
        preview.BackColor = tokens.Canvas;
        preview.Edge = tokens.Border;
    }

    private void LoadPrinter()
    {
        loading = true;
        paper.Items.Clear();
        Target = null;
        string? problem = null;
        Cursor.Current = Cursors.WaitCursor;
        try
        {
            Target = resolve((string)printer.SelectedItem!);
            paper.Items.AddRange([.. Target.Papers.Select(p => p.Name)]);
            paper.SelectedIndex = Target.DefaultPaper;
        }
        catch (InvalidDataException e) { problem = e.Message; }
        finally { loading = false; Cursor.Current = Cursors.Default; }
        Recalculate(problem);
    }

    private void Recalculate(string? problem = null)
    {
        if (loading) return;
        percent.Input.Enabled = fit.SelectedIndex == 1;
        int before = Plan?.Pages.Length ?? 0;
        Plan = null;
        if (Target == null) problem ??= "Ve Windows není nainstalovaná žádná tiskárna.";
        else
        {
            try
            {
                Plan = PrintLayout.Create(map, scene, Paper!, Landscape, (float)margin.Input.Value,
                    fit.SelectedIndex == 1 ? (int)percent.Input.Value : null, Target.Unreachable(Paper!));
            }
            catch (InvalidDataException e) { problem = e.Message; }
        }
        int count = Plan?.Pages.Length ?? 1;
        if (count != before)
        {
            from.Input.Value = to.Input.Value = 1;
            from.Input.Maximum = to.Input.Maximum = count;
            to.Input.Value = count;
        }
        from.Input.Enabled = to.Input.Enabled = count > 1;
        message.Text = problem ?? (Plan!.Pages.Length == 1 ? $"Měřítko {Plan.Scale:0 %}, jedna strana."
            : $"Měřítko {Plan.Scale:0 %}, {Pages(Plan.Pages.Length)} v mřížce {Plan.Columns} × {Plan.Rows}.");
        Show(Math.Min(page, count - 1));
        PlanChanged?.Invoke();
    }

    private static string Pages(int count) => count < 5 ? $"{count} strany" : $"{count} stran";

    private void Show(int index)
    {
        int count = Plan?.Pages.Length ?? 0;
        page = Math.Max(0, Math.Min(index, count - 1));
        back.Enabled = page > 0;
        next.Enabled = page < count - 1;
        place.Text = count == 0 ? "Bez náhledu" : $"Strana {page + 1} z {count}"
            + (count > 1 && Plan!.PlaceOf(page) is var (column, row) ? $" (sloupec {column}, řada {row})" : "");
        preview.Refill();
    }

    private void DrawPreview(Graphics g, Size space)
    {
        if (Plan == null) return;
        float scale = Math.Min((space.Width - 24f) / Plan.Paper.Width, (space.Height - 24f) / Plan.Paper.Height);
        if (scale <= 0) return;
        var sheet = new RectangleF((space.Width - Plan.Paper.Width * scale) / 2, (space.Height - Plan.Paper.Height * scale) / 2, Plan.Paper.Width * scale, Plan.Paper.Height * scale);
        g.FillRectangle(Brushes.White, sheet);
        var area = Rectangle.Round(new RectangleF(sheet.X + Plan.Area.X * scale, sheet.Y + Plan.Area.Y * scale, Plan.Area.Width * scale, Plan.Area.Height * scale));
        if (area.Width > 0 && area.Height > 0)
        {
            using var picture = Plan.Render(map, scene, page, area.Size);
            g.DrawImage(picture, area);
        }
        using var pen = new Pen(preview.Edge);
        g.DrawRectangle(pen, sheet.X, sheet.Y, sheet.Width, sheet.Height);
    }

    public bool Print(string name) => PrintJob.Send(Target!, Paper!, Landscape, Plan!, map, scene, Range.From, Range.To, name);

    /// <summary>Plocha s jednou vykreslenou stranou, která se překresluje jen při změně strany nebo velikosti.</summary>
    private sealed class Preview : Panel
    {
        private Bitmap? image;
        public Action<Graphics, Size>? Draw;
        public Color Edge = SystemColors.ControlDark;

        public Preview() => DoubleBuffered = ResizeRedraw = true;

        public void Refill()
        {
            image?.Dispose();
            image = null;
            Invalidate();
        }

        protected override void OnBackColorChanged(EventArgs e) { base.OnBackColorChanged(e); Refill(); }
        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); Refill(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width < 1 || Height < 1) return;
            if (image == null)
            {
                image = new(Width, Height);
                using var g = Graphics.FromImage(image);
                g.Clear(BackColor);
                Draw?.Invoke(g, Size);
            }
            e.Graphics.DrawImageUnscaled(image, 0, 0);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) image?.Dispose();
            base.Dispose(disposing);
        }
    }
}
