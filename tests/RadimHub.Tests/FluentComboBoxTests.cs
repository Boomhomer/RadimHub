using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using RadimHub.Controls;

/// <summary>
/// Sdílený rozbalovací seznam: fajfka patří jen potvrzené položce, i když otevřený
/// seznam posouvá výběr za kurzorem myši nebo šipkami.
/// </summary>
internal static class FluentComboBoxTests
{
    private const int WmMouseMove = 0x0200;
    private const int WmKeyDown = 0x0100, WmKeyUp = 0x0101, VkDown = 0x28;

    public static void Register(Action<string, Action> run, string? screenshots = null)
    {
        run("UI: combo box keeps the check on the committed item while the list follows the pointer", () => Hover(screenshots));
        run("UI: combo box check follows keyboard and pointer commits after closing", Commit);
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private sealed class Host : IDisposable
    {
        public Host()
        {
            Window = new Form { ClientSize = new Size(360, 260), ShowInTaskbar = false, TopMost = true,
                StartPosition = FormStartPosition.Manual, Location = new Point(60, 60), BackColor = Color.White };
            Combo = new FluentComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Bounds = new Rectangle(16, 16, 300, 36),
                Accent = Color.FromArgb(0, 95, 184), BackColor = Color.White, ForeColor = Color.Black };
            Combo.Items.AddRange(["Všechny (3)", "Bez skupiny (1)", "Eshop (1)", "Sklad (1)"]);
            Combo.SelectedIndex = 0;
            Window.Controls.Add(Combo);
            Window.Show();
            Application.DoEvents();
        }

        public Form Window { get; }
        public FluentComboBox Combo { get; }

        public nint List
        {
            get
            {
                var info = new ComboInfo { Size = Marshal.SizeOf<ComboInfo>() };
                Check(GetComboBoxInfo(Combo.Handle, ref info) && info.List != 0, "Missing native list");
                return info.List;
            }
        }

        public void Dispose() => Window.Dispose();
    }

    private static void Hover(string? screenshots)
    {
        using var host = new Host();
        FluentComboBox combo = host.Combo;
        combo.Focus();
        combo.DroppedDown = true;
        Application.DoEvents();
        Check(combo.DroppedDown, "List did not open");
        Check(combo.CheckedIndex == 0, "Open list must check the committed item");

        // Najetí myší na třetí položku: nativní seznam posune výběr i SelectedIndex.
        int row = combo.ItemHeight, y = row * 2 + row / 2;
        SendMessage(host.List, WmMouseMove, 0, (y << 16) | 20);
        Application.DoEvents();
        Check(combo.SelectedIndex == 2, $"Pointer did not move the native selection (index {combo.SelectedIndex})");
        Check(combo.CheckedIndex == 0, "Hovered item took over the check");

        // Pixely: fajfka jen u potvrzené položky, u zvýrazněné položky pod kurzorem ne.
        Check(CheckPixels(combo, 0, DrawItemState.None) > 0, "Committed item lost its check");
        Check(CheckPixels(combo, 2, DrawItemState.Selected) == 0, "Hovered item draws a check");
        Check(CheckPixels(combo, 1, DrawItemState.None) == 0, "Previously hovered item keeps a stale check");

        if (screenshots is not null)
        {
            Directory.CreateDirectory(screenshots);
            Check(GetWindowRect(host.List, out Rect area), "Missing popup bounds");
            using var bitmap = new Bitmap(area.Right - area.Left, area.Bottom - area.Top);
            using (Graphics g = Graphics.FromImage(bitmap))
            {
                nint dc = g.GetHdc();
                try { Check(PrintWindow(host.List, dc, 0), "Popup capture failed"); }
                finally { g.ReleaseHdc(dc); }
            }
            bitmap.Save(Path.Combine(screenshots, "Combo-hover.png"), ImageFormat.Png);
        }

        combo.DroppedDown = false;
        Application.DoEvents();
    }

    private static void Commit()
    {
        using var host = new Host();
        FluentComboBox combo = host.Combo;
        combo.Focus();

        // Zavřený seznam: šipka výběr rovnou potvrdí a fajfka jde s ním.
        SendMessage(combo.Handle, WmKeyDown, VkDown, 0);
        SendMessage(combo.Handle, WmKeyUp, VkDown, 0);
        Application.DoEvents();
        Check(combo.SelectedIndex == 1 && combo.CheckedIndex == 1, "Keyboard selection on a closed list");

        // Otevřený seznam: po potvrzení a zavření patří fajfka nové položce.
        combo.DroppedDown = true;
        Application.DoEvents();
        Check(combo.CheckedIndex == 1, "Open list must check the committed item");
        int row = combo.ItemHeight, y = row * 3 + row / 2;
        SendMessage(host.List, WmMouseMove, 0, (y << 16) | 20);
        Application.DoEvents();
        Check(combo.CheckedIndex == 1, "Pointer took over the check");
        combo.DroppedDown = false;
        Application.DoEvents();
        Check(combo.CheckedIndex == combo.SelectedIndex, "Closed list must check the selected item");
        Check(CheckPixels(combo, combo.SelectedIndex, DrawItemState.None) > 0, "Selected item lost its check after closing");
    }

    /// <summary>Vykreslí položku do bitmapy a spočítá pixely barvy zvýraznění v pruhu fajfky.</summary>
    private static int CheckPixels(FluentComboBox combo, int index, DrawItemState state)
    {
        int gutter = combo.LogicalToDeviceUnits(24);
        using var bitmap = new Bitmap(240, combo.ItemHeight);
        using (Graphics g = Graphics.FromImage(bitmap))
        {
            var args = new DrawItemEventArgs(g, combo.Font, new Rectangle(0, 0, bitmap.Width, bitmap.Height), index, state);
            typeof(ComboBox).GetMethod("OnDrawItem", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(combo, [args]);
        }
        int count = 0;
        for (int x = 0; x < gutter; x++)
            for (int y = 0; y < bitmap.Height; y++)
            {
                Color pixel = bitmap.GetPixel(x, y);
                if (Math.Abs(pixel.R - combo.Accent.R) + Math.Abs(pixel.G - combo.Accent.G) + Math.Abs(pixel.B - combo.Accent.B) < 60) count++;
            }
        return count;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct ComboInfo
    {
        public int Size;
        public Rect Item, Button;
        public int State;
        public nint Combo, Edit, List;
    }

    [DllImport("user32.dll")] private static extern bool GetComboBoxInfo(nint hwnd, ref ComboInfo info);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out Rect rect);
    [DllImport("user32.dll")] private static extern bool PrintWindow(nint hwnd, nint dc, int flags);
    [DllImport("user32.dll")] private static extern nint SendMessage(nint hwnd, int message, nint wParam, nint lParam);
}
