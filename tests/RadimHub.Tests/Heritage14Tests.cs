using System.Diagnostics;
using RadimHub.Archivist;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Modules.Archivist.UI;

internal static partial class ArchivistTests
{
    private static void Heritage14MultiPageDocuments()
    {
        using var env = new Env();
        using var session = new Session(env, size: new(1280, 860));
        string media = Path.Combine(env.Root, "media");
        Directory.CreateDirectory(media);
        // Create 12 synthetic scans with non-zero-padded names to verify natural sort (scan_2 before scan_10)
        var scanFiles = new List<string>();
        for (int i = 1; i <= 12; i++)
        {
            string p = Path.Combine(media, $"scan_{i}.jpg");
            using (var bmp = new Bitmap(160, 110))
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.FromArgb(40 + i * 14, 70 + i * 8, 120));
                g.DrawString($"S{i}", SystemFonts.DefaultFont, Brushes.White, 12, 12);
                bmp.Save(p, System.Drawing.Imaging.ImageFormat.Jpeg);
            }
            scanFiles.Add(p);
        }
        // Verify natural order explicitly
        var naturallySorted = scanFiles.Select(f => Path.GetFileName(f) ?? "").OrderBy(n => n, DocumentStructure.NaturalOrder).ToArray();
        Check(naturallySorted[1] == "scan_2.jpg" && naturallySorted[9] == "scan_10.jpg", $"Natural sort failed: {string.Join(", ", naturallySorted)}");

        // Start empty catalog
        session.View.Store.CreateEmpty("Sbírka");
        session.View.Store.SetMediaFolder("Sbírka", media);
        session.Await(session.View.Open("Sbírka"));
        var view = session.View;

        // --- 1. Create all 4 new types (booklet, accordionFold, book, multipageDocument) + 1 postcard ---
        string idBooklet = "", idAccordion = "", idBook = "", idMulti = "", idPostcard = "";
        view.Store.Commit(view.Catalog!, c =>
        {
            var now = DateTimeOffset.UtcNow;
            var d1 = RecordDraft.New();
            d1.SetType("booklet");
            d1.SetText("title", "Průvodce Šumavou");
            d1.SetText("city", "Kašperské Hory");
            d1.SetText("year", "1932");
            d1.SetText("documentDetails.author", "Karel Klostermann");
            d1.SetText("documentDetails.publisher", "KČST");
            d1.SetText("documentDetails.expectedPageCount", "8");
            idBooklet = c.Add(d1, now, media);

            var d2 = RecordDraft.New();
            d2.SetType("accordionFold");
            d2.SetText("title", "Leporelo Praha");
            d2.SetText("city", "Praha");
            d2.SetText("year", "1928");
            d2.SetText("documentDetails.expectedPanelCount", "6");
            d2.SetText("documentDetails.foldingStyle", "accordion");
            d2.SetText("documentDetails.accordionBackOrder", "reverse");
            idAccordion = c.Add(d2, now, media);

            var d3 = RecordDraft.New();
            d3.SetType("book");
            d3.SetText("title", "Kronika města");
            d3.SetText("city", "Plzeň");
            idBook = c.Add(d3, now, media);

            var d4 = RecordDraft.New();
            d4.SetType("multipageDocument");
            d4.SetText("title", "Spis 1919");
            idMulti = c.Add(d4, now, media);

            var d5 = RecordDraft.New();
            d5.SetType("postcard");
            d5.SetText("title", "Běžná pohlednice");
            idPostcard = c.Add(d5, now, media);
        }, default);
        session.Await(view.Reload());

        // --- 2. AccordionFold: 6 physical panels x 2 sides = 12 scans, stable IDs on move, missing panel & cover fallback ---
        view.Store.Commit(view.Catalog!, c =>
        {
            var now = DateTimeOffset.UtcNow;
            // Remove initial 2 empty panels and add 6 double-sided panels with 12 scans
            var ov0 = DocumentStructure.Read(c.Items.First(i => i.Id == idAccordion));
            foreach (var p in ov0.Pages.ToArray()) c.RemoveDocumentPage(idAccordion, p.Ref, now);
            for (int p = 0; p < 6; p++)
            {
                var (refA, refB) = c.AddAccordionPanel(idAccordion, doubleSided: true, insertAtPanel: null, now);
                string fA = Path.GetFileName(scanFiles[p * 2]);
                string fB = Path.GetFileName(scanFiles[p * 2 + 1]);
                c.SetPageImageById(idAccordion, refA, fA, fA, fA, now);
                c.SetPageImageById(idAccordion, refB!.Value, fB, fB, fB, now);
            }
            // Add an extra 7th panel marked physically missing + note
            var (missA, _) = c.AddAccordionPanel(idAccordion, doubleSided: false, insertAtPanel: null, now);
            c.UpdateDocumentPage(idAccordion, missA, label: "Panel 7 (chybí)", existence: PageExistence.Missing, condition: PageCondition.Damaged, note: "Vytržený panel", now: now);
        }, default);
        session.Await(view.Reload());

        var accItem = view.Catalog!.Catalog.Items.First(i => i.Id == idAccordion);
        var accOv = DocumentStructure.Read(accItem);
        Check(accOv.Panels.Count == 7 && accOv.ScannedCount == 12 && accOv.PhysicalUnitCount == 7,
            $"Accordion counts wrong: panels={accOv.Panels.Count}, scanned={accOv.ScannedCount}");
        Check(accOv.SummaryBadge == "7 panelů", $"Accordion badge='{accOv.SummaryBadge}'");

        // Move panel-2 to position 0 => stable pageId & filePath MUST stay unchanged!
        var panel2Before = accOv.Panels[1];
        string panel2FileBefore = panel2Before.SideA!.RelativePath;
        view.Store.Commit(view.Catalog!, c => c.MoveAccordionPanel(idAccordion, panel2Before.PanelId, 0, DateTimeOffset.UtcNow), default);
        session.Await(view.Reload());
        var accAfterMove = DocumentStructure.Read(view.Catalog!.Catalog.Items.First(i => i.Id == idAccordion));
        Check(accAfterMove.Panels[0].PanelId == panel2Before.PanelId && accAfterMove.Panels[0].SideA!.RelativePath == panel2FileBefore,
            "Moving accordion panel must preserve PanelId, PageId and RelativePath!");

        // --- 3. Booklet: add pages, mark one physically missing, set & remove cover => transparent fallback ---
        view.Store.Commit(view.Catalog!, c =>
        {
            var now = DateTimeOffset.UtcNow;
            var ov = DocumentStructure.Read(c.Items.First(i => i.Id == idBooklet));
            c.SetPageImageById(idBooklet, ov.MainPages[0].Ref, "scan_1.jpg", "scan_1.jpg", "scan_1.jpg", now);
            c.SetPageImageById(idBooklet, ov.MainPages[1].Ref, "scan_2.jpg", "scan_2.jpg", "scan_2.jpg", now);
            c.UpdateDocumentPage(idBooklet, ov.MainPages[2].Ref, existence: PageExistence.Missing, note: "Chybí list", now: now);
            c.SetCoverPage(idBooklet, ov.MainPages[1].Ref, now);
        }, default);
        session.Await(view.Reload());
        var bkOv1 = DocumentStructure.Read(view.Catalog!.Catalog.Items.First(i => i.Id == idBooklet));
        Check(bkOv1.CoverPage?.Ref == bkOv1.MainPages[1].Ref, "Explicit coverPageRef respected");
        // Remove chosen cover page => cover must fall back cleanly to first cover/available page!
        view.Store.Commit(view.Catalog!, c => c.RemoveDocumentPage(idBooklet, bkOv1.MainPages[1].Ref, DateTimeOffset.UtcNow), default);
        session.Await(view.Reload());
        var bkOv2 = DocumentStructure.Read(view.Catalog!.Catalog.Items.First(i => i.Id == idBooklet));
        Check(bkOv2.CoverPage != null && bkOv2.CoverPage.Ref == bkOv2.MainPages[0].Ref, "Cover fallback after removal failed");

        // --- 4. 120-page Book performance + virtualized filmstrip (0 child controls!) ---
        view.Store.Commit(view.Catalog!, c =>
        {
            var now = DateTimeOffset.UtcNow;
            for (int i = 0; i < 120; i++)
                c.AddDocumentPage(idBook, null, $"Strana {i + 2}", "page", "", null, null, now);
        }, default);
        session.Await(view.Reload());
        var bookOv = DocumentStructure.Read(view.Catalog!.Catalog.Items.First(i => i.Id == idBook));
        Check(bookOv.MainPages.Count >= 120, $"Book has {bookOv.MainPages.Count} pages");

        var sw = Stopwatch.StartNew();
        using (var strip = new PageFilmstripView { Size = new(900, 148) })
        {
            strip.CreateControl();
            strip.SetPages(bookOv.MainPages, "Sbírka", media);
            sw.Stop();
            Check(strip.Controls.Count == 0, $"Virtualized filmstrip must create 0 child controls, got {strip.Controls.Count}");
            Check(sw.ElapsedMilliseconds < 250, $"120-page filmstrip load took {sw.ElapsedMilliseconds} ms");
        }

        // --- 5. Search, Type Filter & Stats (5 physical records, separate page/panel/scan counts!) ---
        var search = new CatalogSearch(view.Catalog!.Catalog);
        Check(search.Run(new CatalogQuery { Search = "Klostermann" }).Count == 1, "Search indexes new author metadata");
        Check(search.Run(new CatalogQuery { Type = "accordionFold" }).Count == 1, "Type filter finds accordionFold");
        var stats = new CatalogStats(view.Catalog!.Catalog, search);
        Check(stats.TotalRecords == 5, $"TotalRecords must be 5 physical items, got {stats.TotalRecords}");
        Check(stats.TotalAccordionPanels == 7, $"TotalAccordionPanels={stats.TotalAccordionPanels}");
        Check(stats.TotalDocumentPages >= 120, $"TotalDocumentPages={stats.TotalDocumentPages}");
        Check(stats.TotalAttachedScans >= 13, $"TotalAttachedScans={stats.TotalAttachedScans}");

        // --- 6. Diagnostics MUST NOT flag intentionally unscanned / missing pages as empty broken links ---
        var conc = Concordance.Build(view.Catalog!.Catalog, DiskInventory.Scan(media), browser: null);
        int falseEmpty = conc.Slots.Count(s => s.Slot.Path.Length == 0 && !s.Slot.Embedded);
        Check(falseEmpty == 0, $"Intentionally unscanned/missing multi-page slots must NOT be flagged as broken empty links (got {falseEmpty})");

        // --- 7. MultiPageViewerDialog (Accordion Strip A/B + Booklet Spread) & MultiPageEditorDialog + screenshots ---
        using (var viewerAcc = new MultiPageViewerDialog(new DialogTheme(true), accAfterMove, "Leporelo Praha", "Sbírka", media, null, null))
        {
            viewerAcc.Show(session.Shell);
            Application.DoEvents();
            Check(viewerAcc.Mode == MultiPageViewerDialog.ViewMode.AccordionStrip, "Accordion opens in Rozvinutý pás mode");
            if (_screenshots != null) Capture(viewerAcc, "her14-viewer-accordion-dark");
            Find<FluentButton>(viewerAcc, "ViewerAccordionSide").PerformClick();
            Application.DoEvents();
            Check(viewerAcc.AccordionSideB, "Accordion switched to Side B");
            viewerAcc.Close();
        }
        using (var viewerBk = new MultiPageViewerDialog(new DialogTheme(false), bkOv2, "Průvodce Šumavou", "Sbírka", media, null, null))
        {
            viewerBk.Show(session.Shell);
            Application.DoEvents();
            Check(viewerBk.Mode == MultiPageViewerDialog.ViewMode.Spread, "Booklet opens in Dvoustrana mode");
            if (_screenshots != null) Capture(viewerBk, "her14-viewer-booklet-light");
            viewerBk.Close();
        }
        using (var editorDlg = new MultiPageEditorDialog(new DialogTheme(true), view.Store, () => view.Catalog, idAccordion, media, null, null,
            (op, m) => { view.Store.Commit(view.Catalog!, m, default); session.Await(view.Reload()); return Task.FromResult(true); }))
        {
            editorDlg.Show(session.Shell);
            Application.DoEvents();
            Check(editorDlg.Overview?.Panels.Count == 7, "Editor shows 7 panels");
            if (_screenshots != null) Capture(editorDlg, "her14-editor-accordion-dark");
            editorDlg.Close();
        }

        // --- 8. 1.3.0-compatible round-trip: reload from bytes preserves all multi-page fields, panels, coverRef & metadata ---
        byte[] rawBytes = view.Catalog!.Catalog.ToBytes();
        var reloaded = NativeCatalog.Load(rawBytes);
        var accReloaded = DocumentStructure.Read(reloaded.Items.First(i => i.Id == idAccordion));
        Check(accReloaded.Panels.Count == 7 && accReloaded.Panels[0].PanelId == panel2Before.PanelId && accReloaded.ScannedCount == 12,
            "Reload from bytes preserves panel order, IDs and scans");
        // Editing a basic field via RecordDraft must NOT drop multi-page structure or unknown fields
        var editDraft = RecordDraft.Edit(reloaded.Items.First(i => i.Id == idAccordion));
        editDraft.SetText("notes", "Zachována celá struktura leporela");
        reloaded.Edit(editDraft, DateTimeOffset.UtcNow);
        var accAfterEdit = DocumentStructure.Read(reloaded.Items.First(i => i.Id == idAccordion));
        Check(accAfterEdit.Panels.Count == 7 && accAfterEdit.ScannedCount == 12, "RecordDraft edit preserves all accordion panels and scans");
    }
}
