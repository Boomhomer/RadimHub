using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using RadimHub.Mastermind;

/// <summary>Mastermind 0.10.1: defects found in the review of 0.9.3 and 0.10.0.</summary>
internal static class Mastermind0101Tests
{
    private const int TvmGetEditControl = 0x110F, TvmEndEditLabelNow = 0x1116,
        WmKeyDown = 0x0100, WmLButtonDown = 0x0201, WmLButtonUp = 0x0202, WmLButtonDoubleClick = 0x0203;
    private const int Foreign = 0xff00ff;

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint Send(nint window, int message, nint wParam, nint lParam);
    [DllImport("user32.dll", EntryPoint = "PostMessageW")]
    private static extern bool PostMessage(nint window, int message, nint wParam, nint lParam);
    [DllImport("user32.dll", EntryPoint = "SetWindowTextW", CharSet = CharSet.Unicode)]
    private static extern bool SetText(nint window, string text);
    [DllImport("user32.dll", EntryPoint = "GetWindowTextW", CharSet = CharSet.Unicode)]
    private static extern int GetText(nint window, StringBuilder text, int count);

    public static void Register(Action<string, Action> run)
    {
        run("Mastermind 0.10.1: přejmenování v Osnově nezapíše značky, řádky ani neuřízne dlouhý text", OutlineRename);
        run("Mastermind 0.10.1: po přejmenování v Osnově nezůstane otevřená další úprava", RenameLeavesNoEditOpen);
        run("Mastermind 0.10.1: dvojklik v Osnově otevře úpravu a nesbalí větev", DoubleClickKeepsBranchOpen);
        run("Mastermind 0.10.1: nová mapa z větve jde vytvořit ve všech rozloženích", ExtractInEveryLayout);
        run("Mastermind 0.10.1: kopírování, vkládání a duplikace partnerů v Rodokmenu", PartnersCopy);
        run("Mastermind 0.10.1: nové téma ve zobrazené větvi je vždy vidět", NewTopicsStayVisible);
        run("Mastermind 0.10.1: tažení ve zobrazené větvi nekreslí zbytek mapy", DragDrawsOnlyBranch);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception("MM-0101: " + message);
    }

    private static object Private(object target, string field) =>
        target.GetType().GetField(field, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(target)!;

    private static Node At(Workspace ws, Guid id) => ws.Document.Nodes.Single(n => n.Id == id);

    private static void InWorkspace(Action<Workspace> test)
    {
        string root = Path.Combine(Path.GetTempPath(), "rh-mm0101-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            using var ws = new Workspace(root) { Dock = DockStyle.Fill };
            using var form = new Form { ClientSize = new Size(1200, 760), StartPosition = FormStartPosition.Manual, Location = new Point(0, 0) };
            form.Controls.Add(ws);
            form.Show();
            form.Activate();
            Application.DoEvents();
            test(ws);
        }
        finally { Directory.Delete(root, true); }
    }

    /// <summary>Root with the branch A (topic A1) and the branch B.</summary>
    private static Map Small(out Guid a, out Guid a1, out Guid b)
    {
        var map = Map.New();
        map = map.Add(map.RootId, default, out a);
        map = map.Add(a, default, out a1);
        map = map.Add(map.RootId, default, out b);
        return map;
    }

    private static void OutlineRename() => InWorkspace(ws =>
    {
        const string lines = "První řádek\nDruhý řádek";
        string longText = new('d', OutlineView.MaxLabelLength + 1);
        ws.ApplyForTest(Small(out var a, out var a1, out var b)
            .Change([a], n => n with { Text = "Úkol A", Done = false, Priority = 1, Status = "Nové" })
            .Change([a1], n => n with { Text = lines, Priority = 2 })
            .Change([b], n => n with { Text = longText }));
        ws.ToggleOutlineMode(true);
        Application.DoEvents();
        var tree = (TreeView)Private(ws.OutlineControlForTest, "tree");

        nint Edit(Guid id)
        {
            ws.SelectNodesForTest(id);
            ws.OutlineControlForTest.SelectNode(id);
            tree.Focus();
            ws.OutlineControlForTest.BeginEditSelected();
            return Send(tree.Handle, TvmGetEditControl, 0, 0);
        }
        void Commit() { Send(tree.Handle, TvmEndEditLabelNow, 0, 0); Application.DoEvents(); }

        nint box = Edit(a);
        var shown = new StringBuilder(300);
        GetText(box, shown, 300);
        Require(shown.ToString() == "Úkol A", $"The edit box must hold only the text, got '{shown}'");
        Commit();
        Require(At(ws, a).Text == "Úkol A", $"An unchanged rename changed the text to '{At(ws, a).Text}'");
        Require(tree.SelectedNode!.Text == "Úkol A   [Úkol] [P1] [Nové]", $"The outline lost its marks: '{tree.SelectedNode.Text}'");

        SetText(Edit(a), "Nový název");
        Commit();
        Require(At(ws, a).Text == "Nový název", $"The new name was not saved: '{At(ws, a).Text}'");
        Require(tree.SelectedNode!.Text == "Nový název   [Úkol] [P1] [Nové]", $"The renamed topic shows '{tree.SelectedNode.Text}'");
        ws.UndoForTest();
        Require(At(ws, a).Text == "Úkol A", "One Undo must return the old name");

        Edit(a1);
        Commit();
        Require(At(ws, a1).Text == lines, "An unchanged rename flattened a text of two lines");

        Require(Edit(b) == 0, "A text longer than the tree can hand over must not open for editing");
        Require(At(ws, b).Text == longText, "The long text changed");
    });

    private static void RenameLeavesNoEditOpen() => InWorkspace(ws =>
    {
        var map = Small(out var a, out var a1, out var b).Change([a], n => n with { Text = "Téma A" })
            .Change([a1], n => n with { Text = "Podtéma A1" }).Change([b], n => n with { Text = "Téma B" });
        ws.ApplyForTest(map);
        ws.ToggleOutlineMode(true);
        var outline = ws.OutlineControlForTest;
        var tree = (TreeView)Private(outline, "tree");

        void Rename(string what, Guid id, string name, Action<nint> confirm)
        {
            var others = ws.Document.Nodes.Where(n => n.Id != id).ToDictionary(n => n.Id, n => n.Text);
            var items = ws.Document.Nodes.Length;
            ws.SelectNodesForTest(id);
            outline.SelectNode(id);
            tree.Focus();
            Application.DoEvents();
            outline.BeginEditSelected();
            nint box = Send(tree.Handle, TvmGetEditControl, 0, 0);
            Require(box != 0, what + ": the edit did not open");
            SetText(box, name);
            confirm(box);
            // Longer than a double click, after which the control may open an edit by itself.
            var until = DateTime.UtcNow.AddMilliseconds(SystemInformation.DoubleClickTime + 300);
            while (DateTime.UtcNow < until) { Application.DoEvents(); Thread.Sleep(10); }
            Require(Send(tree.Handle, TvmGetEditControl, 0, 0) == 0, what + ": another edit stayed open");
            Require(At(ws, id).Text == name, $"{what}: the name is '{At(ws, id).Text}'");
            Require(ws.Document.Nodes.Length == items && others.All(o => At(ws, o.Key).Text == o.Value), what + ": another topic changed");
        }
        void Enter(nint box) => Send(box, WmKeyDown, (nint)Keys.Enter, 0);

        var item = tree.Nodes[0].Nodes[0];
        Rename("Enter with a subtopic", a, "Nové A", Enter);
        Rename("Enter without subtopics", b, "Nové B", Enter);
        Rename("click elsewhere", a, "Další A", _ => ((Control)Private(outline, "expandBtn")).Focus());
        Require(ReferenceEquals(item, tree.Nodes[0].Nodes[0]), "A rename must not rebuild the items");

        // Here the rename takes the topic out of the view, so the items do have to be rebuilt, only later.
        ws.SetFilter(new MapFilter(Text: "Další", HideNonMatching: true));
        Application.DoEvents();
        Require(outline.VisibleNodeCount == 2, $"The filter shows {outline.VisibleNodeCount} topics");
        Rename("Enter under a filter", a, "Jiné A", Enter);
        Require(outline.VisibleNodeCount == 1, "The renamed topic no longer matches and must leave the outline");
    });

    private static void DoubleClickKeepsBranchOpen() => InWorkspace(ws =>
    {
        ws.ApplyForTest(Small(out var a, out _, out _));
        ws.ToggleOutlineMode(true);
        Application.DoEvents();
        var tree = (TreeView)Private(ws.OutlineControlForTest, "tree");
        var item = tree.Nodes[0].Nodes[0];
        Require(item.IsExpanded, "The branch must start open");
        var p = new Point(item.Bounds.Left + 10, item.Bounds.Top + item.Bounds.Height / 2);
        nint at = (p.Y << 16) | p.X;
        // The answer to the control is checked, not the result: Wine folds the branch even when it is refused.
        bool refused = false, asked = false;
        tree.BeforeCollapse += (_, e) => { asked = true; refused = e.Cancel; };
        foreach (int message in new[] { WmLButtonDown, WmLButtonUp, WmLButtonDoubleClick, WmLButtonUp })
        {
            if (message != WmLButtonUp) PostMessage(tree.Handle, WmLButtonUp, 0, at); // Ends the wait for a drag.
            Send(tree.Handle, message, 1, at);
        }
        Application.DoEvents();
        Require(!asked || refused, "A double click folds the branch");
        Require(Send(tree.Handle, TvmGetEditControl, 0, 0) != 0, "A double click must open the text for editing");
        item.EndEdit(true);
        item.Expand();
        item.Collapse();
        Require(!item.IsExpanded, "Folding must keep working");
        item.Expand();
        Require(item.IsExpanded, "Unfolding must keep working");
    });

    private static void ExtractInEveryLayout()
    {
        foreach (var layout in Enum.GetValues<Structure>())
        {
            var map = Geometry.Switch(Small(out var a, out _, out _), layout);
            map.Validate();
            var position = map.Nodes.Single(n => n.Id == a).Manual;
            BranchExtractor.ExtractToNewMap(map, a, "nova.mmind", out var extracted, out var rest);
            Require(extracted.Nodes.Length == 2 && rest.Nodes.Length == 3, $"{layout}: wrong split {extracted.Nodes.Length} + {rest.Nodes.Length}");
            _ = new Geometry(extracted);
            if (layout is Structure.Free or Structure.Network)
                Require(extracted.Nodes.Single(n => n.Id == extracted.RootId).Manual == position, $"{layout}: the new root lost its position");
        }

        // A partner moved out of the branch must not keep the source map from being saved.
        var family = Small(out var person, out var child, out var other) with { Layout = Structure.FamilyTree };
        family = family.AddPartner(child, out var partner);
        family = family.Attach([partner], other);
        BranchExtractor.ExtractToNewMap(family, person, "nova.mmind", out _, out var left);
        Require(left.Nodes.Single(n => n.Id == partner).PartnerId == null, "The link to a person who left the map must go");
    }

    private static void PartnersCopy()
    {
        var map = Small(out var a, out _, out _) with { Layout = Structure.FamilyTree };
        map = map.AddPartner(a, out var p);
        Node Partner(Map result, Guid[] inserted) => result.Nodes.Single(n => inserted.Contains(n.Id) && n.Text == "Partner");

        var alone = ClipboardContent.Paste(map, ClipboardContent.Copy(map, [p]), map.RootId, out var ids);
        Require(ids.Length == 1 && Partner(alone, ids).PartnerId == null, "A partner copied alone must be a plain person");
        var cut = ClipboardContent.Cut(map, [p], bytes => bytes.Length > 0);
        Require(cut.Nodes.All(n => n.Id != p), "A partner alone must be possible to cut");

        foreach (var (target, where) in new[] { (Map.New(), "another map"), (map, "the same map") })
        {
            var pasted = ClipboardContent.Paste(target, ClipboardContent.Copy(map, [a, p]), target.RootId, out ids);
            var copy = Partner(pasted, ids);
            Require(copy.PartnerId is Guid to && to != a && ids.Contains(to), $"A couple pasted to {where} must stay together");
        }

        var doubled = ClipboardContent.Duplicate(map, [a, p], out ids);
        Require(Partner(doubled, ids).PartnerId is Guid mate && mate != a && ids.Contains(mate), "A duplicated couple must stay together");
        Require(doubled.Nodes.Single(n => n.Id == p).PartnerId == a, "The original couple must not change");
        var second = ClipboardContent.Duplicate(map, [p], out ids);
        Require(Partner(second, ids).PartnerId == a, "A partner duplicated alone stays with the same person");
    }

    private static void NewTopicsStayVisible() => InWorkspace(ws =>
    {
        foreach (var layout in new[] { Structure.Mind, Structure.Free, Structure.Network })
        {
            ws.FocusBranch(null);
            ws.ApplyForTest(Geometry.Switch(Small(out var a, out _, out _), layout));
            ws.FocusBranch(a);
            var canvas = (Control)Private(ws, "canvas");

            void Visible(string what, Action add)
            {
                int before = ws.Document.Nodes.Length;
                ws.SelectNodesForTest(a);
                canvas.Focus();
                add();
                Application.DoEvents();
                Require(ws.Document.Nodes.Length == before + 1, $"{layout}, {what}: no topic was added");
                var node = ws.Document.Nodes[^1];
                Require(((Geometry)Private(ws, "scene")).Boxes.ContainsKey(node.Id), $"{layout}, {what}: the new topic is not visible");
                Require(ws.FocusedBranchId == a, $"{layout}, {what}: the branch is no longer focused");
                canvas.Focus();
            }
            void Key(Keys key)
            {
                Require(canvas.Focused, "The test needs the focus on the canvas");
                object[] args = [default(Message), key];
                typeof(Workspace).GetMethod("ProcessCmdKey", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(ws, args);
            }
            void Add(Guid? parent, Point? at) =>
                typeof(Workspace).GetMethod("Add", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(ws, [parent, at]);

            Visible("Enter on the branch", () => Key(Keys.Enter));
            Visible("Tab on the branch", () => Key(Keys.Tab));
            Visible("free topic", () => Add(null, new Point(300, 200)));
            Visible("main topic", () => Add(ws.Document.RootId, null));

            ws.ToggleOutlineMode(true);
            int count = ws.Document.Nodes.Length;
            ws.OutlineControlForTest.SelectNode(a);
            ((Button)Private(ws.OutlineControlForTest, "addSiblingBtn")).PerformClick();
            Application.DoEvents();
            Require(ws.Document.Nodes.Length == count + 1 && ws.Document.Branches([a]).Contains(ws.Document.Nodes[^1].Id),
                $"{layout}, outline: the new topic is outside the shown branch");
            ws.ToggleOutlineMode(false);
        }

        // Without a focused branch nothing changes: Enter makes a sibling, a free topic stays free.
        ws.FocusBranch(null);
        ws.ApplyForTest(Small(out var first, out _, out _));
        typeof(Workspace).GetMethod("Add", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(ws, [null, (Point?)new Point(300, 200)]);
        Require(ws.Document.Nodes[^1].ParentId == null, "A free topic in the whole map must stay free");
    });

    private static void DragDrawsOnlyBranch() => InWorkspace(ws =>
    {
        foreach (var layout in new[] { Structure.Mind, Structure.Free })
        {
            ws.FocusBranch(null);
            var map = Geometry.Switch(Small(out var a, out var a1, out _), layout);
            var outside = map.Nodes.Select(n => n.Id).Where(id => id != a && id != a1).ToArray();
            ws.ApplyForTest(map.Change(outside, n => n with { InheritStyle = false, Style = n.Style with { Fill = Foreign } }));
            var canvas = (Control)Private(ws, "canvas");
            Require(ForeignPixels(canvas) > 50, $"{layout}: the whole map must show the marked topics");
            ws.FocusBranch(a);
            ws.SelectNodesForTest(a1);
            Application.DoEvents();
            Require(ForeignPixels(canvas) == 0, $"{layout}: the shown branch must hide the rest");

            var view = (Viewport)Private(ws, "view");
            var box = ((Geometry)Private(ws, "scene")).Boxes[a1];
            // The rest of the map lies next to the branch, so it would fall into the window.
            int x = (int)(box.Center.X * view.Scale + view.Origin.X), y = (int)(box.Center.Y * view.Scale + view.Origin.Y);
            // Raised directly: a real WM_MOUSEMOVE reads the state of the physical button.
            void Mouse(string handler, int by) => typeof(Control).GetMethod(handler, BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(canvas, [new MouseEventArgs(MouseButtons.Left, 1, x + by, y + by, 0)]);
            Mouse("OnMouseDown", 0);
            Mouse("OnMouseMove", 20);
            Mouse("OnMouseMove", 30);
            Require(typeof(Workspace).GetField("preview", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(ws) != null, $"{layout}: no drag started");
            int seen = ForeignPixels(canvas);
            Mouse("OnMouseUp", 30);
            Require(seen == 0, $"{layout}: {seen} pixels of the rest of the map are drawn during the drag");
        }
    });

    private static int ForeignPixels(Control canvas)
    {
        using var picture = new Bitmap(canvas.Width, canvas.Height);
        canvas.DrawToBitmap(picture, new Rectangle(Point.Empty, canvas.Size));
        int count = 0;
        for (int y = 0; y < picture.Height; y += 2)
            for (int x = 0; x < picture.Width; x += 2)
                if (picture.GetPixel(x, y) is { R: > 240, G: < 20, B: > 240 }) count++;
        return count;
    }
}
