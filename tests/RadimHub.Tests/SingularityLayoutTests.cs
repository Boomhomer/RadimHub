using System.Drawing.Imaging;
using System.IO.Compression;
using System.Text;
using RadimHub.ArchiveProcessing;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Modules.ArchiveTool.Data;
using RadimHub.Modules.ArchiveTool.UI;

/// <summary>Singularity 1.1.0: the new layout (docs/SINGULARITY_1_1_0_PLAN.md).</summary>
internal static partial class SingularityTests
{
    private static T Named<T>(Control root, string name) where T : Control => All(root).OfType<T>().Single(c => c.Name == name);

    private static string WriteFile(Env env, string relative, string text = "obsah")
    {
        string path = Path.Combine(env.Root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text, Encoding.UTF8);
        return path;
    }

    private static string WriteZip(Env env, string relative, params string[] entries)
    {
        string path = Path.Combine(env.Root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var zip = new ZipArchive(File.Create(path), ZipArchiveMode.Create, false, Encoding.UTF8);
        foreach (string name in entries)
        {
            using var stream = zip.CreateEntry(name).Open();
            stream.Write(Encoding.UTF8.GetBytes("obsah souboru " + name));
        }
        return path;
    }

    /// <summary>The window size of the design at the DPI of the display.</summary>
    private static Size Scaled(Session session, int width, int height) => session.Shell.LogicalToDeviceUnits(new Size(width, height));

    private static DataObject Files(params string[] paths) => new(DataFormats.FileDrop, paths);

    private static void GrowingList()
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern int GetWindowLong(nint window, int index);

        using var env = new Env();
        using var session = new Session(env);
        session.Shell.Size = Scaled(session, 1280, 860);
        var view = session.View;
        var files = Enumerable.Range(0, 30).Select(i => WriteFile(env, $@"in\{i:00}.txt")).ToArray();
        bool Bar() => (GetWindowLong(view.Page.Table.List.Handle, -16) & 0x00200000) != 0; // WS_VSCROLL
        foreach (int count in new[] { 1, 5, 8 })
        {
            view.AddCompressInputs(files.Take(count));
            Application.DoEvents();
            Check(!Bar(), $"{count} rows fit, so they need no scroll bar");
        }
        view.AddCompressInputs(files);
        Application.DoEvents();
        Check(Bar(), "30 rows do not fit and scroll");
        view.Page.Table.List.EnsureVisible(29);
        Named<IconButton>(view, "SingularityCompClear").PerformClick();
        view.AddCompressInputs(files.Take(5));
        Application.DoEvents();
        Check(!Bar() && view.Page.Table.List.GetItemRect(0).Top == 0, "a list that got short shows all rows again");
    }

    private static void FocusAfterJob()
    {
        using var env = new Env();
        using var session = new Session(env);
        session.Shell.Size = Scaled(session, 1280, 860);
        session.Shell.Activate();
        var view = session.View;
        view.AddCompressInputs([WriteFile(env, @"in\a.txt")]);
        var page = view.Page;
        page.Main.Focus();
        Check(page.Main.Focused, "the main action takes the focus");
        Wait(view.RunCompressAsync());
        Check(page.Main.Focused, "the focus is back after a finished job");

        view.PrepareDelayHook = (_, ct) => { ct.WaitHandle.WaitOne(5000); ct.ThrowIfCancellationRequested(); };
        var run = view.RunCompressAsync();
        Application.DoEvents();
        Check(page.Cancel.Focused, "a running job offers its cancelling");
        page.Cancel.PerformClick();
        Wait(run);
        Check(page.Main.Focused, "the focus is back after a cancelled job");

        view.PrepareDelayHook = null;
        view.Navigate(ArchiveToolWorkspace.PageKind.Browse);
        Check(Wait(view.OpenArchiveInBrowserAsync(WriteZip(env, @"in\b.zip", "x.txt"))), "open");
        var verify = Named<IconButton>(view, "SingularityBrowseVerify");
        verify.Focus();
        Wait(view.VerifyFromBrowseAsync());
        Check(verify.Focused, "the focus is back on the button that started the job");
    }

    private static void DialogTitleBar()
    {
        [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
        static extern int DwmGetWindowAttribute(nint window, int attribute, out int value, int size);

        foreach (bool dark in new[] { true, false })
        {
            using var ask = new AskDialog(new ArchiveLook(dark), "Test", "Smazat profil", "Opravdu smazat?", null, "Smazat profil", "Nemazat");
            int value = -1;
            ask.Shown += (_, _) => ask.BeginInvoke(() => { _ = DwmGetWindowAttribute(ask.Handle, 20, out value, sizeof(int)); ask.Close(); });
            ask.ShowDialog();
            Check(value == (dark ? 1 : 0), $"title bar of the dialog: dark={dark}, attribute={value}");
        }
    }

    private static void MovedControls()
    {
        using var env = new Env();
        using var session = new Session(env);
        session.Shell.Size = Scaled(session, 1280, 860);
        var view = session.View;
        string a = WriteFile(env, @"in\a.txt"), b = WriteFile(env, @"in\b.txt");

        foreach (string prefix in new[] { "SingularityComp", "SingularityExt" })
        {
            var combo = Named<FluentComboBox>(view, prefix + "ProfileCombo");
            Check(combo.Bottom <= combo.Parent!.ClientSize.Height, $"the profile choice is cut: {combo.Bounds} in {combo.Parent.ClientSize}");
        }

        // Compress: the empty list offers both ways of adding, the panel holds every setting of the profile.
        var page = view.Page;
        Check(page.Table.PromptButtons.Length == 2 && page.Table.PromptButtons.All(x => x.Visible), "empty list must offer files and folder");
        Check(!page.Card.Visible && !page.Main.Enabled, "empty list has no card and no active main action");
        Check(Named<IconButton>(view, "SingularityCompAdd").Menu is { Items.Count: 2 }, "Přidat must offer files and folder");
        view.AddCompressInputs([a, b, a]);
        Application.DoEvents();
        Check(page.Table.Count == 2 && page.Table.PromptButtons.All(x => !x.Visible) && page.Main.Enabled && page.Card.Visible, "two inputs listed once each");

        Named<FluentComboBox>(view, "SingularityCompLevel").SelectedIndex = 3;
        Named<ChoicePair>(view, "SingularityCompMode").SelectedIndex = 1;
        Named<FluentToggle>(view, "SingularityCompKeepRoot").Checked = false;
        Named<ChoicePair>(view, "SingularityCompOutputMode").SelectedIndex = 1;
        var path = Named<FluentTextBox>(view, "SingularityCompOutputDir");
        Check(path.Visible, "own folder must show its path");
        path.Text = env.Root;
        Named<FluentComboBox>(view, "SingularityCompConflict").SelectedIndex = 2;
        Check(view.ReadCompressProfile() == new CompressProfile(CompressionLevel.SmallestSize, true, false, OutputLocationMode.CustomDirectory, env.Root, Conflict.Number),
            "every setting of the panel must reach the profile");
        Check(!Named<FluentTextBox>(view, "SingularityCompArchiveName").Enabled, "separate archives take their names from the inputs");
        Named<ChoicePair>(view, "SingularityCompMode").SelectedIndex = 0;
        Named<FluentTextBox>(view, "SingularityCompArchiveName").Text = "balik";
        Check(page.Card.AllText.Contains(Path.Combine(env.Root, "balik.zip")), "the archive name must show in the plan");
        Named<ChoicePair>(view, "SingularityCompOutputMode").SelectedIndex = 0;
        Check(!path.Visible && page.Card.AllText.Contains(Path.Combine(env.Root, "in", "balik.zip")), "output next to the input");

        // Remove works on the selection, clear on everything.
        var remove = Named<IconButton>(view, "SingularityCompRemove");
        Check(!remove.Enabled, "nothing selected, nothing to remove");
        page.Table.List.Items[0].Selected = true;
        Application.DoEvents();
        remove.PerformClick();
        Check(page.Table.Count == 1 && page.Table.List.Items[0].Text == "b.txt", "only the selected input is removed");
        Named<IconButton>(view, "SingularityCompClear").PerformClick();
        Check(page.Table.Count == 0 && page.Table.PromptButtons.All(x => x.Visible), "clear returns to the empty list");

        // Refused drops stay visible even when the list is empty.
        var (added, rejected) = view.HandleCompressDrop(Files(a, Path.Combine(env.Root, "neni.txt")));
        Check(added == 1 && rejected.Count == 1 && page.Card.AllText.Contains("neni.txt") && page.Card.AllText.Contains("Vznikne 1 archiv"), "refused item and the plan are both shown");
        Named<IconButton>(view, "SingularityCompClear").PerformClick();
        view.HandleCompressDrop(new DataObject());
        Application.DoEvents();
        Check(page.Card.Visible && page.Card.AllText.Contains("Odmítnuto"), "refused drop on an empty list is shown");

        // Extract
        string zip = WriteZip(env, @"zip\web.zip", "index.html", "obrazky/logo.svg", "obrazky/bannery/a.png", "texty/uvod.txt");
        view.Navigate(ArchiveToolWorkspace.PageKind.Extract);
        view.AddExtractInputs([zip]);
        Named<ChoicePair>(view, "SingularityExtOutputMode").SelectedIndex = 1;
        Named<FluentTextBox>(view, "SingularityExtOutputDir").Text = env.Root;
        Named<FluentComboBox>(view, "SingularityExtConflict").SelectedIndex = 1;
        Check(view.ReadExtractProfile() == new ExtractProfile(OutputLocationMode.CustomDirectory, env.Root, Conflict.Skip), "extract settings must reach the profile");
        Check(view.Page.Card.DetailText == Path.Combine(env.Root, "web"), "extract plan names the new folder");
        Check(view.Page.Main.Name == "SingularityExtractRun" && view.Page.Main.Visible && view.Page.Main.Enabled, "extract main action");

        // Browse: tree, going into a folder, up, sorting, search and the actions in the card.
        view.Navigate(ArchiveToolWorkspace.PageKind.Browse);
        Check(!All(view.Page).OfType<ArchiveTree>().Single().Visible && view.Page.Table.PromptButtons.Single().Visible, "browse without an archive offers to open one");
        Check(Wait(view.OpenArchiveInBrowserAsync(zip)), "open");
        Application.DoEvents();
        var table = view.Page.Table;
        var bar = All(view.Page).OfType<BrowseBar>().Single();
        Check(view.BrowseVisibleRowCount == 3 && !bar.Up.Enabled, "root shows 2 folders and 1 file");
        view.OpenBrowseFolder("obrazky");
        Check(view.BrowseVisibleRowCount == 2 && bar.Up.Enabled && bar.Path.Contains("web.zip › obrazky"), "folder content, got " + bar.Path);
        Check(All(view.Page).OfType<ArchiveTree>().Single().SelectedNode?.Text == "obrazky", "the tree follows the list");
        bar.Up.PerformClick();
        Check(view.BrowseVisibleRowCount == 3, "up returns to the root");
        string First() => table.List.Items[0].Text;
        string ascending = First();
        table.ClickHeader(0);
        Check(First() != ascending, "a second click on the header turns the order");
        bar.Search.Text = "logo";
        Check(view.BrowseVisibleRowCount == 1 && First() == "logo.svg", "search goes through the whole archive");
        Check(!view.Page.Main.Enabled, "nothing selected, nothing to extract");
        table.List.SelectedIndices.Add(0);
        Application.DoEvents();
        Check(view.Page.Main.Enabled && view.Page.Card.TitleText == "Vybrána 1 položka", "selection enables the main action, got " + view.Page.Card.TitleText);
        foreach (string name in new[] { "SingularityBrowseVerify", "SingularityBrowseExtractAll", "SingularityBrowseReveal", "SingularityBrowseOpen" })
            Check(Named<IconButton>(view, name) is { Visible: true, Enabled: true }, name + " must be available");
        string outDir = Path.Combine(env.Root, "vyber");
        Directory.CreateDirectory(outDir);
        var partial = Wait(view.ExtractFromBrowseAsync(selectedOnly: true, targetDirectory: outDir));
        Check(partial is { Status: Outcome.Completed, Entries: >= 1 } && File.Exists(Path.Combine(outDir, "web", "obrazky", "logo.svg"))
            && !File.Exists(Path.Combine(outDir, "web", "index.html")), "only the selection is extracted");
        Check(view.Page.Card.AllText.Contains("neověřuje zbytek archivu"), "partial extraction says what it does not verify");
        Check(Wait(view.VerifyFromBrowseAsync()) is { Entries: 4 } && view.Page.Card.AllText.Contains("CRC32"), "archive verified from the card");

        // Verify
        view.Navigate(ArchiveToolWorkspace.PageKind.Verify);
        view.AddVerifyInputs([zip]);
        Check(view.Page.Main is { Name: "SingularityVerifyRun", Visible: true, Enabled: true } && view.Page.Card.AllText.Contains("CRC32"), "verify action and note in the card");

        // One highlighted action per page.
        foreach (var kind in Enum.GetValues<ArchiveToolWorkspace.PageKind>())
        {
            view.Navigate(kind);
            Application.DoEvents();
            Check(All(view).OfType<FluentButton>().Count(x => x.Visible && x.Primary) == 1, $"{kind} must have exactly one highlighted action");
        }
    }

    private static void ProfileMenu()
    {
        using var env = new Env();
        using var session = new Session(env);
        var bar = All(session.View).OfType<ProfileBar<CompressProfile>>().Single();
        var store = session.Composition.ArchiveTool.CompressStore;
        ToolStripItem Item(string name) => bar.Menu.Items["SingularityCompProfile" + name]!;
        string[] Names() => [.. store.Inspect().Profiles.Select(p => p.Name)];
        string original = bar.CurrentName;

        Check(!bar.IsDirty && !Item("Save").Enabled, "a loaded profile has nothing to save");
        var level = Named<FluentComboBox>(session.View, "SingularityCompLevel");
        level.SelectedIndex = 0;
        Check(bar.IsDirty && Item("Save").Enabled, "a changed setting marks the profile");
        Item("Save").PerformClick();
        Check(!bar.IsDirty && store.BeginDraft(store.Inspect().Profiles.Single(p => p.Name == original).Id).Value.Level == CompressionLevel.NoCompression, "saved");

        bar.AskNameOverride = _ => null;
        Item("New").PerformClick();
        int count = Names().Length;
        bar.AskNameOverride = _ => "Fotky";
        Item("New").PerformClick();
        Check(bar.CurrentName == "Fotky" && Names().Length == count + 1, "the new profile is selected");
        bar.AskNameOverride = offered => offered;
        Item("Dup").PerformClick();
        Check(bar.CurrentName == "Fotky – kopie", "duplicate offers a name");
        bar.AskNameOverride = _ => "Zálohy";
        Item("Rename").PerformClick();
        Check(bar.CurrentName == "Zálohy" && !Names().Contains("Fotky – kopie"), "renamed");

        // Deleting asks first; a refusal changes nothing.
        string? asked = null;
        bar.ConfirmDeleteOverride = question => { asked = question; return false; };
        Item("Delete").PerformClick();
        Check(asked is not null && asked.Contains("„Zálohy“") && Names().Contains("Zálohy"), "a refused deletion keeps the profile");
        bar.ConfirmDeleteOverride = _ => true;
        Item("Delete").PerformClick();
        Check(!Names().Contains("Zálohy") && Names().Contains("Fotky"), "a confirmed deletion removes only the named profile");
        while (Names().Length > 1) Item("Delete").PerformClick();
        Check(!Item("Delete").Enabled, "the last profile cannot be deleted");

        // The real question offers to keep the profile.
        using var dialog = new AskDialog(new ArchiveLook(true), "Test", "Smazat profil", "Smazat „X“?", null, "Smazat profil", "Nemazat");
        Check(dialog.AcceptButton == dialog.Decline && dialog.CancelButton == dialog.Decline, "Enter and Esc must not delete");
        string? tried = null;
        using var naming = new AskDialog(new ArchiveLook(true), "Test", "Nový", "Název:", "A", "Vytvořit", "Zrušit", name => { tried = name; return "Název už existuje."; });
        naming.Show();
        naming.Confirm.PerformClick();
        Check(tried == "A" && naming.DialogResult == DialogResult.None && All(naming).Any(c => c.Text == "Název už existuje."), "a refused name keeps the dialog open with the reason");
    }

    private static void CardStates()
    {
        using var env = new Env();
        using var session = new Session(env);
        var view = session.View;
        string a = WriteFile(env, @"x\a.txt"), a2 = WriteFile(env, @"x\a.md"), b = WriteFile(env, @"y\b.txt");
        string outDir = Path.Combine(env.Root, "out");
        Directory.CreateDirectory(outDir);
        ArchiveCard Card() => view.Page.Card;
        CompressProfile Profile(bool separate, OutputLocationMode mode, Conflict conflict) =>
            new(CompressionLevel.Optimal, separate, true, mode, mode == OutputLocationMode.CustomDirectory ? outDir : null, conflict);

        // Plan and blocked plan
        view.AddCompressInputs([a]);
        Check(Card().Content.State == CardState.Plan && Card().TitleText == "Vznikne 1 archiv" && Card().DetailText.EndsWith("a.zip · z 1 vstupu"), "plan of one archive: " + Card().AllText);
        view.AddCompressInputs([b]);
        view.ApplyCompressProfile(Profile(false, OutputLocationMode.NextToInput, Conflict.Reject));
        Check(Card().Content.State == CardState.Blocked && Card().DetailText.Contains("různých složek"), "blocked plan says why");
        Check(Wait(view.RunCompressAsync()) == null && Card().TitleText == "Nelze spustit", "a blocked plan does not start");

        // Several outputs with a warning
        view.AddCompressInputs([a2]);
        view.ApplyCompressProfile(Profile(true, OutputLocationMode.CustomDirectory, Conflict.Skip));
        Check(Card().TitleText == "Vzniknou 2 archivy" && Card().Content.Lines.Any(l => l.Tone == Tone.Warning && l.Text.Contains("bude přeskočeno")), "plan with a warning: " + Card().AllText);

        // Partial: one of the outputs already exists
        File.WriteAllText(Path.Combine(outDir, "b.zip"), "stary");
        var batch = Wait(view.RunCompressAsync());
        Check(batch!.Jobs.Length == 2 && Card().Content.State == CardState.Partial && Card().TitleText == "Dokončeno 1 ze 2 archivů" && Card().DetailText == "přeskočeno 1"
            && Card().Content.Lines.Count == 2 && Card().Open.Visible, "partial result: " + Card().AllText);
        Check(File.ReadAllText(Path.Combine(outDir, "b.zip")) == "stary", "existing file untouched");

        // Done, with every number of the former text
        Named<IconButton>(view, "SingularityCompClear").PerformClick();
        view.AddCompressInputs([b]);
        view.ApplyCompressProfile(Profile(false, OutputLocationMode.CustomDirectory, Conflict.Number));
        var done = Wait(view.RunCompressAsync())!.Jobs.Single();
        Check(Card().Content.State == CardState.Done && Card().Open.Visible && Card().Content.OpenPath == done.CreatedPath, "done: " + Card().AllText);
        foreach (string part in new[] { "1 položka", "úspora", " s", done.Target }) Check(Card().AllText.Contains(part), $"result must contain „{part}“: " + Card().AllText);

        // Failed: a corrupt archive; the reason stays
        view.Navigate(ArchiveToolWorkspace.PageKind.Extract);
        string bad = WriteFile(env, @"z\vadny.zip", "PK nic");
        view.AddExtractInputs([bad]);
        Wait(view.RunExtractAsync());
        Check(Card().Content.State == CardState.Failed && Card().TitleText.Contains("vadny.zip") && Card().DetailText.Length > 10 && !Card().Open.Visible, "failed: " + Card().AllText);
        view.ApplyExtractProfile(new(OutputLocationMode.CustomDirectory, @"\\server\share", Conflict.Reject));
        Check(Card().Content.State == CardState.Blocked, "invalid extract target blocks the plan");
        view.ApplyExtractProfile(new(OutputLocationMode.NextToInput, null, Conflict.Reject));

        // Running on every page, then cancelled
        var started = new ManualResetEventSlim();
        view.PrepareDelayHook = (_, ct) => { started.Set(); for (int i = 0; i < 200; i++) { ct.ThrowIfCancellationRequested(); Thread.Sleep(20); } };
        var task = view.RunExtractAsync();
        for (int i = 0; i < 300 && !started.IsSet; i++) { Application.DoEvents(); Thread.Sleep(10); }
        Check(Card().JobShown && Card().TitleText == "Rozbalení ZIP archivů" && view.Page.Cancel.Visible && !view.Page.Main.Visible, "running job has progress and cancel instead of the main action");
        view.Navigate(ArchiveToolWorkspace.PageKind.Verify);
        Application.DoEvents();
        Check(Card().JobShown && view.Page.Cancel is { Visible: true, Enabled: true }, "the job is visible and can be cancelled from another page");
        view.Page.Cancel.PerformClick();
        Check(Card().TitleText == "Ruším úlohu" && !view.Page.Cancel.Enabled, "cancelling is announced");
        var cancelled = Wait(task);
        view.PrepareDelayHook = null;
        view.Navigate(ArchiveToolWorkspace.PageKind.Extract);
        Application.DoEvents();
        Check(cancelled.Single().Result.Status == Outcome.Cancelled && Card().Content.State == CardState.Cancelled && !Card().JobShown && view.Page.Main.Visible && !view.Page.Cancel.Visible,
            "cancelled: " + Card().AllText);

        // Verify: result in the rows and in the card
        view.Navigate(ArchiveToolWorkspace.PageKind.Verify);
        view.AddVerifyInputs([done.Target, bad]);
        Wait(view.RunVerifyAsync());
        var rows = view.Page.Table.List.Items;
        Check(rows[0].SubItems[2].Text == "Ověřeno" && rows[1].SubItems[2].Text == "Selhalo" && rows[1].SubItems[3].Text.Length > 5, "verify results in the rows");
        Check(Card().TitleText == "Ověřeno bez chyby: 1 ze 2" && Card().Content.Lines.Single().Text.Contains("vadny.zip"), "verify summary: " + Card().AllText);
    }

    private static void NarrowWindow()
    {
        using var env = new Env();
        using var session = new Session(env, size: new Size(1280, 860));
        session.Shell.Size = Scaled(session, 1280, 860);
        var view = session.View;
        view.AddCompressInputs([WriteFile(env, "a.txt")]);
        Application.DoEvents();
        var page = view.Page;
        var (settings, toggle) = (page.Settings!, page.SettingsButton!);
        Check(!page.Narrow && settings.Visible && page.Main.Parent == settings.Footer && !toggle.Visible, "a wide window shows the settings beside the list");

        session.Shell.Size = Scaled(session, 840, 600);
        Application.DoEvents();
        Check(page.Narrow && !settings.Visible && page.Table.Visible && toggle.Visible, "a narrow window hides the settings");
        Check(page.Main.Parent == page.Card && page.Main.Visible && page.ClientRectangle.Contains(page.RectangleToClient(page.Main.RectangleToScreen(page.Main.ClientRectangle))),
            "the main action moves to the card and stays in view");
        toggle.PerformClick();
        Application.DoEvents();
        Check(settings.Visible && !page.Table.Visible && page.Main.Visible, "Nastavení shows the settings instead of the list");
        Named<FluentComboBox>(view, "SingularityCompLevel").SelectedIndex = 1;
        Check(view.ReadCompressProfile().Level == CompressionLevel.Fastest, "the settings work in a narrow window");
        toggle.PerformClick();
        Application.DoEvents();
        Check(page.Table.Visible && !settings.Visible, "and back to the list");
        page.Main.PerformClick();
        for (int i = 0; i < 1000 && view.IsRunning; i++) { Application.DoEvents(); Thread.Sleep(10); }
        Check(page.Card.Content.State == CardState.Done && File.Exists(Path.Combine(env.Root, "a.zip")), "the main action works from the card: " + page.Card.AllText);

        // Nothing in the header and in the card overlaps or leaves the page.
        foreach (var kind in Enum.GetValues<ArchiveToolWorkspace.PageKind>())
        {
            view.Navigate(kind);
            Application.DoEvents();
            foreach (var parent in new Control[] { view.Page, view.Page.Card })
            {
                var parts = parent.Controls.Cast<Control>().Where(c => c.Visible).ToArray();
                foreach (var part in parts) Check(parent.ClientRectangle.Contains(part.Bounds), $"{kind}: {part.Name} leaves {parent.Name}");
                foreach (var part in parts) foreach (var other in parts.TakeWhile(o => o != part))
                    Check(!part.Bounds.IntersectsWith(other.Bounds), $"{kind}: {part.Name} overlaps {other.Name}");
            }
            foreach (var button in All(view.Page).OfType<IconButton>().Where(x => x.Visible)) Check(button.Width >= button.FitWidth, $"{kind}: {button.Name} cuts its text");
        }
        session.Shell.Size = Scaled(session, 1280, 860);
        view.Navigate(ArchiveToolWorkspace.PageKind.Compress);
        Application.DoEvents();
        Check(!page.Narrow && settings.Visible && page.Main.Parent == settings.Footer, "a wide window returns the panel and the main action");
    }

    private static void ThemeDuringJob()
    {
        using var env = new Env();
        using var session = new Session(env);
        var view = session.View;
        view.AddCompressInputs([WriteFile(env, "a.txt")]);
        var started = new ManualResetEventSlim();
        view.PrepareDelayHook = (_, ct) => { started.Set(); Thread.Sleep(400); };
        var task = view.RunCompressAsync();
        for (int i = 0; i < 300 && !started.IsSet; i++) { Application.DoEvents(); Thread.Sleep(10); }
        session.Shell.SetTheme(HubTheme.Light);
        Application.DoEvents();
        Check(view.IsRunning && view.Page.Card.JobShown && view.Page.Card.BackColor == ControlTokens.Light.Panel && view.Page.Table.List.BackColor == ControlTokens.Light.Canvas,
            "the light theme reaches a running page");
        session.Shell.SetTheme(HubTheme.Dark);
        Check(Wait(task) is { Status: Outcome.Completed } && view.Page.Card.Content.State == CardState.Done, "the job is not affected");
        // No white surface in the dark theme.
        foreach (var control in All(view).Append(view).Where(c => c is not FluentButton { Primary: true }))
            Check(control.BackColor.GetBrightness() < .5f, $"{control.GetType().Name} {control.Name} is light in the dark theme");
    }

    private static void LayoutAndScreenshots(string? screenshots)
    {
        if (screenshots == null) return;
        Directory.CreateDirectory(screenshots);
        using var env = new Env();
        using var session = new Session(env, size: new Size(1280, 860));
        session.Shell.Size = Scaled(session, 1280, 860);
        var view = session.View;
        string[] inputs = [WriteFile(env, @"Jaro\cenik.xlsx", new string('x', 1_800_000)), WriteFile(env, @"Jaro\popis-kolekce.docx", new string('x', 640_000)), WriteFile(env, @"Jaro\logo-tisk.pdf", new string('x', 90_000))];
        string folder = Path.GetDirectoryName(WriteFile(env, @"Jaro\Fotky produktů\1.jpg"))!;
        string web = WriteZip(env, @"Stažené\zaloha-web.zip", "index.html", "obrazky/logo.svg", "obrazky/hlavicka.png", "obrazky/bannery/a.png", "obrazky/produkty/b.png", "sablony/x.html", "texty/uvod.txt");
        string photos = WriteZip(env, @"Stažené\fotky-dodavatel.zip", "1.jpg", "2.jpg");
        string bad = WriteFile(env, @"Stažené\stary-katalog.zip", "PK nic");

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool PrintWindow(nint hwnd, nint hdcBlt, uint nFlags);

        void Snap(string fileName, Form? window = null)
        {
            var form = window ?? session.Shell;
            form.PerformLayout();
            form.Refresh();
            Application.DoEvents();
            using var bmp = new Bitmap(form.Width, form.Height);
            using (var g = Graphics.FromImage(bmp))
            {
                nint hdc = g.GetHdc();
                try
                {
                    if (!PrintWindow(form.Handle, hdc, 2))
                    {
                        g.ReleaseHdc(hdc);
                        hdc = 0;
                        form.DrawToBitmap(bmp, new Rectangle(Point.Empty, form.Size));
                    }
                }
                finally { if (hdc != 0) g.ReleaseHdc(hdc); }
            }
            bmp.Save(Path.Combine(screenshots, fileName), ImageFormat.Png);
        }

        void Pages(string suffix)
        {
            foreach (var (kind, name) in new[] { (ArchiveToolWorkspace.PageKind.Compress, "compress"), (ArchiveToolWorkspace.PageKind.Extract, "extract"),
                (ArchiveToolWorkspace.PageKind.Browse, "browse"), (ArchiveToolWorkspace.PageKind.Verify, "verify") })
            {
                view.Navigate(kind);
                Snap($"at-d-{name}-{suffix}.png");
            }
        }

        foreach (bool dark in new[] { true, false })
        {
            session.Shell.SetTheme(dark ? HubTheme.Dark : HubTheme.Light);
            view.Navigate(ArchiveToolWorkspace.PageKind.Compress);
            Snap($"at-d-empty-{(dark ? "dark" : "light")}.png");
            if (!dark) break;
            view.Navigate(ArchiveToolWorkspace.PageKind.Browse);
            Snap("at-d-browse-empty-dark.png");
        }

        view.AddCompressInputs([folder, .. inputs]);
        view.AddExtractInputs([photos, web, bad]);
        Check(Wait(view.OpenArchiveInBrowserAsync(web)), "open sample zip for screenshot");
        view.OpenBrowseFolder("obrazky");
        view.AddVerifyInputs([photos, web, bad]);
        view.Navigate(ArchiveToolWorkspace.PageKind.Browse);
        view.Page.Table.List.SelectedIndices.Add(2);
        view.Page.Table.List.SelectedIndices.Add(3);
        view.Navigate(ArchiveToolWorkspace.PageKind.Verify);
        Wait(view.RunVerifyAsync());

        foreach (bool dark in new[] { true, false })
        {
            string theme = dark ? "dark" : "light";
            session.Shell.SetTheme(dark ? HubTheme.Dark : HubTheme.Light);
            foreach (var size in new[] { new Size(1280, 860), new Size(840, 600) })
            {
                session.Shell.Size = Scaled(session, size.Width, size.Height);
                Pages($"{theme}-{size.Width}x{size.Height}");
            }
            view.Navigate(ArchiveToolWorkspace.PageKind.Compress);
            view.Page.SettingsButton!.PerformClick();
            Snap($"at-d-settings-{theme}-840x600.png");
            view.Page.SettingsButton.PerformClick();
            session.Shell.Size = Scaled(session, 1280, 860);
        }

        // Running, done, a recovery message, dialogs
        session.Shell.SetTheme(HubTheme.Dark);
        Named<FluentComboBox>(view, "SingularityCompLevel").SelectedIndex = 3;
        view.PrepareDelayHook = (_, _) => Thread.Sleep(1200);
        var run = view.RunCompressAsync();
        for (int i = 0; i < 30; i++) { Application.DoEvents(); Thread.Sleep(20); }
        Snap("at-d-running-dark.png");
        Wait(run);
        view.PrepareDelayHook = null;
        Snap("at-d-done-dark.png");
        view.InspectRecoveryOverride = () => new([], "Přístup ke složce zotavení byl odepřen.");
        view.Navigate(ArchiveToolWorkspace.PageKind.Extract);
        Wait(view.RunExtractAsync());
        Wait(view.RefreshRecoveryBannerAsync());
        Snap("at-d-partial-banner-dark.png");
        using (var ask = new AskDialog(new ArchiveLook(true), "Test", "Smazat profil", "Opravdu smazat profil „Fotky“? Smazání nejde vrátit zpět.", null, "Smazat profil", "Nemazat"))
        {
            ask.Show(session.Shell);
            Snap("at-d-ask-dark.png", ask);
        }

        // High contrast: the colours of the system in the parts of the module.
        ArchiveLook.ContrastForTests = true;
        try
        {
            view.ApplyTheme(true);
            Pages("contrast-1280x860");
        }
        finally { ArchiveLook.ContrastForTests = null; }
    }
}
