using System.Drawing.Imaging;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Modules.PdfConverter.Data;
using RadimHub.Modules.PdfConverter.UI;
using RadimHub.PdfProcessing;
using RadimHub.Shell.UI;

/// <summary>Scribe 0.3.0 (Upravit stránky) and 0.4.0 (Zmenšit PDF, PDF na text, heslo v paměti).</summary>
internal static partial class ScribeTests
{
    private static void Register030And040(Action<string, Action> run, string? screenshots)
    {
        void Window(string name, Action test) => run("Scribe 0.3/0.4: " + name, () => { using var ui = new RadimNexusTests.UiContext(); test(); });
        Window("Upravit stránky: náhledy, pořadí, otočení, odebrání, Zpět/Znovu, přímé uložení a rozdělení", EditPagesWorkflow);
        Window("Zmenšit PDF a PDF na text: profily, český text a hlášení úspory velikosti", CompressAndTextWorkflow);
        Window("Heslo v paměti: odemčení v editoru i dávce bez uložení hesla na disk", PasswordWorkflow);
        Window("Rozložení režimů 0.3.0 a 0.4.0 v obou motivech a velikostech", () => Layout030And040(screenshots));
    }

    private static void EditPagesWorkflow()
    {
        using var temp = new TestDirectory();
        string src = Path.Combine(temp.Root, "navod.pdf");
        File.Copy(Fixture("dvacet-stran"), src);
        byte[] originalBytes = File.ReadAllBytes(src);

        using var session = new Session(temp.Root);
        var view = Open(session);
        Switch(view, ScribeMode.EditPages);

        Wait(() => view.OpenPdfInPageEditorAsync(src));
        Check(view.PageEditor.Pages.Count == 20 && view.PageEditor.SourcePath == Path.GetFullPath(src), "loaded 20 pages");

        // Select pages 0..2, rotate right, reorder page 0 after page 2, remove page 19, Undo & Redo
        view.PageEditor.SelectPositions([0, 1]);
        view.PageEditor.RotateSelected(1);
        Check(view.PageEditor.Pages[0].NormalizedTurns == 1 && view.PageEditor.Pages[1].NormalizedTurns == 1, "rotated CW");

        view.PageEditor.ReorderSelected([0], 3); // move first page to position before index 3 -> [1, 2, 0, 3, ...]
        Check(view.PageEditor.Pages[0].SourcePageIndex == 1 && view.PageEditor.Pages[2].SourcePageIndex == 0, "reordered");

        view.PageEditor.SelectPositions([19]);
        view.PageEditor.RemoveSelected();
        Check(view.PageEditor.Pages.Count == 19 && view.PageEditor.CanUndo, "removed");

        view.PageEditor.Undo();
        Check(view.PageEditor.Pages.Count == 20 && view.PageEditor.CanRedo, "undo remove");
        view.PageEditor.Redo();
        Check(view.PageEditor.Pages.Count == 19, "redo remove");

        // Direct save (Extract selected 3 pages) -> never overwrites original
        view.PageEditor.SelectPositions([0, 1, 2]);
        string extracted = Path.Combine(temp.Root, "vytazeno.pdf");
        view.SaveFileOverride = _ => extracted;
        Wait(() => view.SaveEditedDirectAsync(selectedOnly: true));
        Check(File.Exists(extracted), "extracted file missing");
        using (var d = new PdfDocument(extracted))
            Check(d.PageCount == 3 && d.GetPageRotation(0) == 2 && d.GetPageRotation(2) == 1, $"extracted pages/rot: {d.PageCount}");

        // Split mode via right panel: EveryNPages (5 pages per file) -> 4 files (5, 5, 5, 4)
        Named<FluentComboBox>(view, "ScribeSplitMode").SelectedIndex = 2;
        Named<FluentTextBox>(view, "ScribeSplitCount").Text = "5";
        Check(Named<FluentButton>(view, "ScribeConvert").Text == "Rozdělit PDF", "split button label");
        Convert(view);
        string[] splitFiles = Directory.GetFiles(view.LastFolder!, "*.pdf");
        Check(splitFiles.Length == 4, $"expected 4 split PDFs, got {splitFiles.Length} ({view.StatusText})");

        // Split mode ByRanges ("1-2; 3-4") -> 2 files
        Named<FluentComboBox>(view, "ScribeSplitMode").SelectedIndex = 3;
        Named<FluentTextBox>(view, "ScribeSplitRanges").Text = "1-2; 3-4";
        Convert(view);
        Check(Directory.GetFiles(view.LastFolder!, "*.pdf").Length == 2, "by ranges split");
        Check(File.ReadAllBytes(src).SequenceEqual(originalBytes), "original untouched");
    }

    private static void CompressAndTextWorkflow()
    {
        using var temp = new TestDirectory();
        string input = Path.Combine(temp.Root, "vstup");
        Directory.CreateDirectory(input);

        // Build a large photographic PDF (gradient + fine grain -> > 2 MB PDF) so compression yields strong real savings
        string bigPhoto = Path.Combine(input, "fotka.png");
        using (var bmp = new Bitmap(1400, 900, PixelFormat.Format24bppRgb))
        {
            var data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
            try
            {
                byte[] buf = new byte[Math.Abs(data.Stride) * bmp.Height];
                uint st = 0xCAFEBABEu;
                for (int y = 0; y < bmp.Height; y++)
                {
                    int row = y * data.Stride;
                    for (int x = 0; x < bmp.Width; x++)
                    {
                        st = st * 1664525u + 1013904223u;
                        int n = (int)((st >> 24) & 31) - 16;
                        buf[row + x * 3] = (byte)Math.Clamp(x * 255 / bmp.Width + n, 0, 255);
                        buf[row + x * 3 + 1] = (byte)Math.Clamp(y * 255 / bmp.Height + n, 0, 255);
                        buf[row + x * 3 + 2] = (byte)Math.Clamp(128 + n, 0, 255);
                    }
                }
                System.Runtime.InteropServices.Marshal.Copy(buf, 0, data.Scan0, buf.Length);
            }
            finally { bmp.UnlockBits(data); }
            bmp.Save(bigPhoto, ImageFormat.Png);
        }
        string bigPdf = PdfComposition.RunAsync([bigPhoto], input, new() { PageSize = PdfPageSize.A4 }).GetAwaiter().GetResult().Files[0].Outputs[0];
        string labelPdf = Path.Combine(input, "stitek.pdf");
        File.Copy(Fixture("stitek"), labelPdf);

        using var session = new Session(temp.Root);
        var view = Open(session);

        // Compress mode (Email preset)
        Switch(view, ScribeMode.Compress);
        Add(view, [bigPdf, labelPdf]);
        Named<FluentComboBox>(view, "ScribeCompressPreset").SelectedIndex = 0; // Email
        Check(view.SaveProfile("Na mail rychle", ScribeProfile.BuiltInOf(ScribeMode.Compress) with { CompressionPreset = PdfCompressionPreset.Email }) is null, "save compress profile");
        Convert(view);
        Check(view.Items[0].Details.Contains("→") && view.Items[0].Details.Contains("−"), "compress savings: " + view.Items[0].Details);
        Check(view.Items[1].Details.Contains("bez úspory"), "compress no savings: " + view.Items[1].Details);

        // PdfToText mode (with Czech diacritics & page headers)
        Switch(view, ScribeMode.PdfToText);
        Add(view, [labelPdf]);
        Convert(view);
        string txtOut = Path.Combine(view.LastFolder!, "stitek.txt");
        Check(File.Exists(txtOut), "txt output missing");
        string content = File.ReadAllText(txtOut);
        Check(content.Contains("Příliš žluťoučký kůň") && content.Contains("--- Stránka 1 ---"), "txt diacritics/headers");
    }

    private static void PasswordWorkflow()
    {
        using var temp = new TestDirectory();
        string locked = Path.Combine(temp.Root, "smlouva.pdf");
        File.Copy(Fixture("heslo"), locked);

        using var session = new Session(temp.Root);
        var view = Open(session);

        // 1. In Page Editor: wrong password -> fails; right password -> opens & saves unlocked copy
        Switch(view, ScribeMode.EditPages);
        int tries = 0;
        view.PasswordOverride = _ => tries++ == 0 ? "spatne" : "tajne";
        Wait(() => view.OpenPdfInPageEditorAsync(locked));
        Check(view.PageEditor.Pages.Count == 3 && view.PageEditor.UnlockedByPassword, "unlocked in page editor");
        string unlocked = Path.Combine(temp.Root, "smlouva_odemceno.pdf");
        view.SaveFileOverride = _ => unlocked;
        Wait(() => view.SaveEditedDirectAsync(selectedOnly: false));
        using (var d = new PdfDocument(unlocked)) Check(d.PageCount == 3 && !d.WasPasswordProtected, "saved unlocked");

        // 2. In batch mode (PdfToText): unlock a new protected file via Password button -> converts, password NEVER written to disk/logs
        string locked2 = Path.Combine(temp.Root, "smlouva2.pdf");
        File.Copy(Fixture("heslo"), locked2);
        Switch(view, ScribeMode.PdfToText);
        Add(view, [locked2]);
        Check(view.Items[0].NeedsPassword && Named<Control>(view, "ScribePassword").Visible, "password button shown");
        view.PasswordOverride = _ => "tajne";
        Wait(() => view.PromptPasswordForListAsync());
        Check(!view.Items[0].NeedsPassword && view.Items[0].Pages == 3, "unlocked in list");
        Convert(view);
        string txt = Path.Combine(view.LastFolder!, "smlouva2.txt");
        Check(File.Exists(txt) && File.ReadAllText(txt).Contains("ZKUŠEBNÍ ŠTÍTEK"), "extracted text from locked PDF");

        // Verify password "tajne" is NOT stored anywhere on disk (settings, profiles, or batch log)
        foreach (string file in Directory.GetFiles(temp.Root, "*", SearchOption.AllDirectories))
        {
            if (file.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) continue;
            string body = File.ReadAllText(file);
            Check(!body.Contains("tajne", StringComparison.Ordinal), "password leaked to " + file);
        }
    }

    private static void Layout030And040(string? screenshots)
    {
        using var temp = new TestDirectory();
        string navod = Path.Combine(temp.Root, "navod-pracka.pdf");
        File.Copy(Fixture("dvacet-stran"), navod);
        string stitek = Path.Combine(temp.Root, "stitek.pdf");
        File.Copy(Fixture("stitek"), stitek);

        using var session = new Session(temp.Root);
        var form = session.Form;
        var view = Open(session);

        void Capture(string state, bool isPageEditor = false)
        {
            foreach (var theme in new[] { HubTheme.Dark, HubTheme.Light })
                foreach (var size in new[] { new Size(1280, 860), new Size(840, 600) })
                {
                    form.SetTheme(theme);
                    form.Size = size;
                    form.PerformLayout();
                    Application.DoEvents();
                    if (isPageEditor) InsidePageEditor(view, $"030/040 {state} {theme} {size}");
                    else Inside(view, $"030/040 {state} {theme} {size}");
                    Shot(form, screenshots, $"scribe040-{state}-{theme}-{size.Width}".ToLowerInvariant());
                }
        }

        // EditPages loaded with thumbnails, selected & rotated pages
        Switch(view, ScribeMode.EditPages);
        Wait(() => view.OpenPdfInPageEditorAsync(navod));
        Thread.Sleep(250);
        Application.DoEvents();
        view.PageEditor.SelectPositions([3, 4]);
        view.PageEditor.RotateSelected(1);
        view.PageEditor.SelectPositions([3, 4]);
        Capture("stranky", isPageEditor: true);

        // Compress mode
        Switch(view, ScribeMode.Compress);
        Add(view, [stitek]);
        Convert(view);
        Capture("zmensit");

        // PdfToText mode
        Switch(view, ScribeMode.PdfToText);
        Add(view, [stitek]);
        Convert(view);
        Capture("text");
    }

    private static void InsidePageEditor(ScribeWorkspace view, string state)
    {
        var side = Named<Label>(view, "ScribeNames").Parent!;
        Control[] fields = [.. side.Controls.Cast<Control>().Where(c => c.Visible)];
        Check(fields.Zip(fields.Skip(1)).All(pair => pair.First.Bottom <= pair.Second.Top), "order of EditPages settings at " + state);

        var toolbar = Named<Panel>(view, "ScribePageToolbar");
        FluentButton[] buttons = [.. toolbar.Controls.OfType<FluentButton>().Where(b => b.Visible)];
        foreach (var b in buttons)
        {
            Check(toolbar.ClientRectangle.Contains(b.Bounds), $"{b.Name} outside toolbar at {state}: {b.Bounds} in {toolbar.ClientSize}");
            Check(buttons.All(o => o == b || !o.Bounds.IntersectsWith(b.Bounds)), $"{b.Name} overlaps in toolbar at {state}");
            Check(TextRenderer.MeasureText(b.Text, b.Font).Width <= b.Width, $"{b.Name} text cut at {state}");
        }
        var editor = view.PageEditor;
        Control[] parts = [.. editor.Controls.Cast<Control>().Where(c => c.Visible)];
        foreach (var p in parts)
        {
            Check(editor.ClientRectangle.Contains(p.Bounds), $"{p.Name} outside editor at {state}: {p.Bounds} in {editor.ClientSize}");
            Check(parts.All(o => o == p || !o.Bounds.IntersectsWith(p.Bounds)), $"{p.Name} overlaps in editor at {state}");
        }
    }

    private static void Wait(Func<Task> action)
    {
        Task t = action();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (!t.IsCompleted && watch.Elapsed < TimeSpan.FromSeconds(30)) { Application.DoEvents(); Thread.Sleep(10); }
        Application.DoEvents();
        t.GetAwaiter().GetResult();
    }
}
