using System.Reflection;
using System.Runtime.InteropServices;
using Rozcestnik;

/// <summary>
/// Chování lehké karty položky Rozcestníku: klik, tlačítka, tooltipy, čtečka obrazovky
/// a klávesa Nabídka. Karta se testuje samostatně, takže se nic skutečně neotevírá ani nekopíruje.
/// </summary>
internal static class RozcestnikCardTests
{
    private const int WmMouseMove = 0x0200;
    private const int WmLButtonDown = 0x0201;
    private const int WmLButtonUp = 0x0202;
    private const int WmRButtonDown = 0x0204;
    private const int WmRButtonUp = 0x0205;

    public static void Register(Action<string, Action> run)
    {
        run("UI: item card clicks open, buttons copy and show the menu", Clicks);
        run("UI: item card tooltips, metadata and accessibility parts", ToolTipsAndAccessibility);
        run("UI: menu key opens the menu of the keyboard-selected item", MenuKey);
    }

    private static void Check(bool condition, string message = "Check failed")
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private sealed class Host : IDisposable
    {
        public Host(ItemCardLayout layout, ItemIconType icon = ItemIconType.Folder)
        {
            Item = LinkItem.Create("Smyšlená položka", @"C:\Smyšlená\cesta\k\velmi\dlouhé\složce\pro\test", "a", icon, "blue");
            // Nejvyšší okno: WinForms vyvolá Click jen tehdy, když je karta pod bodem kliknutí (WindowFromPoint).
            Window = new Form { ClientSize = new Size(900, 300), ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(40, 40) };
            Card = new ItemCard(layout, Item, "Práce", Item.Path, ToolTip) { Width = 600, Location = new Point(10, 10) };
            Card.OpenRequested += (_, _) => Opened++;
            Card.CopyRequested += (_, _) => Copied++;
            Card.MenuRequested += (_, _) => Menus++;
            Window.Controls.Add(Card);
            Window.Show();
            // R2 (RN-04): TopMost nastavené před zobrazením Windows u okna procesu na pozadí nemusí použít (bez WS_EX_TOPMOST
            // leželo okno pod maximalizovaným oknem jiné aplikace a Click se nevyvolal). Po zobrazení ho nastaví SetWindowPos.
            Window.TopMost = true;
            Application.DoEvents();
        }

        public LinkItem Item { get; }
        public Form Window { get; }
        public ItemCard Card { get; }
        public ToolTip ToolTip { get; } = new();
        public int Opened { get; private set; }
        public int Copied { get; private set; }
        public int Menus { get; private set; }

        public void Dispose()
        {
            Window.Dispose();
            ToolTip.Dispose();
        }
    }

    private static Point Center(Rectangle rectangle) =>
        new(rectangle.Left + rectangle.Width / 2, rectangle.Top + rectangle.Height / 2);

    private static void Send(Control control, int message, Point point, int keys = 0, bool pump = true)
    {
        SendMessage(control.Handle, message, (IntPtr)keys, (IntPtr)((point.Y << 16) | (point.X & 0xFFFF)));
        if (pump) Application.DoEvents();
    }

    // Bez zpracování fronty: skutečný kurzor je jinde a WM_MOUSELEAVE by stav najetí hned zrušil.
    private static void Move(Control control, Point point) => Send(control, WmMouseMove, point, pump: false);

    private static void LeftClick(Control control, Point down, Point? up = null)
    {
        Send(control, WmLButtonDown, down, 1);
        Send(control, WmLButtonUp, up ?? down);
    }

    private static void Clicks()
    {
        foreach (ItemCardLayout layout in Enum.GetValues<ItemCardLayout>())
        {
            using var host = new Host(layout);
            ItemCard card = host.Card;
            Rectangle copy = card.CopyBounds;
            Point menu = new(card.MenuAnchor.X + 5, card.MenuAnchor.Y - 5);
            Point body = new(card.Width / 2, card.Height - 4);

            Check(card.HitTest(Center(copy)) == ItemCardPart.Copy, $"{layout}: copy hit test");
            Check(card.HitTest(menu) == ItemCardPart.Menu, $"{layout}: menu hit test");
            Check(card.HitTest(body) is ItemCardPart.Body or ItemCardPart.Path or ItemCardPart.Name, $"{layout}: body hit test");

            // Předpoklad testu, ne jeho výsledek: v bodě kliknutí musí být na obrazovce karta, jinak WinForms Click nevyvolá.
            string before = UnderPoint(card, body);
            Check(before == "the card", $"{layout}: test environment – the click point is covered by {before}");
            LeftClick(card, body);
            Check(host.Opened == 1 && host.Copied == 0 && host.Menus == 0,
                $"{layout}: body click must open once (opened {host.Opened}; at the point after: {UnderPoint(card, body)})");

            LeftClick(card, Center(copy));
            Check(host.Opened == 1 && host.Copied == 1, $"{layout}: copy button must copy and not open");

            int favorites = 0, locations = 0;
            card.FavoriteRequested += (_, _) => favorites++;
            card.LocationRequested += (_, _) => locations++;
            int first = card.ShowsMetadata ? 1 : 0;
            var star = card.AccessibilityObject.GetChild(first)!;
            Check(star.Role == AccessibleRole.CheckButton && star.Name!.Contains("oblíbených"), "Favorite accessible name");
            LeftClick(card, card.PointToClient(Center(star.Bounds)));
            LeftClick(card, card.PointToClient(Center(card.AccessibilityObject.GetChild(first + 1)!.Bounds)));
            Check(favorites == 1 && locations == 1 && host.Opened == 1 && host.Copied == 1, $"{layout}: action isolation");

            LeftClick(card, menu);
            Check(host.Opened == 1 && host.Menus == 1, $"{layout}: menu button must show the menu and not open");

            // Stisk na tlačítku a uvolnění mimo něj nic neprovede, stejně jako u samostatného tlačítka.
            LeftClick(card, Center(copy), body);
            Check(host.Opened == 1 && host.Copied == 1, $"{layout}: release outside the button must do nothing");

            Send(card, WmRButtonDown, Center(copy), 2);
            Send(card, WmRButtonUp, Center(copy));
            Check(host.Copied == 1 && host.Opened == 1, $"{layout}: right click on the button must not copy or open");
        }
    }

    private static void ToolTipsAndAccessibility()
    {
        using (var host = new Host(ItemCardLayout.Tile))
        {
            ItemCard card = host.Card;
            int hovers = 0;
            card.HoverChanged += (_, _) => hovers++;
            Move(card, Center(card.CopyBounds));
            Check(card.IsHovered && hovers >= 1, "Mouse move must hover the card");
            Check(host.ToolTip.GetToolTip(card) == ItemCard.CopyToolTip, "Copy tooltip missing");
            card.CopyFeedback = true;
            Check(host.ToolTip.GetToolTip(card) == ItemCard.CopiedToolTip, "Copied tooltip missing");
            card.CopyFeedback = false;
            Check(card.GetToolTip(ItemCardPart.Path) == host.Item.Path, "Long tile path tooltip missing");
            Check(card.GetToolTip(ItemCardPart.Metadata) == ItemCard.MetadataLoadingToolTip, "Loading metadata tooltip missing");
            Check(card.MetadataText == FolderMetadataFormatter.LoadingText, "Metadata starts loading");

            card.SetFolderMetadata("3 podsložky", "Podrobnosti");
            Check(card.MetadataText == "3 podsložky" && card.GetToolTip(ItemCardPart.Metadata) == "Podrobnosti", "Metadata update");

            AccessibleObject accessible = card.AccessibilityObject;
            Check(accessible.Name == host.Item.Name && accessible.Role == AccessibleRole.ListItem, "Card accessible name");
            Check(accessible.GetChildCount() == 5, "Folder tile exposes metadata, favorite, location, copy and menu");
            Check(accessible.GetChild(0)!.Name == $"Metadata složky {host.Item.Name}" && accessible.GetChild(0)!.Value == "3 podsložky", "Metadata accessible text");
            Check(accessible.GetChild(3)!.Name == $"Kopírovat cestu položky {host.Item.Name}" && accessible.GetChild(3)!.Role == AccessibleRole.PushButton, "Copy accessible button");
            Check(accessible.GetChild(4)!.Name == $"Nabídka položky {host.Item.Name}", "Menu accessible button");
            Check(accessible.GetChild(3)!.Bounds.Size == card.CopyBounds.Size, "Copy accessible bounds");
            accessible.GetChild(3)!.DoDefaultAction();
            accessible.GetChild(4)!.DoDefaultAction();
            Check(host.Copied == 1 && host.Menus == 1 && host.Opened == 0, "Accessible default actions");

            Move(card, new Point(card.Width / 2, card.Height - 4));
            Check(host.ToolTip.GetToolTip(card) == string.Empty, "Plain body has no tooltip");
        }

        using (var host = new Host(ItemCardLayout.Condensed))
        {
            ItemCard card = host.Card;
            Check(!card.ShowsMetadata && card.AccessibilityObject.GetChildCount() == 4, "Condensed card shows metadata only in the tooltip");
            Check(card.GetToolTip(ItemCardPart.Name) == host.Item.Path + "\n" + FolderMetadataFormatter.LoadingText, "Condensed loading tooltip");
            card.SetFolderMetadata("3 podsložky", "Podrobnosti");
            Check(card.GetToolTip(ItemCardPart.Name) == host.Item.Path + "\nPodrobnosti", "Condensed metadata tooltip");
            Check(card.GetToolTip(ItemCardPart.Group) == "Práce" && card.GetToolTip(ItemCardPart.Icon) == host.Item.Path, "Condensed group and icon tooltips");
        }

        using (var host = new Host(ItemCardLayout.List, ItemIconType.File))
        {
            Check(host.Card.AccessibilityObject.GetChildCount() == 4, "File card has no metadata part");
            Check(host.Card.GetToolTip(ItemCardPart.Path) == host.Item.Path, "List path tooltip");
        }
    }

    private static void MenuKey()
    {
        string directory = Path.Combine(Path.GetTempPath(), "Rozcestnik-card-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var store = new LinkStore(Path.Combine(directory, "links.json"));
            StoreLoadResult result = store.LoadOrCreate();
            AppData data = result.Data!;
            data.Links = [
                LinkItem.Create("První", "https://example.invalid/a", data.Groups[0].Id, ItemIconType.File, "blue"),
                LinkItem.Create("Druhá", "https://example.invalid/b", data.Groups[0].Id, ItemIconType.File, "green")];
            data.Links.ForEach(item => item.Favorite = true);
            data.Normalize();
            Check(store.TrySave(data, out _), "Seed save failed");
            using var provider = new FolderMetadataProvider((_, _) => FolderMetadata.Unavailable, TimeProvider.System, _ => false);
            using var window = new Form { ClientSize = new Size(1000, 700), ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Location = new Point(40, 40) };
            var form = new Form1(store, result, provider, systemIntegration: false) { Dock = DockStyle.Fill };
            window.Controls.Add(form);
            window.Show();
            Application.DoEvents();

            MethodInfo processKey = typeof(Form1).GetMethod("ProcessCmdKey", BindingFlags.Instance | BindingFlags.NonPublic)!;
            bool Press(Keys keys) => (bool)processKey.Invoke(form, [new Message(), keys])!;

            Check(!Press(Keys.Apps), "Menu key without a keyboard selection must pass through");
            typeof(Form1).GetMethod("MoveItemSelection", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(form, [1]);
            Check(Press(Keys.Apps), "Menu key must open the selected item menu");
            Check(CloseOpenMenus() == 1, "Menu key did not show the item menu");
            Check(Press(Keys.Shift | Keys.F10), "Shift+F10 must open the selected item menu");
            Check(CloseOpenMenus() == 1, "Shift+F10 did not show the item menu");
            window.Close();
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>Zavře nabídky otevřené tímto vláknem, bez posílání kláves jiným oknům.</summary>
    private static int CloseOpenMenus()
    {
        Application.DoEvents();
        var menus = new List<ContextMenuStrip>();
        EnumThreadWindows(GetCurrentThreadId(), (handle, _) =>
        {
            if (Control.FromHandle(handle) is ContextMenuStrip { Visible: true } menu) menus.Add(menu);
            return true;
        }, IntPtr.Zero);
        foreach (ContextMenuStrip menu in menus) menu.Close();
        Application.DoEvents();
        return menus.Count;
    }

    private delegate bool EnumWindowsProc(IntPtr handle, IntPtr parameter);

    /// <summary>R2 diagnostics: which window the screen has at the click point (WinForms raises Click only for the card).</summary>
    private static string UnderPoint(Control control, Point point)
    {
        IntPtr hit = WindowFromPoint(control.PointToScreen(point));
        if (hit == control.Handle) return "the card";
        var name = new System.Text.StringBuilder(256);
        _ = GetClassName(hit, name, name.Capacity);
        _ = GetWindowThreadProcessId(hit, out uint process);
        string owner;
        try { owner = System.Diagnostics.Process.GetProcessById((int)process).ProcessName; }
        catch (ArgumentException) { owner = "?"; }
        return $"0x{hit:X} {name} of {owner} ({process})";
    }

    [DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(Point point);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder name, int capacity);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumThreadWindows(uint threadId, EnumWindowsProc callback, IntPtr parameter);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();
}
