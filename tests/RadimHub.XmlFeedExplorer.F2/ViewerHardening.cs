using System.Text;
using RadimHub.Contracts;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

public static partial class StartupHook
{
    private sealed partial class ViewerJourney
    {
        private const string LongComplete = "  0000123 abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ01234567890123456789012345678901234567890123456789012345  ";

        public async Task VerifyHardening()
        {
            await OpenShell();
            string input = Path.Combine(_root, "ukazka-uplnosti.xml");
            var rows = new StringBuilder("<catalog>");
            rows.Append("<r><code> 000001 </code><name>").Append(LongComplete)
                .Append("</name><empty/><values><v>one</v><v>two</v></values><late>present</late></r>");
            rows.Append("<r><code> 000002 </code><name>").Append('x', 5000)
                .Append("</name><empty/><values><v>one</v><v>two</v></values></r>");
            rows.Append("<r><code> 000003 </code><name>bounded</name><values>");
            for (int index = 0; index < 320; index++) rows.Append("<v>value</v>");
            rows.Append("</values><late>past cutoff</late></r>");
            for (int index = 4; index <= 56; index++) rows.Append($"<r><code>{index:D6}</code><name>Sample {index:D2}</name></r>");
            await File.WriteAllTextAsync(input, rows.Append("</catalog>").ToString());
            Drop(input);
            await Ready();
            await Until(() => Grid(_viewer, "ViewerTable").RowCount == 25, "first hardening page");
            await VerifyCompleteness();
            await VerifyNavigation();
            await VerifyClose(input);
        }

        private async Task VerifyCompleteness()
        {
            var grid = Grid(_viewer, "ViewerTable");
            int Column(string name) => grid.Columns.Cast<DataGridViewColumn>().Single(column => column.HeaderText == name).Index;
            int codes = Column("code"), names = Column("name"), empty = Column("empty"), list = Column("values/v"), late = Column("late");
            string Cell(int col, int row) => (string)grid[col, row].Value!;
            Check(Cell(names, 0).EndsWith("…", StringComparison.Ordinal) && !Cell(names, 0).StartsWith('['), "visual-only clipping");
            Check(Cell(names, 1).StartsWith("[Zkráceno]", StringComparison.Ordinal), "actual clipping clearly visible");
            Check(Cell(list, 1) == "one  [2×]" && Cell(late, 1) == "—", "unrelated clipping doesn't affect a complete list or a missing field");
            Check(Cell(list, 2).StartsWith("[Možná neúplný seznam]", StringComparison.Ordinal) && Cell(list, 2).Contains("[≥"),
                "partial occurrence list has a lower bound");
            Check(Cell(late, 2) == "[Přítomnost neznámá]" && Cell(empty, 0) == "(prázdné)", "unknown, missing, and empty differ");

            IDataObject? clipboard = Clipboard.GetDataObject();
            try
            {
                Check(ClipboardCells((names, 0)) == LongComplete, "complete visually shortened cell copies unmodified");
                Check(ClipboardCells((codes, 0), (names, 0)) == $"\" 000001 \"\t\"{LongComplete}\"", "TSV preserves leading zeros and spaces");
                string truncated = ClipboardCells((names, 1));
                Check(truncated == "[Zkráceno] " + new string('x', 4096), "single-cell truncation warning and preserved prefix");
                string multiple = ClipboardCells((names, 1), (list, 2), (late, 2));
                Check(multiple.Contains("[Zkráceno]") && multiple.Contains("[Možná neúplný seznam]") &&
                    multiple.Contains("[Přítomnost neznámá]"), "mixed TSV preserves individual warnings");
                Check(ClipboardCells((empty, 0)) == "" && ClipboardCells((late, 1)) == "[Chybí]", "empty and missing in clipboard");

                grid.CurrentCell = grid[names, 1];
                Tabs().SelectedIndex = 1;
                var detail = Find<TreeView>(_viewer, "ViewerDetail");
                detail.SelectedNode = detail.Nodes.Cast<TreeNode>().SelectMany(TreeNodes).Single(node => node.Tag is ViewerValue { Limited: true });
                Check(detail.SelectedNode.Text.StartsWith("[Zkráceno]", StringComparison.Ordinal) &&
                    Find<TextBox>(_viewer, "ViewerDetailValue").Text == truncated, "detail never presents the prefix as complete");
                detail.ContextMenuStrip!.Items[0].PerformClick();
                Check(Clipboard.GetText() == truncated, "detail copy contains truncation warning");

                Tabs().SelectedIndex = 0;
                grid.CurrentCell = grid[list, 2];
                Tabs().SelectedIndex = 1;
                Check(detail.Nodes[0].Text.StartsWith("[Možná neúplné]", StringComparison.Ordinal), "bounded detail marks the open element");
            }
            finally
            {
                if (clipboard is null) Clipboard.Clear();
                else Clipboard.SetDataObject(clipboard, copy: true);
            }
            Tabs().SelectedIndex = 0;
            grid.CurrentCell = grid[names, 1];
            shell.SetTheme(HubTheme.Dark);
            await Capture("01-zavreni-a-neuplna-hodnota");
            Passed.Add("Visual and actual truncation, partial lists, empty, missing and unknown fields, single and multi-cell and detail clipboard");

            string ClipboardCells(params (int Col, int Row)[] cells)
            {
                grid.ClearSelection();
                foreach (var (col, row) in cells) grid[col, row].Selected = true;
                grid.ContextMenuStrip!.Items[0].PerformClick();
                return Clipboard.GetText();
            }
        }

        private async Task VerifyNavigation()
        {
            var grid = Grid(_viewer, "ViewerTable");
            grid.CurrentCell = grid[1, 1];
            Check(Ordinal() == "2" && Enabled("ViewerFirst"), "first is enabled from a different row on the first page");
            Task before = Field<Task>(_viewer, "_reading");
            Click(_viewer, "ViewerFirst");
            AssertSelection(1, "000001");
            Check(ReferenceEquals(before, Field<Task>(_viewer, "_reading")) && !Enabled("ViewerFirst"), "first didn't read the cache again");
            Find<TextBox>(_viewer, "ViewerOrdinal").Text = "55";
            Click(_viewer, "ViewerJump");
            await Until(() => Ordinal() == "55" && Equals(grid[0, 0].Value, 51L), "select a row on the last page");
            Check(Enabled("ViewerLast") && !Enabled("ViewerNext"), "last record is independent of next page");
            before = Field<Task>(_viewer, "_reading");
            Click(_viewer, "ViewerLast");
            AssertSelection(56, "000056");
            Check(ReferenceEquals(before, Field<Task>(_viewer, "_reading")) && !Enabled("ViewerLast"), "last didn't read the cache again");

            await OpenSmall("jedna-stranka.xml", "<doc><row>1</row><row>2</row><row>3</row></doc>", 3);
            grid.CurrentCell = grid[0, 1];
            Check(Enabled("ViewerFirst") && Enabled("ViewerLast") && !Enabled("ViewerPrevious") && !Enabled("ViewerNext"), "one page navigation");
            before = Field<Task>(_viewer, "_reading");
            Click(_viewer, "ViewerLast");
            AssertSelection(3, ">3<");
            Click(_viewer, "ViewerFirst");
            AssertSelection(1, ">1<");
            Check(ReferenceEquals(before, Field<Task>(_viewer, "_reading")), "single page reused");

            await OpenSmall("jeden-zaznam.xml", "<doc><row>single</row></doc>", 0);
            var tree = Find<TreeView>(_viewer, "ViewerStructure");
            tree.SelectedNode = tree.Nodes[0].Nodes[0];
            tree.ContextMenuStrip!.Items[0].PerformClick();
            await Until(() => grid.RowCount == 1, "singleton selected manually");
            AssertSelection(1, "single");
            Check(new[] { "ViewerFirst", "ViewerLast", "ViewerPrevious", "ViewerNext" }.All(name => !Enabled(name)), "singleton navigation disabled");
            Passed.Add("First/last on current page without reread, one-page and one-record documents, synchronized row, ordinal, detail and XML");

            void AssertSelection(long target, string xmlValue)
            {
                var selected = grid.CurrentCell?.RowIndex ?? -1;
                Check(selected >= 0 && Equals(grid[0, selected].Value, target) && Ordinal() == target.ToString(), "selected row and ordinal");
                Tabs().SelectedIndex = 1;
                Check(Find<Label>(_viewer, "ViewerDetailLabel").Text.StartsWith($"Výskyt {target} ·", StringComparison.Ordinal), "detail follows selected row");
                Tabs().SelectedIndex = 2;
                Find<ComboBox>(_viewer, "ViewerXmlMode").SelectedIndex = 0;
                Check(Find<RichTextBox>(_viewer, "ViewerXmlText").Text.Contains(xmlValue, StringComparison.Ordinal), "XML follows selected row");
                Tabs().SelectedIndex = 0;
            }
        }

        private async Task VerifyClose(string input)
        {
            Drop(input);
            await Ready();
            await Until(() => Grid(_viewer, "ViewerTable").RowCount == 25, "reopened long fixture");
            Tabs().SelectedIndex = 1;
            Tabs().SelectedIndex = 2;
            Tabs().SelectedIndex = 3;
            Check(Directory.EnumerateFiles(Path.Combine(_moduleRoot, "viewer"), "*.tmp").Count() == 2, "owned cache exists");
            AssertLocked(input);
            await Close();
            using (File.Open(input, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }

            string source = Path.Combine(_root, "pro-snapshot.xml");
            await File.WriteAllTextAsync(source, "<doc><row>snapshot</row></doc>");
            var feed = new Feed(Guid.NewGuid(), "Test uvolnění snapshotu", [new(Guid.NewGuid(), SourceKind.File, source)], []);
            _scheduler.Catalog.ConfigureFeed(feed, new(new(IndexMode.Structural)), null);
            var acquisition = await new FeedAcquirer(_scheduler.Catalog, new(Path.Combine(AppContext.BaseDirectory, "XmlWorker", "RadimHub.XmlWorker.exe")))
                .AcquireAsync(feed.Id);
            await PickSnapshot(0);
            Check((await Ready()).Profile.Hash == acquisition.Hash, "viewer holds chosen snapshot");
            string snapshot = Path.Combine(_moduleRoot, "snapshots", acquisition.Hash + ".xml");
            AssertLocked(snapshot);
            await Close();
            using (File.Open(snapshot, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }

            string pending = await CreateCancellationFixture();
            Drop(pending);
            var open = Field<Task>(_viewer, "_opening");
            await Until(() => Field<WorkerProgress?>(_viewer, "_workerProgress") is { ParsedBytes: > 0 } && !open.IsCompleted,
                "actual worker is analyzing when Close is clicked");
            await Close();
            Check(open.IsCompleted, "close waited for worker and guard disposal");
            using (File.Open(pending, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
            Drop(input);
            Check((await Ready()).SourcePrefix.Contains("000001", StringComparison.Ordinal), "can reopen after cancellation and close");
            await Close();
            Passed.Add("Close loaded document, release snapshot and cache, close during real analysis, prevent late UI results and reopen");

            async Task Close()
            {
                Click(_viewer, "ViewerCloseDocument");
                await Field<Task>(_viewer, "_opening").WaitAsync(TimeSpan.FromSeconds(25));
                await Until(() => Status() == "", "close status clears");
                Check(Current() is null && !Enabled("ViewerCloseDocument") && !Enabled("ViewerCancel") && !Enabled("ViewerJump") &&
                    Find<Label>(_viewer, "ViewerDocument").Text == "Otevřete soubor, zdroj nebo snapshot.", "empty viewer state");
                Check(Ordinal() == "" && Find<ComboBox>(_viewer, "ViewerRecordPath").Items.Count == 0 &&
                    Find<TreeView>(_viewer, "ViewerStructure").Nodes.Count == 0 && Grid(_viewer, "ViewerTable").RowCount == 0 &&
                    Find<TreeView>(_viewer, "ViewerDetail").Nodes.Count == 0 && Find<RichTextBox>(_viewer, "ViewerXmlText").Text == "" &&
                    Find<TextBox>(_viewer, "ViewerStatistics").Text == "Statistiky budou dostupné po dokončení analýzy." &&
                    !Directory.EnumerateFiles(Path.Combine(_moduleRoot, "viewer"), "*.tmp").Any(), "all panes and caches reset");
            }

            static void AssertLocked(string path)
            {
                try
                {
                    using var handle = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                    throw new InvalidOperationException("Expected the active document to hold its file.");
                }
                catch (IOException error) when ((error.HResult & 65535) is 32 or 33) { }
            }
        }

        private bool Enabled(string button) => Find<Button>(_viewer, button).Enabled;

        private async Task OpenSmall(string name, string xml, int count)
        {
            string path = Path.Combine(_root, name);
            await File.WriteAllTextAsync(path, xml);
            Drop(path);
            await Ready();
            await Until(() => Grid(_viewer, "ViewerTable").RowCount == count, "small document rows");
        }
    }
}
