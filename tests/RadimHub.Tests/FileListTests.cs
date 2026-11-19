using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using RadimHub.Contracts;
using RadimHub.ImageProcessing;

internal static class FileListTests
{
    [DllImport("user32.dll")]
    private static extern nint SendMessage(nint window, int message, nint key, nint data);

    internal static void Verify(string directory)
    {
        Directory.CreateDirectory(directory);
        using var session = new ImageWorkspaceTests.Session();
        session.Shell.ClientSize = new(1120, 850);
        var list = session.List;
        var items = (List<ImageSourceItem>)session.View.Items;
        string[] names = ["Ateliér – ranní světlo.jpg", "Detail povrchu.png", "Exteriér – severní pohled.jpg",
            "Katalog – finální fotografie s dlouhým názvem.tiff", "Náhled obálky.webp", "Poškozený snímek.png"];
        var formats = new[] { ImageFileFormat.Jpeg, ImageFileFormat.Png, ImageFileFormat.Jpeg, ImageFileFormat.Tiff, ImageFileFormat.WebP, ImageFileFormat.Png };
        const string root = @"D:\Fotografie\Podklady\Produktový katalog\Podzimní kolekce";
        for (int i = 0; i < names.Length; i++)
        {
            string name = names[i];
            items.Add(new(Path.Combine(root, name), root, 1234567 + i * 314159,
                i == 5 ? null : new(formats[i], 3840, 2560, 8, false, 1, "sRGB", true),
                i == 5 ? new(ImageErrorCode.InvalidImage, "Poškozený soubor") : null));
        }
        session.View.SortBy(0);
        var descending = session.View.VisibleItems.Select(item => item.Path).ToArray();
        session.View.SortBy(0);
        if (!descending.Reverse().SequenceEqual(session.View.VisibleItems.Select(item => item.Path)))
            throw new InvalidOperationException("Changing sort direction did not reverse the file list");
        var panel = list.Parent!;
        foreach (var theme in new[] { HubTheme.Dark, HubTheme.Light })
        {
            session.Shell.SetTheme(theme);
            list.EnsureVisible(0);
            list.Focus();
            list.SelectedIndices.Clear();
            list.Items[1].Selected = list.Items[1].Focused = true;
            SendMessage(list.Handle, 0x100, (int)Keys.Down, 0);
            SendMessage(list.Handle, 0x101, (int)Keys.Down, 0);
            ImageWorkspaceTests.Pump(() => list.Focused && list.SelectedIndices.Contains(2) &&
                panel.Controls["BatchSummary"]!.Text.Contains("1 vybráno"));
            var row = list.GetItemRect(2);
            var hover = list.GetItemRect(3);
            SendMessage(list.Handle, 0x200, 0, (hover.Top + hover.Height / 2) << 16 | 50);
            var headerHeight = list.GetItemRect(0).Top;
            if (row.Height < list.LogicalToDeviceUnits(24) || row.Height > list.LogicalToDeviceUnits(28) ||
                headerHeight < list.LogicalToDeviceUnits(28) || headerHeight > list.LogicalToDeviceUnits(30))
                throw new InvalidOperationException($"Header {headerHeight}, row {row.Height} at {list.DeviceDpi} DPI");
            using var screen = ModuleDesignTests.Capture(session.Shell, pump: false);
            Color SampleRow(Rectangle r)
            {
                var point = session.Shell.PointToClient(list.PointToScreen(new(8, r.Top + r.Height / 2)));
                return screen.GetPixel(point.X, point.Y);
            }
            if (SampleRow(hover) == SampleRow(list.GetItemRect(1)) || SampleRow(hover) == SampleRow(row))
                throw new InvalidOperationException($"Hover {SampleRow(hover)}, regular {SampleRow(list.GetItemRect(1))}, selected {SampleRow(row)}, hit {list.GetItemAt(50, hover.Top + hover.Height / 2)?.Index}");
            void Save(Rectangle region, string name)
            {
                var relative = session.Shell.RectangleToClient(region);
                using var crop = screen.Clone(relative, PixelFormat.Format32bppArgb);
                crop.Save(Path.Combine(directory, name + ".png"));
            }
            Save(panel.RectangleToScreen(panel.ClientRectangle), theme.ToString());
            var widths = list.Columns.Cast<ColumnHeader>().Select(column => column.Width).ToArray();
            foreach (ColumnHeader column in list.Columns) column.Width = list.LogicalToDeviceUnits(75);
            using var narrow = ModuleDesignTests.Capture(session.Shell);
            var origin = session.Shell.PointToClient(list.PointToScreen(Point.Empty));
            var tokens = RadimHub.Controls.ControlTokens.For(theme == HubTheme.Dark);
            int right = origin.X + list.ClientSize.Width - 6;
            if (narrow.GetPixel(right, origin.Y + 4).ToArgb() != tokens.Raised.ToArgb())
                throw new InvalidOperationException("Header overflow does not match the header surface");
            int emptyY = origin.Y + list.GetItemRect(names.Length - 1).Bottom + 6;
            for (int x = origin.X + 1; x <= right; x++)
                if (narrow.GetPixel(x, emptyY).ToArgb() != tokens.Panel.ToArgb())
                    throw new InvalidOperationException("Empty list area is not a uniform panel surface");
            for (int i = 0; i < widths.Length; i++) list.Columns[i].Width = widths[i];
        }
        var originalFont = list.Font;
        foreach (float scale in new[] { 1.25f, 1.5f, 2f })
        {
            using var font = new Font(originalFont.FontFamily, originalFont.SizeInPoints * scale);
            list.Font = font;
            Application.DoEvents();
            list.EnsureVisible(0);
            var first = list.GetItemRect(0);
            if (first.Height <= font.Height || first.Top <= font.Height || list.GetItemRect(1).Top != first.Bottom)
                throw new InvalidOperationException($"Scale {scale}, font {font.Height}, header {first.Top}, row {first.Height}, next {list.GetItemRect(1).Top}");
            list.Font = originalFont;
        }
    }
}
