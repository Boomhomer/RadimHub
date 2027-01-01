using System.Drawing.Imaging;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml.Linq;
using RadimHub.Mastermind;
using SkiaSharp;

internal static class Mastermind092Tests
{
    [DllImport("user32.dll")]
    private static extern bool PrintWindow(nint hwnd, nint hdc, uint flags);

    private static void Require(bool cond, string msg)
    {
        if (!cond) throw new Exception("MM-092: " + msg);
    }

    private static void ExpectRejected(Action action, string label)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new Exception($"MM-092: Expected InvalidDataException for {label}");
    }

    private static readonly byte[] SampleSvgIconBytes = Encoding.UTF8.GetBytes("""
        <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 24 24" width="24" height="24">
          <title>Vektorový štít</title>
          <path d="M12 2L4 5v6c0 5.2 3.4 9.9 8 11 4.6-1.1 8-5.8 8-11V5l-8-3z" fill="currentColor" fill-opacity="0.18" stroke="currentColor" stroke-width="2" stroke-linejoin="round"/>
          <polyline points="8.5,12 11,14.5 16,9.5" fill="none" stroke="#16a34a" stroke-width="2.2" stroke-linecap="round" stroke-linejoin="round"/>
        </svg>
        """);

    private static readonly byte[] SampleSvgIllustrationBytes = Encoding.UTF8.GetBytes("""
        <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 240 150">
          <rect x="4" y="4" width="232" height="142" rx="14" fill="#eef6ff" stroke="#2563eb" stroke-width="2.5"/>
          <g transform="translate(20, 20)">
            <circle cx="44" cy="54" r="32" fill="#3b82f6" fill-opacity="0.85"/>
            <ellipse cx="122" cy="54" rx="40" ry="26" style="fill:#10b981;fill-opacity:0.75;stroke:#065f46;stroke-width:2"/>
            <polygon points="165,24 198,84 132,84" fill="#f59e0b" stroke="#92400e" stroke-width="2" stroke-linejoin="round"/>
            <line x1="12" y1="98" x2="196" y2="98" stroke="#1e3a8a" stroke-width="2.5" stroke-dasharray="6,4" stroke-linecap="round"/>
            <g transform="translate(96, 14) rotate(12) scale(0.9)">
              <rect x="-12" y="-6" width="24" height="12" rx="4" fill="rgb(124, 58, 237)"/>
            </g>
          </g>
        </svg>
        """);

    public static void RunSafeSvgValidation()
    {
        // Valid SVGs parse cleanly and render onto Skia
        var iconDoc = SafeSvg.Parse(SampleSvgIconBytes, SafeSvg.MaxIconBytes);
        Require(iconDoc.Primitives.Length == 2 && iconDoc.NominalWidth == 24 && iconDoc.NominalHeight == 24,
            "Sample SVG icon parsed with unexpected geometry");

        var picDoc = SafeSvg.Parse(SampleSvgIllustrationBytes, SafeSvg.MaxPictureBytes);
        Require(picDoc.Primitives.Length == 6 && picDoc.ViewBox.Width == 240f && picDoc.ViewBox.Height == 150f,
            "Sample SVG illustration parsed with unexpected geometry");

        using (var surface = SKSurface.Create(new SKImageInfo(240, 150)))
        {
            surface.Canvas.Clear(SKColors.White);
            SafeSvg.Draw(surface.Canvas, picDoc, SKRect.Create(240, 150), SKColors.Navy);
        }

        // Security & limit rejections
        string[] malicious =
        [
            // DTD / XXE
            "<!DOCTYPE svg [<!ENTITY xxe SYSTEM \"file:///c:/windows/win.ini\">]><svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\"><rect width=\"10\" height=\"10\"/></svg>",
            // Script element
            "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\"><script>alert(1)</script><rect width=\"10\" height=\"10\"/></svg>",
            // Event handler attribute
            "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\" onload=\"alert(1)\"><rect width=\"10\" height=\"10\"/></svg>",
            "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\"><rect width=\"10\" height=\"10\" onclick=\"evil()\"/></svg>",
            // foreignObject
            "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\"><foreignObject width=\"10\" height=\"10\"/></svg>",
            // image / use / animate / style element
            "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\"><image href=\"http://evil.invalid/a.png\" width=\"10\" height=\"10\"/></svg>",
            "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\"><use href=\"#x\"/></svg>",
            "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\"><rect width=\"10\" height=\"10\"><animate attributeName=\"x\" from=\"0\" to=\"5\"/></rect></svg>",
            "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\"><style>rect{fill:red}</style><rect width=\"10\" height=\"10\"/></svg>",
            // External url() / data: reference in presentation attribute or style
            "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\"><rect width=\"10\" height=\"10\" fill=\"url(http://evil.invalid/g)\"/></svg>",
            "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\"><rect width=\"10\" height=\"10\" style=\"fill:url(data:text/plain,abc)\"/></svg>",
            // Empty SVG without shapes
            "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\"></svg>",
            // Missing viewBox/dimensions
            "<svg xmlns=\"http://www.w3.org/2000/svg\"><rect width=\"10\" height=\"10\"/></svg>"
        ];

        for (int i = 0; i < malicious.Length; i++)
        {
            byte[] payload = Encoding.UTF8.GetBytes(malicious[i]);
            ExpectRejected(() => SafeSvg.Parse(payload, SafeSvg.MaxPictureBytes), $"malicious case #{i}");
        }

        // Depth > 16 rejected
        var deepSb = new StringBuilder("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\">");
        for (int d = 0; d < 18; d++) deepSb.Append("<g>");
        deepSb.Append("<rect width=\"5\" height=\"5\"/>");
        for (int d = 0; d < 18; d++) deepSb.Append("</g>");
        deepSb.Append("</svg>");
        ExpectRejected(() => SafeSvg.Parse(Encoding.UTF8.GetBytes(deepSb.ToString()), SafeSvg.MaxPictureBytes), "excessive depth");

        // Element count > 512 rejected
        var manySb = new StringBuilder("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 100 100\">");
        for (int k = 0; k < 520; k++) manySb.Append("<rect x=\"1\" y=\"1\" width=\"2\" height=\"2\"/>");
        manySb.Append("</svg>");
        ExpectRejected(() => SafeSvg.Parse(Encoding.UTF8.GetBytes(manySb.ToString()), SafeSvg.MaxPictureBytes), "excessive element count");

        // Oversized SVG rejected
        byte[] huge = Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\"><rect width=\"5\" height=\"5\"/><!--" + new string('a', SafeSvg.MaxIconBytes) + "--></svg>");
        ExpectRejected(() => SafeSvg.Parse(huge, SafeSvg.MaxIconBytes), "oversized icon SVG");

        // NUL byte rejected
        byte[] withNul = [.. SampleSvgIconBytes, 0x00];
        ExpectRejected(() => SafeSvg.Parse(withNul, SafeSvg.MaxIconBytes), "NUL byte in SVG");
    }

    public static void RunSvgIconsPicturesAndExport(string? shotDir)
    {
        string root = Path.Combine(Path.GetTempPath(), "rh-mm092-svg-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            // 1. Import SVG icon into ManagedMaps library.mmpack, test deduplication & malicious rejection without touching library
            var store = new ManagedMaps(Path.Combine(root, "profileA"));
            var lib1 = store.ImportCustomIconTransactional(SampleSvgIconBytes, "Vektorový štít", null, out var entry1, out bool dedup1);
            Require(!dedup1 && lib1.CustomIcons.Length == 1 && entry1.Width == 24 && entry1.Height == 24,
                "First SVG icon import failed");

            var lib2 = store.ImportCustomIconTransactional(SampleSvgIconBytes, "Duplikát", null, out var entry2, out bool dedup2);
            Require(dedup2 && entry2.Sha256 == entry1.Sha256 && lib2.CustomIcons.Length == 1,
                "SVG icon deduplication failed");

            // Malicious SVG import must fail without modifying library.mmpack
            byte[] badSvg = Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\"><script>x()</script><rect width=\"5\" height=\"5\"/></svg>");
            ExpectRejected(() => store.ImportCustomIconTransactional(badSvg, "Bad", null, out _, out _), "malicious icon import");
            Require(store.ReadLibrary().CustomIcons.Length == 1, "Failed SVG import mutated library");

            byte[]? storedBytes = store.ReadCustomIconBytes(entry1.Sha256);
            Require(storedBytes != null && storedBytes.SequenceEqual(SampleSvgIconBytes),
                "Stored SVG icon bytes mismatch");

            // ValidateLibraryPackStream accepts icons/<sha>.svg cleanly
            string packPath = Path.Combine(store.Folder, ManagedMaps.LibraryPack);
            using (var packStream = File.OpenRead(packPath))
            {
                var validatedLib = ManagedMaps.ValidateLibraryPackStream(packStream, out _, retainBytes: false);
                Require(validatedLib.CustomIcons.Length == 1, "ValidateLibraryPackStream failed on SVG icon");
            }

            // 2. Attach SVG icon + SVG picture to a map, save as v8, reload cleanly
            var customRef = entry1.ToRef(storedBytes!);
            var svgPic = Picture.Load(SampleSvgIllustrationBytes);
            Require(svgPic.IsSvg && svgPic.Preview.Length > 100, "SVG Picture failed to generate preview");

            var map = MapTheme.Executive.Apply(Map.New());
            map = map.Change([map.RootId], n => n with { Text = "Vektorové SVG 0.9.2", GraphicIcon = NodeIcon.FromCustom(customRef) });
            map = map.Add(map.RootId, default, out var picNode).Change([picNode], n => n with
            {
                Text = "Ilustrace SVG",
                Subtitle = "Ostrá při libovolném přiblížení",
                GraphicIcon = NodeIcon.FromCustom(customRef),
                Picture = svgPic,
                HasPicture = true
            });

            string mapPath = Path.Combine(root, "svg-map.mmind");
            MapFile.Write(mapPath, map, null);
            var loaded = MapFile.Read(mapPath, out _);
            Require(loaded.Version == MapFile.CurrentVersion && loaded.Version >= 8, $"Expected >= v8, got v{loaded.Version}");
            var loadedPicNode = loaded.Map.Nodes.Single(n => n.Id == picNode);
            Require(loadedPicNode.Picture is { IsSvg: true } && loadedPicNode.Picture.Bytes.SequenceEqual(SampleSvgIllustrationBytes),
                "SVG picture lost after v8 save/load");
            Require(loadedPicNode.GraphicIcon?.Custom?.Sha256 == customRef.Sha256
                && loadedPicNode.GraphicIcon.Custom.Bytes!.SequenceEqual(SampleSvgIconBytes),
                "SVG custom icon lost after v8 save/load");

            // 3. Strict v7 guard: forged v7 archive containing SVG must be rejected
            string fakeV7 = Path.Combine(root, "fake-v7-svg.mmind");
            using (var srcZip = ZipFile.OpenRead(mapPath))
            using (var dstZip = ZipFile.Open(fakeV7, ZipArchiveMode.Create))
            {
                foreach (var ze in srcZip.Entries)
                {
                    using var s = ze.Open();
                    using var ms = new MemoryStream();
                    s.CopyTo(ms);
                    byte[] payload = ms.ToArray();
                    if (ze.FullName == "map.json")
                    {
                        string text = Encoding.UTF8.GetString(payload).Replace($"\"version\":{MapFile.CurrentVersion}", "\"version\":7", StringComparison.Ordinal);
                        payload = Encoding.UTF8.GetBytes(text);
                    }
                    using var d = dstZip.CreateEntry(ze.FullName).Open();
                    d.Write(payload, 0, payload.Length);
                }
            }
            ExpectRejected(() => MapFile.Read(fakeV7, out _), "v7 archive containing SVG assets");

            // 4. Clipboard copy/paste, Duplicate, Template round-trip preserve SVG icon & SVG picture
            var frag = ClipboardContent.Copy(loaded.Map, [picNode]);
            using (var clipMs = new MemoryStream(MapFile.ClipboardBytes(frag)))
            {
                var clipDoc = MapFile.Read(clipMs);
                var pasted = ClipboardContent.Paste(loaded.Map, clipDoc.Map, map.RootId, out var inserted);
                var pastedNode = pasted.Nodes.Single(n => n.Id == inserted[0]);
                Require(pastedNode.Picture is { IsSvg: true } && pastedNode.GraphicIcon?.Custom?.Sha256 == customRef.Sha256,
                    "Clipboard paste lost SVG assets");
            }
            var dup = ClipboardContent.Duplicate(loaded.Map, [picNode], out var dupIds);
            Require(dup.Nodes.Single(n => n.Id == dupIds[0]).Picture is { IsSvg: true }, "Duplicate lost SVG picture");

            var tpl = MapTemplates.CreateTemplateFromMap(loaded.Map, new TemplateExportOptions([loaded.Map.SheetId]));
            var inst = MapTemplates.Instantiate(tpl);
            Require(inst.Nodes.Any(n => n.Picture is { IsSvg: true } && n.GraphicIcon?.Custom?.Sha256 == customRef.Sha256),
                "Template instantiation lost SVG assets");

            // 5. True vector SVG export & PDF/PNG export
            byte[] svgOut = Export.Svg(loaded.Map);
            using var svgStream = new MemoryStream(svgOut);
            var svgXml = XDocument.Load(svgStream);
            Require(!svgXml.Descendants().Any(e => e.Name.LocalName == "image"),
                "SVG export must draw SVG illustrations and icons as true vectors, not embedded raster <image>");
            int pathCount = svgXml.Descendants().Count(e => e.Name.LocalName is "path" or "rect" or "circle" or "ellipse" or "polygon" or "line");
            Require(pathCount >= 12, $"SVG export should contain rich vector geometry (found {pathCount} primitives)");

            string pngPath = Path.Combine(root, "svg-map.png");
            string pdfPath = Path.Combine(root, "svg-map.pdf");
            Export.Write(loaded.Map, pngPath, pdf: false);
            Export.Write(loaded.Map, pdfPath, pdf: true);
            Require(new FileInfo(pngPath).Length > 500 && new FileInfo(pdfPath).Length > 500, "PNG/PDF export failed for SVG map");

            // 6. Clean profile restore of library.mmpack with SVG icon -> profileB
            var storeB = new ManagedMaps(Path.Combine(root, "profileB"));
            Directory.CreateDirectory(storeB.Folder);
            string packB = Path.Combine(storeB.Folder, ManagedMaps.LibraryPack);
            File.Copy(packPath, packB);
            using (var streamB = File.OpenRead(packB))
            {
                var restoredLib = ManagedMaps.ValidateLibraryPackStream(streamB, out _, retainBytes: false);
                Require(restoredLib.CustomIcons.Length == 1 && storeB.ReadCustomIconBytes(entry1.Sha256)!.SequenceEqual(SampleSvgIconBytes),
                    "Clean profile restore of library.mmpack lost SVG icon");
            }

            if (shotDir != null)
            {
                Directory.CreateDirectory(shotDir);
                File.Copy(pngPath, Path.Combine(shotDir, "092-svg-node-export.png"), overwrite: true);
            }
        }
        finally { Directory.Delete(root, true); }
    }

    public static void RunVectorBadgesAndUi(string? shotDir)
    {
        string root = Path.Combine(Path.GetTempPath(), "rh-mm092-ui-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var store = new ManagedMaps(Path.Combine(root, "profile"));
            var lib = store.ImportCustomIconTransactional(SampleSvgIconBytes, "Štít SVG", null, out var entry, out _);
            var customIcon = NodeIcon.FromCustom(entry.ToRef(SampleSvgIconBytes));

            // Showcase map with all legacy Symbol values + Done + Priority + Note + Link + InternalLink + Attachments + SVG Picture
            var map = MapTheme.NordicPro.Apply(Map.New());
            map = map.Change([map.RootId], n => n with { Text = "Vektorové značky 0.9.2", GraphicIcon = customIcon });

            (string Title, Symbol Sym, bool? Done, int Prio, string Note, string Link)[] items =
            [
                ("Hvězda + Hotovo", Symbol.Star, true, 1, "Poznámka", "https://example.com"),
                ("Vlajka + Úkol", Symbol.Flag, false, 2, "", ""),
                ("Nápad + Priorita", Symbol.Idea, null, 3, "Detail", ""),
                ("Srdce + Odkaz", Symbol.Heart, true, 0, "", "https://example.org"),
                ("Otázka", Symbol.Question, false, 4, "", ""),
                ("Varování + SVG", Symbol.Warning, null, 5, "Pozor", "")
            ];

            Guid firstChild = Guid.Empty;
            foreach (var it in items)
            {
                map = map.Add(map.RootId, default, out var id).Change([id], n => n with
                {
                    Text = it.Title,
                    Icon = it.Sym,
                    Done = it.Done,
                    Priority = it.Prio,
                    Note = it.Note,
                    Link = it.Link,
                    Picture = it.Sym == Symbol.Warning ? Picture.Load(SampleSvgIllustrationBytes) : null,
                    HasPicture = it.Sym == Symbol.Warning,
                    InternalLink = firstChild != Guid.Empty && it.Sym == Symbol.Heart
                        ? new InternalLink(InternalLinkKind.Node, TargetNodeId: firstChild, Label: "Cíl")
                        : null
                });
                if (firstChild == Guid.Empty) firstChild = id;
            }

            // Export SVG must NOT depend on Segoe UI Symbol font for node badges
            string svgText = Encoding.UTF8.GetString(Export.Svg(map));
            Require(!svgText.Contains("Segoe UI Symbol", StringComparison.OrdinalIgnoreCase),
                "Exported SVG still references Segoe UI Symbol font for badges");

            // Render real IconGalleryDialog with custom SVG icon in light and dark mode
            if (shotDir != null)
            {
                string absShots = Path.GetFullPath(shotDir);
                Directory.CreateDirectory(absShots);
                Export.Write(map, Path.Combine(absShots, "092-vector-badges-showcase.png"), pdf: false);

                using (var dlgLight = new IconGalleryDialog(store, () => lib, ch => { lib = ch(lib); return true; },
                    _ => false, _ => false, customIcon, dark: false, Color.FromArgb(46, 125, 82)))
                {
                    CaptureForm(dlgLight, Path.Combine(absShots, "092-icon-gallery-light.png"));
                }
                using (var dlgDark = new IconGalleryDialog(store, () => lib, ch => { lib = ch(lib); return true; },
                    _ => false, _ => false, customIcon, dark: true, Color.FromArgb(46, 125, 82)))
                {
                    CaptureForm(dlgDark, Path.Combine(absShots, "092-icon-gallery-dark.png"));
                }
            }
        }
        finally { Directory.Delete(root, true); }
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
