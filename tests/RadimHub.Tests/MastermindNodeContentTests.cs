using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RadimHub.Mastermind;

internal static class MastermindNodeContentTests
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("MM-NC: " + message);
    }

    private static void CheckThrows<TException>(Action action, string message) where TException : Exception
    {
        try { action(); }
        catch (TException) { return; }
        throw new InvalidOperationException("MM-NC: Expected " + typeof(TException).Name + " – " + message);
    }

    private static string Sha256File(string path)
    {
        using var fs = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(fs));
    }

    public static void RunBlock01()
    {
        // 1. Model, validation, Czech formatting & type conversion
        var map = Map.New();
        map = map.Add(map.RootId, default, out var childId);
        map = map.Add(map.RootId, default, out var targetParentId);

        NodeTag[] tags = [new("Priorita", 0xd9383a), new("Výzkum", null), new("Čeština ěščřžýáíé", 0x06796f)];
        CustomField[] fields =
        [
            new("Vlastník", CustomFieldType.Text, "Radim Novák"),
            new("Rozpočet", CustomFieldType.Number, "12500.5"),
            new("Termín", CustomFieldType.Date, "2026-12-19"),
            new("Schváleno", CustomFieldType.Boolean, "true"),
            new("Prázdné číslo", CustomFieldType.Number, "")
        ];

        map = map.Change([childId], n => n with
        {
            Text = "Hlavní úkol",
            Subtitle = "Podrobný podtitulek projektu",
            Tags = tags,
            Status = "Probíhá",
            Done = false, // Separate from Status
            Progress = 0, // 0% must be distinct from null
            Fields = fields
        });
        map.Validate();

        var child = map.Nodes.Single(n => n.Id == childId);
        Check(child.Progress == 0 && child.Progress.HasValue, "0% must be distinct from null");
        Check(child.Done == false && child.Status == "Probíhá", "Status and checkbox Done must remain independent");
        Check(fields[1].FormatDisplay(CultureInfo.GetCultureInfo("cs-CZ")) == "12500,5", "Czech number formatting failed");
        Check(fields[2].FormatDisplay(CultureInfo.GetCultureInfo("cs-CZ")) == "19. 12. 2026", "Czech date formatting failed");
        Check(fields[3].FormatDisplay(CultureInfo.GetCultureInfo("cs-CZ")) == "Ano", "Czech boolean formatting failed");
        Check(fields[4].FormatDisplay(CultureInfo.GetCultureInfo("cs-CZ")) == "—", "Empty custom field display failed");

        // Type conversion safety (no silent data loss)
        Check(CustomField.TryConvertStoredValue(CustomFieldType.Number, CustomFieldType.Text, "42.5", out var asText) && asText == "42,5",
            "Number->Text conversion failed");
        Check(!CustomField.TryConvertStoredValue(CustomFieldType.Text, CustomFieldType.Date, "Není datum", out _),
            "Invalid Text->Date conversion must fail instead of silently clearing");

        // Validation rejections (no silent normalization on load/validate)
        CheckThrows<InvalidDataException>(() => map.Change([childId], n => n with { Progress = -1 }).Validate(), "Negative progress");
        CheckThrows<InvalidDataException>(() => map.Change([childId], n => n with { Progress = 101 }).Validate(), "Progress > 100");
        CheckThrows<InvalidDataException>(() => map.Change([childId], n => n with { Subtitle = "Řádek1\nŘádek2" }).Validate(), "Control char in subtitle");
        CheckThrows<InvalidDataException>(() => map.Change([childId], n => n with { Tags = [new("A"), new("a")] }).Validate(), "Duplicate tags");
        CheckThrows<InvalidDataException>(() => map.Change([childId], n => n with { Tags = [new("  ")] }).Validate(), "Blank tag");
        CheckThrows<InvalidDataException>(() => map.Change([childId], n => n with { Tags = [new("A", 0x1000000)] }).Validate(), "Out-of-range tag color");
        CheckThrows<InvalidDataException>(() => map.Change([childId], n => n with { Fields = [new("D", CustomFieldType.Date, "2026-12-19T10:00:00Z")] }).Validate(), "Date with time/tz");
        CheckThrows<InvalidDataException>(() => map.Change([childId], n => n with { Fields = [new("N", CustomFieldType.Number, "12,5")] }).Validate(), "Non-invariant comma in stored number");
        CheckThrows<InvalidDataException>(() => map.Change([childId], n => n with { Fields = [new("B", CustomFieldType.Boolean, "ano")] }).Validate(), "Non-canonical boolean");
        CheckThrows<InvalidDataException>(() => map.Change([childId], n => n with { Fields = [new("X", CustomFieldType.Text, "1"), new("x", CustomFieldType.Text, "2")] }).Validate(), "Duplicate field names");

        // 2. Search across subtitle, tags, status and custom fields
        Check(map.Find("Podrobný podtitulek").Any(h => h.Node.Id == childId), "Find by subtitle failed");
        Check(map.Find("Výzkum").Any(h => h.Node.Id == childId), "Find by tag failed");
        Check(map.Find("Probíhá").Any(h => h.Node.Id == childId), "Find by status failed");
        Check(map.Find("Radim Novák").Any(h => h.Node.Id == childId), "Find by text field failed");
        Check(map.Find("19. 12. 2026").Any(h => h.Node.Id == childId), "Find by Czech formatted date failed");
        Check(map.Find("12500,5").Any(h => h.Node.Id == childId), "Find by Czech formatted number failed");

        // 3. Survival across Attach, Structure switch, Undo/Redo, Copy/Paste/Duplicate
        var history = new History(map);
        history.Apply(history.Current.Attach([childId], targetParentId));
        var moved = history.Current.Nodes.Single(n => n.Id == childId);
        Check(moved.ParentId == targetParentId && moved.Subtitle == "Podrobný podtitulek projektu"
            && moved.Tags.Length == 3 && moved.Progress == 0 && moved.Fields.Length == 5, "Attach lost node content");

        foreach (var layout in Enum.GetValues<Structure>())
        {
            var switched = Geometry.Switch(history.Current, layout);
            var n = switched.Nodes.Single(x => x.Id == childId);
            Check(n.Subtitle == "Podrobný podtitulek projektu" && n.Fields.Length == 5 && n.Progress == 0,
                $"Switch to {layout} lost node content");
        }

        history.Apply(history.Current.Change([childId], n => n with { Progress = 100, Status = "Hotovo" }));
        Check(history.Current.Nodes.Single(n => n.Id == childId).Progress == 100, "Progress update failed");
        history.Undo();
        Check(history.Current.Nodes.Single(n => n.Id == childId).Progress == 0, "Undo progress failed");
        history.Redo();
        Check(history.Current.Nodes.Single(n => n.Id == childId).Progress == 100, "Redo progress failed");

        var copied = ClipboardContent.Copy(history.Current, [childId]);
        var pasted = ClipboardContent.Paste(history.Current, copied, map.RootId, out var pastedIds);
        var pNode = pasted.Nodes.Single(n => n.Id == pastedIds[0]);
        Check(pNode.Subtitle == "Podrobný podtitulek projektu" && pNode.Tags.Length == 3 && pNode.Progress == 100 && pNode.Fields.Length == 5,
            "Copy/Paste lost node content");

        var duplicated = ClipboardContent.Duplicate(history.Current, [childId], out var dupIds);
        var dNode = duplicated.Nodes.Single(n => n.Id == dupIds[0]);
        Check(dNode.Subtitle == "Podrobný podtitulek projektu" && dNode.Tags.Length == 3 && dNode.Status == "Hotovo" && dNode.Fields.Length == 5,
            "Duplicate lost node content");

        // 4. Save/load v5 round-trip + v99 rejection without touching file + authentic 0.4.0 rejects v5
        string tempDir = Path.Combine(Path.GetTempPath(), "radimhub-mmnc-01-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            string v5Path = Path.Combine(tempDir, "sample-v5.mmind");
            MapFile.Write(v5Path, history.Current, null);
            var loaded = MapFile.Read(v5Path, out _);
            Check(loaded.Version == MapFile.CurrentVersion, $"Saved version must be {MapFile.CurrentVersion}");
            var ln = loaded.Map.Nodes.Single(n => n.Id == childId);
            Check(ln.Subtitle == "Podrobný podtitulek projektu" && ln.Tags.SequenceEqual(tags)
                && ln.Status == "Hotovo" && ln.Progress == 100 && ln.Fields.SequenceEqual(fields),
                "v5 round-trip mismatch");

            // Future schema v99 rejected without changing file SHA-256
            string v99Path = Path.Combine(tempDir, "future-v99.mmind");
            using (var srcZip = ZipFile.OpenRead(v5Path))
            using (var dstZip = ZipFile.Open(v99Path, ZipArchiveMode.Create))
            {
                foreach (var entry in srcZip.Entries)
                {
                    using var inp = entry.Open();
                    using var outp = dstZip.CreateEntry(entry.FullName).Open();
                    if (entry.FullName == "map.json")
                    {
                        using var r = new StreamReader(inp);
                        using var w = new StreamWriter(outp, new UTF8Encoding(false));
                        w.Write(r.ReadToEnd().Replace($"\"version\":{MapFile.CurrentVersion}", "\"version\":99"));
                    }
                    else inp.CopyTo(outp);
                }
            }
            string hashBefore = Sha256File(v99Path);
            CheckThrows<InvalidDataException>(() => MapFile.Read(v99Path, out _), "v99 must be rejected");
            Check(Sha256File(v99Path) == hashBefore, "Rejected v99 file was modified");

            // Authentic 0.4.0 baseline rejects v5 without changing file SHA-256
            VerifyAuthentic040RejectsV5(v5Path);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }

        Console.WriteLine("PASS: MM-NC-01 subtitle, tags, status, progress, custom fields, search, v5 round-trip and 0.4.0 rejection");
    }

    public static void RunBlock02()
    {
        // 1. RichNote model with Czech multi-paragraph text, bold/italic/underline and bullets
        var rich = new RichNote([
            new NoteParagraph([
                new NoteRun("Úvodní ", Bold: true),
                new NoteRun("kurzíva ", Italic: true),
                new NoteRun("podtrženo", Underline: true)
            ], Bullet: false),
            new NoteParagraph([new NoteRun("První odrážka – žluťoučký kůň", Bold: true, Italic: true)], Bullet: true),
            new NoteParagraph([new NoteRun("Druhá odrážka – úpěl ďábelské ódy")], Bullet: true)
        ]);
        Check(rich.Valid && rich.HasFormatting, "RichNote must be valid and report formatting");
        string plain = rich.ToPlainText();
        Check(plain.Contains("Úvodní kurzíva podtrženo") && plain.Contains("• První odrážka – žluťoučký kůň"),
            "Plain-text projection mismatch");

        // 2. Live RichNoteEditor round-trip (load + extract without RTF injection)
        using (var editor = new RichNoteEditor())
        {
            editor.CreateControl();
            editor.LoadNote(plain, rich);
            editor.ExtractNote(out var extractedPlain, out var extractedRich);
            Check(extractedRich != null && extractedRich.Equals(rich) && extractedPlain == plain,
                "RichNoteEditor round-trip failed for formatted Czech note");

            // Legacy plain text containing raw RTF / HTML-like payloads must stay literal text
            string hostileLiteral = @"{\rtf1\ansi {\object\objemb malicious} <script>alert(1)</script>}";
            editor.LoadNote(hostileLiteral, null);
            editor.ExtractNote(out var litPlain, out var litRich);
            Check(litRich == null && litPlain == hostileLiteral,
                "Legacy plain text with RTF/HTML tokens was altered or interpreted");
        }

        // 3. Save/load v5, recovery draft, cross-map Copy/Paste, search without format tokens
        var map = Map.New();
        map = map.Add(map.RootId, default, out var noteNodeId);
        map = map.Change([noteNodeId], n => n with { Text = "Poznámkový uzel", Note = plain, RichNote = rich });
        map.Validate();

        Check(map.Find("žluťoučký").Any(h => h.Node.Id == noteNodeId), "Search must match rich note content");
        Check(!map.Find("underline").Any() && !map.Find("paragraphs").Any(), "Search must not match formatting tokens");

        // Validation rejects mismatched plain/rich or invalid control chars
        CheckThrows<InvalidDataException>(() => map.Change([noteNodeId], n => n with { Note = "Jiný text" }).Validate(),
            "Mismatched Note vs RichNote must fail validation");
        CheckThrows<InvalidDataException>(() =>
            map.Change([noteNodeId], n => n with
            {
                RichNote = new RichNote([new NoteParagraph([new NoteRun("bad\nrun")])]),
                Note = "bad\nrun"
            }).Validate(), "Newline inside NoteRun must fail validation");

        // Copy/Paste into another map preserves RichNote losslessly
        var targetMap = Map.New();
        var copied = ClipboardContent.Copy(map, [noteNodeId]);
        var pasted = ClipboardContent.Paste(targetMap, copied, targetMap.RootId, out var inserted);
        var pastedNode = pasted.Nodes.Single(n => n.Id == inserted[0]);
        Check(Equals(pastedNode.RichNote, rich) && pastedNode.Note == plain,
            "Cross-map Copy/Paste lost RichNote formatting");

        // Save/load + recovery draft round-trip
        string tempDir = Path.Combine(Path.GetTempPath(), "radimhub-mmnc-02-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            string filePath = Path.Combine(tempDir, "rich-notes.mmind");
            var src = MapFile.Write(filePath, map, null);
            var reloaded = MapFile.Read(filePath, out _);
            var rn = reloaded.Map.Nodes.Single(n => n.Id == noteNodeId);
            Check(Equals(rn.RichNote, rich) && rn.Note == plain, "v5 save/load lost RichNote");

            string draftPath = Path.Combine(tempDir, "recovery.mmind");
            MapFile.Write(draftPath, map, null, original: src);
            var recovered = MapFile.Read(draftPath, out _, recovery: true);
            var recNode = recovered.Map.Nodes.Single(n => n.Id == noteNodeId);
            Check(Equals(recNode.RichNote, rich) && recNode.Note == plain, "Recovery draft lost RichNote");
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }

        Console.WriteLine("PASS: MM-NC-02 formatted notes, RichNoteEditor round-trip, legacy literal safety, recovery and cross-map copy");
    }

    public static void RunBlock03()
    {
        // 1. Links between nodes, sheets, rename survival, delete + undo recovery, no silent name swap
        var map = Map.New();
        map = map.Add(map.RootId, default, out var branchId);
        map = map.Add(branchId, default, out var hiddenTargetId);
        map = map.Add(map.RootId, default, out var sourceNodeId);
        map = map.Change([branchId], n => n with { Text = "Větev", Folded = true })
            .Change([hiddenTargetId], n => n with { Text = "Cíl A" })
            .Change([sourceNodeId], n => n with
            {
                Text = "Zdroj",
                Link = "https://example.com", // Existing web link stays separate
                InternalLink = new InternalLink(InternalLinkKind.Node, TargetSheetId: map.SheetId, TargetNodeId: hiddenTargetId, Label: "Cíl A")
            });

        // Add second sheet with target node
        var sheet1Id = map.SheetId;
        map = map.AddSheet("List 2");
        var sheet2Id = map.SheetId;
        map = map.Add(map.RootId, default, out var sheet2NodeId);
        map = map.Change([sheet2NodeId], n => n with { Text = "Téma na listu 2" });
        map = map.OpenSheet(sheet1Id);
        map = map.Add(map.RootId, default, out var crossSheetSrcId);
        map = map.Change([crossSheetSrcId], n => n with
        {
            Text = "Odkaz na list 2",
            InternalLink = new InternalLink(InternalLinkKind.Node, TargetSheetId: sheet2Id, TargetNodeId: sheet2NodeId, Label: "Téma na listu 2")
        });

        // Rename target node -> link still resolves by stable GUID
        map = map.Change([hiddenTargetId], n => n with { Text = "Přejmenovaný cíl" });
        var resolved = InternalLinkResolver.FindNode(map, map.Nodes.Single(n => n.Id == sourceNodeId).InternalLink!);
        Check(resolved is { } r1 && r1.Node.Id == hiddenTargetId && r1.Node.Text == "Přejmenovaný cíl",
            "Rename broke internal link resolution");

        // Delete target & add decoy with same original name -> must NOT silently resolve to decoy; Undo restores link
        var history = new History(map);
        history.Apply(history.Current.Delete([hiddenTargetId]));
        history.Apply(history.Current.Add(map.RootId, default, out var decoyId));
        history.Apply(history.Current.Change([decoyId], n => n with { Text = "Cíl A" }));
        var missingLink = history.Current.Nodes.Single(n => n.Id == sourceNodeId).InternalLink!;
        Check(missingLink.TargetNodeId == hiddenTargetId, "Original TargetNodeId must be preserved when target is deleted");
        Check(InternalLinkResolver.FindNode(history.Current, missingLink) == null,
            "Deleted target must not silently bind to same-named decoy node");
        history.Undo();
        history.Undo();
        history.Undo();
        Check(InternalLinkResolver.FindNode(history.Current, history.Current.Nodes.Single(n => n.Id == sourceNodeId).InternalLink!)?.Node.Id == hiddenTargetId,
            "Undo did not restore internal link target");

        // 2. Copy/Paste & Duplicate remapping
        // Copy subtree [branchId, hiddenTargetId] + add internal link from branchId -> hiddenTargetId AND from branchId -> sourceNodeId (outside)
        var remapMap = history.Current.Change([branchId], n => n with
        {
            InternalLink = new InternalLink(InternalLinkKind.Node, TargetSheetId: sheet1Id, TargetNodeId: hiddenTargetId, Label: "Dovnitř")
        }).Change([hiddenTargetId], n => n with
        {
            InternalLink = new InternalLink(InternalLinkKind.Node, TargetSheetId: sheet1Id, TargetNodeId: sourceNodeId, Label: "Ven")
        });

        var dup = ClipboardContent.Duplicate(remapMap, [branchId], out var dupTops);
        var dupBranch = dup.Nodes.Single(n => n.Id == dupTops[0]);
        var dupChild = dup.Nodes.Single(n => n.ParentId == dupBranch.Id);
        Check(dupBranch.InternalLink?.TargetNodeId == dupChild.Id, "Duplicate did not remap internal link inside copied subtree");
        Check(dupChild.InternalLink?.TargetNodeId == sourceNodeId, "Duplicate did not preserve external in-document link");

        var otherDoc = Map.New();
        var frag = ClipboardContent.Copy(remapMap, [branchId]);
        var pastedOther = ClipboardContent.Paste(otherDoc, frag, otherDoc.RootId, out var pastedTops);
        var pastedBranch = pastedOther.Nodes.Single(n => n.Id == pastedTops[0]);
        var pastedChild = pastedOther.Nodes.Single(n => n.ParentId == pastedBranch.Id);
        Check(pastedBranch.InternalLink?.TargetNodeId == pastedChild.Id && pastedBranch.InternalLink.TargetSheetId == otherDoc.SheetId,
            "Cross-doc paste did not remap intra-subtree internal link");
        Check(pastedChild.InternalLink?.TargetNodeId == sourceNodeId
            && InternalLinkResolver.FindNode(pastedOther, pastedChild.InternalLink!) == null,
            "Out-of-scope link in another doc must remain unresolved rather than binding to wrong node");

        // 3. Live Workspace navigation: intra-sheet unfold, cross-sheet, cross-document & DocumentId mismatch rejection
        string tempDir = Path.Combine(Path.GetTempPath(), "radimhub-mmnc-03-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            string docBPath = Path.Combine(tempDir, "doc-b.mmind");
            var docB = Map.New();
            docB = docB.Add(docB.RootId, default, out var docBNodeId);
            docB = docB.Change([docBNodeId], n => n with { Text = "Cíl v dokumentu B" });
            MapFile.Write(docBPath, docB, null);

            var docA = history.Current;
            docA = docA.Add(docA.RootId, default, out var extLinkNodeId);
            var extLink = new InternalLink(InternalLinkKind.Document,
                TargetDocumentId: docB.DocumentId, TargetSheetId: docB.SheetId, TargetNodeId: docBNodeId,
                DocumentLocator: docBPath, Label: "Dokument B");
            docA = docA.Change([extLinkNodeId], n => n with { Text = "Odkaz na Doc B", InternalLink = extLink });
            string docAPath = Path.Combine(tempDir, "doc-a.mmind");
            MapFile.Write(docAPath, docA, null);

            using var ws = new Workspace(tempDir);
            ws.CreateControl();
            ws.LoadMap(docA, null, false);

            // Navigate to folded node -> unfolds ancestor and selects target
            Check(ws.NavigateInternalLink(ws.Document.Nodes.Single(n => n.Id == sourceNodeId).InternalLink!, silent: true),
                "Intra-sheet navigation failed");
            Check(!ws.Document.Nodes.Single(n => n.Id == branchId).Folded, "Folded ancestor was not unfolded on navigation");

            // Navigate across sheets
            Check(ws.NavigateInternalLink(ws.Document.Nodes.Single(n => n.Id == crossSheetSrcId).InternalLink!, silent: true),
                "Cross-sheet navigation failed");
            Check(ws.Document.SheetId == sheet2Id, "Did not switch to target sheet 2");

            // Navigate to Document B (clean state -> no save prompt)
            ws.LoadMap(docA, null, false);
            Check(ws.NavigateInternalLink(extLink, silent: true), "Cross-document navigation failed");
            Check(ws.Document.DocumentId == docB.DocumentId, "Did not load target Document B");

            // Overwrite docBPath with a DIFFERENT DocumentId -> navigation must reject without silent swap
            var impostor = Map.New();
            File.Delete(docBPath);
            MapFile.Write(docBPath, impostor, null);
            ws.LoadMap(docA, null, false);
            Check(!ws.NavigateInternalLink(extLink, silent: true), "Mismatched DocumentId must be rejected");
            Check(ws.Document.DocumentId == docA.DocumentId, "Original document context must remain intact after rejected navigation");
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }

        Console.WriteLine("PASS: MM-NC-03 internal links (node, sheet, document, unfold, rename, delete/undo, remap, identity check)");
    }

    public static void RunBlock04()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), "radimhub-mmnc-04-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            // 1. Create fixtures on disk, attach, then modify/delete originals -> map stays intact
            string txtSrc = Path.Combine(tempDir, "zprava.txt");
            string pdfSrc = Path.Combine(tempDir, "smlouva.pdf");
            string binSrc = Path.Combine(tempDir, "payload-1mib.bin");
            byte[] txtBytes = Encoding.UTF8.GetBytes("Český dokument přílohy – ěščřžýáíé.\n");
            byte[] pdfBytes = Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj<<>>endobj\n%%EOF\n");
            byte[] binBytes = new byte[1024 * 1024];
            new Random(42).NextBytes(binBytes);
            File.WriteAllBytes(txtSrc, txtBytes);
            File.WriteAllBytes(pdfSrc, pdfBytes);
            File.WriteAllBytes(binSrc, binBytes);

            var attTxt = AttachmentRules.FromFile(txtSrc);
            var attPdf = AttachmentRules.FromFile(pdfSrc);
            var attBin = AttachmentRules.FromFile(binSrc);
            // Deduplicated reference to the same bytes on a second node with a different display name
            var attBinDup = AttachmentRules.FromBytes("kopie-payload.bin", binBytes);
            Check(attBin.Sha256 == attBinDup.Sha256 && attBin.Id != attBinDup.Id && attBin.Name != attBinDup.Name,
                "Deduplicated attachments must share SHA-256 while keeping distinct Id and Name");

            // Mutate and delete original disk fixtures AFTER embedding
            File.WriteAllText(txtSrc, "ZMĚNĚNO NA DISKU");
            File.Delete(pdfSrc);
            File.Delete(binSrc);

            var map = Map.New();
            map = map.Add(map.RootId, default, out var nodeA);
            map = map.Add(map.RootId, default, out var nodeB);
            map = map.Change([nodeA], n => n with { Text = "Uzel A", Attachments = [attTxt, attPdf, attBin] })
                .Change([nodeB], n => n with { Text = "Uzel B", Attachments = [attBinDup] });
            map.Validate();

            string mapPath = Path.Combine(tempDir, "with-attachments.mmind");
            var src = MapFile.Write(mapPath, map, null);
            Check(new FileInfo(mapPath).Length < 10_000_000, "Map with attachments must stay well below 10 MB");

            // Verify ZIP contains only 3 unique attachment blobs (deduplicated)
            using (var zip = ZipFile.OpenRead(mapPath))
            {
                var attEntries = zip.Entries.Where(e => e.FullName.StartsWith("attachments/", StringComparison.Ordinal)).ToArray();
                Check(attEntries.Length == 3, $"Expected 3 deduplicated attachment entries, got {attEntries.Length}");
            }

            // Reopen map, extract attachments and verify SHA-256 byte-for-byte
            var reloaded = MapFile.Read(mapPath, out _);
            var loadedA = reloaded.Map.Nodes.Single(n => n.Id == nodeA);
            string extractDir = Path.Combine(tempDir, "extracted");
            Directory.CreateDirectory(extractDir);
            foreach (var att in loadedA.Attachments)
            {
                string outFile = Path.Combine(extractDir, att.Name);
                AttachmentRules.ExportToFile(att, outFile, overwrite: false);
                Check(Sha256File(outFile).ToLowerInvariant() == att.Sha256, $"Extracted SHA-256 mismatch for {att.Name}");
                // Collision protection when overwrite=false
                CheckThrows<IOException>(() => AttachmentRules.ExportToFile(att, outFile, overwrite: false),
                    "Export without overwrite must refuse colliding file");
            }
            Check(File.ReadAllBytes(Path.Combine(extractDir, "zprava.txt")).SequenceEqual(txtBytes),
                "Mutating original disk file must not affect embedded attachment bytes");

            // 2. Delete nodeA -> shared blob on nodeB stays intact; Undo restores nodeA + attachments
            var history = new History(reloaded.Map);
            history.Apply(history.Current.Delete([nodeA]));
            string afterDelPath = Path.Combine(tempDir, "after-del.mmind");
            MapFile.Write(afterDelPath, history.Current, null);
            var afterDel = MapFile.Read(afterDelPath, out _);
            var remainingB = afterDel.Map.Nodes.Single(n => n.Id == nodeB);
            Check(remainingB.Attachments.Length == 1 && remainingB.Attachments[0].Bytes!.SequenceEqual(binBytes),
                "Deleting nodeA broke shared attachment blob on nodeB");
            history.Undo();
            Check(history.Current.Nodes.Single(n => n.Id == nodeA).Attachments.Length == 3,
                "Undo did not restore nodeA attachments");

            // 3. Cross-map ClipboardBytes Copy/Paste + Recovery draft preserve attachments
            var frag = ClipboardContent.Copy(reloaded.Map, [nodeA]);
            byte[] clipBytes = MapFile.ClipboardBytes(frag);
            using var clipMs = new MemoryStream(clipBytes);
            var clipMap = MapFile.Read(clipMs).Map;
            var otherMap = Map.New();
            var pasted = ClipboardContent.Paste(otherMap, clipMap, otherMap.RootId, out var pastedIds);
            var pastedNode = pasted.Nodes.Single(n => n.Id == pastedIds[0]);
            Check(pastedNode.Attachments.Length == 3 && pastedNode.Attachments[2].Bytes!.SequenceEqual(binBytes),
                "Cross-map clipboard transfer lost attachment bytes");

            string draftPath = Path.Combine(tempDir, "recovery.mmind");
            MapFile.Write(draftPath, reloaded.Map, null, original: src);
            var recovered = MapFile.Read(draftPath, out _, recovery: true);
            Check(recovered.Map.Nodes.Single(n => n.Id == nodeA).Attachments[2].Bytes!.SequenceEqual(binBytes),
                "Recovery draft lost attachment bytes");

            // 4. Security & limit rejections
            // Over 4 MiB single attachment rejected
            CheckThrows<InvalidDataException>(() => AttachmentRules.FromBytes("too-big.bin", new byte[AttachmentRef.MaxSingleBytes + 1]),
                "Single attachment > 4 MiB must be rejected");
            // Over 8 MiB unique total rejected
            byte[] b3a = new byte[3 * 1024 * 1024]; b3a[0] = 1;
            byte[] b3b = new byte[3 * 1024 * 1024]; b3b[0] = 2;
            byte[] b3c = new byte[3 * 1024 * 1024]; b3c[0] = 3;
            var overTotal = Map.New();
            overTotal = overTotal.Change([overTotal.RootId], n => n with
            {
                Attachments = [AttachmentRules.FromBytes("a.bin", b3a), AttachmentRules.FromBytes("b.bin", b3b), AttachmentRules.FromBytes("c.bin", b3c)]
            });
            CheckThrows<InvalidDataException>(() => overTotal.Validate(), "Unique attachments > 8 MiB must be rejected");

            // Export filename sanitization (reserved Windows names, path traversal, ADS)
            Check(AttachmentRules.SanitizeExportFileName("CON.txt") == "file_CON.txt", "Reserved name not sanitized");
            Check(!AttachmentRules.SanitizeExportFileName("../../evil:ads.txt").Contains(".."), "Traversal not sanitized");
            Check(!AttachmentRules.SanitizeExportFileName("a:b.bin").Contains(':'), "ADS colon not sanitized");

            // Corrupt attachment byte (SHA-256 mismatch) rejected without modifying original
            string corruptPath = Path.Combine(tempDir, "corrupt-att.mmind");
            using (var srcZip = ZipFile.OpenRead(mapPath))
            using (var dstZip = ZipFile.Open(corruptPath, ZipArchiveMode.Create))
            {
                foreach (var entry in srcZip.Entries)
                {
                    using var inp = entry.Open();
                    using var outp = dstZip.CreateEntry(entry.FullName, CompressionLevel.NoCompression).Open();
                    if (entry.FullName == $"attachments/{attTxt.Sha256}")
                    {
                        byte[] tampered = (byte[])txtBytes.Clone();
                        tampered[0] ^= 0xff;
                        outp.Write(tampered);
                    }
                    else inp.CopyTo(outp);
                }
            }
            string corruptShaBefore = Sha256File(corruptPath);
            CheckThrows<InvalidDataException>(() => MapFile.Read(corruptPath, out _), "Tampered attachment must fail SHA-256 check");
            Check(Sha256File(corruptPath) == corruptShaBefore, "Rejected corrupt file was modified");

            // Zip-slip / path traversal entry rejected
            string slipPath = Path.Combine(tempDir, "zip-slip.mmind");
            using (var srcZip = ZipFile.OpenRead(mapPath))
            using (var dstZip = ZipFile.Open(slipPath, ZipArchiveMode.Create))
            {
                foreach (var entry in srcZip.Entries)
                {
                    using var inp = entry.Open();
                    using var outp = dstZip.CreateEntry(entry.FullName).Open();
                    inp.CopyTo(outp);
                }
                using var evil = dstZip.CreateEntry("attachments/../../evil.txt").Open();
                evil.Write("evil"u8);
            }
            CheckThrows<InvalidDataException>(() => MapFile.Read(slipPath, out _), "Zip-slip entry must be rejected");

            // 5. Real Backup V2 capture & clean-profile restore with SHA-256 verification
            BackupLab.MastermindAttachmentsRoundTrip(Path.Combine(tempDir, "backup-v2"));
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }

        Console.WriteLine("PASS: MM-NC-04 embedded attachments (1 MiB, dedup, undo, clipboard, recovery, security, Backup V2 SHA-256)");
    }

    public static void RunBlock05()
    {
        // 1. Plain legacy node in Standard mode keeps zero extra card height
        var plainMap = Map.New();
        var plainGeom = new Geometry(plainMap);
        Check(plainGeom.Boxes[plainMap.RootId].Card.BottomExtraHeight == 0f,
            "Plain node in Standard mode must have zero extra bottom height");

        // 2. Build a rich map with subtitle, overflowing tags, status, progress (0%, 65%, 100%), overflowing fields, attachments, internal link
        var map = Map.New();
        map = map.Change([map.RootId], n => n with
        {
            Text = "Projekt RadimNexus 0.5",
            Subtitle = "Plánování etapy Node Content",
            Status = "Probíhá",
            Progress = 65,
            Tags = [new("Priorita", 0xd9383a), new("UX", 0x2563eb), new("Data", 0x06796f), new("Bezpečnost", 0x8841aa), new("Testy", null)],
            Fields =
            [
                new("Vlastník", CustomFieldType.Text, "Radim"),
                new("Rozpočet", CustomFieldType.Number, "25000.5"),
                new("Termín", CustomFieldType.Date, "2026-12-19"),
                new("Schváleno", CustomFieldType.Boolean, "true"),
                new("Fáze", CustomFieldType.Text, "MM-NC-05"),
                new("Riziko", CustomFieldType.Text, "Nízké"),
                new("Poznámka pole", CustomFieldType.Text, "Sedmé pole pro ověření přetečení")
            ],
            Attachments = [AttachmentRules.FromBytes("zadani.txt", Encoding.UTF8.GetBytes("Obsah zadání"))]
        });

        var branchIds = new List<Guid>();
        for (int i = 0; i < 4; i++)
        {
            map = map.Add(map.RootId, default, out var bid);
            branchIds.Add(bid);
            map = map.Change([bid], n => n with
            {
                Text = $"Větev {i + 1} · žluťoučký kůň",
                Subtitle = "Podtitulek větve",
                Status = i == 0 ? "Nezahájeno" : i == 3 ? "Hotovo" : "Probíhá",
                Progress = i == 0 ? 0 : i == 3 ? 100 : 50,
                Tags = [new("Štítek A", 0x385ac9), new("Štítek B", 0x06796f)],
                Fields = [new("Kód", CustomFieldType.Text, $"NC-0{i + 1}"), new("Hotovo", CustomFieldType.Boolean, i == 3 ? "true" : "false")]
            });
            for (int j = 0; j < 2; j++)
            {
                map = map.Add(bid, default, out var cid);
                map = map.Change([cid], n => n with
                {
                    Text = $"Podtéma {i + 1}.{j + 1}",
                    Subtitle = "Krátký popis kroku",
                    Progress = j == 0 ? 25 : 80
                });
            }
        }
        // Add internal link on branch 0 -> branch 3
        map = map.Change([branchIds[0]], n => n with
        {
            InternalLink = new InternalLink(InternalLinkKind.Node, TargetSheetId: map.SheetId, TargetNodeId: branchIds[3], Label: "Větev 4")
        });

        // Verify ViewMode changes geometry without losing data + Undo/Redo + per-sheet persistence
        var history = new History(map);
        var gStd = new Geometry(history.Current);
        history.Apply(history.Current with { ViewMode = ViewMode.Compact });
        var gCmp = new Geometry(history.Current);
        history.Apply(history.Current with { ViewMode = ViewMode.Expanded });
        var gExp = new Geometry(history.Current);

        float hCmp = gCmp.Boxes[map.RootId].Bounds.Height;
        float hStd = gStd.Boxes[map.RootId].Bounds.Height;
        float hExp = gExp.Boxes[map.RootId].Bounds.Height;
        Check(hCmp < hStd && hStd < hExp, $"Expected Compact ({hCmp}) < Standard ({hStd}) < Expanded ({hExp})");
        Check(gStd.Boxes[map.RootId].Card.TagPills.Any(p => p.Text == "+2"), "Standard mode must indicate tag overflow (+2)");
        Check(gExp.Boxes[map.RootId].Card.FieldsOverflowText != null, "Expanded mode must indicate custom field overflow");
        Check(history.Current.Nodes.Single(n => n.Id == map.RootId).Fields.Length == 7, "Switching ViewMode must not lose data");

        history.Undo();
        Check(history.Current.ViewMode == ViewMode.Compact, "Undo ViewMode failed");
        history.Redo();
        Check(history.Current.ViewMode == ViewMode.Expanded, "Redo ViewMode failed");

        // Verify all automatic structures + mixed branch have zero node overlaps in all 3 view modes
        Structure[] autoStructures = [Structure.Mind, Structure.Tree, Structure.Organization, Structure.Timeline, Structure.Ishikawa, Structure.Radial];
        foreach (var layout in autoStructures)
        {
            var layoutMap = Geometry.Switch(map, layout);
            foreach (var mode in new[] { ViewMode.Compact, ViewMode.Standard, ViewMode.Expanded })
            {
                var geom = new Geometry(layoutMap with { ViewMode = mode });
                var boxes = geom.Boxes.Values.ToArray();
                for (int a = 0; a < boxes.Length; a++)
                {
                    for (int b = a + 1; b < boxes.Length; b++)
                    {
                        Check(!boxes[a].Bounds.IntersectsWith(boxes[b].Bounds),
                            $"Overlap detected in {layout}/{mode} between '{boxes[a].Node.Text}' and '{boxes[b].Node.Text}'");
                    }
                }
            }
        }
        // Mixed branch structure in Expanded mode
        var mixedMap = Geometry.Switch(map, Structure.Mind)
            .Change([branchIds[0]], n => n with { BranchLayout = Structure.Organization })
            .Change([branchIds[1]], n => n with { BranchLayout = Structure.Tree }) with { ViewMode = ViewMode.Expanded };
        var mixedGeom = new Geometry(mixedMap);
        var mBoxes = mixedGeom.Boxes.Values.ToArray();
        for (int a = 0; a < mBoxes.Length; a++)
            for (int b = a + 1; b < mBoxes.Length; b++)
                Check(!mBoxes[a].Bounds.IntersectsWith(mBoxes[b].Bounds),
                    $"Overlap detected in Mixed/Expanded between '{mBoxes[a].Node.Text}' and '{mBoxes[b].Node.Text}'");

        // Verify PNG & PDF export in all 3 modes + per-sheet ViewMode round-trip in v5
        string tempDir = Path.Combine(Path.GetTempPath(), "radimhub-mmnc-05-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var twoSheet = (map with { ViewMode = ViewMode.Expanded }).AddSheet("Kompaktní list") with { ViewMode = ViewMode.Compact };
            string mmPath = Path.Combine(tempDir, "viewmodes.mmind");
            MapFile.Write(mmPath, twoSheet, null);
            var reread = MapFile.Read(mmPath, out _);
            Check(reread.Map.ViewMode == ViewMode.Compact && reread.Map.Others[0].ViewMode == ViewMode.Expanded,
                "Per-sheet ViewMode round-trip failed");

            foreach (var mode in new[] { ViewMode.Compact, ViewMode.Standard, ViewMode.Expanded })
            {
                string png = Path.Combine(tempDir, $"export-{mode}.png");
                string pdf = Path.Combine(tempDir, $"export-{mode}.pdf");
                Export.Write(map with { ViewMode = mode }, png, pdf: false);
                Export.Write(map with { ViewMode = mode }, pdf, pdf: true);
                Check(new FileInfo(png).Length > 1000 && new FileInfo(pdf).Length > 1000, $"Export failed for {mode}");
            }
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }

        Console.WriteLine("PASS: MM-NC-05 view modes (Compact/Standard/Expanded), unified geometry across all structures, zero overlaps, PNG/PDF export");
    }

    public static void RunReviewRegressions()
    {
        // --- NC-R01: Validation order & explicit null resilience in v1-v4 and v5 documents ---
        string tempDir = Path.Combine(Path.GetTempPath(), "radimhub-mmnc-rv-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        try
        {
            var baseMap = Map.New();
            string v5Base = Path.Combine(tempDir, "base-v5.mmind");
            MapFile.Write(v5Base, baseMap, null);

            void AssertCorruptRejected(string name, Func<string, string> mutateJson)
            {
                string badPath = Path.Combine(tempDir, name + ".mmind");
                using (var srcZip = ZipFile.OpenRead(v5Base))
                using (var dstZip = ZipFile.Open(badPath, ZipArchiveMode.Create))
                {
                    foreach (var entry in srcZip.Entries)
                    {
                        using var inp = entry.Open();
                        using var outp = dstZip.CreateEntry(entry.FullName).Open();
                        if (entry.FullName == "map.json")
                        {
                            using var r = new StreamReader(inp);
                            using var w = new StreamWriter(outp, new UTF8Encoding(false));
                            w.Write(mutateJson(r.ReadToEnd()));
                        }
                        else inp.CopyTo(outp);
                    }
                }
                string shaBefore = Sha256File(badPath);
                CheckThrows<InvalidDataException>(() => MapFile.Read(badPath, out _), $"Corrupt document '{name}' must fail with InvalidDataException (never NRE)");
                Check(Sha256File(badPath) == shaBefore, $"Rejected corrupt file '{name}' was modified");
            }

            // Explicit nulls in v4 (would previously trigger NRE before Validate!)
            string curVerToken = $"\"version\":{MapFile.CurrentVersion}";
            AssertCorruptRejected("v4-null-others", j => j.Replace(curVerToken, "\"version\":4").Replace("\"others\":[]", "\"others\":null"));
            AssertCorruptRejected("v4-null-subtitle", j => j.Replace(curVerToken, "\"version\":4").Replace("\"subtitle\":\"\"", "\"subtitle\":null"));
            AssertCorruptRejected("v4-null-tags", j => j.Replace(curVerToken, "\"version\":4").Replace("\"tags\":[]", "\"tags\":null"));
            AssertCorruptRejected("v4-null-fields", j => j.Replace(curVerToken, "\"version\":4").Replace("\"fields\":[]", "\"fields\":null"));
            AssertCorruptRejected("v4-null-attachments", j => j.Replace(curVerToken, "\"version\":4").Replace("\"attachments\":[]", "\"attachments\":null"));
            AssertCorruptRejected("v4-with-v5-subtitle", j => j.Replace(curVerToken, "\"version\":4").Replace("\"subtitle\":\"\"", "\"subtitle\":\"Zakázáno ve v4\""));

            // Explicit nulls in v5
            AssertCorruptRejected("v5-null-others", j => j.Replace("\"others\":[]", "\"others\":null"));
            AssertCorruptRejected("v5-null-subtitle", j => j.Replace("\"subtitle\":\"\"", "\"subtitle\":null"));
            AssertCorruptRejected("v5-null-status", j => j.Replace("\"status\":\"\"", "\"status\":null"));
            AssertCorruptRejected("v5-null-tags", j => j.Replace("\"tags\":[]", "\"tags\":null"));
            AssertCorruptRejected("v5-null-fields", j => j.Replace("\"fields\":[]", "\"fields\":null"));
            AssertCorruptRejected("v5-null-attachments", j => j.Replace("\"attachments\":[]", "\"attachments\":null"));
            AssertCorruptRejected("v5-null-node-element", j => j.Replace("\"nodes\":[", "\"nodes\":[null,"));

            // Null-safe direct call
            Check(!NodeContentRules.HasV5NodeContent(null), "HasV5NodeContent(null) must return false safely");

            // --- NC-R02: Numeric custom field parsing (no silent space stripping) ---
            void AssertNumOk(string input, string expectedStored)
            {
                Check(CustomField.TryParseUserValue(CustomFieldType.Number, input, out var stored, out var err) && stored == expectedStored,
                    $"Expected '{input}' -> '{expectedStored}', got '{stored}' (err='{err}')");
            }
            void AssertNumFail(string input)
            {
                Check(!CustomField.TryParseUserValue(CustomFieldType.Number, input, out var stored, out _),
                    $"Invalid number '{input}' must be rejected (got '{stored}')");
            }

            AssertNumOk("42", "42");
            AssertNumOk("-12,5", "-12.5");
            AssertNumOk("12.50", "12.50");
            AssertNumOk("1 000", "1000");
            AssertNumOk("12\u00A0500,75", "12500.75");
            AssertNumOk("-1 234 567.89", "-1234567.89");
            AssertNumOk("", "");

            AssertNumFail("1 2");
            AssertNumFail("12 34");
            AssertNumFail("1 23");
            AssertNumFail("1  000");
            AssertNumFail("1 234 5");
            AssertNumFail("1234 567");
            AssertNumFail("12, 5");
            AssertNumFail("1,234.56");
            AssertNumFail("1.234,56");
            AssertNumFail("12.");
            AssertNumFail(".5");
            AssertNumFail("+ 5");

            // --- NC-R03: Windows reserved attachment names (multi-extension, trailing space before dot, superscripts) ---
            string[] unsafeNames =
            [
                "CON", "con.txt", "CON.test.txt", "nul.a.b.c", "PRN .txt", "AUX.tar.gz",
                "COM1.log.bak", "LPT9.data.bin", "COM0.txt", "LPT0.txt", "COM¹.txt", "LPT².pdf", "CLOCK$.txt",
                "../secret.txt", "foo:ads.txt", "trailingdot.", " leading.txt", "bad/slash.txt"
            ];
            foreach (var bad in unsafeNames)
            {
                Check(!AttachmentRules.IsSafeDisplayName(bad), $"Unsafe attachment name '{bad}' must be rejected by IsSafeDisplayName");
                string sanitized = AttachmentRules.SanitizeExportFileName(bad);
                Check(AttachmentRules.IsSafeDisplayName(sanitized), $"Sanitized name '{sanitized}' from '{bad}' must be safe");
            }
            Check(AttachmentRules.SanitizeExportFileName("CON.test.txt") == "file_CON.test.txt", "CON.test.txt sanitization mismatch");
            Check(AttachmentRules.IsSafeDisplayName("console.test.txt"), "Valid non-reserved name 'console.test.txt' must be allowed");
            Check(AttachmentRules.IsSafeDisplayName("dokument-2026.final.pdf"), "Valid multi-extension name must be allowed");

            // --- NC-R04: Inspector dirty flags & pending edits (Subtitle, Status, Progress, Bulk, Clear, Timer, Escape, Undo/Redo) ---
            var map = Map.New();
            map = map.Add(map.RootId, default, out var n1);
            map = map.Add(map.RootId, default, out var n2);
            map = map.Change([n1], n => n with { Text = "Uzel 1", Subtitle = "Sub 1", Status = "Probíhá", Progress = 20 })
                .Change([n2], n => n with { Text = "Uzel 2", Subtitle = "Sub 2", Status = "Probíhá", Progress = 80 });

            using var ws = new Workspace(Path.Combine(tempDir, "ws"));
            ws.CreateControl();
            ws.LoadMap(map, null, false);

            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var selectNodes = typeof(Workspace).GetMethod("SelectNodes", flags)!;
            var syncInspector = typeof(Workspace).GetMethod("SyncInspector", flags)!;
            var metaSubtitle = (Control)typeof(Workspace).GetField("metaSubtitle", flags)!.GetValue(ws)!;
            var metaStatus = (ComboBox)typeof(Workspace).GetField("metaStatus", flags)!.GetValue(ws)!;
            var metaSubtitleClear = (Control)typeof(Workspace).GetField("metaSubtitleClear", flags)!.GetValue(ws)!;
            var metaStatusClear = (Control)typeof(Workspace).GetField("metaStatusClear", flags)!.GetValue(ws)!;
            var metaProgressEnabled = (CheckBox)typeof(Workspace).GetField("metaProgressEnabled", flags)!.GetValue(ws)!;
            var travel = typeof(Workspace).GetMethod("Travel", flags)!;

            // Case A: Edit subtitle (uncommitted), then click Clear Status -> subtitle MUST be preserved, status cleared!
            selectNodes.Invoke(ws, [new[] { n1 }]);
            metaSubtitle.Text = "Rozpracovaný podtitulek";
            metaStatusClear.GetType().GetMethod("OnClick", flags)!.Invoke(metaStatusClear, [EventArgs.Empty]);
            var afterClearStatus = ws.Document.Nodes.Single(n => n.Id == n1);
            Check(afterClearStatus.Subtitle == "Rozpracovaný podtitulek" && afterClearStatus.Status == "",
                "Clearing status lost uncommitted subtitle edit");

            // Case B: Edit status (uncommitted), then click Clear Subtitle -> status MUST be preserved, subtitle cleared!
            metaStatus.Text = "Vlastní stav";
            metaSubtitleClear.GetType().GetMethod("OnClick", flags)!.Invoke(metaSubtitleClear, [EventArgs.Empty]);
            var afterClearSub = ws.Document.Nodes.Single(n => n.Id == n1);
            Check(afterClearSub.Status == "Vlastní stav" && afterClearSub.Subtitle == "",
                "Clearing subtitle lost uncommitted status edit");

            // Case C: Edit subtitle (uncommitted), then toggle progress off -> subtitle MUST be preserved!
            metaSubtitle.Text = "Zachovaný před průběhem";
            metaProgressEnabled.Checked = false;
            var afterProg = ws.Document.Nodes.Single(n => n.Id == n1);
            Check(afterProg.Subtitle == "Zachovaný před průběhem" && afterProg.Progress == null,
                "Toggling progress lost uncommitted subtitle edit");

            // Case D: Bulk edit with mixed subtitles & shared status -> editing status must NOT overwrite mixed subtitles!
            ws.LoadMap(map, null, false);
            selectNodes.Invoke(ws, [new[] { n1, n2 }]);
            metaStatus.Text = "Hotovo";
            ws.CommitMetaContent(commitSubtitle: false, commitStatus: true);
            Check(ws.Document.Nodes.Single(n => n.Id == n1).Subtitle == "Sub 1"
                && ws.Document.Nodes.Single(n => n.Id == n2).Subtitle == "Sub 2"
                && ws.Document.Nodes.Single(n => n.Id == n1).Status == "Hotovo"
                && ws.Document.Nodes.Single(n => n.Id == n2).Status == "Hotovo",
                "Bulk status edit corrupted mixed subtitles");

            // Case E: Autosave PendingMetaInspector captures in-progress text into recovery draft without mutating History
            selectNodes.Invoke(ws, [new[] { n1 }]);
            metaSubtitle.Text = "Rozepsáno při autosave";
            var pendingSnap = ws.PendingMetaInspector(ws.Document);
            Check(pendingSnap.Nodes.Single(n => n.Id == n1).Subtitle == "Rozepsáno při autosave",
                "PendingMetaInspector did not capture uncommitted subtitle for recovery draft");
            Check(ws.Document.Nodes.Single(n => n.Id == n1).Subtitle == "Sub 1",
                "PendingMetaInspector must not mutate live Document/History");

            // Case F: Escape (SyncInspector) discards uncommitted text; selection switch commits uncommitted text; Undo reverts it
            syncInspector.Invoke(ws, null);
            Check(metaSubtitle.Text == "Sub 1", "Escape/SyncInspector did not revert uncommitted subtitle");
            metaSubtitle.Text = "Uloženo při přepnutí výběru";
            selectNodes.Invoke(ws, [new[] { n2 }]);
            Check(ws.Document.Nodes.Single(n => n.Id == n1).Subtitle == "Uloženo při přepnutí výběru",
                "Switching selection did not commit uncommitted subtitle");
            travel.Invoke(ws, [false]); // Undo
            Check(ws.Document.Nodes.Single(n => n.Id == n1).Subtitle == "Sub 1", "Undo did not revert committed subtitle");
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }

        Console.WriteLine("PASS: MM-NC-REVIEW-FIX regressions (NC-R01 null/v4-v5 resilience, NC-R02 strict number parsing, NC-R03 Windows reserved names, NC-R04 inspector dirty state)");
    }

    private static void VerifyAuthentic040RejectsV5(string v5Path)
    {
        // Locate archived baseline 0.4.0 DLL inside current worktree artifacts
        string? dir = AppContext.BaseDirectory;
        string? baselineDll = null;
        for (int i = 0; i < 8 && dir != null; i++)
        {
            string candidate = Path.Combine(dir, "artifacts", "mm-nc", "baseline-0.4.0", "RadimHub.Mastermind.dll");
            if (File.Exists(candidate)) { baselineDll = candidate; break; }
            dir = Directory.GetParent(dir)?.FullName;
        }
        Check(baselineDll != null, "Archived baseline 0.4.0 DLL not found in artifacts/mm-nc/baseline-0.4.0/");

        string shaBefore = Sha256File(v5Path);
        var alc = new BaselineLoadContext(Path.GetDirectoryName(baselineDll!)!);
        try
        {
            var asm = alc.LoadFromAssemblyPath(baselineDll!);
            var version = asm.GetName().Version;
            Check(version is { Major: 0, Minor: 4, Build: 0 }, $"Expected authentic 0.4.0 assembly, got {version}");
            var mapFileType = asm.GetType("RadimHub.Mastermind.MapFile", throwOnError: true)!;
            var readStream = mapFileType.GetMethod("Read", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public,
                [typeof(Stream), typeof(bool)])!;
            using var fs = File.OpenRead(v5Path);
            bool rejected = false;
            try { readStream.Invoke(null, [fs, false]); }
            catch (TargetInvocationException tie) when (tie.InnerException is InvalidDataException or JsonException) { rejected = true; }
            Check(rejected, "Authentic 0.4.0 assembly did not reject v5 .mmind file");
        }
        finally
        {
            alc.Unload();
        }
        string shaAfter = Sha256File(v5Path);
        Check(shaBefore == shaAfter, "v5 file SHA-256 changed after 0.4.0 rejection");
    }

    private sealed class BaselineLoadContext(string folder) : AssemblyLoadContext(isCollectible: true)
    {
        protected override Assembly? Load(AssemblyName assemblyName)
        {
            string path = Path.Combine(folder, assemblyName.Name + ".dll");
            return File.Exists(path) ? LoadFromAssemblyPath(path) : null;
        }
    }
}
