using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using RadimHub.Contracts;
using RadimHub.Modules.ImageConverter;
using RadimHub.Modules.Rozcestnik;
using RadimHub.ImageProcessing;

internal static class FileListTests
{
    [DllImport("user32.dll")]
    private static extern nint SendMessage(nint window, int message, nint key, nint data);

    internal static void VerifyWorkspace(string directory)
    {
        Directory.CreateDirectory(directory);
        using var session = new ImageWorkspaceTests.Session();
        var view = session.View;
        var list = session.List;
        var work = (TableLayoutPanel)view.Controls.Find("ConverterWork", true).Single();
        var actions = work.Controls["ImageActions"]!;
        var split = work.Controls["ImageWorkspaceSplit"]!;
        // IC-E7 (RH-075, approved): the search and filters return as a part of the list panel, right above the list; the
        // list panel itself still directly follows the batch actions.
        var panel = ((SplitContainer)split).Panel1;
        var filters = view.Controls.Find("ImageFilterBar", true).SingleOrDefault();
        if (filters is null || filters.Parent != panel || filters.Bottom > list.Top || view.Controls.Find("ImageSearch", true).Single().Parent != filters
            || work.GetRow(split) != work.GetRow(actions) + 1 || split.Top != actions.Bottom)
            throw new InvalidOperationException("The file list must directly follow the batch actions, its filters right above it");

        var items = (List<ImageSourceItem>)view.Items;
        foreach (string path in new[] { session.A, session.B })
            items.Add(new(path, session.Images, new FileInfo(path).Length,
                new(ImageFileFormat.Png, 320, 200, 8, false, 1, "sRGB", false), null));
        items.Add(new(Path.Combine(session.Images, "Chybný snímek.png"), session.Images, 0,
            null, new(ImageErrorCode.InvalidImage, "Neplatný obrázek")));
        view.SortBy(0);
        list.Items[0].Selected = list.Items[1].Selected = true;
        var paths = list.SelectedIndices.Cast<int>().Select(i => view.VisibleItems[i].Path).ToHashSet();
        var order = view.VisibleItems.Select(i => i.Path).Reverse().ToArray();
        view.SortBy(0);
        if (list.VirtualListSize != items.Count || paths.Count != 2 ||
            !order.SequenceEqual(view.VisibleItems.Select(i => i.Path)) ||
            !paths.SetEquals(list.SelectedIndices.Cast<int>().Select(i => view.VisibleItems[i].Path)))
            throw new InvalidOperationException("Sorting must retain all files and both selections");
        foreach (var theme in new[] { HubTheme.Dark, HubTheme.Light })
        {
            session.Shell.SetTheme(theme);
            using var screen = ModuleDesignTests.Capture(session.Shell);
            screen.Save(Path.Combine(directory, theme + ".png"), ImageFormat.Png);
        }
        string[] versions = [];
        session.Shell.BeginInvoke(() =>
        {
            var dialog = Application.OpenForms["AboutRadimHub"]!;
            versions = ((TextBox)dialog.Controls.Find("AboutVersions", true).Single()).Lines;
            dialog.Close();
        });
        ((Button)session.Shell.Controls.Find("ShellAbout", true).Single()).PerformClick();
        foreach (var line in new[] { $"RadimNexus Shell  {ComponentVersion.Of(typeof(RadimHub.Shell.MainForm))}", $"Pathfinder  {ComponentVersion.Of(typeof(RozcestnikModule))}", $"Prism  {ComponentVersion.Of(typeof(ImageConverterModule))}" })
            if (!versions.Contains(line)) throw new InvalidOperationException("Missing displayed version: " + line);
    }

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
