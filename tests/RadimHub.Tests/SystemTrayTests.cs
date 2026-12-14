using System.Drawing.Imaging;
using System.Reflection;
using RadimHub.Core;
using RadimHub.Shell.UI;

internal static partial class RadimNexusTests
{
    private static void TrayNavigation(string? screenshots)
    {
        foreach (bool dark in new[] { false, true })
        {
            using var shell = new HomeShell(new(), dark, dark ? new Size(900, 640) : new Size(1280, 860));
            var form = shell.Form;
            var icon = form.TrayIcon;
            var menu = icon.ContextMenuStrip!;
            Check(icon.Visible && icon.Icon != null && menu.Items.Count == 5, "Tray missing");
            if (screenshots != null)
            {
                Directory.CreateDirectory(screenshots);
                menu.Show(form, new Point(120, 120)); UiEvents();
                using var shot = new Bitmap(menu.Width, menu.Height);
                menu.DrawToBitmap(shot, menu.ClientRectangle);
                shot.Save(Path.Combine(screenshots, dark ? "menu-dark.png" : "menu-light.png"), ImageFormat.Png);
                menu.Close();
            }
            form.OpenModule("Rozcestnik"); UiEvents();
            var screen = Descendants(form).OfType<Rozcestnik.Form1>().Single();
            var localIcon = (NotifyIcon)typeof(Rozcestnik.Form1).GetField("_trayIcon", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(screen)!;
            Check(!localIcon.Visible, "Second tray icon");
            form.WindowState = FormWindowState.Minimized; UiEvents();
            Check(form.Visible, "Pathfinder intercepted minimize");
            menu.Items[0].PerformClick(); UiEvents();
            Check(form.Visible && form.WindowState == FormWindowState.Normal, "Normal restore");
            form.WindowState = FormWindowState.Maximized; UiEvents();
            form.WindowState = FormWindowState.Minimized; UiEvents();
            form.Hide();
            typeof(NotifyIcon).GetMethod("OnMouseDoubleClick", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(icon, [new MouseEventArgs(MouseButtons.Left, 2, 0, 0, 0)]);
            UiEvents();
            Check(form.Visible && form.WindowState == FormWindowState.Maximized, "Double click restore");
            menu.Items[2].PerformClick(); UiEvents();
            Check(form.ActiveView == HubHeader.SettingsId, "Settings");
            form.Hide();
            SendMessage(screen.Handle, Rozcestnik.GlobalHotKey.MessageId, Rozcestnik.GlobalHotKey.Identifier, 0);
            UiEvents();
            Check(form.Visible && form.ActiveView == "Rozcestnik" && screen.ContainsFocus, "Pathfinder hotkey");
            bool details = false;
            form.BeginInvoke(() =>
            {
                var dialog = Application.OpenForms.Cast<Form>().FirstOrDefault(f => f.Modal);
                details = dialog != null && Descendants(dialog).Any(c => c.Name == "StatusDetailsText");
                dialog?.Close();
            });
            menu.Items[1].PerformClick();
            Check(details, "Task details");
            menu.Items[4].PerformClick();
            Pump(() => form.IsDisposed);
            Check(menu.IsDisposed && !icon.Visible, "Tray not disposed");
        }
    }
}
