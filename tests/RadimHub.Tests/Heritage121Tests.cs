using ImageMagick;
using RadimHub.Archivist;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Modules.Archivist.UI;

internal static partial class ArchivistTests
{
    private static void Heritage121Notes()
    {
        using var env = new Env();

        // --- 1. High-resolution image decoding (>100 MP allowed up to 300 MP, >300 MP rejected cleanly) ---
        string hiResDir = Path.Combine(env.Root, "hires");
        Directory.CreateDirectory(hiResDir);
        // 12 000 x 9 000 = 108 MP (previously rejected by 100 MP limit)
        string hiResFile = Path.Combine(hiResDir, "invoice_108mp.jpg");
        using (var img = new MagickImage(MagickColors.Cornsilk, 12_000, 9_000))
        {
            img.Format = MagickFormat.Jpeg;
            img.Quality = 50;
            img.Write(hiResFile);
        }
        using (var imgSvc = new ArchivistImageService())
        {
            var thumb = imgSvc.DecodeFileAsync(hiResDir, "invoice_108mp.jpg", 768).GetAwaiter().GetResult();
            Check(thumb.Succeeded && thumb.DisplayWidth <= 768 && thumb.SourceWidth == 12_000 && thumb.SourceHeight == 9_000,
                $"108 MP thumbnail decode failed: status={thumb.Status} err={thumb.ErrorMessage} src={thumb.SourceWidth}x{thumb.SourceHeight}");
            var viewer = imgSvc.DecodeFileAsync(hiResDir, "invoice_108mp.jpg", 4096, preferPng: true).GetAwaiter().GetResult();
            Check(viewer.Succeeded && viewer.DisplayWidth <= 4096, $"108 MP viewer decode failed: status={viewer.Status} err={viewer.ErrorMessage}");
        }

        // --- 2. ID gap reuse with disk-file safety ---
        using var session = new Session(env, size: new(1280, 860));
        string media = Path.Combine(env.Root, "media");
        session.Import(HeritageFixture(media, 6), "Sbírka");
        var view = session.View;
        view.Store.SetMediaFolder("Sbírka", media);
        Press(view, "ArchivistDismiss");

        // Delete P000002 and P000004 to create two gaps
        view.Store.Commit(view.Catalog!, c =>
        {
            c.Delete("P000002", DateTimeOffset.UtcNow);
            c.Delete("P000004", DateTimeOffset.UtcNow);
        }, default);
        session.Await(view.Reload());

        // Create an orphan file for P000002 on disk => NextId(media) must skip P000002 and reuse P000004!
        File.Copy(Path.Combine(media, "0.jpg"), Path.Combine(media, "P000002_front.jpg"));
        Check(view.Catalog!.Catalog.NextId(media) == "P000004",
            $"ID gap reuse should skip disk-occupied P000002 and pick P000004, got {view.Catalog!.Catalog.NextId(media)}");
        // Without media folder, lowest free gap is P000002
        Check(view.Catalog!.Catalog.NextId() == "P000002",
            $"ID gap reuse without disk file should pick P000002, got {view.Catalog!.Catalog.NextId()}");

        // Adding a new record via UI SaveDraft uses mediaFolder and reuses P000004
        session.Await(view.StartNew());
        Find<FluentTextBox>(view.Editor, "ArchivistEdit.title").Text = "Nový do mezery";
        var saveGap = view.SaveDraft();
        session.Await(saveGap);
        Check(saveGap.Result && view.Catalog!.Catalog.Items.Any(i => i.Id == "P000004" && i.Title == "Nový do mezery"),
            "SaveDraft reused gap P000004 while skipping disk-occupied P000002");

        // Remove the orphan file => next free ID is now P000002, followed by P000007
        File.Delete(Path.Combine(media, "P000002_front.jpg"));
        var twoFree = view.Catalog!.Catalog.NextFreeIds(2, media);
        Check(twoFree.Count == 2 && twoFree[0] == "P000002" && twoFree[1] == "P000007",
            $"NextFreeIds(2) expected [P000002, P000007], got [{string.Join(", ", twoFree)}]");

        // --- 3. Country autocomplete in RecordEditor ---
        view.Pick("P000001");
        view.StartEdit();
        var countryBox = Find<FluentTextBox>(view.Editor, "ArchivistEdit.country");
        countryBox.Text = "";
        countryBox.Text = "rakous";
        Application.DoEvents();
        var hints = Find<FlowLayoutPanel>(view.Editor, "ArchivistPlaceHints");
        Check(hints.Controls.Count >= 1 && hints.Controls.Cast<Control>().Any(c => c.Text.Contains("AT – Rakousko")),
            $"Country autocomplete should suggest AT – Rakousko, got [{string.Join(" | ", hints.Controls.Cast<Control>().Select(c => c.Text))}]");
        if (_screenshots != null)
        {
            session.Shell.SetTheme(HubTheme.Dark);
            Application.DoEvents();
            Capture(session.Shell, "her121-editor-country-dark");
            session.Shell.SetTheme(HubTheme.Light);
            Application.DoEvents();
            Capture(session.Shell, "her121-editor-country-light");
        }
        hints.Controls.Cast<FluentButton>().First(b => b.Text.Contains("AT – Rakousko")).PerformClick();
        Application.DoEvents();
        Check(countryBox.Text == "Rakousko", $"Country chip should fill 'Rakousko', got '{countryBox.Text}'");
        // Search by ISO-2 code
        countryBox.Text = "DE";
        Application.DoEvents();
        Check(hints.Controls.Cast<Control>().Any(c => c.Text.Contains("DE – Německo")),
            $"Country autocomplete by ISO-2 'DE' failed: [{string.Join(" | ", hints.Controls.Cast<Control>().Select(c => c.Text))}]");
        // Free custom text stays allowed
        countryBox.Text = "Rakousko-Uhersko";
        Application.DoEvents();
        Check(view.Editor.Draft!.Text("country") == "Rakousko-Uhersko", "Free custom country text preserved");
        view.ShowOverride = _ => DialogResult.No;
        session.Await(view.LeaveDraft());
        view.ShowOverride = null;

        // --- 4. R3 RenameImagesDialog: status filter, text filter, filtered execution & manual row selection ---
        if (_screenshots != null)
        {
            using var dlgLight = new RenameImagesDialog(new DialogTheme(false), view.Store, view.Catalog!, media, "P000001", [], RenameScope.WholeCatalog);
            dlgLight.Show(session.Shell);
            Application.DoEvents();
            Capture(dlgLight, "her121-r3-filter-light");
            dlgLight.Close();
        }
        using (var dlg = new RenameImagesDialog(new DialogTheme(true), view.Store, view.Catalog!, media, "P000001", [], RenameScope.WholeCatalog))
        {
            dlg.Show(session.Shell);
            Application.DoEvents();
            var statusBox = Find<FluentComboBox>(dlg, "ArchivistRenameStatusFilter");
            var searchBox = Find<FluentTextBox>(dlg, "ArchivistRenameSearch");
            var table = Find<ListView>(dlg, "ArchivistRenameTable");
            var execBtn = Find<FluentButton>(dlg, "ArchivistRenameExecute");
            Check(dlg.CurrentPlan != null && dlg.CurrentPlan.ReadyCount >= 3, $"R3 plan ready count={dlg.CurrentPlan?.ReadyCount}");

            // Filter by status "Připraveno"
            statusBox.SelectedIndex = 1;
            Application.DoEvents();
            Check(dlg.FilteredItems.All(i => i.Status == RenameItemStatus.Ready), "R3 status filter Ready");

            // Filter by text "P000001" => only P000001 slots shown and targeted
            searchBox.Text = "P000001";
            Application.DoEvents();
            var targetsFiltered = dlg.TargetReadyItems();
            Check(targetsFiltered.Count >= 1 && targetsFiltered.All(i => i.RecordId == "P000001"),
                $"R3 text filter targets only P000001 (got {targetsFiltered.Count})");
            Check(execBtn.Text.Contains("vyfiltrované", StringComparison.Ordinal) && execBtn.Enabled,
                $"R3 execute button reflects filtered subset: '{execBtn.Text}'");
            if (_screenshots != null) Capture(dlg, "her121-r3-filter-dark");

            // Manual row selection overrides filtered set to only selected Ready row(s)
            searchBox.Text = "";
            statusBox.SelectedIndex = 0;
            Application.DoEvents();
            var firstReadyLvi = table.Items.Cast<ListViewItem>().First(l => l.Tag is ImageRenameItem { Status: RenameItemStatus.Ready });
            firstReadyLvi.Selected = true;
            Application.DoEvents();
            var targetsSelected = dlg.TargetReadyItems();
            Check(targetsSelected.Count == 1 && execBtn.Text.Contains("vybrané (1)", StringComparison.Ordinal),
                $"R3 manual selection targets only 1 row: count={targetsSelected.Count}, btn='{execBtn.Text}'");

            // Execute ONLY the filtered subset for one non-P000001 Ready record and verify P000001 stays unrenamed!
            firstReadyLvi.Selected = false;
            var targetItem = dlg.CurrentPlan!.Items.First(i => i.Status == RenameItemStatus.Ready && i.RecordId != "P000001");
            searchBox.Text = targetItem.RecordId;
            statusBox.SelectedIndex = 1;
            Application.DoEvents();
            var runTask = (Task)typeof(RenameImagesDialog).GetMethod("RunExecutionAsync", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(dlg, null)!;
            session.Await(runTask);
            Check(dlg.ExecutionResult is { CatalogCommitted: true, RenamedCount: >= 1 }, $"R3 filtered execute failed: {dlg.ExecutionResult?.SummaryMessage}");
            Check(File.Exists(Path.Combine(media, targetItem.ProposedFileName)), $"{targetItem.ProposedFileName} renamed");
            Check(!File.Exists(Path.Combine(media, "P000001_front.jpg")), "Unfiltered P000001 was NOT renamed");
            dlg.Close();
        }
        session.Await(view.Reload());

        // --- 5. Card click zones: image area = immediate preview, below image = single-click select, double-click open detail ---
        var gallery = view.Gallery;
        int viewerOpens = 0;
        view.ShowOverride = form =>
        {
            if (form is ImageViewerForm) { viewerOpens++; return DialogResult.Cancel; }
            return DialogResult.Cancel;
        };
        var card0 = gallery.Shown(0);
        var band0 = gallery.CardBandRect(0);
        // 5a. Click on image area => immediate preview (no pending timer, profile stays closed)
        gallery.SimulateMouseDown(new MouseEventArgs(MouseButtons.Left, 1, band0.X + band0.Width / 2, band0.Y + band0.Height / 2, 0));
        Check(viewerOpens == 1 && !gallery.HasPendingClick && !view.PaneOpen,
            $"Image click must open preview immediately (viewerOpens={viewerOpens}, pending={gallery.HasPendingClick}, pane={view.PaneOpen})");

        // 5b. Single-click below image (text area, left of tick) => selects card, does NOT open preview or profile
        int belowX = card0.X + 20;
        int belowY = band0.Bottom + 18;
        gallery.SimulateMouseDown(new MouseEventArgs(MouseButtons.Left, 1, belowX, belowY, 0));
        Check(viewerOpens == 1 && !view.PaneOpen && view.Selection.Contains(gallery[0].Id),
            $"Single-click below image must select only (viewerOpens={viewerOpens}, pane={view.PaneOpen}, selected={view.Selection.Contains(gallery[0].Id)})");

        // 5c. Double-click below image => opens detail/profile without opening viewer
        gallery.SimulateMouseDown(new MouseEventArgs(MouseButtons.Left, 2, belowX, belowY, 0));
        session.Settle();
        Check(viewerOpens == 1 && view.PaneOpen, $"Double-click below image must open detail (viewerOpens={viewerOpens}, pane={view.PaneOpen})");
        Press(view, "ArchivistBack");
        session.Settle();
        view.ShowOverride = null;
    }
}
