using System.Reflection;
using ImageMagick;
using ImageMagick.Drawing;
using RadimHub.Archivist;
using RadimHub.Controls;
using RadimHub.Core;
using RadimHub.Contracts;
using RadimHub.Modules.Archivist.UI;
using RadimHub.Shell;

/// <summary>Heritage 1.7.0: what dropped images are, a new multi-page document and its pages in the editor. Synthetic data only.</summary>
internal static partial class ArchivistTests
{
    private static void Heritage170Register(Action<string, Action> ui)
    {
        ui("HER-170-A: the question after a drop, one, ten and mixed images, types, cancel and a failure leave nothing", Heritage170Drop);
        ui("HER-170-B: twelve scans are one accordion fold with six panels; orders, fronts only, moving, leaving out, a booklet", Heritage170NewDocument);
        ui("HER-170-C: pages in the editor: strip, menu, state, files, return, cancel and save", Heritage170Editor);
        ui("HER-170-C: the type there and back, the kind, attachments, an older record unchanged after opening", Heritage170Types);
        ui("HER-170-C: a letter of more pages, a book of a hundred pages", Heritage170Long);
        ui("HER-170: look of the windows and of the editor in both themes and sizes", Heritage170Look);
        ui("HER-170: Backup V2 and its restore keep the pages", Heritage170Backup);
    }

    /// <summary>Simple drawn views, so that the pictures can be told apart on a screenshot.</summary>
    private static string[] Scans170(string folder, string name, int count, bool backs = true, uint w = 700, uint h = 1000)
    {
        Directory.CreateDirectory(folder);
        MagickColor[] hills = [MagickColors.DarkSeaGreen, MagickColors.OliveDrab, MagickColors.CadetBlue, MagickColors.RosyBrown, MagickColors.SteelBlue, MagickColors.Peru];
        var files = new List<string>();
        for (int i = 1; i <= count; i++)
        {
            string file = Path.Combine(folder, $"{name}_{i}.jpg");
            bool back = backs && i % 2 == 0;
            using var image = new MagickImage(back ? new MagickColor("#e9dec4") : new MagickColor("#cfdad6"), w, h);
            var draw = new Drawables();
            if (back) for (int line = 0; line < 9; line++) draw.FillColor(new MagickColor("#8d8068")).Rectangle(w * .12, h * (.2 + line * .07), w * (.5 + line * 7 % 4 * .1), h * (.2 + line * .07) + 9);
            else draw.FillColor(hills[i % hills.Length]).Polygon(new PointD(0, h * .7), new PointD(w * (.25 + i % 5 * .12), h * .35), new PointD(w, h * .75), new PointD(w, h), new PointD(0, h));
            draw.Draw(image);
            image.Write(file, MagickFormat.Jpeg);
            files.Add(file);
        }
        return [.. files];
    }

    private static Session Heritage170Session(Env env, Size? size = null)
    {
        string media = Path.Combine(env.Root, "media");
        Directory.CreateDirectory(media);
        MakeTestImage(Path.Combine(media, "lic.jpg"), MagickColors.Coral, 1200, 800);
        MakeTestImage(Path.Combine(media, "rub.jpg"), MagickColors.Teal, 1200, 800);
        string json = Path.Combine(env.Root, "her170.json");
        File.WriteAllText(json, """
        {
          "version": "1.7.0",
          "postcards": [
            { "id": "P000001", "documentType": "postcard", "title": "Vzorov", "city": "Vzorov", "notes": "Zůstane.", "imageFrontRelativePath": "lic.jpg", "imageFrontFileName": "lic.jpg", "imageBackRelativePath": "rub.jpg", "imageBackFileName": "rub.jpg" },
            { "id": "P000002", "documentType": "letter", "title": "Dopis", "city": "Vzorov", "imageFrontRelativePath": "lic.jpg", "imageFrontFileName": "lic.jpg" },
            { "id": "P000003", "documentType": "postcard", "title": "Prázdná", "city": "Vzorov" }
          ]
        }
        """);
        var session = new Session(env, size: size ?? new(1600, 1000));
        session.Import(json, "Sbírka");
        session.View.Store.SetMediaFolder("Sbírka", media);
        session.View.Thumbnails!.ClearMemory();
        if (session.View.NoticeText != null) Press(session.View, "ArchivistDismiss");
        return session;
    }

    private static CatalogItem[] Items170(ArchivistWorkspace view) => [.. view.Catalog!.Catalog.Items];
    private static DocumentOverview Structure(ArchivistWorkspace view, string id) => DocumentStructure.Read(Record(view, id));
    private static string Shown170(ArchivistWorkspace view) => string.Join('|', view.Editor.Stage.Tiles.Items.Select(g => g.Title));
    private static void Choice170(Form dialog, string name) { var card = Find<ChoiceCard>(dialog, name); Check(card.Visible, name + " is not offered"); card.Checked = true; Application.DoEvents(); }
    private static void SetType170(ArchivistWorkspace view, string text) { var box = Find<FluentComboBox>(view, "ArchivistEditType"); box.SelectedIndex = box.Items.Cast<object>().ToList().FindIndex(o => o.ToString() == text); Application.DoEvents(); }
    private static void SetKind170(ArchivistWorkspace view, string text) { var box = Find<FluentComboBox>(view, "ArchivistEditKind"); Check(box.Visible, "the kind is not offered"); box.SelectedIndex = box.Items.Cast<object>().ToList().FindIndex(o => o.ToString() == text); Application.DoEvents(); }

    private static void Heritage170Drop()
    {
        using var env = new Env();
        using var session = Heritage170Session(env);
        var view = session.View;
        string media = Path.Combine(env.Root, "media"), outside = Path.Combine(env.Root, "venku");
        string[] ten = Scans170(Path.Combine(outside, "deset"), "pohled", 10, backs: false, 900, 600);
        string note = Path.Combine(outside, "poznamka.txt");
        File.WriteAllText(note, "není obrázek");
        string files = MediaTree(media);
        int records = Items170(view).Length;
        bool Create(params string[] dropped) { var task = view.CreateRecordsFromImagesAsync(dropped); session.Await(task); return task.Result; }

        // Closing the question leaves nothing.
        var asked = Answers(session, On<AddImagesDialog>(d => { Check(d.OutcomeText.Contains("10 záznamů"), d.OutcomeText); Press(d, "AddImagesCancel"); }));
        Check(!Create([.. ten, note]) && MediaTree(media) == files && Items170(view).Length == records, "a cancel copies nothing");
        Check(asked().Contains("nejsou podporované obrázky: 1"), "the skipped file is named");

        // Explorer waits for the end of a drop, so the question comes only after it.
        bool open = false;
        asked = Answers(session, On<AddImagesDialog>(d => { open = true; Press(d, "AddImagesCancel"); }));
        typeof(GalleryView).GetMethod("OnDragDrop", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(Find<GalleryView>(view, "ArchivistGallery"), [new DragEventArgs(Dropped(ten), 1, 0, 0, DragDropEffects.Copy, DragDropEffects.Copy)]);
        Check(!open, "the question is inside the drop");
        Pump(() => open); asked();

        // Ten postcards with one confirmation.
        asked = Answers(session, On<AddImagesDialog>(d => Press(d, "AddImagesOk")));
        Check(Create(ten) && Items170(view).Length == records + 10, "ten postcards " + view.NoticeText);
        asked();
        var made = Items170(view).TakeLast(10).ToArray();
        Check(made.All(i => i.DocumentType == "postcard" && i.Text("imageFrontRelativePath").EndsWith("_front.jpg")) && made[0].Text("title") == "pohled_1" && made[9].Text("title") == "pohled_10", "in the natural order");
        records += 10;

        // One image as a photograph by its own choice, another by the common one.
        asked = Answers(session, On<AddImagesDialog>(d => { Menu(d.BuildMenu(0), "AddImagesType.photograph"); Check(d.Tiles.Items[0].Choice == "Fotografie", "chosen"); Press(d, "AddImagesOk"); }));
        Check(Create(ten[0]) && Items170(view)[^1].DocumentType == "photograph", "a photograph");
        asked();
        records++;

        // Mixed: six of ten images are one accordion fold without backs, the others stay on their own.
        asked = Answers(session, On<AddImagesDialog>(d =>
        {
            var all = Find<FluentComboBox>(d, "AddImagesAll");
            Check(all.Bottom <= all.Parent!.ClientSize.Height, $"the type for all is cut off: {all.Bottom} > {all.Parent!.ClientSize.Height}");
            all.SelectedIndex = all.Items.IndexOf("Faktura");
            d.Tiles.Tick(Enumerable.Range(4, 6));
            Press(d, "AddImagesJoin");
            // Split again, every image has the type it had before.
            Menu(d.BuildMenu(4), "AddImagesSplit");
            Check(d.Tiles.Items.Count == 10 && d.Tiles.Items.All(t => t.Choice == "Faktura"), "the types after the split: " + string.Join(", ", d.Tiles.Items.Select(t => t.Choice)));
            d.Tiles.Tick(Enumerable.Range(4, 6));
            Press(d, "AddImagesJoin");
            Check(d.Tiles.Items.Count == 5 && d.Tiles.Items[4].Choice == "Leporelo, 6 panelů" && d.OutcomeText.Contains("5 záznamů"), d.OutcomeText + d.Tiles.Items[^1].Choice);
            Press(d, "AddImagesOk");
        }), On<NewPagesDialog>(d => { Choice170(d, "NewPagesScans.FrontsOnly"); Check(Find<FluentButton>(d, "NewPagesOk").Text == "Spojit do dokumentu", "joining creates nothing yet"); Press(d, "NewPagesOk"); }), On<NewPagesDialog>(d => { Choice170(d, "NewPagesScans.FrontsOnly"); Press(d, "NewPagesOk"); }));
        Check(Create(ten) && Items170(view).Length == records + 5, "a mixed import " + view.NoticeText);
        asked();
        made = [.. Items170(view).TakeLast(5)];
        var fold = DocumentStructure.Read(made[4]);
        Check(made.Take(4).All(i => i.DocumentType == "invoice") && fold.Panels.Count == 6 && fold.Panels.All(p => p.SideA!.HasScan && p.SideB == null), "four invoices and a fold of fronts");
        records += 5;
        files = MediaTree(media);

        // A failing disk: neither records nor copies.
        view.Store.Hooks = FailingDisk;
        asked = Answers(session, On<AddImagesDialog>(d => Press(d, "AddImagesOk")));
        Check(!Create(ten), "the failure is told");
        asked();
        view.Store.Hooks = null;
        Check(MediaTree(media) == files && Items170(view).Length == records && view.NoticeText != null, "a failed save leaves no copies: " + view.NoticeText);
        // A file that is no picture inside stops the whole import and is named.
        string broken = Path.Combine(outside, "vadny.jpg");
        File.WriteAllText(broken, "není obrázek");
        asked = Answers(session, On<AddImagesDialog>(d => Press(d, "AddImagesOk")));
        Check(!Create(ten[0], broken) && view.NoticeText!.Contains("vadny.jpg") && MediaTree(media) == files, "the broken file is named: " + view.NoticeText);
        asked();
    }

    private static void Heritage170NewDocument()
    {
        using var env = new Env();
        using var session = Heritage170Session(env);
        var view = session.View;
        string outside = Path.Combine(env.Root, "venku"), media = Path.Combine(env.Root, "media");
        string[] twelve = Scans170(outside, "krkonose", 12);
        string Plan(NewPagesDialog d) => string.Join(' ', d.Tiles.Items.Select(g => string.Join('+', g.Tiles.Select(t => Path.GetFileNameWithoutExtension(t.File)!["krkonose_".Length..]))));

        // Twelve scans, one drop, one record; back returns to the first question.
        string before = MediaTree(media);
        var asked = Answers(session, On<AddImagesDialog>(d => { Choice170(d, "AddImagesOne"); Press(d, "AddImagesOk"); Check(d.DialogResult == DialogResult.None && d.Visible, "back"); Press(d, "AddImagesOk"); }),
            On<NewPagesDialog>(d => Press(d, "NewPagesBack")),
            On<NewPagesDialog>(d =>
            {
                Check(Plan(d) == "1+2 3+4 5+6 7+8 9+10 11+12", Plan(d));
                Choice170(d, "NewPagesScans.FrontsThenBacks"); Check(Plan(d) == "1+7 2+8 3+9 4+10 5+11 6+12", Plan(d));
                Find<FluentCheckBox>(d, "NewPagesReverse").Checked = true; Check(Plan(d) == "1+12 2+11 3+10 4+9 5+8 6+7", Plan(d));
                Choice170(d, "NewPagesScans.FrontsOnly"); Check(d.Tiles.Items.Count == 12 && d.OutcomeText.Contains("12 panelů"), Plan(d));
                Choice170(d, "NewPagesKind.booklet");
                Check(d.Tiles.Items[0].Title == "Přední obálka" && d.Tiles.Items[^1].Title == "Zadní obálka" && d.Tiles.Items[1].Title == "Strana 1", "covers");
                Find<FluentCheckBox>(d, "NewPagesCovers").Checked = false; Check(d.Tiles.Items[0].Title == "Strana 1", "no covers");
                Choice170(d, "NewPagesKind.accordionFold"); Choice170(d, "NewPagesScans.Alternating");
                // The keyboard moves and leaves out.
                d.Tiles.Pick(0); Key(d.Tiles, Keys.Control | Keys.Right); Check(Plan(d).StartsWith("2+1 3+4") && d.Tiles.Selected == 1, Plan(d));
                Key(d.Tiles, Keys.Control | Keys.Left); Check(Plan(d).StartsWith("1+2 3+4") && d.Tiles.Selected == 0, Plan(d));
                Press(d, "NewPagesOk");
            }));
        var task = view.CreateRecordsFromImagesAsync(twelve);
        session.Await(task);
        asked();
        string id = Items170(view)[^1].Id;
        var fold = Structure(view, id);
        Check(task.Result && fold.Panels.Count == 6 && fold.Pages.Count == 12 && fold.Pages.All(p => p.HasScan) && Record(view, id).Text("title") == "krkonose", "one record, six panels " + view.NoticeText);
        Check(fold.Pages.Select(p => p.RelativePath).Distinct().Count() == 12 && MediaTree(media).Split('\n').Length == before.Split('\n').Length + 12, "each scan once");
        Check(view.Editing && view.Editor.Draft!.Id == id && !view.Editor.IsDirty && Shown170(view) == "Panel 1|Panel 2|Panel 3|Panel 4|Panel 5|Panel 6", "the editor is open: " + Shown170(view));
        session.Await(view.LeaveDraft());

        // Only fronts: no empty backs in the record, in the strip or in the numbers; leaving one out and a move by the mouse.
        asked = Answers(session, On<AddImagesDialog>(d => { Choice170(d, "AddImagesOne"); Press(d, "AddImagesOk"); }), On<NewPagesDialog>(d =>
        {
            Choice170(d, "NewPagesScans.FrontsOnly");
            d.Tiles.Pick(5); Key(d.Tiles, Keys.Delete); Check(d.Tiles.Items.Count == 5, "left out");
            Drag170(d.Tiles, 4, 0); Check(Plan(d) == "5 1 2 3 4", Plan(d));
            Press(d, "NewPagesOk");
        }));
        session.Await(view.CreateRecordsFromImagesAsync([.. twelve.Take(6)]));
        asked();
        id = Items170(view)[^1].Id;
        fold = Structure(view, id);
        Check(fold.Panels.Count == 5 && fold.Pages.Count == 5 && fold.ScannedCount == 5 && fold.SummaryBadge == "5 panelů" && fold.Panels.All(p => p.SideB == null), "five fronts");
        Check(view.Editor.Stage.Tiles.Items.All(g => g.Tiles.Count == 1), "one picture for a panel");
        // A back can come later.
        Menu(view.Editor.Stage.BuildMenu()!, "ArchivistPageAddBack");
        Check(view.Editor.Stage.Selected is { Side: "B", HasScan: false } && view.Editor.Stage.Tiles.Items[0].Tiles.Count == 2, "a back");
        asked = Answers(session, On<UnsavedDialog>(d => Press(d, "ArchivistUnsavedDiscard")));
        session.Await(view.LeaveDraft());
        asked();
        OpenDetail(view, id);
        Check(view.Profile.Stage.Cards.Count(c => c.Visible) == 1 && !view.Profile.Stage.Prompt.Visible, "the detail asks for no back of a fold with fronts only");
        Check(view.Profile.Stage.PartsText.StartsWith("5 panelů · ") && view.Profile.Stage.Cards.First(c => c.Visible).Chip.StartsWith("Panel 1"), "the detail counts panels: " + view.Profile.Stage.PartsText);
        Check(!CatalogText.Kept(Record(view, id)).Contains("obrázky"), "the pages are in the strip: " + CatalogText.Kept(Record(view, id)));
        using (var viewer = new MultiPageViewerDialog(new DialogTheme(true), fold, "Leporelo", "Sbírka", media, null, null))
        {
            viewer.Show(session.Shell);
            Application.DoEvents();
            string words = string.Join('\n', All(viewer).Where(c => c.Visible).Select(c => c.Text));
            Check(!All(viewer).Any(c => c.Name == "ViewerAccordionSide" && c.Visible && c.Enabled), "no side B is offered: " + words);
            if (_screenshots != null) Capture(viewer, "her170-prohlizec-jen-lice");
            viewer.Close();
        }
    }

    private static void Drag170(PageTiles tiles, int from, int to)
    {
        void Mouse(string name, Point at) => typeof(Control).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(tiles, [new MouseEventArgs(MouseButtons.Left, 1, at.X, at.Y, 0)]);
        Point Middle(int tile) { var r = tiles.TileBounds(tile); return new(r.X + r.Width / 2, r.Y + r.Height / 2); }
        Mouse("OnMouseDown", Middle(from)); Mouse("OnMouseMove", Middle(to)); Mouse("OnMouseUp", Middle(to));
        Application.DoEvents();
    }

    private static void Heritage170Editor()
    {
        using var env = new Env();
        using var session = Heritage170Session(env);
        var view = session.View;
        string media = Path.Combine(env.Root, "media"), outside = Path.Combine(env.Root, "venku"), files = MediaTree(media);
        string[] scans = Scans170(outside, "strana", 6);
        var editor = view.Editor;

        // The reported way: a postcard made from a picture becomes a fold and gets other scans; its front stays the first page.
        view.Pick("P000001"); view.StartEdit();
        Check(!editor.Stage.Visible && editor.FrontSlot.Visible, "a postcard keeps its two sides");
        SetType170(view, "Vícestránkový dokument"); SetKind170(view, "Leporelo");
        Check(editor.Stage.Visible && !editor.FrontSlot.Visible && !editor.FrontSide.Visible && Shown170(view) == "Panel 1", "one panel: " + Shown170(view));
        CheckForm(view, "pages", 1);
        var asked = Answers(session, On<NewPagesDialog>(d => { Check(!All(d).OfType<ChoiceCard>().Any(c => c.Name.StartsWith("NewPagesKind")), "the kind is given"); Press(d, "NewPagesOk"); }));
        editor.Stage.Tiles.SimulateDrop(Dropped(scans[0], scans[1], scans[2], scans[3]), new(5, 5));
        asked();
        Check(Shown170(view) == "Panel 1|Panel 2|Panel 3" && editor.Stage.Selected!.Label == "Panel 2 – líc" && MediaTree(media) == files, "added " + Shown170(view) + editor.Stage.Selected!.Label);
        // The strip moves a panel, the menu swaps, the form writes.
        editor.Stage.Tiles.Pick(4); Key(editor.Stage.Tiles, Keys.Control | Keys.Left);
        Check(editor.Stage.Selected!.Label == "Panel 2 – líc" && editor.Pages!.Files[editor.Stage.Selected.Ref] == scans[2], "moved");
        Menu(editor.Stage.BuildMenu()!, "ArchivistPageSwap");
        Check(editor.Stage.Selected!.Label == "Panel 2 – rub", "swapped");
        Find<FluentTextBox>(editor, "ArchivistPageNote").Text = "Natržený roh";
        var state = Find<FluentComboBox>(editor, "ArchivistPageState");
        state.SelectedIndex = state.Items.Cast<object>().ToList().FindIndex(o => o.ToString() == "Poškozená");
        Check(!Find<Control>(editor, "ArchivistPageRole").Visible, "a panel needs no kind of page");
        // One more scan onto the large picture replaces with a question; onto an empty page without one.
        asked = Answers(session, No, Yes);
        var chosen = editor.Stage.Selected.Ref;
        void Replace()
        {
            string before = editor.Pages!.Files[chosen];
            typeof(PagePicture).GetMethod("OnDragDrop", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(editor.Stage.Picture, [new DragEventArgs(Dropped(scans[5]), 1, 0, 0, DragDropEffects.Copy, DragDropEffects.Copy)]);
            Check(editor.Pages.Files[chosen] == before, "the drop ends before its question");
            Application.DoEvents();
        }
        Replace(); Check(editor.Pages!.Files[chosen] == scans[3 - 0] || editor.Pages.Files[chosen] == scans[2], "refused");
        Replace(); Check(editor.Pages.Files[chosen] == scans[5], "replaced");
        asked();
        // The first page: unlink and return.
        editor.Stage.Tiles.Pick(0);
        Menu(editor.Stage.BuildMenu()!, "ArchivistPageUnlink"); Check(!editor.Stage.Selected!.HasScan, "unlinked");
        Press(editor.Stage, "ArchivistPageReturn"); Check(editor.Stage.Selected!.RelativePath == "lic.jpg", "returned");
        // The removal asks, and the last panel goes.
        editor.Stage.Tiles.Pick(5);
        asked = Answers(session, No, Yes);
        Key(editor.Stage.Tiles, Keys.Delete); Check(editor.Pages.View.Panels.Count == 3, "kept");
        Key(editor.Stage.Tiles, Keys.Delete); Check(editor.Pages.View.Panels.Count == 2, "removed");
        asked();
        if (_screenshots != null) { editor.Stage.Tiles.Pick(3); Pump(() => editor.Stage.Picture.SharpEdge > 0); Capture(session.Shell, "her170-editor-zmeny"); }

        // Cancel leaves nothing; then the same once more and saved.
        asked = Answers(session, On<UnsavedDialog>(d => Press(d, "ArchivistUnsavedDiscard")));
        session.Await(view.LeaveDraft()); asked();
        Check(MediaTree(media) == files && Record(view, "P000001").DocumentType == "postcard" && Structure(view, "P000001").Pages.Count(p => p.HasScan) <= 2, "a cancel leaves no trace");

        view.Pick("P000001"); view.StartEdit();
        SetType170(view, "Vícestránkový dokument"); SetKind170(view, "Leporelo");
        asked = Answers(session, On<NewPagesDialog>(d => Press(d, "NewPagesOk")));
        editor.AddPages(scans[..4]); asked();
        view.Store.Hooks = FailingDisk;
        var save = view.SaveDraft(); session.Await(save);
        Check(!save.Result && view.Editing && editor.IsDirty && MediaTree(media) == files, "a failed save keeps the draft and no copies: " + view.NoticeText);
        view.Store.Hooks = null;
        save = view.SaveDraft(); session.Await(save);
        var stored = Structure(view, "P000001");
        Check(save.Result && !view.Editing && stored.Panels.Count == 3 && stored.Pages[0].RelativePath == "lic.jpg" && stored.Pages[1].RelativePath == "rub.jpg" && stored.CoverPage!.RelativePath == "lic.jpg" && stored.Pages.All(p => p.HasScan), "saved: " + string.Join('|', stored.Pages.Select(p => p.RelativePath)));
        Check(Record(view, "P000001").Text("notes") == "Zůstane." && Record(view, "P000001").Text("imageFrontRelativePath") == "lic.jpg", "the rest stays");
        Check(MediaTree(media).Split('\n').Length == files.Split('\n').Length + 4 && files.Split('\n').All(MediaTree(media).Contains), "only new files");

        // Only a page changes, not the record.
        view.Pick("P000001"); view.StartEdit();
        editor.Stage.Tiles.Pick(2);
        Menu(editor.Stage.BuildMenu()!, "ArchivistPageTitle");
        Check(editor.IsDirty, "the title page is a change");
        save = view.SaveDraft(); session.Await(save);
        Check(save.Result && Structure(view, "P000001").CoverPage!.Label == "Panel 2 – líc" && Record(view, "P000001").Text("imageFrontRelativePath") == Structure(view, "P000001").CoverPage!.RelativePath, "the title page is in the gallery");

        // A new document written from nothing, first without scans.
        session.Await(view.StartNew());
        SetType170(view, "Vícestránkový dokument"); SetKind170(view, "Kniha");
        Check(editor.Stage.Empty && Find<Control>(editor, "ArchivistPagesPick").Visible && !Find<Control>(editor, "ArchivistEditorCard.page").Visible, "the large place for the pages");
        Input<TextBox>(session, "title").Text = "Kniha bez skenů";
        save = view.SaveDraft(); session.Await(save);
        string id = Items170(view)[^1].Id;
        Check(save.Result && Record(view, id).DocumentType == "book" && Structure(view, id).Pages.Count == 0, "a book without pages");
        view.Pick(id); view.StartEdit();
        view.PickImageFiles = (_, several) => { Check(several, "several files"); return scans; };
        asked = Answers(session, On<NewPagesDialog>(d => Press(d, "NewPagesOk")));
        Press(editor.Stage, "ArchivistPagesPick"); asked();
        Check(Shown170(view) == "Přední desky|Strana 1|Strana 2|Strana 3|Strana 4|Zadní desky", Shown170(view));
        save = view.SaveDraft(); session.Await(save);
        Check(save.Result && Structure(view, id).ScannedCount == 6 && view.Store.Open("Sbírka").Catalog.Items.Count() == 4, "on the disk");
    }

    private static void Heritage170Types()
    {
        using var env = new Env();
        using var session = Heritage170Session(env);
        var view = session.View;
        var editor = view.Editor;
        string outside = Path.Combine(env.Root, "venku"), fresh = Scans170(outside, "novy", 1)[0];
        var before = Stored(env, "Sbírka");

        // There and back without a trace, also with a new side that waits for the save.
        view.Pick("P000001"); view.StartEdit();
        foreach (string type in (string[])["Vícestránkový dokument", "Dopis", "Vícestránkový dokument", "Pohlednice"]) SetType170(view, type);
        Check(!editor.IsDirty && editor.FrontSlot.Visible && editor.FrontSlot.Stored == "lic.jpg" && !editor.Stage.Visible, "there and back is a change: " + editor.StatusText);
        editor.FrontSlot.Accept(fresh);
        SetType170(view, "Vícestránkový dokument");
        Check(editor.Pages!.Files.Values.Single() == fresh && editor.Pages.View.Pages.Count == 2, "the new front goes along");
        SetType170(view, "Pohlednice");
        Check(editor.FrontSlot.Pending == fresh && editor.BackSlot.Stored == "rub.jpg", "and back");
        // The kind there and back keeps the pairs of panels.
        SetType170(view, "Vícestránkový dokument"); SetKind170(view, "Leporelo");
        Check(editor.Pages.View.Panels.Count == 1, "a pair");
        SetKind170(view, "Kniha"); Check(Shown170(view) == "Strana 1|Strana 2", Shown170(view));
        SetKind170(view, "Leporelo"); Check(editor.Pages.View.Panels.Count == 1 && editor.Pages.View.Panels[0].SideB != null, "the pair again");
        // Too many pages have no way to a postcard; it is said and nothing changes.
        editor.AddPages([fresh]);
        SetType170(view, "Fotografie");
        Check(Find<FluentComboBox>(view, "ArchivistEditType").Text == "Vícestránkový dokument" && editor.StatusText.Contains("3 strany") && editor.Pages!.MainPages == 3, "refused: " + editor.StatusText);
        // Two pages have one.
        Key(editor.Stage.Tiles, Keys.End);
        var asked = Answers(session, Yes);
        Key(editor.Stage.Tiles, Keys.Delete); asked();
        SetType170(view, "Fotografie");
        Check(editor.FrontSlot.Visible && editor.FrontSlot.Pending == fresh && editor.BackSlot.Stored == "rub.jpg", "a photograph with both sides: " + editor.FrontSlot.Pending + editor.BackSlot.Stored);
        var save = view.SaveDraft(); session.Await(save);
        Check(save.Result && Record(view, "P000001").DocumentType == "photograph" && Record(view, "P000001").Text("imageBackRelativePath") == "rub.jpg" && Record(view, "P000001").Text("imageFrontRelativePath") == "P000001_front.jpg", "saved as a photograph: " + view.NoticeText + Record(view, "P000001").Text("imageFrontRelativePath"));

        // Attachments of a fold are at the end of the strip and go back with one button.
        view.Pick("P000003"); view.StartEdit();
        SetType170(view, "Vícestránkový dokument"); SetKind170(view, "Leporelo");
        editor.AddPages([fresh]);
        Check(editor.PartsText.Contains("Zatím žádné"), editor.PartsText);
        Menu(editor.BuildPartMenu(), "ArchivistAddPart.cover");
        Check(editor.PartsText == "Obálka / přebal" && editor.Stage.Selected is { IsMainDocument: false } && Shown170(view) == "Panel 1|Obálka / přebal", editor.PartsText + Shown170(view));
        CheckForm(view, "an attachment", 1);
        Press(editor, "ArchivistUndoParts");
        Check(editor.Stage.Empty && editor.PartsText.Contains("Zatím žádné"), "all pages returned");
        asked = Answers(session, On<UnsavedDialog>(d => Press(d, "ArchivistUnsavedDiscard")));
        session.Await(view.LeaveDraft()); asked();

        // An older fold with the parts of a postcard inside: opening changes nothing, the next save puts it right.
        view.Store.Commit(view.Catalog!, c => { var draft = RecordDraft.Edit(c.Items.Single(i => i.Id == "P000002")); draft.SetType("accordionFold"); c.Edit(draft, DateTimeOffset.UtcNow); }, default);
        session.Await(view.Reload());
        before = Stored(env, "Sbírka");
        view.Pick("P000002"); view.StartEdit();
        Check(!editor.IsDirty && Shown170(view) == "Panel 1" && !Find<FluentButton>(editor, "ArchivistSave").Enabled, "only opened: " + Shown170(view));
        session.Await(view.LeaveDraft());
        Check(Differences(before, Stored(env, "Sbírka")) == "", "opening saved something");
        view.Pick("P000002"); view.StartEdit();
        Input<TextBox>(session, "notes").Text = "opraveno";
        save = view.SaveDraft(); session.Await(save);
        Check(save.Result && Structure(view, "P000002") is { Panels: [{ SideB: null, SideA.RelativePath: "lic.jpg" }] }, "put right with the save");
    }

    private static void Heritage170Long()
    {
        using var env = new Env();
        using var session = Heritage170Session(env, new(2322, 1276));
        var view = session.View;
        var editor = view.Editor;
        string outside = Path.Combine(env.Root, "venku");
        string[] scans = Scans170(outside, "list", 100, backs: false, 1400, 2000);
        view.Pick("P000002"); view.StartEdit();
        Menu(editor.BuildPartMenu(), "ArchivistAddPage");
        editor.Stage.SimulateDrop(Dropped(scans[0]));
        Check(editor.Draft!.Type == "letter" && editor.Pages!.MainPages == 4 && Find<FluentComboBox>(view, "ArchivistEditType").Text == "Dopis", "a letter stays a letter: " + editor.Pages!.MainPages);
        var save = view.SaveDraft(); session.Await(save);
        view.Pick("P000002"); view.StartEdit();
        Check(save.Result && editor.Stage.Visible && editor.Pages!.MainPages == 4 && editor.Stage.Tiles.Items[0].Tiles[0].Stored == "lic.jpg", "its pages come again");
        session.Await(view.LeaveDraft());

        view.Pick("P000003"); view.StartEdit();
        SetType170(view, "Vícestránkový dokument"); SetKind170(view, "Kniha");
        var asked = Answers(session, On<NewPagesDialog>(d => Press(d, "NewPagesOk")));
        editor.AddPages(scans); asked();
        Check(editor.Pages!.MainPages == 100 && editor.Stage.Tiles.Overflows, "a hundred pages");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 50; i++) { Key(editor.Stage.Tiles, Keys.Right); editor.Stage.Tiles.Refresh(); }
        long each = watch.ElapsedMilliseconds / 50;
        Console.WriteLine($"HER-170: one step in the strip of 100 pages {each} ms");
        Check(each < 120, $"the strip is slow: {each} ms");
        Key(editor.Stage.Tiles, Keys.End);
        Check(editor.Stage.Tiles.ClientRectangle.Contains(editor.Stage.Tiles.TileBounds(99)), "the last page is seen");
        Pump(() => editor.Stage.Picture.SharpEdge > 0);
        if (_screenshots != null) { Thread.Sleep(500); Capture(session.Shell, "her170-kniha-100-stran"); }
        watch.Restart();
        save = view.SaveDraft(); session.Await(save);
        Console.WriteLine($"HER-170: a book of 100 new pages saved in {watch.ElapsedMilliseconds} ms");
        Check(save.Result && Structure(view, "P000003").ScannedCount == 100, "saved " + view.NoticeText);
        view.Pick("P000003");
        watch.Restart();
        view.StartEdit(); Application.DoEvents();
        Console.WriteLine($"HER-170: the book opened in the editor in {watch.ElapsedMilliseconds} ms");
        session.Await(view.LeaveDraft());
    }

    private static void Heritage170Look()
    {
        using var env = new Env();
        using var session = Heritage170Session(env, new(2322, 1276));
        var view = session.View;
        var editor = view.Editor;
        string outside = Path.Combine(env.Root, "venku");
        string[] fold = Scans170(outside, "krkonose", 12), cards = Scans170(Path.Combine(outside, "p"), "pohled", 4, backs: false, 900, 600);
        var asked = Answers(session, On<AddImagesDialog>(d => { Choice170(d, "AddImagesOne"); Press(d, "AddImagesOk"); }), On<NewPagesDialog>(d => Press(d, "NewPagesOk")));
        session.Await(view.CreateRecordsFromImagesAsync(fold)); asked();
        session.Await(view.LeaveDraft());
        string id = Items170(view)[^1].Id;
        void Settled(PageTiles tiles) { Pump(() => tiles.Items.SelectMany(g => g.Tiles).Where((_, i) => tiles.ClientRectangle.IntersectsWith(tiles.TileBounds(i))).All(t => !t.HasPicture || !tiles.Pictures!.Get(t).Loading)); tiles.Refresh(); }
        foreach (var theme in new[] { HubTheme.Dark, HubTheme.Light })
        {
            session.Shell.SetTheme(theme);
            string look = theme.ToString().ToLowerInvariant();
            asked = Answers(session, On<AddImagesDialog>(d =>
            {
                Settled(d.Tiles); CheckDialog(d, 1); d.Tiles.Tick([0, 1, 2]); Capture(d, "her170-co-pridavate-" + look);
                Choice170(d, "AddImagesOne"); Press(d, "AddImagesOk"); Press(d, "AddImagesCancel");
            }), On<NewPagesDialog>(d =>
            {
                Settled(d.Tiles); CheckDialog(d, 1); Capture(d, "her170-novy-leporelo-" + look);
                Choice170(d, "NewPagesScans.FrontsThenBacks"); CheckDialog(d, 1);
                Choice170(d, "NewPagesScans.FrontsOnly"); Settled(d.Tiles); Capture(d, "her170-novy-jen-lice-" + look);
                Choice170(d, "NewPagesKind.book"); Settled(d.Tiles); CheckDialog(d, 1); Capture(d, "her170-novy-kniha-" + look);
                Press(d, "NewPagesBack");
            }));
            session.Await(view.CreateRecordsFromImagesAsync([.. fold.Take(6), .. cards])); asked();
            foreach (var size in new[] { new Size(2322, 1276), new Size(1280, 800), session.Shell.MinimumSize })
            {
                session.Shell.Size = size;
                view.Pick(id); view.StartEdit();
                editor.Stage.Tiles.Pick(4);
                Application.DoEvents();
                string state = $"{size.Width}×{size.Height} {look}";
                CheckForm(view, state, 1); CheckStage170(editor.Stage, state);
                Pump(() => editor.Stage.Picture.SharpEdge > 0); Settled(editor.Stage.Tiles);
                Capture(session.Shell, $"her170-leporelo-{size.Width}-{look}");
                session.Await(view.LeaveDraft());
                view.Pick("P000003"); view.StartEdit();
                SetType170(view, "Vícestránkový dokument"); SetKind170(view, "Kniha");
                CheckForm(view, "an empty book " + state, 1); CheckStage170(editor.Stage, "an empty book " + state);
                Capture(session.Shell, $"her170-prazdna-kniha-{size.Width}-{look}");
                SetType170(view, "Pohlednice");
                Check(!editor.IsDirty, "nothing changed");
                session.Await(view.LeaveDraft());
            }
        }
    }

    private static void CheckStage170(PageStage stage, string state)
    {
        var shown = stage.Controls.Cast<Control>().Where(c => c.Visible).ToArray();
        foreach (var control in shown)
        {
            Check(stage.ClientRectangle.Contains(control.Bounds), $"{control.Name} is out at {state}: {control.Bounds} in {stage.ClientSize}");
            foreach (var other in shown) Check(control == other || !control.Bounds.IntersectsWith(other.Bounds), $"{control.Name} {control.Bounds} overlaps {other.Name} {other.Bounds} at {state}");
            if (control is FluentButton button) Check(TextRenderer.MeasureText(button.Text, button.Font).Width <= button.Width, $"{button.Text} does not fit at {state}");
        }
    }

    private static void Heritage170Backup()
    {
        BackupTrip160(store =>
        {
            store.Commit(store.Open("Sbírka"), c =>
            {
                string id = c.Items.First().Id;
                var pages = PageDraft.New("accordionFold");
                pages.Add([.. Enumerable.Range(0, 6).Select(i => new PlannedPage($"s{i}.jpg", i, "panel", i % 2 == 0 ? "A" : "B", i / 2))]);
                pages.Update(pages.View.Pages[3].Ref, note: "Natržený roh", condition: PageCondition.Damaged);
                var draft = RecordDraft.Edit(c.Items.First()); draft.SetType("accordionFold"); c.Edit(draft, DateTimeOffset.UtcNow);
                c.WritePages(id, pages, (file, name) => new(name, name, file, true), DateTimeOffset.UtcNow);
            }, default);
        }, after => Check(after.Contains(" roh\"") && after.Contains("panel-3-b"), "the pages are restored: " + after));
    }
}
