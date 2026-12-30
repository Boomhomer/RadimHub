using System.ComponentModel;
using System.Text.Json.Nodes;
using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// AR-06A image layer integration for <see cref="ArchivistWorkspace"/>:
/// thumbnail manager, detail image strip, full-size image viewer, attaching/replacing/removing image bindings,
/// creating records from images, media diagnostics, and R3 manual filename unification + crash recovery.
/// </summary>
internal sealed partial class ArchivistWorkspace
{
    private ArchivistImageService? _imageService;
    private ThumbnailCache? _thumbCache;
    private ThumbnailManager? _thumbs;
    private string? _galleryFolder;
    private readonly RecordImageStrip _imageStrip = new();
    private readonly FluentButton _viewImage = new() { Name = "ArchivistViewImage", Text = "Zobrazit", Size = new(86, 34), Visible = false };
    private readonly FluentButton _imageActions = new() { Name = "ArchivistImageActions", Text = "Obrázky ▾", AccessibleName = "Správa obrázků záznamu", Size = new(104, 34), Visible = false };

    /// <summary>Test seam for picking one or more image files without opening the OS dialog.</summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal Func<IWin32Window, bool, string[]?>? PickImageFiles { get; set; }

    internal RecordImageStrip ImageStrip => _imageStrip;
    internal ThumbnailManager? Thumbnails => _thumbs;
    internal ThumbnailCache? ThumbCache => _thumbCache;

    private void BuildMediaLayer()
    {
        string moduleDir = _store.ModuleDirectory;
        _imageService = new ArchivistImageService();
        _thumbCache = new ThumbnailCache(moduleDir, _imageService);
        _thumbs = new ThumbnailManager(this, _thumbCache, _imageService);

        // Take a fresh settings snapshot on catalog/folder changes and window activation, never per painted card.
        _thumbs.RefreshSource += () => _galleryFolder = _catalog != null ? _store.MediaFolder(_catalog.Name) : null;
        _thumbs.Ready += _ => { if (_editing) _editor.Stage.Came(); };
        _gallery.AttachThumbnails(_thumbs, () => _catalog?.Name ?? "", () => _galleryFolder);
        _gallery.FilesDropped += files => _ = CreateRecordsFromImagesAsync(files);

        _imageStrip.Attach(_thumbs);
        _imageStrip.SlotClicked += idx =>
        {
            if (ShownEntry is { } entry && idx >= 0 && idx < _imageStrip.Slots.Count)
                OpenImageViewer(entry.Id, _imageStrip.Slots[idx].Role);
        };

        _viewImage.Click += (_, _) => { if (ShownEntry is { } entry) OpenImageViewer(entry.Id); };
        _imageActions.Click += (_, _) => ShowRecordImageMenu(_imageActions);
        _tips.SetToolTip(_viewImage, "Otevřít obrázky záznamu ve velkém prohlížeči");
        _tips.SetToolTip(_imageActions, "Připojit, nahradit nebo odebrat obrazovou vazbu, nebo sjednotit názvy podle R3");
    }

    private void CloseMediaLayer()
    {
        _thumbs?.Dispose();
        _imageService?.Dispose();
    }

    private void ThemeMediaLayer()
    {
        _imageStrip.ApplyTheme(_look);
        foreach (var b in (FluentButton[])[_viewImage, _imageActions]) _look.Apply(b, _look.Tokens.Canvas);
    }

    private void RefreshRecordImages()
    {
        if (_catalog == null || ShownEntry is not { } entry)
        {
            _imageStrip.Show(null, "", null);
            _viewImage.Visible = _imageActions.Visible = _editGeo.Visible = _printRecord.Visible = false;
            return;
        }
        string? mediaFolder = _store.MediaFolder(_catalog.Name);
        // HER-DETAIL: the strip only lists the pictures of the record; showing it for a moment would lay out the whole detail twice.
        _paneHost.SuspendLayout();
        _imageStrip.Show(entry.Item, _catalog.Name, mediaFolder);
        _imageStrip.Visible = false;
        _paneHost.ResumeLayout(false);
        _viewImage.Visible = _printRecord.Visible = _imageStrip.Slots.Count > 0;
        _imageActions.Visible = true;
        _editGeo.Visible = true;
    }

    internal void OpenImageViewer(string recordId, string? role = null)
    {
        if (_catalog == null || _imageService == null || Blocked) return;
        var entry = _index?.Search.Find(recordId);
        if (entry == null) return;
        var context = GalleryViewerContext.FromSelection(_selection.Results, entry);
        var slots = RecordImageStrip.ExtractSlots(entry.Item);
        if (slots.Count == 0 && context.Count <= 1) { ShowNotice("Vybraný záznam nemá žádný přiřazený obrázek.", error: false); return; }
        int start = role != null && slots.Count > 0 ? Math.Max(0, slots.FindIndex(s => s.Role == role)) : 0;
        string? mediaFolder = _store.MediaFolder(_catalog.Name);
        using var viewer = new ImageViewerForm(_look, _imageService, mediaFolder, CatalogText.Title(entry.Item), slots, start, context);
        Ask(viewer);
    }

    private void ShowRecordImageMenu(Control anchor)
    {
        if (_catalog == null || ShownEntry is not { } entry) return;
        bool ready = !Blocked;
        var slots = RecordImageStrip.ExtractSlots(entry.Item);
        var menu = new ModuleMenu(_look);
        menu.Add("ArchivistImgAttachFront", "Připojit / nahradit líc…", () => _ = AttachImageToSlotAsync(entry.Id, "front"), enabled: ready);
        menu.Add("ArchivistImgAttachBack", "Připojit / nahradit rub…", () => _ = AttachImageToSlotAsync(entry.Id, "back"), enabled: ready);

        // Component pages
        if (entry.Item.Raw["components"] is JsonArray comps)
        {
            for (int ci = 0; ci < comps.Count; ci++)
            {
                if (comps[ci] is not JsonObject comp || comp["pages"] is not JsonArray pages) continue;
                string compLabel = StrictJson.Text(comp["label"]) ?? StrictJson.Text(comp["id"]) ?? $"Součást {ci + 1}";
                for (int pi = 0; pi < pages.Count; pi++)
                {
                    if (pages[pi] is not JsonObject page) continue;
                    if (StrictJson.Text(page["legacyImageField"]) is "imageFront" or "imageBack") continue;
                    string pageLabel = StrictJson.Text(page["label"]) ?? StrictJson.Text(page["id"]) ?? $"Strana {pi + 1}";
                    string role = $"components/{ci}/pages/{pi}";
                    menu.Add($"ArchivistImgAttach_{ci}_{pi}", $"Připojit k „{CatalogText.OneLine(compLabel, 24)} – {CatalogText.OneLine(pageLabel, 20)}“…",
                        () => _ = AttachImageToSlotAsync(entry.Id, role), enabled: ready);
                }
            }
        }

        if (slots.Count > 0)
        {
            menu.Items.Add(new ToolStripSeparator());
            foreach (var s in slots)
            {
                string role = s.Role, lbl = s.Label;
                menu.Add($"ArchivistImgRemove_{role}", $"Odebrat vazbu: {lbl}", () => _ = RemoveImageBindingAsync(entry.Id, role), enabled: ready);
            }
            menu.Items.Add(new ToolStripSeparator());
            menu.Add("ArchivistImgRenameOne", "Sjednotit názvy obrázků tohoto záznamu…", () => _ = OpenRenameImagesAsync(RenameScope.CurrentRecord), enabled: ready);
        }

        OpenMenu(menu, anchor, new(0, anchor.Height), ToolStripDropDownDirection.BelowLeft);
    }

    /// <summary>
    /// The stable name, or when a file of that name is already there (the side is being replaced), the first free
    /// "name-2", "name-3"… An original is never overwritten; the copy that cannot take the stable name stays recognisable.
    /// </summary>
    internal static string FreeName(string mediaFolder, string stable)
    {
        string stem = Path.GetFileNameWithoutExtension(stable), ext = Path.GetExtension(stable);
        for (int i = 1; i < 1000; i++)
        {
            string name = i == 1 ? stable : $"{stem}-{i}{ext}";
            if (!Path.Exists(Path.Combine(mediaFolder, name))) return name;
        }
        return stable; // the copy then refuses with its own message
    }

    internal async Task<bool> AttachImageToSlotAsync(string recordId, string role, string? directFilePath = null)
    {
        if (await Ready() is not { } open) return false;
        string? mediaFolder = _store.MediaFolder(open.Name);
        if (string.IsNullOrWhiteSpace(mediaFolder))
        {
            ShowNotice("Nejprve nastavte složku médií katalogu v nabídce Katalog → Složka médií…");
            return false;
        }

        string? file = directFilePath;
        if (file == null)
        {
            _dialog = true;
            try { file = (PickImageFiles ?? AskImages)(this, false)?.FirstOrDefault(); }
            finally { _dialog = false; }
        }
        if (string.IsNullOrWhiteSpace(file)) return false;

        var entry = _index?.Search.Find(recordId);
        if (entry == null) return false;

        string? compId = null, pageId = null;
        if (role.StartsWith("components/", StringComparison.Ordinal))
        {
            var parts = role.Split('/');
            if (parts.Length == 4 && int.TryParse(parts[1], out int ci) && int.TryParse(parts[3], out int pi) &&
                entry.Item.Raw["components"] is JsonArray comps && ci < comps.Count && comps[ci] is JsonObject comp &&
                comp["pages"] is JsonArray pages && pi < pages.Count && pages[pi] is JsonObject page)
            {
                compId = StrictJson.Text(comp["id"]);
                pageId = StrictJson.Text(page["id"]);
            }
        }

        MediaFileAttachment.AttachedFile attached;
        try
        {
            string stableName = FreeName(mediaFolder, StableImageNaming.ForNewFile(recordId, role, compId, pageId, Path.GetFileName(file)));
            attached = MediaFileAttachment.ResolveOrCopy(mediaFolder, file, stableName);
        }
        catch (Exception ex)
        {
            ShowNotice(ex.Message);
            return false;
        }

        bool ok = await Change(open, "Přiřazení obrázku", "Ukládám vazbu obrázku", "obrázek přiřazen",
            c => c.SetSlotImage(recordId, role, attached.RelativePath, attached.FileName, attached.OriginalName, DateTimeOffset.UtcNow));
        if (ok)
        {
            _thumbs?.ClearMemory();
            _gallery.Invalidate();
            RefreshRecordImages();
            ShowNotice(attached.CopiedIntoMediaFolder
                ? $"Obrázek byl zkopírován pod stabilním názvem „{attached.FileName}“ a přiřazen záznamu."
                : $"Obrázek „{attached.FileName}“ byl přiřazen se zachováním původního názvu a umístění.", error: false);
        }
        return ok;
    }

    internal async Task<bool> RemoveImageBindingAsync(string recordId, string role)
    {
        if (await Ready() is not { } open) return false;
        if (!Confirm("Odebrat obrazovou vazbu", $"Záznam {recordId}",
            ["Odebere se pouze odkaz na obrázek v katalogu.", "Původní soubor na disku zůstane beze změny a nesmaže se."],
            "Obrázek můžete kdykoli znovu připojit.", "Odebrat vazbu", destructive: false))
            return false;

        bool ok = await Change(open, "Odebrání obrazové vazby", "Ukládám katalog", "obrazová vazba odebrána",
            c => c.ClearSlotImage(recordId, role, DateTimeOffset.UtcNow));
        if (ok)
        {
            _thumbs?.ClearMemory();
            _gallery.Invalidate();
            RefreshRecordImages();
            ShowNotice("Obrazová vazba byla odebrána. Původní soubor na disku zůstal zachován.", error: false);
        }
        return ok;
    }

    internal async Task<bool> CreateRecordsFromImagesAsync(string[]? droppedFiles = null)
    {
        if (await Ready() is not { } open) return false;
        string? mediaFolder = _store.MediaFolder(open.Name);
        if (string.IsNullOrWhiteSpace(mediaFolder))
        {
            ShowNotice("Nejprve nastavte složku médií katalogu v nabídce Katalog → Složka médií…");
            return false;
        }

        string[]? files = droppedFiles ?? PickFiles();
        if (files == null || files.Length == 0) return false;
        string[] images = [.. files.Where(f => ArchivistImageService.IsSupportedExtension(f) && File.Exists(f)).Distinct(StringComparer.OrdinalIgnoreCase)];
        if (images.Length == 0)
        {
            ShowNotice("Žádný z vybraných souborů nebyl platný podporovaný obrázek.");
            return false;
        }
        if (_editing && !await LeaveDraft()) return false;

        IReadOnlyList<NewDocument> documents;
        using (var dialog = new AddImagesDialog(_look, images, files.Length - images.Length, LoadPictureAsync) { ShowOverride = ShowOverride })
        {
            if (Ask(dialog) != DialogResult.OK) return false;
            documents = dialog.Result;
        }
        if (await Ready() is not { } now) return false;
        return await CreateDocumentsAsync(now, mediaFolder, documents);
    }

    /// <summary>1.7.0: all records of one import in one save. When it does not succeed, neither records nor copies stay behind.</summary>
    private async Task<bool> CreateDocumentsAsync(OpenCatalog open, string mediaFolder, IReadOnlyList<NewDocument> documents)
    {
        var copies = new ImageCopies(mediaFolder);
        var created = new string[documents.Count];
        bool ok = await Change(open, "Založení záznamů z obrázků", "Zakládám záznamy z obrázků", $"založeno {CatalogText.Records(documents.Count)}", c =>
        {
            var now = DateTimeOffset.UtcNow;
            var ids = c.NextFreeIds(documents.Count, mediaFolder);
            for (int i = 0; i < documents.Count; i++)
            {
                var document = documents[i];
                if (document.Plan is { } plan)
                    created[i] = c.AddDocument(ids[i], PageArrangement.TitleOf(document.Files), document.Type, plan, copies.Attach, now);
                else
                {
                    var file = copies.Attach(document.Files[0], StableImageNaming.ForNewFile(ids[i], "front", null, null, Path.GetFileName(document.Files[0])));
                    created[i] = c.AddRecordsFromImages([new(Path.GetFileNameWithoutExtension(file.OriginalName), file.RelativePath, file.FileName, file.OriginalName, ids[i], document.Type)], now)[0];
                }
            }
        });
        if (!ok)
        {
            if (_outcome == Outcome.NotSaved) copies.Undo();
            return false;
        }
        _thumbs?.ClearMemory();
        Pick(created[0]);
        ShowNotice($"Založeno {CatalogText.Records(created.Length)} z obrázků.", error: false);
        // One document with pages goes on to its details; more records stay in the gallery.
        if (documents is [{ Plan: not null }]) StartEdit();
        return true;
    }

    internal async Task OpenMediaDiagnosticsAsync()
    {
        if (await Ready() is not { } open) return;
        string? mediaFolder = _store.MediaFolder(open.Name);
        if (string.IsNullOrWhiteSpace(mediaFolder))
        {
            ShowNotice("Nejprve nastavte složku médií katalogu v nabídce Katalog → Složka médií…");
            return;
        }

        using var dialog = new MediaDiagnosticsDialog(_look, () => _catalog, mediaFolder, async (recordId, role, relPath) =>
        {
            if (_catalog == null) return false;
            string name = Path.GetFileName(relPath.Replace('/', Path.DirectorySeparatorChar));
            bool ok = await Change(_catalog, "Spárování obrázku", "Ukládám obrazovou vazbu", "obrázek spárován",
                c => c.SetSlotImage(recordId, role, relPath, name, name, DateTimeOffset.UtcNow));
            if (ok) { _thumbs?.ClearMemory(); _gallery.Invalidate(); RefreshRecordImages(); }
            return ok;
        }, async plan =>
        {
            // RV-09: an unfinished renaming of images (R3) decides the paths first; nothing is relinked meanwhile.
            if (_catalog == null) return null;
            if (ImageRenameEngine.HasPendingJournal(_catalog))
            {
                ShowNotice("Nejprve je třeba dokončit přerušené přejmenování obrázků (Katalog → Přejmenovat obrázky…). Vazby se zatím nezměnily.");
                return null;
            }
            int content = plan.Fixes.Count(f => f.Match == RelinkMatch.Content);
            if (!Confirm("Oprava obrazových vazeb", "Opravit jednoznačně nalezené obrázky?",
                [
                    $"Uloží se nové relativní cesty u {plan.Fixes.Count:N0} obrázků: {content:N0} podle stejného obsahu, {plan.Fixes.Count - content:N0} podle jediného souboru stejného názvu ve složce médií.",
                    $"Beze změny zůstanou nejednoznačné ({plan.Ambiguous:N0}), už použité ({plan.Taken:N0}) a nenalezené ({plan.NotFound:N0}) vazby; ty lze spárovat ručně."
                ],
                "Soubory se nepřesouvají, nepřejmenovávají ani nemažou. Mění se jen vazby v katalogu; platné vazby zůstávají.", "Opravit vazby", destructive: false)) return null;
            int done = 0;
            var now = DateTimeOffset.UtcNow;
            bool ok = await Change(_catalog, "Oprava obrazových vazeb", "Ukládám opravené obrazové vazby", "obrazové vazby opraveny", c => done = plan.Apply(c, now));
            if (ok) { _thumbs?.ClearMemory(); _gallery.Invalidate(); RefreshRecordImages(); }
            return ok ? done : null;
        }, async emptySlots =>
        {
            if (_catalog == null || emptySlots.Count == 0) return null;
            if (ImageRenameEngine.HasPendingJournal(_catalog))
            {
                ShowNotice("Nejprve je třeba dokončit přerušené přejmenování obrázků (Katalog → Přejmenovat obrázky…). Vazby se zatím nezměnily.");
                return null;
            }
            string sample = string.Join(", ", emptySlots.Take(6).Select(s => $"{s.RecordId} ({StableImageNaming.DescribeRole(s)})"));
            if (emptySlots.Count > 6) sample += $" a dalších {emptySlots.Count - 6}";
            if (!Confirm("Vyčistit prázdné vazby", $"Odstranit {emptySlots.Count:N0} prázdných obrazových vazeb?",
                [
                    $"Z katalogu se odstraní nepropojené vazby bez cesty k souboru: {sample}.",
                    "Vložené obrázky ani platné vazby na soubory zůstanou beze změny."
                ],
                "Žádný soubor na disku se nemaže ani nemění.", "Vyčistit vazby", destructive: false)) return null;
            var now = DateTimeOffset.UtcNow;
            bool ok = await Change(_catalog, "Vyčištění prázdných vazeb", "Odstraňuji prázdné obrazové vazby", "prázdné vazby vyčištěny",
                c => { foreach (var slot in emptySlots) c.ClearSlotImage(slot.RecordId, slot.Role, now); });
            if (ok) { _thumbs?.ClearMemory(); _gallery.Invalidate(); RefreshRecordImages(); }
            return ok ? emptySlots.Count : null;
        });
        Ask(dialog);
    }

    internal async Task OpenRenameImagesAsync(RenameScope scope)
    {
        if (await Ready() is not { } open) return;
        string? mediaFolder = _store.MediaFolder(open.Name);
        if (string.IsNullOrWhiteSpace(mediaFolder))
        {
            ShowNotice("Nejprve nastavte složku médií katalogu v nabídce Katalog → Složka médií…");
            return;
        }

        if (ImageRenameEngine.HasPendingJournal(open))
        {
            // It may hash many files and wait for a backup, so never on the thread of the screen.
            RenameRecoveryResult? rec = null;
            if (!await Run("Zotavení přejmenování", "Dokončuji přejmenování obrázků", (token, _) => ImageRenameEngine.RecoverPendingJournal(_store, open, mediaFolder, token), done => rec = done)) return;
            if (rec!.ReconciledCount > 0 || rec.Resolved)
            {
                _thumbs?.ClearMemory();
                await Reload();
            }
            ShowNotice(rec.Message + (rec.Resolved ? "" : " Další možnosti jsou na stránce Nastavení."), error: !rec.Resolved);
            if (!rec.Resolved) return;
            if (_catalog == null || Blocked) return;
            open = _catalog;
        }

        using var dialog = new RenameImagesDialog(_look, _store, open, mediaFolder, ShownEntry?.Id, [.. _selection.Ids], scope);
        Ask(dialog);
        if (dialog.ExecutionResult is { } res && (res.RenamedCount > 0 || res.RolledBack || res.RecoveryPending))
        {
            _thumbs?.ClearMemory();
            await Reload();
            ShowNotice(res.SummaryMessage, error: !res.CatalogCommitted || res.RecoveryPending);
        }
    }

    private void CheckPendingRenameJournal()
    {
        if (_catalog == null || !ImageRenameEngine.HasPendingJournal(_catalog)) return;
        ShowNotice("V katalogu zůstal nedokončený záznam přejmenování obrázků (R3). Dokud se nevyřeší, katalogy nejde zálohovat ani obnovit. Vyřešíte ho na stránce Nastavení.", error: true);
    }

    private static string[]? AskImages(IWin32Window owner, bool multiSelect)
    {
        using var dialog = new OpenFileDialog
        {
            Title = multiSelect ? "Vybrat obrázky pro založení záznamů" : "Vybrat obrázek",
            Filter = "Obrázky (*.jpg;*.jpeg;*.png;*.webp;*.gif;*.bmp;*.tif;*.tiff;*.avif;*.heic)|*.jpg;*.jpeg;*.png;*.webp;*.gif;*.bmp;*.tif;*.tiff;*.avif;*.heic|Všechny soubory (*.*)|*.*",
            Multiselect = multiSelect,
            CheckFileExists = true,
            RestoreDirectory = true,
            AddToRecent = false
        };
        return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.FileNames : null;
    }
}
