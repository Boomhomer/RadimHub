using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using RadimHub.Backup;
using RadimHub.Modules.Memoir.Data;
using RadimHub.Modules.Memoir.UI;
using RadimHub.Restore;
using SkiaSharp;

internal static class Memoir050Tests
{
    [DllImport("user32.dll")]
    private static extern bool PrintWindow(nint hwnd, nint hdc, uint flags);

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new Exception("MEM-050: " + message);
    }

    private static void ExpectInvalid(Action action, string label)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        catch (JsonException) { return; }
        throw new Exception("MEM-050: Expected InvalidDataException for " + label);
    }

    private static byte[] MakeTestPng(int w = 80, int h = 50)
    {
        using var surface = SKSurface.Create(new SKImageInfo(w, h));
        surface.Canvas.Clear(new SKColor(0x25, 0x63, 0xeb));
        using var p = new SKPaint { Color = SKColors.White, IsAntialias = true };
        surface.Canvas.DrawCircle(w * 0.5f, h * 0.5f, MathF.Min(w, h) * 0.3f, p);
        using var img = surface.Snapshot();
        using var data = img.Encode(SKEncodedImageFormat.Png, 90);
        return data.ToArray();
    }

    public static void RunKnowledgeModelAndLifecycle()
    {
        string root = Path.Combine(Path.GetTempPath(), "rh-mem050-km-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var mediaStore = new MemoirMediaStore(root);
            byte[] pngBytes = MakeTestPng(120, 80);
            var mediaContent = new MediaContent("png", pngBytes);
            Require(mediaStore.Put(mediaContent, out string? putErr), "MediaStore.Put failed: " + putErr);
            var testMedia = new MemoirMedia(mediaContent.Sha256, "ukazka.png", "png", pngBytes.Length, 120, 80, MediaSize.Medium);

            // Dataset dle MEMOIR_0_5_0_PLAN.md § 6: 3 bloky, 5 témat s podstránkami, 20 stránek, 8 propojených, 2 rozbité, archiv, koš, 3 verze s obrázkem, 2 šablony
            var doc = new MemoirDocument();
            for (int nbIdx = 0; nbIdx < 3; nbIdx++)
                doc.Notebooks.Add(new MemoirNotebook { Name = $"Blok {nbIdx + 1}" });

            var allPages = new List<(MemoirNotebook Nb, MemoirPage Page)>();
            // 5 témat s podstránkami + další témata -> celkem 20 stránek
            for (int t = 0; t < 5; t++)
            {
                MemoirNotebook nb = doc.Notebooks[t % 3];
                var topic = new MemoirPage { Title = $"Téma {t + 1}", Modified = DateTimeOffset.Now, Mode = PageMode.Page };
                topic.Notes.Add(new MemoirNote { Kind = NoteKind.Text, Title = $"Úvod {t + 1}", Text = $"Text tématu {t + 1} s českou diakritikou: příliš žluťoučký kůň.", X = 24, Y = 24, Width = 480, Height = 120 });
                nb.Pages.Add(topic);
                allPages.Add((nb, topic));

                for (int s = 0; s < 2; s++)
                {
                    var sub = new MemoirPage { Title = $"Podstránka {t + 1}.{s + 1}", ParentId = topic.Id, Modified = DateTimeOffset.Now, Mode = PageMode.Page };
                    sub.Notes.Add(new MemoirNote { Kind = NoteKind.Text, Text = $"Obsah podstránky {t + 1}.{s + 1}", X = 24, Y = 24, Width = 440, Height = 100 });
                    nb.Pages.Add(sub);
                    allPages.Add((nb, sub));
                }
            }
            for (int extra = 0; extra < 5; extra++)
            {
                MemoirNotebook nb = doc.Notebooks[extra % 3];
                var p = new MemoirPage { Title = $"Poznámka {extra + 1}", Modified = DateTimeOffset.Now, Mode = PageMode.Page };
                p.Notes.Add(new MemoirNote { Kind = NoteKind.Text, Text = $"Samostatná poznámka {extra + 1}", X = 24, Y = 24, Width = 440, Height = 100 });
                nb.Pages.Add(p);
                allPages.Add((nb, p));
            }
            Require(allPages.Count == 20, $"Expected 20 pages, got {allPages.Count}");

            // Štítky & oblíbené
            MemoirTag tagPrace = MemoirKnowledge.AddTag(doc, "Práce", "blue");
            MemoirTag tagProjekt = MemoirKnowledge.AddTag(doc, "Projekt", "green");
            MemoirTag tagOsobni = MemoirKnowledge.AddTag(doc, "Osobní", "purple");
            ExpectInvalid(() => MemoirKnowledge.AddTag(doc, "práce", "orange"), "duplicate tag case-insensitive");

            MemoirKnowledge.TogglePageTag(doc, allPages[0].Page, tagPrace.Id);
            MemoirKnowledge.TogglePageTag(doc, allPages[0].Page, tagProjekt.Id);
            MemoirKnowledge.TogglePageTag(doc, allPages[3].Page, tagOsobni.Id);
            allPages[0].Page.Favorite = true;
            allPages[3].Page.Favorite = true;

            Require(doc.Search("prace").Any(h => h.Page == allPages[0].Page), "Search did not find page by tag name");
            Require(doc.Search("", tagId: tagProjekt.Id).Count == 1, "Tag filter failed");
            Require(doc.Search("", favoritesOnly: true).Count == 2, "Favorites filter failed");

            // 8 propojených stránek (interní odkazy na stránku i konkrétní blok) + odvozené zpětné odkazy
            MemoirPage hubPage = allPages[0].Page;
            MemoirNote hubNote = hubPage.Notes[0];
            for (int i = 1; i <= 7; i++)
            {
                MemoirNote linkNote = i % 2 == 0
                    ? MemoirKnowledge.CreateInternalLinkNote(doc, hubPage, hubNote)
                    : MemoirKnowledge.CreateInternalLinkNote(doc, hubPage);
                allPages[i].Page.Notes.Add(linkNote);
            }
            var backlinks = MemoirKnowledge.BacklinksOf(doc, hubPage);
            Require(backlinks.Count == 7, $"Expected 7 backlinks to hubPage, got {backlinks.Count}");

            // Přejmenování cílové stránky nezneplatní odkaz
            hubPage.Title = "Přejmenované centrum znalostí";
            ResolvedLink resolvedAfterRename = MemoirKnowledge.ResolveInternalLink(doc, MemoirTarget.ForPage(hubPage.Id));
            Require(resolvedAfterRename.Found && resolvedAfterRename.Page == hubPage && resolvedAfterRename.DisplayTitle == "Přejmenované centrum znalostí",
                "Internal link broke after target rename");

            // 2 odkazy na později odstraněný cíl -> nikdy tiše nepřesměruje na stejně pojmenovanou stránku!
            var doomed = allPages[18].Page;
            string doomedTitle = doomed.Title;
            allPages[1].Page.Notes.Add(MemoirKnowledge.CreateInternalLinkNote(doc, doomed));
            allPages[2].Page.Notes.Add(MemoirKnowledge.CreateInternalLinkNote(doc, doomed, doomed.Notes[0]));
            allPages[18].Nb.Pages.Remove(doomed);
            // Přidat novou stránku se STEJNÝM názvem — starý odkaz NESMÍ přesměrovat na ni!
            allPages[18].Nb.Pages.Add(new MemoirPage { Title = doomedTitle, Modified = DateTimeOffset.Now, Mode = PageMode.Page });
            ResolvedLink brokenPage = MemoirKnowledge.ResolveInternalLink(doc, MemoirTarget.ForPage(doomed.Id));
            ResolvedLink brokenNote = MemoirKnowledge.ResolveInternalLink(doc, MemoirTarget.ForNote(doomed.Notes[0].Id));
            Require(!brokenPage.Found && !brokenNote.Found, "Broken internal links must NOT redirect by title");

            // Duplikace stránky s přemapováním vnitřního odkazu na poznámku uvnitř stránky
            MemoirPage dupSrc = allPages[4].Page;
            dupSrc.Notes.Add(MemoirKnowledge.CreateInternalLinkNote(doc, dupSrc, dupSrc.Notes[0]));
            MemoirPage dupCopy = MemoirKnowledge.DuplicatePage(doc, allPages[4].Nb, dupSrc);
            Require(dupCopy.Id != dupSrc.Id && dupCopy.Notes[0].Id != dupSrc.Notes[0].Id, "Duplicate reused IDs");
            Require(dupCopy.Notes[^1].Target == MemoirTarget.ForNote(dupCopy.Notes[0].Id), "Duplicate did not remap internal self-note link");

            // 3 verze stránky s obrázkem + ochrana médií + obnova jako nová verze
            MemoirPage versioned = allPages[5].Page;
            versioned.Notes.Add(new MemoirNote { Kind = NoteKind.Image, Title = "Náčrt", Media = testMedia, Text = testMedia.Name, X = 24, Y = 160, Width = 320, Height = 200 });
            var t0 = DateTimeOffset.UtcNow.AddHours(-2);
            MemoirSnapshot s1 = MemoirKnowledge.CaptureSnapshot(versioned, "Verze 1 s obrázkem", t0)!;
            versioned.Notes[0].Text = "Upravený text v2";
            MemoirSnapshot s2 = MemoirKnowledge.CaptureSnapshot(versioned, "Verze 2", t0.AddMinutes(30))!;
            // Automatický snapshot uvnitř 10 minut se přeskočí (žádné ukládání každého stisku)
            Require(MemoirKnowledge.CaptureSnapshot(versioned, "Auto", t0.AddMinutes(32), automatic: true) is null,
                "Auto snapshot should throttle within 10 minutes");
            // Odebereme obrázek z živé stránky, ale zůstává ve snapshotu -> UsedContents() ho musí chránit!
            versioned.Notes.RemoveAt(1);
            MemoirSnapshot s3 = MemoirKnowledge.CaptureSnapshot(versioned, "Verze 3 bez obrázku", t0.AddMinutes(60))!;
            Require(versioned.Snapshots!.Count == 3, "Expected 3 snapshots");
            Require(doc.UsedContents().Contains(testMedia.Sha256), "UsedContents must protect media referenced by version history");
            // MediaStore.Clean nesmí obrázek smazat ani po 40 dnech!
            Require(mediaStore.Clean(doc.UsedContents(), DateTimeOffset.UtcNow.AddDays(40)) == 0 && mediaStore.Has(testMedia.Sha256),
                "Media referenced by snapshot was unexpectedly deleted");

            // Obnova s1 uloží předtím aktuální stav jako "Před obnovením" a vrátí obrázek!
            Require(MemoirKnowledge.RestoreSnapshot(versioned, s1.Id, DateTimeOffset.UtcNow), "RestoreSnapshot failed");
            Require(versioned.Notes.Any(n => n.Kind == NoteKind.Image && n.Media?.Sha256 == testMedia.Sha256), "Restored snapshot lost image");
            Require(versioned.Snapshots!.Count == 4 && versioned.Snapshots[0].Label == "Před obnovením", "RestoreSnapshot did not preserve safety version");

            // Archiv a koš + připnutí na Domů + řešení konfliktů názvu a chybějícího rodiče při obnově
            MemoirPage archPage = allPages[6].Page; // téma 3 (má 2 podstránky!)
            archPage.Notes[0].Pinned = true;
            Require(doc.PinnedNotes().Any(p => p.Note == archPage.Notes[0]), "Active pinned note missing from Home");
            MemoirKnowledge.ArchivePage(doc, allPages[6].Nb, archPage, DateTimeOffset.UtcNow);
            Require(archPage.State == PageState.Archived && allPages[7].Page.State == PageState.Archived, "Archive did not include subpages");
            Require(!doc.PinnedNotes().Any(p => p.Note == archPage.Notes[0]), "Archived pinned note must NOT show on Home");
            Require(!allPages[6].Nb.Topics().Contains(archPage), "Archived topic should be hidden from active Topics()");
            Require(doc.Search(archPage.Title, includeArchived: false).All(h => h.Page != archPage), "Default search must hide archived page");
            Require(doc.Search(archPage.Title, includeArchived: true).Any(h => h.Page == archPage), "Explicit archive search must find archived page");

            // Obnova z archivu při kolizi názvu -> bezpečně přejmenuje a vrátí připnutí na Domů!
            allPages[6].Nb.Pages.Add(new MemoirPage { Title = archPage.Title, Modified = DateTimeOffset.Now, Mode = PageMode.Page });
            RestorePageResult archRes = MemoirKnowledge.RestorePage(doc, archPage);
            Require(archRes.Renamed && archPage.State == PageState.Active && allPages[7].Page.State == PageState.Active, "Restore from archive failed");
            Require(doc.PinnedNotes().Any(p => p.Note == archPage.Notes[0]), "Restored pinned note did not return to Home");

            // Koš: přesun podstránky do koše, archivace jejího rodiče, pak obnova podstránky -> bezpečně povýší na téma
            MemoirPage trashedSub = allPages[10].Page;
            MemoirPage parentOfSub = allPages[9].Page;
            MemoirKnowledge.TrashPage(doc, allPages[10].Nb, trashedSub, DateTimeOffset.UtcNow);
            MemoirKnowledge.ArchivePage(doc, allPages[9].Nb, parentOfSub, DateTimeOffset.UtcNow);
            ExpectInvalid(() => MemoirKnowledge.PermanentlyDeleteTrashed(doc, allPages[0].Page), "permanent delete of active page");
            RestorePageResult subRes = MemoirKnowledge.RestorePage(doc, trashedSub);
            Require(subRes.Relocated && trashedSub.ParentId is null && trashedSub.State == PageState.Active, "Restored orphan subpage should be promoted to topic");

            // Trvalé smazání z koše
            MemoirPage toPurge = allPages[19].Page;
            MemoirKnowledge.TrashPage(doc, allPages[19].Nb, toPurge, DateTimeOffset.UtcNow);
            Require(MemoirKnowledge.PermanentlyDeleteTrashed(doc, toPurge) == 1 && doc.FindPage(toPurge.Id) is null, "Permanent delete from trash failed");

            // 8 továrních šablon + 2 vlastní šablony
            Require(MemoirTemplates.BuiltIn.Length == 8, $"Expected 8 built-in templates, got {MemoirTemplates.BuiltIn.Length}");
            foreach (var bt in MemoirTemplates.BuiltIn)
            {
                MemoirPage created = MemoirTemplates.CreatePageFromTemplate(doc, doc.Notebooks[0], bt.Build(), null, null, out _);
                Require(created.Notes.Count > 0, $"Template {bt.Id} created empty page");
            }
            MemoirTemplate custom1 = MemoirTemplates.SavePageAsTemplate(doc, versioned, "Vlastní bez médií", "Popis 1", includeText: true, includeMedia: false);
            MemoirTemplate custom2 = MemoirTemplates.SavePageAsTemplate(doc, versioned, "Vlastní s médiem", "Popis 2", includeText: false, includeMedia: true);
            Require(custom1.Notes.All(n => n.Kind != NoteKind.Image), "Custom template with includeMedia=false kept image");
            Require(custom2.Notes.Any(n => n.Kind == NoteKind.Image) && doc.Templates!.Count == 2, "Custom template with includeMedia=true lost image");

            // Validace a round-trip schématu 4 + odmítnutí v3 s v4 daty
            byte[] jsonV4 = doc.ToJson();
            MemoirDocument reloaded = MemoirDocument.FromJson(jsonV4);
            Require(reloaded.ToJson().SequenceEqual(jsonV4), "Schema 4 round-trip mismatch");
            string forgedV3 = Encoding.UTF8.GetString(jsonV4).Replace("\"schema\": 4", "\"schema\": 3", StringComparison.Ordinal);
            ExpectInvalid(() => MemoirDocument.FromJson(Encoding.UTF8.GetBytes(forgedV3)), "forged schema 3 with schema 4 data");
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    public static void RunMarkdownPdfAndBackupV4()
    {
        string root = Path.Combine(Path.GetTempPath(), "rh-mem050-io-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var mediaStore = new MemoirMediaStore(root);
            byte[] png = MakeTestPng(180, 110);
            var mc = new MediaContent("png", png);
            Require(mediaStore.Put(mc, out _), "Put media failed");
            var picMedia = new MemoirMedia(mc.Sha256, "graf.png", "png", png.Length, 180, 110, MediaSize.Medium);

            // Stránka s 30 smíšenými bloky (texty, checklisty, tabulky, rámečky, odkazy, obrázek)
            var doc = new MemoirDocument();
            var nb = new MemoirNotebook { Name = "Znalosti" };
            doc.Notebooks.Add(nb);
            MemoirTag tag = MemoirKnowledge.AddTag(doc, "Export", "teal");
            var mixedPage = new MemoirPage { Title = "Přehled 30 smíšených bloků – čeština", Modified = DateTimeOffset.Now, Mode = PageMode.Page };
            MemoirKnowledge.TogglePageTag(doc, mixedPage, tag.Id);
            nb.Pages.Add(mixedPage);

            for (int i = 0; i < 6; i++)
            {
                mixedPage.Notes.Add(new MemoirNote { Kind = NoteKind.Text, Title = $"Odstavec {i + 1}", Text = $"Příliš žluťoučký kůň úpěl ďábelské ódy ({i + 1}).", X = 24, Y = 24 + i * 100, Width = 500, Height = 100 });
                var clItems = new List<MemoirItem> { new() { Text = $"Hotový úkol {i + 1}", Done = true }, new() { Text = $"Otevřený úkol {i + 1}", Done = false } };
                mixedPage.Notes.Add(new MemoirNote { Kind = NoteKind.Checklist, Title = $"Seznam {i + 1}", Items = clItems, Text = MemoirNote.ItemsText(clItems), X = 24, Y = 24, Width = 500, Height = 120 });
                var tbl = new MemoirTable(true, [new(140, CellAlign.Left), new(120, CellAlign.Center), new(120, CellAlign.Right)], [["Položka", "Stav", "Cena"], [$"Díl {i + 1}", "OK", $"{(i + 1) * 150} Kč"]]);
                mixedPage.Notes.Add(new MemoirNote { Kind = NoteKind.Table, Title = $"Tabulka {i + 1}", Table = tbl, Text = tbl.ToText(), X = 24, Y = 24, Width = 500, Height = 140 });
                mixedPage.Notes.Add(new MemoirNote { Kind = NoteKind.Callout, Callout = (CalloutKind)(i % 5), Title = $"Rámeček {i + 1}", Text = $"Důležité zjištění č. {i + 1}.", X = 24, Y = 24, Width = 500, Height = 100 });
                mixedPage.Notes.Add(new MemoirNote { Kind = NoteKind.Link, Title = $"Web {i + 1}", Target = $"https://example.org/doc/{i + 1}", Text = $"https://example.org/doc/{i + 1}", X = 24, Y = 24, Width = 420, Height = MemoirDocument.RowHeight });
            }
            Require(mixedPage.Notes.Count == 30, $"Expected 30 mixed blocks, got {mixedPage.Notes.Count}");

            // 1. Český Markdown round-trip + bezpečnostní testy importu
            string md = MemoirMarkdown.ExportPage(doc, mixedPage, out _);
            string mdPath = Path.Combine(root, "prehled.md");
            MemoirMarkdown.WriteMarkdownFile(mdPath, md);
            MarkdownImportResult imported = MemoirMarkdown.ReadMarkdownFile(mdPath);
            Require(imported.Title == mixedPage.Title, $"Markdown title mismatch: '{imported.Title}'");
            Require(imported.Notes.Count(n => n.Kind == NoteKind.Checklist) == 6, "Markdown lost checklists");
            Require(imported.Notes.Count(n => n.Kind == NoteKind.Table) == 6, "Markdown lost tables");
            Require(imported.Notes.Count(n => n.Kind == NoteKind.Callout) == 6, "Markdown lost callouts");
            Require(imported.Notes.Count(n => n.Kind == NoteKind.Link) == 6, "Markdown lost web links");
            Require(imported.Notes.Any(n => n.Text.Contains("žluťoučký kůň", StringComparison.Ordinal)), "Markdown lost Czech diacritics");

            // Bezpečnost: HTML <script>, lokální obrázky a javascript: odkazy se nespustí a nahlásí varování
            const string hostileMd = "# Bezpečnost\n\n<script>alert(1)</script>\n\n![img](C:\\Windows\\win.ini)\n\n[Bad](javascript:alert(1))\n\nNormální text.";
            MarkdownImportResult safeRes = MemoirMarkdown.ParseMarkdown(hostileMd, "Fallback");
            Require(safeRes.Warnings.Length >= 3, $"Expected >= 3 security warnings, got {safeRes.Warnings.Length}");
            Require(safeRes.Notes.All(n => n.Kind != NoteKind.Link && !n.Text.Contains("<script>", StringComparison.Ordinal)), "Unsafe Markdown leaked through");

            // 2. Vektorový PDF export (Page mode vícestránkový + Board mode fit-to-page + vložený obrázek)
            mixedPage.Notes.Add(new MemoirNote { Kind = NoteKind.Image, Title = "Výsledný graf", Media = picMedia, Text = picMedia.Name, X = 24, Y = 24, Width = 300, Height = 190 });
            string pdfFlowPath = Path.Combine(root, "stranka.pdf");
            MemoirPdfExport.WritePdfFile(pdfFlowPath, doc, mixedPage, mediaStore);
            byte[] flowBytes = File.ReadAllBytes(pdfFlowPath);
            Require(flowBytes.Length > 4000 && Encoding.ASCII.GetString(flowBytes, 0, 5) == "%PDF-", "Flow PDF header/size invalid");

            MemoirPage boardPage = MemoirTemplates.CreatePageFromTemplate(doc, nb, MemoirTemplates.BrainstormBoard(), "Nástěnka PDF", null, out _);
            string pdfBoardPath = Path.Combine(root, "nastenka.pdf");
            MemoirPdfExport.WritePdfFile(pdfBoardPath, doc, boardPage, mediaStore);
            byte[] boardBytes = File.ReadAllBytes(pdfBoardPath);
            Require(boardBytes.Length > 2000 && Encoding.ASCII.GetString(boardBytes, 0, 5) == "%PDF-", "Board PDF header/size invalid");

            // 3. Backup V2 payload 4 round-trip + Merge + zpětná kompatibilita payload 3
            var targetPage = new MemoirPage { Title = "Cíl odkazu", Modified = DateTimeOffset.Now, Mode = PageMode.Page };
            targetPage.Notes.Add(new MemoirNote { Kind = NoteKind.Text, Text = "Cílový text", X = 24, Y = 24, Width = 300, Height = 100 });
            nb.Pages.Add(targetPage);
            mixedPage.Notes.Add(MemoirKnowledge.CreateInternalLinkNote(doc, targetPage));
            MemoirKnowledge.CaptureSnapshot(mixedPage, "Před zálohou", DateTimeOffset.UtcNow);
            MemoirTemplates.SavePageAsTemplate(doc, targetPage, "Šablona pro zálohu");
            MemoirKnowledge.ArchivePage(doc, nb, boardPage, DateTimeOffset.UtcNow);

            var store = new MemoirStore(root);
            store.Load();
            Require(store.Save(doc, out string? saveErr), "Save v4 failed: " + saveErr);

            BackupAdapter adapter = MemoirTransfer.Backup(root);
            Require(adapter.PayloadVersion == 4 && adapter.MinimumPayloadVersion == 1, "BackupAdapter payload versions mismatch");
            JsonElement payloadV4 = JsonSerializer.SerializeToElement(MemoirTransfer.ToPortable(MemoirTransfer.Read(root)),
                new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
            adapter.Validate(4, payloadV4);

            string restoreDir = Path.Combine(root, "restored");
            Directory.CreateDirectory(restoreDir);
            var component = new BackupComponent(BackupComponentIds.Memoir, 4, payloadV4, BackupComponentStatus.Supported);
            TargetPreview preview = MemoirTransfer.Restore(restoreDir).Plan(component, RestoreMode.Replace, [], new PathRemapper([]));
            Require(preview.Conflicts.Count == 0, "Unexpected conflict on clean Replace");
            MemoirDocument restored = MemoirDocument.FromJson(preview.Candidate);
            Require(restored.Tags!.Count == 1 && restored.Templates!.Count == 1, "Backup v4 lost tags or templates");
            Require(restored.Notebooks[0].Pages.Any(p => p.State == PageState.Archived), "Backup v4 lost archived page");
            Require(restored.Notebooks[0].Pages[0].Snapshots!.Count == 1, "Backup v4 lost page snapshots");
            Require(restored.Notebooks[0].Pages[0].Notes.Any(n => n.Kind == NoteKind.Link && MemoirTarget.IsInternal(n.Target)), "Backup v4 lost internal link");

            // Podvržený payload 3 s interním odkazem musí být odmítnut
            string forgedP3 = payloadV4.GetRawText().Replace("\"schemaVersion\":4", "\"schemaVersion\":3", StringComparison.Ordinal);
            ExpectInvalid(() => MemoirTransfer.Decode(3, JsonDocument.Parse(forgedP3).RootElement), "forged payload 3 with v4 fields");
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    public static void RunUiNavigationAndScreenshots(string? shotDir)
    {
        string root = Path.Combine(Path.GetTempPath(), "rh-mem050-ui-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            // Naplnit realistická data (bloky, oblíbená stránka, štítky, interní + zpětný odkaz, archiv)
            var doc = new MemoirDocument();
            var nb1 = new MemoirNotebook { Name = "Pracovní znalosti" };
            var nb2 = new MemoirNotebook { Name = "Osobní projekty" };
            doc.Notebooks.Add(nb1);
            doc.Notebooks.Add(nb2);

            MemoirTag t1 = MemoirKnowledge.AddTag(doc, "Architektura", "blue");
            MemoirTag t2 = MemoirKnowledge.AddTag(doc, "Důležité", "orange");
            MemoirTag t3 = MemoirKnowledge.AddTag(doc, "Návrh", "green");

            MemoirPage proj = MemoirTemplates.CreatePageFromTemplate(doc, nb1, MemoirTemplates.ProjectNotes(), "RadimNexus – Znalostní báze", null, out _);
            proj.Favorite = true;
            MemoirKnowledge.TogglePageTag(doc, proj, t1.Id);
            MemoirKnowledge.TogglePageTag(doc, proj, t2.Id);

            MemoirPage sub = MemoirTemplates.CreatePageFromTemplate(doc, nb1, MemoirTemplates.MeetingNotes(), "Porada k 0.5.0", proj, out _);
            MemoirKnowledge.TogglePageTag(doc, sub, t3.Id);
            sub.Notes.Add(MemoirKnowledge.CreateInternalLinkNote(doc, proj));
            proj.Notes.Add(MemoirKnowledge.CreateInternalLinkNote(doc, sub));

            MemoirPage arch = MemoirTemplates.CreatePageFromTemplate(doc, nb2, MemoirTemplates.DailyJournal(), "Starší zápis z prosince", null, out _);
            MemoirKnowledge.ArchivePage(doc, nb2, arch, DateTimeOffset.Now.AddDays(-2));
            MemoirKnowledge.CaptureSnapshot(proj, "Výchozí návrh", DateTimeOffset.Now.AddHours(-1));

            var store = new MemoirStore(root);
            store.Load();
            Require(store.Save(doc, out _), "Seed UI doc failed");

            using var form = new Form { Size = new Size(1280, 820), StartPosition = FormStartPosition.Manual, Location = new Point(40, 40) };
            using var ws = new MemoirWorkspace(root);
            ws.Dock = DockStyle.Fill;
            form.Controls.Add(ws);
            form.Show();
            form.Refresh();
            Application.DoEvents();

            // Otevřít hlavní stránku, přejít po interním odkazu na podstránku a zpět přes NavigateBack
            MemoirPage loadedProj = ws.Document.Notebooks[0].Pages[0];
            MemoirPage loadedSub = ws.Document.Notebooks[0].Pages[1];
            ws.OpenPage(loadedProj);
            Application.DoEvents();
            Require(ws.FavoriteButton.Active && ws.BacklinksButton.Visible && ws.MetaBar.Visible,
                "Expected favorite, backlinks button and tags MetaBar to be visible");

            if (shotDir is not null)
            {
                Directory.CreateDirectory(shotDir);
                ws.ApplyTheme(dark: true);
                Application.DoEvents();
                CaptureForm(form, Path.Combine(shotDir, "050-page-dark.png"));

                ws.ApplyTheme(dark: false);
                Application.DoEvents();
                CaptureForm(form, Path.Combine(shotDir, "050-page-light.png"));
            }

            // Otevřít podstránku kliknutím na interní odkaz a vrátit se zpět
            NoteBlock linkBlock = ws.Blocks.First(b => b.Note.Kind == NoteKind.Link && MemoirTarget.IsInternal(b.Note.Target));
            ws.OpenInternalLink(linkBlock);
            Application.DoEvents();
            Require(ws.CurrentPage == loadedSub && ws.CanNavigateBack, "Internal link navigation failed");
            Require(ws.NavigateBack() && ws.CurrentPage == loadedProj, "NavigateBack did not return to previous page");
            Require(ws.CanNavigateForward && ws.NavigateForward() && ws.CurrentPage == loadedSub, "NavigateForward failed");

            // Zobrazit archivovanou stránku a zachytit banner stavu
            MemoirPage loadedArch = ws.Document.Notebooks[1].Pages[0];
            ws.OpenPage(loadedArch);
            Application.DoEvents();
            Require(ws.MetaBar.Visible, "Archive status bar should be visible");
            if (shotDir is not null)
            {
                ws.ApplyTheme(dark: false);
                Application.DoEvents();
                CaptureForm(form, Path.Combine(shotDir, "050-archive-banner-light.png"));
            }
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    private static void CaptureForm(Form form, string path)
    {
        form.Refresh();
        Application.DoEvents();
        using var bmp = new Bitmap(form.Width, form.Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            nint hdc = g.GetHdc();
            try { PrintWindow(form.Handle, hdc, 2); }
            finally { g.ReleaseHdc(hdc); }
        }
        bmp.Save(path, ImageFormat.Png);
    }
}
