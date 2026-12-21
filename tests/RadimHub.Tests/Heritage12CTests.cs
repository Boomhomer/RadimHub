using RadimHub.Contracts;
using System.Text;
using ImageMagick;
using RadimHub.Archivist;
using RadimHub.Controls;
using RadimHub.Modules.Archivist.UI;

/// <summary>Heritage 1.2.0 Checkpoint C in the real workspace. Synthetic files only.</summary>
internal static partial class ArchivistTests
{
    private static string MediaTree(string folder) => string.Join('\n', Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
        .Select(f => $"{Path.GetRelativePath(folder, f)} {StrictJson.Sha256(File.ReadAllBytes(f))}"));

    private static void Heritage12Relink()
    {
        using var env = new Env();
        string media = Path.Combine(env.Root, "media");
        foreach (var (file, color) in new[] { ("nova/A.jpg", MagickColors.Coral), ("nova/B.jpg", MagickColors.Teal), ("1/dup.jpg", MagickColors.Olive), ("2/dup.jpg", MagickColors.Plum) })
            MakeTestImage(Path.Combine(media, file.Replace('/', Path.DirectorySeparatorChar)), color, 320, 220);
        string json = Path.Combine(env.Root, "rv09.json");
        File.WriteAllText(json, """
        {
          "version": "1.7.0",
          "postcards": [
            { "id": "P000001", "documentType": "postcard", "city": "Cvikov", "imageFrontRelativePath": "stara/A.jpg", "imageFrontFileName": "A.jpg" },
            { "id": "P000002", "documentType": "postcard", "city": "Brno", "imageBackRelativePath": "stara/B.jpg", "imageBackFileName": "B.jpg" },
            { "id": "P000003", "documentType": "postcard", "city": "Aš", "imageFrontRelativePath": "x/dup.jpg", "imageFrontFileName": "dup.jpg" },
            { "id": "P000004", "documentType": "postcard", "city": "Ostrava", "imageFrontRelativePath": "gone.jpg", "imageFrontFileName": "gone.jpg" }
          ]
        }
        """, Encoding.UTF8);
        using var session = new Session(env, size: new(1280, 860));
        session.Import(json, "RV09");
        var view = session.View;
        view.Store.SetMediaFolder("RV09", media);
        string files = MediaTree(media);

        var asked = Answers(session, On<MediaDiagnosticsDialog>(d =>
        {
            Pump(() => !d.Working && d.Plan != null);
            var list = Find<ListView>(d, "ArchivistDiagList");
            string Rows() => string.Join(" | ", list.Items.Cast<ListViewItem>().Select(i => string.Join(';', i.SubItems.Cast<ListViewItem.ListViewSubItem>().Select(s => s.Text))));
            Check(d.Plan!.Fixes.Count == 2 && d.Plan.Ambiguous == 1 && d.Plan.NotFound == 1, $"plan: {d.Plan.Fixes.Count}/{d.Plan.Ambiguous}/{d.Plan.NotFound}");
            Check(Rows().Contains("→ nova/A.jpg", StringComparison.Ordinal) && Rows().Contains("→ nova/B.jpg", StringComparison.Ordinal) && Rows().Contains("Nejednoznačné (2)", StringComparison.Ordinal), "the preview names every repair: " + Rows());
            Check(d.Summary.Contains("Jednoznačně opravitelné: 2", StringComparison.Ordinal), "summary: " + d.Summary);
            var bulk = Find<FluentButton>(d, "ArchivistDiagRelinkAll");
            Check(bulk.Text == "Opravit jednoznačné (2)…" && TextRenderer.MeasureText(bulk.Text, bulk.Font).Width <= bulk.Width, "the button");
            if (_screenshots != null) Capture(d, "her12-rv09-nahled");
            // Cancelled: nothing changes.
            Press(d, "ArchivistDiagRelinkAll");
            Pump(() => bulk.Enabled);
            Check(d.Plan.Fixes.Count == 2 && MediaTree(media) == files, "a cancel changes nothing");
            // Confirmed: one save, the check runs again over the new version of the catalogue.
            Press(d, "ArchivistDiagRelinkAll");
            Pump(() => !d.Working && d.Plan is { Fixes.Count: 0 });
            Check(d.LastConcordance!.Slots.Count(s => s.Disk == "present") == 2 && d.Summary.StartsWith("Opraveno vazeb: 2.", StringComparison.Ordinal), "repaired: " + d.Summary);
            Check(Rows().Contains("Nejednoznačné (2)", StringComparison.Ordinal) && Rows().Contains("Chybí soubor", StringComparison.Ordinal) && !Rows().Contains("→", StringComparison.Ordinal), "the rest stays: " + Rows());
            if (_screenshots != null) Capture(d, "her12-rv09-hotovo");
            Press(d, "ArchivistDiagClose");
        }), No, Yes);
        session.Await(view.OpenMediaDiagnosticsAsync());
        string said = asked();
        Check(said.Contains("Soubory se nepřesouvají", StringComparison.Ordinal), "the confirmation says the files stay");
        Check(MediaTree(media) == files, "no file was moved, renamed or deleted");

        // After a restart of the workspace the catalogue still has the repaired paths.
        var reopened = new CatalogStore(env.Module).Open("RV09");
        Check(reopened.Catalog.Items.Single(i => i.Id == "P000001").Text("imageFrontRelativePath") == "nova/A.jpg" && reopened.Catalog.Items.Single(i => i.Id == "P000002").Text("imageBackRelativePath") == "nova/B.jpg"
            && reopened.Catalog.Items.Single(i => i.Id == "P000003").Text("imageFrontRelativePath") == "x/dup.jpg", "stored after a restart");
    }
}

internal static partial class ArchivistTests
{
    private static DataObject Dropped(params string[] files) { var data = new DataObject(); data.SetData(DataFormats.FileDrop, files); return data; }

    private static void Heritage12EditorDrop()
    {
        using var env = new Env();
        string media = Path.Combine(env.Root, "media"), outside = Path.Combine(env.Root, "venku");
        MakeTestImage(Path.Combine(media, "P000001_front.jpg"), MagickColors.Coral, 480, 320);
        MakeTestImage(Path.Combine(outside, "novy_lic.jpg"), MagickColors.Teal, 480, 320);
        MakeTestImage(Path.Combine(outside, "novy_rub.png"), MagickColors.Olive, 480, 320, MagickFormat.Png);
        MakeTestImage(Path.Combine(outside, "dalsi.jpg"), MagickColors.Plum, 320, 480);
        File.WriteAllText(Path.Combine(outside, "poznamka.txt"), "není obrázek");
        string json = Path.Combine(env.Root, "rv11.json");
        File.WriteAllText(json, """
        {
          "version": "1.7.0",
          "postcards": [
            { "id": "P000001", "documentType": "postcard", "title": "Cvikov", "city": "Cvikov", "imageFrontRelativePath": "P000001_front.jpg", "imageFrontFileName": "P000001_front.jpg" },
            { "id": "P000002", "documentType": "postcard", "title": "Brno", "city": "Brno" }
          ]
        }
        """, Encoding.UTF8);
        using var session = new Session(env, size: new(1280, 860));
        session.Import(json, "RV11");
        var view = session.View;
        view.Store.SetMediaFolder("RV11", media);
        string outsideFiles = MediaTree(outside);
        string Stored(string id, string side) => view.Catalog!.Catalog.Items.Single(i => i.Id == id).Text($"image{side}RelativePath");

        // The gallery says that a drop there makes new records.
        var gallery = Find<GalleryView>(view, "ArchivistGallery");
        var at = gallery.PointToScreen(new Point(40, 40));
        typeof(Control).GetMethod("OnDragEnter", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(gallery, [new DragEventArgs(Dropped(Path.Combine(outside, "dalsi.jpg")), 0, at.X, at.Y, DragDropEffects.Copy, DragDropEffects.None)]);
        Check(gallery.Dropping, "the gallery names its target");
        if (_screenshots != null) Capture(session.Shell, "her12-rv11-galerie-cil");
        typeof(Control).GetMethod("OnDragLeave", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(gallery, [EventArgs.Empty]);
        Check(!gallery.Dropping, "the hint goes with the drag");

        // An existing record: the stored front is shown, a new back needs no question, a new front asks first.
        view.Pick("P000001");
        view.StartEdit();
        var editor = view.Editor;
        var (front, back) = (editor.FrontSlot, editor.BackSlot);
        Check(front.Stored == "P000001_front.jpg" && back.Stored == null && !editor.IsDirty, "the stored sides");
        Pump(() => front.HasPreview);
        back.SimulateDrop(Dropped(Path.Combine(outside, "poznamka.txt")));
        back.SimulateDrop(Dropped(Path.Combine(outside, "novy_rub.png"), Path.Combine(outside, "dalsi.jpg")));
        Check(back.Pending == null && !editor.IsDirty, "only one image is taken");
        back.SimulateDrop(Dropped(Path.Combine(outside, "novy_rub.png")));
        Check(back.Pending == Path.Combine(outside, "novy_rub.png") && editor.IsDirty && Find<FluentButton>(editor, "ArchivistSave").Enabled, "the back is remembered");
        Pump(() => back.HasPreview);
        var asked = Answers(session, No, Yes);
        front.SimulateDrop(Dropped(Path.Combine(outside, "novy_lic.jpg")));
        Check(front.Pending == null, "a refused replacement changes nothing");
        front.SimulateDrop(Dropped(Path.Combine(outside, "novy_lic.jpg")));
        Check(front.Pending == Path.Combine(outside, "novy_lic.jpg") && front.State.StartsWith("Nový: novy_lic.jpg", StringComparison.Ordinal), "the front is replaced in the draft: " + front.State);
        Pump(() => front.HasPreview);
        Check(asked().Contains("Nahradit líc?", StringComparison.Ordinal), "the question names the side");
        if (_screenshots != null) Capture(session.Shell, "her12-rv11-editor-nahled");

        // Cancel: nothing is stored, nothing is copied.
        string mediaBefore = MediaTree(media);
        asked = Answers(session, On<UnsavedDialog>(d => Press(d, "ArchivistUnsavedDiscard")));
        session.Await(view.LeaveDraft());
        asked();
        Check(!view.Editing && MediaTree(media) == mediaBefore && Stored("P000001", "Front") == "P000001_front.jpg" && Stored("P000001", "Back") == "", "a cancel leaves no trace");

        // Again, and saved: one change for both sides, copies under the stable names, the originals stay.
        view.StartEdit();
        Check(front.Pending == null && back.Pending == null && front.Stored == "P000001_front.jpg", "a new edit starts clean");
        back.SimulateDrop(Dropped(Path.Combine(outside, "novy_rub.png")));
        asked = Answers(session, Yes);
        front.SimulateDrop(Dropped(Path.Combine(outside, "novy_lic.jpg")));
        asked();
        var save = view.SaveDraft();
        session.Await(save);
        Check(save.Result && !view.Editing, $"saved: {save.Result} {view.Editing} {view.NoticeText} / {editor.StatusText}");
        string newFront = Stored("P000001", "Front"), newBack = Stored("P000001", "Back");
        Check(newFront == "P000001_front-2.jpg" && newBack.StartsWith("P000001_back", StringComparison.Ordinal) && newBack.EndsWith(".png", StringComparison.Ordinal), $"stable names: {newFront}, {newBack}");
        Check(File.Exists(Path.Combine(media, newFront)) && File.Exists(Path.Combine(media, newBack)) && File.Exists(Path.Combine(media, "P000001_front.jpg")), "copies made, the old front kept");
        Check(MediaTree(outside) == outsideFiles, "the dropped originals are untouched");
        Check(StrictJson.Sha256(File.ReadAllBytes(Path.Combine(media, newBack))) == StrictJson.Sha256(File.ReadAllBytes(Path.Combine(outside, "novy_rub.png"))), "an exact copy");

        // Opened again, the editor shows the stored sides.
        view.StartEdit();
        Check(front.Stored == Path.GetFileName(newFront) && back.Stored == Path.GetFileName(newBack) && !editor.IsDirty, "reopened");
        session.Await(view.LeaveDraft());

        // A new record gets its front after the save, and the button is an alternative to the drop.
        view.PickImageFiles = (_, _) => [Path.Combine(outside, "dalsi.jpg")];
        session.Await(view.StartNew());
        Find<TextBox>(editor, "ArchivistEdit.title").Text = "Nový s obrázkem";
        Press(editor, "ArchivistEditorImage.front.pick");
        Check(front.Pending == Path.Combine(outside, "dalsi.jpg"), "picked");
        save = view.SaveDraft();
        session.Await(save);
        var created = view.Catalog!.Catalog.Items.Single(i => i.Text("title") == "Nový s obrázkem");
        Check(save.Result && created.Text("imageFrontRelativePath").StartsWith(created.Id + "_front", StringComparison.Ordinal) && File.Exists(Path.Combine(media, created.Text("imageFrontRelativePath"))), "a new record with its front");

        // Without a media folder nothing is taken.
        view.Store.SetMediaFolder("RV11", null);
        view.Pick("P000002");
        view.StartEdit();
        back.SimulateDrop(Dropped(Path.Combine(outside, "novy_rub.png")));
        Check(back.Pending == null && editor.StatusText.StartsWith("Nejprve nastavte složku médií", StringComparison.Ordinal), "no media folder: " + editor.StatusText);
        session.Await(view.LeaveDraft());
    }
}

internal static partial class ArchivistTests
{
    /// <summary>RV-11 changed the editor; AR-04B stops at an older failure before its form checks, so the form is checked here.</summary>
    private static void Heritage12EditorFits()
    {
        foreach (float scale in new[] { 1f, 1.25f, 1.5f, 2f })
        {
            using var env = new Env();
            using var dpi = new SystemDpi(scale);
            using var session = new Session(env);
            session.Import(env.Copy("edge-cases.json"), "Katalog");
            var view = session.View;
            foreach (Size size in new[] { new Size(1280, 860), session.Shell.MinimumSize })
                foreach (HubTheme theme in Enum.GetValues<HubTheme>())
                {
                    session.Shell.SetTheme(theme);
                    session.Shell.Size = Scaled(session, size, scale);
                    if (!view.Editing) { view.Pick(view.Selection.Results[2].Id); view.StartEdit(); }
                    Application.DoEvents();
                    string state = $"{size} ×{scale} {theme}";
                    CheckForm(view, state, scale);
                    foreach (var slot in new[] { view.Editor.FrontSlot, view.Editor.BackSlot })
                    {
                        Check(slot.Width >= 160 * scale && slot.Height >= slot.PreferredHeight, $"{slot.Name} too small at {state}: {slot.Size}");
                        var pick = Find<FluentButton>(slot, slot.Name + ".pick");
                        Check(pick.Visible && slot.ClientRectangle.Contains(pick.Bounds) && TextRenderer.MeasureText(pick.Text, pick.Font).Width <= pick.Width, $"{pick.Name} does not fit at {state}: {pick.Bounds} in {slot.ClientSize}");
                    }
                    if (_screenshots != null && size.Width == 1280 && scale is 1f or 1.5f) Capture(session.Shell, $"her12-rv11-editor-{scale * 100:0}-{theme.ToString().ToLowerInvariant()}");
                }
            session.Await(view.LeaveDraft());
        }
    }
}
