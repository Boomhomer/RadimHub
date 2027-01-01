using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using RadimHub.Mastermind;
using SkiaSharp;

internal static class Mastermind091Tests
{
    [DllImport("user32.dll")]
    private static extern bool PrintWindow(nint hwnd, nint hdc, uint flags);
    private static void Require(bool cond, string msg)
    {
        if (!cond) throw new Exception(msg);
    }

    private static string Sha256Hex(byte[] data) => Convert.ToHexString(SHA256.HashData(data));

    private static byte[] RenderMapPng(Map map, int w, int h)
    {
        using var bmp = RenderBitmap(map, w, h);
        using var ms = new MemoryStream();
        bmp.Save(ms, ImageFormat.Png);
        return ms.ToArray();
    }

    private static Bitmap RenderBitmap(Map map, int w, int h)
    {
        var scene = new Geometry(map);
        var bounds = SKRect.Inflate(scene.Bounds, 24f, 20f);
        float scale = MathF.Min((w - 16f) / MathF.Max(40f, bounds.Width), (h - 16f) / MathF.Max(40f, bounds.Height));
        scale = Math.Clamp(scale, 0.1f, 1.35f);
        float tx = (w - bounds.Width * scale) / 2f - bounds.Left * scale;
        float ty = (h - bounds.Height * scale) / 2f - bounds.Top * scale;

        var bmp = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
        var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        try
        {
            using var surface = SKSurface.Create(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul), data.Scan0, data.Stride);
            surface.Canvas.Clear(new SKColor((uint)map.Background | 0xff000000u));
            surface.Canvas.Save();
            surface.Canvas.Translate(tx, ty);
            surface.Canvas.Scale(scale);
            Renderer.Draw(surface.Canvas, map, scene, [], scale);
            surface.Canvas.Restore();
            surface.Flush();
        }
        finally { bmp.UnlockBits(data); }
        return bmp;
    }

    public static void RunThemesAndPalettes(string? shotDir)
    {
        // 16 built-in themes, unique names, all valid
        Require(MapTheme.BuiltIn.Length == 16, $"Expected 16 built-in themes, got {MapTheme.BuiltIn.Length}");
        Require(MapTheme.BuiltIn.Select(t => t.Name).Distinct(StringComparer.CurrentCultureIgnoreCase).Count() == 16,
            "Duplicate built-in theme names");
        foreach (var (name, theme) in MapTheme.BuiltIn)
            Require(theme.Valid, $"Built-in theme '{name}' is invalid");

        // Original 8 themes intact in order
        string[] origThemes = ["Modrý", "Lesní", "Noční", "Břidlice", "Písek", "Severský", "Vínový", "Vysoký kontrast"];
        for (int i = 0; i < origThemes.Length; i++)
            Require(MapTheme.BuiltIn[i].Name == origThemes[i], $"Original theme #{i} changed: {MapTheme.BuiltIn[i].Name}");

        // 8 new themes present & visually distinct on sample map
        string[] newThemes = ["Executive", "Vintage", "Midnight", "Pastel", "Monochrome", "Bauhaus", "Botanical", "Nordic Pro"];
        var sample = ThemeEditorDialog.CreateSampleMap();
        var hashes = new HashSet<string>(StringComparer.Ordinal);
        var renderedCards = new List<(string Name, Bitmap Bmp)>();
        try
        {
            foreach (var name in newThemes)
            {
                var entry = MapTheme.BuiltIn.SingleOrDefault(t => t.Name == name);
                Require(entry.Theme != null, $"Missing new built-in theme '{name}'");
                var styled = entry.Theme!.ApplyWithPairedPalette(sample);
                styled.Validate();
                var png = RenderMapPng(styled, 360, 260);
                Require(hashes.Add(Sha256Hex(png)), $"Theme '{name}' rendered identically to another theme");
                if (shotDir != null) renderedCards.Add((name, RenderBitmap(styled, 360, 260)));
            }

            // Nordic Pro must clearly differ from original Severský
            var nordicPng = RenderMapPng(MapTheme.Nordic.ApplyWithPairedPalette(sample), 360, 260);
            var nordicProPng = RenderMapPng(MapTheme.NordicPro.ApplyWithPairedPalette(sample), 360, 260);
            Require(!nordicPng.SequenceEqual(nordicProPng), "Nordic Pro must visually differ from Severský");

            if (shotDir != null)
            {
                Directory.CreateDirectory(shotDir);
                using var sheet = new Bitmap(4 * 376 + 24, 2 * 304 + 24);
                using var g = Graphics.FromImage(sheet);
                g.Clear(Color.White);
                using var titleFont = new Font("Segoe UI", 11f, FontStyle.Bold);
                using var borderPen = new Pen(Color.FromArgb(210, 218, 230), 1f);
                for (int i = 0; i < renderedCards.Count; i++)
                {
                    int col = i % 4, row = i / 4;
                    int x = 12 + col * 376, y = 12 + row * 304;
                    g.DrawImageUnscaled(renderedCards[i].Bmp, x, y);
                    g.DrawRectangle(borderPen, x, y, 360, 260);
                    TextRenderer.DrawText(g, renderedCards[i].Name, titleFont, new Rectangle(x, y + 264, 360, 28),
                        Color.FromArgb(24, 36, 58), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }
                sheet.Save(Path.Combine(shotDir, "091-8-motivu-skutecny-renderer.png"), ImageFormat.Png);
            }
        }
        finally
        {
            foreach (var (_, bmp) in renderedCards) bmp.Dispose();
        }

        // 14 built-in palettes, unique names, all valid
        Require(BranchPalette.BuiltIn.Length == 14, $"Expected 14 built-in palettes, got {BranchPalette.BuiltIn.Length}");
        Require(BranchPalette.BuiltIn.Select(p => p.Name).Distinct(StringComparer.CurrentCultureIgnoreCase).Count() == 14,
            "Duplicate built-in palette names");
        foreach (var pal in BranchPalette.BuiltIn)
            Require(pal.Valid, $"Built-in palette '{pal.Name}' is invalid");

        // Paired palettes + single Undo step + LocalStyle preservation
        var leafId = sample.Nodes.First(n => n.ParentId != null && n.ParentId != sample.RootId).Id;
        var map = sample.Change([leafId], n => n with { LocalStyle = new StyleOverride { Fill = 0xabcdef, Bold = true } });
        var hist = new History(map);

        hist.Apply(MapTheme.Pastel.ApplyWithPairedPalette(hist.Current, preserveLocalOverrides: true));
        Require(hist.Current.Theme == MapTheme.Pastel, "Theme should be Pastel");
        Require(hist.Current.StyleRules?.Palette?.Name == "Pastelové spektrum", "Pastel must pair with Pastelové spektrum");
        var resolvedLeaf = StyleResolver.ResolveNode(hist.Current.Active, leafId);
        Require(resolvedLeaf.Fill == 0xabcdef && resolvedLeaf.Bold, "Applying Pastel must preserve LocalStyle");

        hist.Apply(MapTheme.Bauhaus.ApplyWithPairedPalette(hist.Current, preserveLocalOverrides: true));
        Require(hist.Current.StyleRules?.Palette?.Name == "Primární", "Bauhaus must pair with Primární");

        hist.Apply(MapTheme.Executive.ApplyWithPairedPalette(hist.Current, preserveLocalOverrides: true));
        Require(hist.Current.Theme == MapTheme.Executive, "Theme should switch to Executive");
        Require(hist.Current.StyleRules?.Palette == null, "Switching from paired theme to Executive should clear paired palette");

        // Single Undo restores Bauhaus + Primární
        hist.Undo();
        Require(hist.Current.Theme == MapTheme.Bauhaus && hist.Current.StyleRules?.Palette?.Name == "Primární",
            "Single Undo must restore previous theme and palette");
        hist.Undo();
        Require(hist.Current.Theme == MapTheme.Pastel && hist.Current.StyleRules?.Palette?.Name == "Pastelové spektrum",
            "Second Undo must restore Pastel and Pastelové spektrum");
        hist.Redo();
        Require(hist.Current.Theme == MapTheme.Bauhaus, "Redo must restore Bauhaus");
    }

    public static void RunThemeEditorAndTransfer(string? shotDir)
    {
        string root = Path.Combine(Path.GetTempPath(), "rh-mm091-editor-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string profileA = Path.Combine(root, "profileA");
            string profileB = Path.Combine(root, "profileB");
            Directory.CreateDirectory(profileA);
            Directory.CreateDirectory(profileB);

            var libA = Library.Empty;
            var doc = MapTemplates.ProjectPlan();
            string savedMapPath = Path.Combine(profileA, "existing.mmind");
            MapFile.Write(savedMapPath, doc, null);
            byte[] savedMapBefore = File.ReadAllBytes(savedMapPath);

            using (var dlg = new ThemeEditorDialog(
                () => libA,
                change => { libA = change(libA); return true; },
                doc,
                dark: false,
                accent: Color.FromArgb(46, 125, 82)))
            {
                // Live preview works in both sample and current sheet modes and updates when theme changes
                dlg.SelectThemeForTest("Vintage");
                using var previewSampleVintage = dlg.RenderPreviewBitmap(420, 220);
                dlg.SelectThemeForTest("Midnight");
                using var previewSampleMidnight = dlg.RenderPreviewBitmap(420, 220);
                Require(!BitmapBytes(previewSampleVintage).SequenceEqual(BitmapBytes(previewSampleMidnight)),
                    "Live preview must change when switching themes");

                dlg.SetPreviewModeForTest(currentSheet: true);
                Require(dlg.PreviewCurrentSheet, "Preview mode should switch to current sheet");
                using var previewCurrentMidnight = dlg.RenderPreviewBitmap(420, 220);
                Require(!BitmapBytes(previewSampleMidnight).SequenceEqual(BitmapBytes(previewCurrentMidnight)),
                    "Preview on current sheet must differ from sample map");

                // Built-in theme name cannot be overwritten
                dlg.SetNameForTest("Executive");
                Require(!dlg.SaveForTest(), "Saving with a built-in theme name must be rejected");
                Require(libA.Themes.Length == 0, "Library must remain untouched after rejected save");

                // Create custom theme from copy & modify background + root + main + topic
                var customTheme = MapTheme.Vintage with
                {
                    Background = 0xefe7da,
                    Root = MapTheme.Vintage.Root with { Fill = 0x2b4162, Shape = Shape.Capsule },
                    Main = MapTheme.Vintage.Main with { Fill = 0x385f71, Link = Link.Elbow },
                    Topic = MapTheme.Vintage.Topic with { Fill = 0xfaf7f2, Border = 0x385f71 }
                };
                dlg.SetNameForTest("Můj archivní");
                dlg.SetEditingThemeForTest(customTheme);
                Require(dlg.SaveForTest(), "Saving valid custom theme must succeed");
                Require(libA.Themes.Length == 1 && libA.Themes[0].Name == "Můj archivní" && libA.Themes[0].Theme == customTheme,
                    "Saved custom theme not found in library");

                // Rename existing custom theme cleanly
                dlg.SelectThemeForTest("Můj archivní");
                dlg.SetNameForTest("Archivní speciál");
                Require(dlg.SaveForTest(), "Renaming custom theme must succeed");
                Require(libA.Themes.Length == 1 && libA.Themes[0].Name == "Archivní speciál",
                    "Renamed custom theme must replace old name without duplicating");

                // Closing without Apply leaves AppliedTheme == null
                Require(dlg.AppliedTheme == null, "AppliedTheme must be null when not applied");

                if (shotDir != null)
                {
                    Directory.CreateDirectory(shotDir);
                    CaptureForm(dlg, Path.Combine(shotDir, "091-editor-light.png"));
                }
            }

            if (shotDir != null)
            {
                using var darkDlg = new ThemeEditorDialog(
                    () => libA,
                    change => { libA = change(libA); return true; },
                    doc,
                    dark: true,
                    accent: Color.FromArgb(46, 125, 82));
                darkDlg.SelectThemeForTest("Midnight");
                CaptureForm(darkDlg, Path.Combine(shotDir, "091-editor-dark.png"));

                darkDlg.ClientSize = new Size(820, 560);
                CaptureForm(darkDlg, Path.Combine(shotDir, "091-editor-small.png"));
            }

            // Export .mmstyle.json from profileA -> import into clean profileB
            var pkg = new StylePackage(StylePackage.CurrentVersion, libA.Themes, [BranchPalette.PastelSpectrum], []);
            string styleFile = Path.Combine(root, "transfer.mmstyle.json");
            File.WriteAllBytes(styleFile, pkg.Serialize());

            var importedPkg = StylePackage.Deserialize(File.ReadAllBytes(styleFile));
            var libB = Library.Empty with { Themes = importedPkg.Themes, Palettes = importedPkg.Palettes };
            string libBPath = Path.Combine(profileB, "library.json");
            libB.Write(libBPath);
            var reloadedB = Library.Read(libBPath);
            Require(reloadedB.Themes.Length == 1 && reloadedB.Themes[0].Name == "Archivní speciál",
                "Transferred custom theme did not survive round-trip into profileB");

            // Delete custom theme in profileA -> existing saved map stays byte-for-byte unchanged
            using (var dlgDel = new ThemeEditorDialog(
                () => libA,
                change => { libA = change(libA); return true; },
                doc,
                dark: false,
                accent: Color.FromArgb(46, 125, 82)))
            {
                Require(dlgDel.DeleteCustomForTest("Archivní speciál"), "Deleting custom theme must succeed");
                Require(libA.Themes.Length == 0, "Deleted custom theme must be removed from library");
            }
            Require(File.ReadAllBytes(savedMapPath).SequenceEqual(savedMapBefore),
                "Deleting custom theme must not alter previously saved maps");
        }
        finally { Directory.Delete(root, true); }
    }

    public static void RunTemplatesAndUi(string? shotDir)
    {
        Require(MapTemplates.BuiltIn.Length == 20, $"Expected 20 built-in templates, got {MapTemplates.BuiltIn.Length}");
        Require(MapTemplates.BuiltIn.Select(t => t.Id).Distinct(StringComparer.Ordinal).Count() == 20, "Duplicate template IDs");
        Require(MapTemplates.BuiltIn.Select(t => t.Name).Distinct(StringComparer.CurrentCultureIgnoreCase).Count() == 20, "Duplicate template names");

        string[] newIds = ["pestle", "project-plan", "product-roadmap", "option-comparison"];
        string root = Path.Combine(Path.GetTempPath(), "rh-mm091-tpl-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            foreach (var id in newIds)
            {
                var bt = MapTemplates.BuiltIn.SingleOrDefault(t => t.Id == id);
                Require(bt != null, $"Missing built-in template '{id}'");
                var m1 = bt!.Create();
                var m2 = bt.Create();
                m1.Validate();
                Require(m1.DocumentId != m2.DocumentId, $"Template '{id}' must create independent documents");
                var g = new Geometry(m1);
                Require(g.Boxes.Count >= 10, $"Template '{id}' should have meaningful starter content (got {g.Boxes.Count} nodes)");

                // Edit + save + reload + export PNG/PDF/SVG
                var edited = m1.Add(m1.RootId, default, out var added).Change([added], n => n with { Text = "Vlastní bod" });
                string mmPath = Path.Combine(root, $"{id}.mmind");
                MapFile.Write(mmPath, edited, null);
                var reloaded = MapFile.Read(mmPath, out _);
                Require(reloaded.Version == MapFile.CurrentVersion, $"Template '{id}' must save as v{MapFile.CurrentVersion}");
                Require(reloaded.Map.Nodes.Any(n => n.Text == "Vlastní bod"), $"Edited node lost after reload in '{id}'");

                string pngPath = Path.Combine(root, $"{id}.png");
                string pdfPath = Path.Combine(root, $"{id}.pdf");
                string svgPath = Path.Combine(root, $"{id}.svg");
                Export.Write(reloaded.Map, pngPath, pdf: false);
                Export.Write(reloaded.Map, pdfPath, pdf: true);
                Export.WriteSvg(reloaded.Map, svgPath);
                Require(new FileInfo(pngPath).Length > 200 && new FileInfo(pdfPath).Length > 200 && new FileInfo(svgPath).Length > 200,
                    $"Exports failed for template '{id}'");

                if (shotDir != null)
                {
                    Directory.CreateDirectory(shotDir);
                    File.Copy(pngPath, Path.Combine(shotDir, $"091-tpl-{id}.png"), overwrite: true);
                }
            }

            // ThemeGallery renders all 16 built-in themes + custom theme cleanly in light & dark mode
            var customList = new[] { new NamedTheme("Vlastní test", MapTheme.Vintage) };
            using (var gallery = new ThemeGallery(compact: false, _ => { }, () => { }, _ => { }, () => { }))
            {
                gallery.ApplyTheme(false, Color.FromArgb(46, 125, 82));
                gallery.RefreshItems(customList, MapTheme.Pastel);
                if (shotDir != null)
                {
                    using var host = new Form
                    {
                        FormBorderStyle = FormBorderStyle.None,
                        StartPosition = FormStartPosition.Manual,
                        Location = new Point(-32000, -32000),
                        ShowInTaskbar = false,
                        ClientSize = new Size(400, 480)
                    };
                    gallery.Dock = DockStyle.Fill;
                    host.Controls.Add(gallery);
                    CaptureForm(host, Path.Combine(shotDir, "091-theme-gallery-light.png"));
                    gallery.ApplyTheme(true, Color.FromArgb(46, 125, 82));
                    gallery.RefreshItems(customList, MapTheme.Midnight);
                    CaptureForm(host, Path.Combine(shotDir, "091-theme-gallery-dark.png"));
                }
            }
        }
        finally { Directory.Delete(root, true); }
    }

    private static byte[] BitmapBytes(Bitmap bmp)
    {
        using var ms = new MemoryStream();
        bmp.Save(ms, ImageFormat.Png);
        return ms.ToArray();
    }

    private static void CaptureForm(Form form, string path)
    {
        var origPos = form.StartPosition;
        var origShow = form.ShowInTaskbar;
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(-32000, -32000);
        form.ShowInTaskbar = false;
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
        form.Hide();
        form.StartPosition = origPos;
        form.ShowInTaskbar = origShow;
    }
}
