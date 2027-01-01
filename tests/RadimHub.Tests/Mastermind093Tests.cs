using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using RadimHub.Mastermind;
using SkiaSharp;

internal static class Mastermind093Tests
{
    [DllImport("user32.dll")]
    private static extern bool PrintWindow(nint hwnd, nint hdc, uint flags);

    private static void Require(bool cond, string msg)
    {
        if (!cond) throw new Exception("MM-093: " + msg);
    }

    private static Map BuildLargeMap(int branches, int perBranch, out Guid firstBranchId, out Guid targetLeafId)
    {
        var map = MapTheme.Executive.Apply(Map.New());
        map = map.Change([map.RootId], n => n with { Text = "Velký projekt 2027" });
        firstBranchId = Guid.Empty;
        targetLeafId = Guid.Empty;
        string[] statuses = ["Nový", "Rozpracováno", "Hotovo", "Blokováno"];
        string[] tags = ["Backend", "UI", "Dokumentace", "Testy"];

        for (int b = 0; b < branches; b++)
        {
            map = map.Add(map.RootId, default, out var bid).Change([bid], n => n with
            {
                Text = $"Etapa {b + 1}",
                Status = statuses[b % statuses.Length],
                Priority = (b % 5) + 1
            });
            if (b == 0) firstBranchId = bid;
            for (int k = 0; k < perBranch; k++)
            {
                int idx = b * perBranch + k;
                map = map.Add(bid, default, out var kid).Change([kid], n => n with
                {
                    Text = $"Úkol {b + 1}.{k + 1}",
                    Status = statuses[idx % statuses.Length],
                    Priority = (idx % 5) + 1,
                    Done = idx % 3 == 0 ? true : (idx % 3 == 1 ? false : null),
                    Tags = [new NodeTag(tags[idx % tags.Length], 0x2563eb)]
                });
                if (b == 0 && k == 1) targetLeafId = kid;
            }
        }
        return map;
    }

    public static void RunFilterAndFocusBranch()
    {
        // 200-node map (10 branches x 20 children = 211 nodes)
        var big = BuildLargeMap(10, 20, out var branch0, out _);
        Require(big.Nodes.Length == 211, $"Expected 211 nodes, got {big.Nodes.Length}");

        // 1. Focus branch projection (non-destructive)
        var sw = Stopwatch.StartNew();
        var focused = BranchView.Project(big, branch0, null, out _);
        var focusedGeom = new Geometry(focused);
        sw.Stop();
        Require(focused.RootId == branch0, "Focused projection must promote branch root");
        Require(focused.Nodes.Length == 21, $"Expected 21 nodes in focused branch, got {focused.Nodes.Length}");
        Require(big.Nodes.Length == 211 && big.RootId != branch0, "Original map must remain untouched");
        Require(focusedGeom.Boxes.Count == 21 && sw.ElapsedMilliseconds < 1000, $"Focused layout slow: {sw.ElapsedMilliseconds} ms");

        // Returning to full map restores all 211 nodes
        var restored = BranchView.Project(big, null, null, out _);
        Require(restored.Nodes.Length == 211 && restored.RootId == big.RootId, "Exiting focus branch must restore full map");

        // 2. Multi-criteria filter (Status + Tag + Priority + Done)
        var f = new MapFilter(Status: "Rozpracováno", Tag: "UI", Priority: 2, Done: false, HideNonMatching: true);
        sw.Restart();
        var filtered = BranchView.Project(big, null, f, out var res);
        var filteredGeom = new Geometry(filtered);
        sw.Stop();
        Require(res != null && res.MatchCount > 0 && res.MatchCount < 50, $"Unexpected filter match count: {res?.MatchCount}");
        Require(filtered.Nodes.Length == res!.VisibleWithAncestors.Count, "Hidden filter projection must keep only matching nodes + ancestors");
        Require(filteredGeom.Boxes.ContainsKey(big.RootId), "Root must remain visible in filtered view");
        foreach (var mid in res.Matches)
        {
            var n = big.Nodes.Single(x => x.Id == mid);
            Require(n.Status == "Rozpracováno" && n.Tags.Any(t => t.Name == "UI") && n.Priority == 2 && n.Done == false,
                "Matched node violated filter criteria");
        }
        Require(sw.ElapsedMilliseconds < 1000, $"Filter+Geometry on 200+ nodes too slow: {sw.ElapsedMilliseconds} ms");

        // Dim mode (HideNonMatching = false) keeps all nodes in projection
        var fDim = f with { HideNonMatching = false };
        var dimmedProj = BranchView.Project(big, null, fDim, out var dimRes);
        Require(dimmedProj.Nodes.Length == 211 && dimRes!.MatchCount == res.MatchCount,
            "Dim filter must keep all nodes while reporting identical match set");
    }

    public static void RunExtractLinkAndBack()
    {
        string root = Path.Combine(Path.GetTempPath(), "rh-mm093-nav-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            using var ws = new Workspace(root);
            var map = MapTheme.NordicPro.Apply(Map.New());
            map = map.Change([map.RootId], n => n with { Text = "Hlavní mapa" });
            map = map.Add(map.RootId, default, out var branchA).Change([branchA], n => n with
            {
                Text = "Výzkum a vývoj",
                Note = "Poznámka větve",
                Status = "Aktivní",
                Tags = [new NodeTag("R&D", 0x16a34a)]
            });
            map = map.Add(branchA, default, out var sub1).Change([sub1], n => n with { Text = "Prototyp 1", Priority = 1 });
            map = map.Add(branchA, default, out var sub2).Change([sub2], n => n with { Text = "Ověření", Done = true });
            map = map with { Relations = [new Relation(sub1, sub2) { Label = "Navazuje" }] };
            map = map.Add(map.RootId, default, out var branchB).Change([branchB], n => n with { Text = "Provoz" });
            ws.ApplyForTest(map);
            ws.SelectNodesForTest(branchA);

            Guid origDocId = ws.Document.DocumentId;
            Guid origSheetId = ws.Document.SheetId;

            // 1. Extract branchA into new managed map
            Require(ws.ExtractBranchToNewMap(branchA, "vyzkum-a-vyvoj.mmind"), "ExtractBranchToNewMap must succeed");
            Require(ws.Sessions.Count == 2, $"Expected 2 open sessions after extract, got {ws.Sessions.Count}");
            Require(ws.Document.DocumentId != origDocId, "Active session should be the newly extracted map");
            Require(ws.Document.Nodes.Length == 3 && ws.Document.Relations.Length == 1,
                $"Extracted map should contain 3 nodes and 1 internal relation (got {ws.Document.Nodes.Length} nodes, {ws.Document.Relations.Length} rels)");
            Require(ws.Document.Nodes.Single(n => n.Id == ws.Document.RootId).Note == "Poznámka větve",
                "Extracted root node must preserve note/metadata");

            // 2. Navigate Back returns to the original map & branchA
            Require(ws.CanNavigateBack, "Navigation Back should be enabled after extracting branch");
            Require(ws.NavigateBack(), "NavigateBack must succeed");
            Require(ws.Document.DocumentId == origDocId && ws.Document.SheetId == origSheetId,
                "NavigateBack did not return to original document");
            var linkedBranch = ws.Document.Nodes.Single(n => n.Id == branchA);
            Require(ws.Document.Nodes.Length == 3, $"Original map should have 3 nodes after extract (got {ws.Document.Nodes.Length})");
            Require(linkedBranch.InternalLink is { Kind: InternalLinkKind.Document, DocumentLocator: "vyzkum-a-vyvoj.mmind" },
                "Original branch node must contain InternalLink to extracted map");

            // 3. Direct link badge hit-test & click opens extracted map again, and Back returns again
            var geom = new Geometry(ws.Document);
            var box = geom.Boxes[branchA];
            Renderer.GetNodeLinkHitRects(box, out var ilRect, out _);
            Require(ilRect is SKRect r && r.Width > 10f && r.Height > 10f, "InternalLink badge hit rect missing on node");

            Require(ws.NavigateInternalLink(linkedBranch.InternalLink!), "Following internal link to extracted map failed");
            Require(ws.Document.DocumentId != origDocId, "Following internal link should activate extracted map");
            Require(ws.CanNavigateBack && ws.NavigateBack(), "Second NavigateBack failed");
            Require(ws.Document.DocumentId == origDocId, "Second NavigateBack did not return to original map");

            // 4. Single Undo on original map restores all extracted subnodes & removes link
            ws.UndoForTest();
            Require(ws.Document.Nodes.Length == 5 && ws.Document.Nodes.Single(n => n.Id == branchA).InternalLink == null,
                "Single Undo on original map must restore removed branch children and clear link");

            // 5. Intra-document Sheet/Node jump + Back
            var withSheet2 = ws.Document.AddSheet("Druhý list");
            Guid sheet2Id = withSheet2.SheetId;
            Guid sheet2Root = withSheet2.RootId;
            withSheet2 = withSheet2.OpenSheet(origSheetId);
            ws.ApplyForTest(withSheet2);
            Require(ws.NavigateInternalLink(new InternalLink(InternalLinkKind.Node, TargetSheetId: sheet2Id, TargetNodeId: sheet2Root, Label: "List 2")),
                "Intra-document node link navigation failed");
            Require(ws.Document.SheetId == sheet2Id, "Did not switch to target sheet");
            Require(ws.NavigateBack() && ws.Document.SheetId == origSheetId, "NavigateBack failed for intra-document jump");
        }
        finally { Directory.Delete(root, true); }
    }

    public static void RunOutlineAndUiScreenshots(string? shotDir)
    {
        string root = Path.Combine(Path.GetTempPath(), "rh-mm093-ui-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            using var ws = new Workspace(root);
            var map = BuildLargeMap(4, 3, out var branch0, out var leaf0);
            map = map.Change([branch0], n => n with
            {
                InternalLink = new InternalLink(InternalLinkKind.Node, TargetSheetId: map.SheetId, TargetNodeId: leaf0, Label: "Detail úkolu")
            });
            ws.ApplyForTest(map);

            // Toggle Outline mode & verify synchronization
            ws.ToggleOutlineMode(true);
            Require(ws.OutlineModeActive, "Outline mode should be active");
            Require(ws.OutlineControlForTest.VisibleNodeCount == map.Nodes.Length,
                $"Outline should list all {map.Nodes.Length} nodes, got {ws.OutlineControlForTest.VisibleNodeCount}");

            // Focus branch works inside outline too
            ws.FocusBranch(branch0);
            Require(ws.FocusedBranchId == branch0 && ws.OutlineControlForTest.VisibleNodeCount == 4,
                $"Outline in focused branch should show 4 nodes, got {ws.OutlineControlForTest.VisibleNodeCount}");
            ws.FocusBranch(null);
            Require(ws.OutlineControlForTest.VisibleNodeCount == map.Nodes.Length, "Exiting focus branch should restore outline count");

            // Visual screenshots in light, dark and narrow window
            if (shotDir != null)
            {
                string absShots = Path.GetFullPath(shotDir);
                Directory.CreateDirectory(absShots);
                using var host = new Form
                {
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(-32000, -32000),
                    ShowInTaskbar = false,
                    ClientSize = new Size(1280, 760)
                };
                ws.Dock = DockStyle.Fill;
                host.Controls.Add(ws);

                // 1. Outline mode (light)
                ws.Theme(false);
                CaptureForm(host, Path.Combine(absShots, "093-outline-light.png"));

                // 2. Outline mode (dark)
                ws.Theme(true);
                CaptureForm(host, Path.Combine(absShots, "093-outline-dark.png"));

                // 3. Map with Filter bar + Focus Branch banner (light)
                ws.ToggleOutlineMode(false);
                ws.Theme(false);
                ws.ToggleFilterBar(true);
                ws.SetFilter(new MapFilter(Status: "Rozpracováno", HideNonMatching: false));
                ws.FocusBranch(branch0);
                CaptureForm(host, Path.Combine(absShots, "093-filter-focus-light.png"));

                // 4. Map with Filter bar (dark, compact window 960x640)
                ws.FocusBranch(null);
                ws.Theme(true);
                host.ClientSize = new Size(960, 640);
                CaptureForm(host, Path.Combine(absShots, "093-filter-dark-small.png"));
            }
        }
        finally { Directory.Delete(root, true); }
    }

    private static void CaptureForm(Form form, string path)
    {
        form.Show();
        form.PerformLayout();
        Application.DoEvents();
        form.Invalidate(true);
        form.Update();
        Application.DoEvents();
        using var bmp = new Bitmap(Math.Max(1, form.Width), Math.Max(1, form.Height));
        using (var g = Graphics.FromImage(bmp))
        {
            nint dc = g.GetHdc();
            try { PrintWindow(form.Handle, dc, 2); }
            finally { g.ReleaseHdc(dc); }
        }
        bmp.Save(path, ImageFormat.Png);
    }
}
