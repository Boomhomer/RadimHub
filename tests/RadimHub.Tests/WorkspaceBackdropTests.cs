using System.Drawing.Imaging;
using System.Reflection;
using RadimHub.Controls;
using RadimHub.Modules.ImageConverter;
using RadimHub.Modules.XmlFeedExplorer;

/// <summary>RN-05: the shared workspace motif of every module (placement, empty areas only, cache, themes).</summary>
internal static class WorkspaceBackdropTests
{
    public static void Register(Action<string, Action> run, string? screenshots)
    {
        run("Backdrop: bottom-right motif in empty space, clipped by the surface", Placement);
        run("Backdrop: never under occupied areas, shrinks or hides", Occupied);
        run("Backdrop: off in narrow and scrolled surfaces", NarrowAndScrolled);
        run("Backdrop: one cached rendering per size and theme", Cache);
        run("Backdrop: Synapse overview and Prism list show it only below their content", () => Modules(screenshots));
    }

    private static void Check(bool value, string message) { if (!value) throw new InvalidOperationException(message); }

    private static void Pump()
    {
        for (int i = 0; i < 5; i++) { Application.DoEvents(); Thread.Sleep(5); }
    }

    private sealed class Host : IDisposable
    {
        public readonly Form Form = new() { StartPosition = FormStartPosition.Manual, Location = new(-3000, -3000), ShowInTaskbar = false,
            FormBorderStyle = FormBorderStyle.None, AutoScaleMode = AutoScaleMode.None };
        public readonly Panel Surface = new() { Dock = DockStyle.Fill, BackColor = ControlTokens.Dark.Canvas };
        public readonly WorkspaceBackdrop Backdrop;

        public Host(Size size, string module = "Rozcestnik")
        {
            Form.ClientSize = size;
            Form.Controls.Add(Surface);
            Backdrop = new WorkspaceBackdrop(Surface, module);
            Form.Show();
            Pump();
        }

        public Bitmap Capture()
        {
            Surface.Invalidate(true); Surface.Update(); Pump();
            var bitmap = new Bitmap(Surface.Width, Surface.Height);
            Surface.DrawToBitmap(bitmap, new Rectangle(Point.Empty, Surface.Size));
            return bitmap;
        }

        public void Dispose() { Backdrop.Dispose(); Form.Dispose(); }
    }

    private static int Painted(Bitmap bitmap, Rectangle area, Color background)
    {
        int painted = 0;
        area.Intersect(new Rectangle(Point.Empty, bitmap.Size));
        for (int y = area.Top; y < area.Bottom; y++)
            for (int x = area.Left; x < area.Right; x++)
                if (bitmap.GetPixel(x, y).ToArgb() != background.ToArgb()) painted++;
        return painted;
    }

    private static void Placement()
    {
        using var host = new Host(new Size(1000, 640));
        host.Backdrop.Update();
        Rectangle art = host.Backdrop.Bounds;
        Check(host.Backdrop.IsShown, "Motif missing in an empty surface");
        Check(art.Right > 1000 && art.Bottom > 640, "Motif is not anchored past the bottom-right corner");
        Check(art.Left > 500 && art.Top > 300, "Motif is not in the bottom-right corner: " + art);
        Check(Math.Abs(art.Width * 144 - art.Height * 224) <= 224, "Motif lost its aspect ratio");
        Check(art.Width <= WorkspaceBackdrop.MaxWidth, "Motif exceeds its maximum size");
        using Bitmap capture = host.Capture();
        Color background = ControlTokens.Dark.Canvas;
        Check(Painted(capture, Rectangle.Intersect(art, new Rectangle(0, 0, 1000, 640)), background) > 1500, "Motif was not painted");
        Check(Painted(capture, new Rectangle(0, 0, 1000, art.Top), background) == 0, "Motif painted outside its bounds");
        // Background opacity: no pixel of the faint motif reaches the full ink colour.
        Color ink = Color.FromArgb(112, 221, 208);
        int strong = 0;
        for (int y = art.Top; y < 640; y++) for (int x = art.Left; x < 1000; x++)
        {
            Color pixel = capture.GetPixel(x, y);
            if (Math.Abs(pixel.R - ink.R) + Math.Abs(pixel.G - ink.G) + Math.Abs(pixel.B - ink.B) < 60) strong++;
        }
        Check(strong == 0, "Motif is not faint");
    }

    private static void Occupied()
    {
        var random = new Random(5);
        for (int round = 0; round < 40; round++)
        {
            using var host = new Host(new Size(random.Next(560, 1300), random.Next(300, 900)));
            int count = random.Next(1, 7);
            for (int i = 0; i < count; i++)
            {
                var child = new Label { Text = "Text " + i, BackColor = Color.Transparent, AutoSize = false,
                    Bounds = new Rectangle(random.Next(0, host.Surface.Width - 40), random.Next(0, host.Surface.Height - 20), random.Next(40, 400), random.Next(20, 200)) };
                host.Surface.Controls.Add(child);
            }
            Pump(); host.Backdrop.Update();
            Rectangle visible = Rectangle.Intersect(host.Backdrop.Bounds, host.Surface.ClientRectangle);
            foreach (Control child in host.Surface.Controls)
                Check(!Rectangle.Inflate(child.Bounds, WorkspaceBackdrop.Clearance - 1, WorkspaceBackdrop.Clearance - 1).IntersectsWith(visible),
                    $"Motif {host.Backdrop.Bounds} under occupied {child.Bounds}");
            if (!host.Backdrop.IsShown) continue;
            // Transparent labels paint the surface below them: their pixels must equal a capture without the motif.
            using Bitmap with = host.Capture();
            host.Backdrop.Dispose();
            using Bitmap without = host.Capture();
            foreach (Control child in host.Surface.Controls)
                for (int y = child.Top; y < Math.Min(child.Bottom, with.Height); y++)
                    for (int x = child.Left; x < Math.Min(child.Right, with.Width); x++)
                        Check(with.GetPixel(x, y) == without.GetPixel(x, y), "Motif pixels appear under a label");
        }
        // A large child in the corner shrinks the motif; one covering the whole bottom hides it.
        using (var host = new Host(new Size(1000, 640)))
        {
            host.Backdrop.Update();
            int full = host.Backdrop.Bounds.Width;
            host.Surface.Controls.Add(new Panel { Bounds = new Rectangle(0, 0, 1000, 420) });
            Pump(); host.Backdrop.Update();
            Check(host.Backdrop.IsShown && host.Backdrop.Bounds.Width < full, "Motif did not shrink into the remaining space");
            host.Surface.Controls.Add(new Panel { Bounds = new Rectangle(0, 420, 1000, 220) });
            Pump(); host.Backdrop.Update();
            Check(!host.Backdrop.IsShown, "Motif shown although the surface is full");
            host.Surface.Controls[1].Visible = false;
            Pump(); host.Backdrop.Update();
            Check(host.Backdrop.IsShown, "Motif did not return when the area became empty");
        }
    }

    private static void NarrowAndScrolled()
    {
        using (var host = new Host(new Size(WorkspaceBackdrop.MinSurfaceWidth - 1, 700)))
        { host.Backdrop.Update(); Check(!host.Backdrop.IsShown, "Motif shown in a narrow window"); }
        using (var host = new Host(new Size(1000, WorkspaceBackdrop.MinSurfaceHeight - 1)))
        { host.Backdrop.Update(); Check(!host.Backdrop.IsShown, "Motif shown in a low window"); }
        using (var host = new Host(new Size(1000, 640)))
        {
            host.Surface.AutoScroll = true;
            host.Surface.Controls.Add(new Panel { Bounds = new Rectangle(0, 0, 200, 2000) });
            Pump(); host.Backdrop.Update();
            Check(!host.Backdrop.IsShown, "Motif shown in a scrolled surface");
        }
    }

    private static void Cache()
    {
        using var host = new Host(new Size(1000, 640));
        FieldInfo field = typeof(WorkspaceBackdrop).GetField("_cache", BindingFlags.Instance | BindingFlags.NonPublic)!;
        using (host.Capture()) { }
        object? first = field.GetValue(host.Backdrop);
        using (host.Capture()) { }
        Check(first is not null && ReferenceEquals(first, field.GetValue(host.Backdrop)), "Motif is rendered again on every paint");
        using Bitmap dark = host.Capture();
        host.Surface.BackColor = ControlTokens.Light.Canvas;
        host.Backdrop.ApplyTheme(dark: false);
        using Bitmap light = host.Capture();
        Check(!ReferenceEquals(first, field.GetValue(host.Backdrop)), "Theme change kept the dark rendering");
        Rectangle art = Rectangle.Intersect(host.Backdrop.Bounds, host.Surface.ClientRectangle);
        Check(Painted(light, art, ControlTokens.Light.Canvas) > 1500, "Light motif missing");
        host.Form.ClientSize = new Size(1200, 760); Pump();
        using (host.Capture()) { }
        Check(((Bitmap)field.GetValue(host.Backdrop)!).Width == host.Backdrop.Bounds.Width, "Cache did not follow the new size");
    }

    private static void Modules(string? screenshots)
    {
        foreach (bool dark in new[] { true, false })
        {
            ControlTokens tokens = ControlTokens.For(dark);
            using var form = new Form { StartPosition = FormStartPosition.Manual, Location = new(-3000, -3000), ShowInTaskbar = false,
                FormBorderStyle = FormBorderStyle.None, ClientSize = new Size(1000, 640), AutoScaleMode = AutoScaleMode.None };
            var overview = new OverviewSection((_, _) => { }, () => { }, _ => Task.CompletedTask, () => { });
            overview.ApplyTheme(tokens, dark);
            form.Controls.Add(overview);
            form.Show(); Pump();
            var backdrop = (WorkspaceBackdrop)typeof(ExplorerSectionView).GetField("_backdrop", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(overview)!;
            backdrop.Update();
            Control content = overview.Controls.Cast<Control>().Single();
            Check(backdrop.IsShown && backdrop.Bounds.Top > content.Bottom, "Synapse overview motif missing or under its content");
            using var bitmap = new Bitmap(form.ClientSize.Width, form.ClientSize.Height);
            form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, form.ClientSize));
            Check(Painted(bitmap, Rectangle.Intersect(backdrop.Bounds, form.ClientRectangle), tokens.Canvas) > 1500, "Synapse motif not painted");
            if (screenshots is not null) bitmap.Save(Path.Combine(screenshots, $"backdrop-synapse-{(dark ? "dark" : "light")}.png"), ImageFormat.Png);

            // Prism: the native list paints the motif in its post-paint step, below the last row.
            using var listForm = new Form { StartPosition = FormStartPosition.Manual, Location = new(-3000, -3000), ShowInTaskbar = false,
                FormBorderStyle = FormBorderStyle.None, ClientSize = new Size(900, 560), AutoScaleMode = AutoScaleMode.None };
            var list = new ConverterFileList { Dock = DockStyle.Fill, View = View.Details, OwnerDraw = true, VirtualMode = true, FullRowSelect = true };
            list.Columns.AddRange([new() { Text = "Název", Width = 300 }, new() { Text = "Stav", Width = 200 }]);
            list.RetrieveVirtualItem += (_, e) => e.Item = new ListViewItem(["obrázek-" + e.ItemIndex + ".png", "Připraveno"]);
            list.VirtualListSize = 3;
            list.BackColor = tokens.Panel; list.ForeColor = tokens.Text;
            list.ApplyPalette(tokens, Color.MediumPurple, dark);
            listForm.Controls.Add(list);
            listForm.Show(); list.Invalidate(); list.Update(); Pump();
            Check(list.Backdrop.IsShown, "Prism list motif missing below few rows");
            int rows = list.GetItemRect(2).Bottom;
            Check(list.Backdrop.Bounds.Top > rows, "Prism motif reaches the rows");
            list.VirtualListSize = 60; list.Invalidate(); list.Update(); Pump();
            Check(!list.Backdrop.IsShown, "Prism motif stays under a full list");
        }
    }
}
