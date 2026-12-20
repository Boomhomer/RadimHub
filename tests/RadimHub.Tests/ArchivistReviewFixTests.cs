using System.Diagnostics;
using RadimHub.Archivist;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Modules.Archivist.UI;
using RadimHub.Shell.BackupV2;
using RadimHub.Shell.UI;

/// <summary>AR-07A-REVIEW-FIX on the screen: a new catalogue in a store that cannot be used (RV-03) and the way out of an unfinished rename of images (RV-02).</summary>
internal static partial class ArchivistTests
{
    private sealed class CrashException : Exception;

    private static void NewCatalogueRefused()
    {
        using var env = new Env();
        var store = new CatalogStore(env.Module);
        store.CreateEmpty("KATALOG");
        string index = Path.Combine(Held(env), CatalogSet.IndexName);
        byte[] list = File.ReadAllBytes(index);

        void Refused(Session session, string expected)
        {
            var view = session.View;
            view.PickFile = _ => throw new InvalidOperationException("a file was asked for");
            foreach (string way in (string[])["new", "import"])
            {
                view.ShowOverride = form => throw new InvalidOperationException("a dialog " + form.Name);
                var watch = Stopwatch.StartNew();
                if (way == "new") session.Await(view.CreateNew()); else { view.ImportFile(); session.Settle(); }
                Check(view.NoticeText is { } said && said.Contains(expected, StringComparison.Ordinal), $"{way}: {view.NoticeText}");
                Check(watch.Elapsed < TimeSpan.FromSeconds(5) && !view.Busy, $"{way}: the window stood still for {watch.Elapsed}");
            }
            view.ShowOverride = null;
        }

        File.WriteAllText(index, "{");
        using (var session = new Session(env))
        {
            Refused(session, "Obnovte katalogy ze zálohy RadimNexusu");
            Check(Find<FluentButton>(session.View, "ArchivistWelcomeNew").Enabled && File.ReadAllText(index) == "{", "after the refusal");
            Capture(session.Shell, "ar07a-fix-poskozene-uloziste");
            // The way to the restore stays open.
            session.Shell.OpenModule(HubHeader.SettingsId);
            All(session.Shell).OfType<HubButton>().Single(b => b.Name == "SettingsSection4").PerformClick();
            var tabs = All(session.Shell).OfType<FluentTabControl>().Single(t => t.Name == "SettingsBackupTabs");
            tabs.SelectedIndex = 2;
            Application.DoEvents();
            Check(All(tabs.TabPages[2]).OfType<RestorePage>().Single() is { Visible: true, Enabled: true }, "the page of restores");
        }
        File.Delete(index);
        using (var session = new Session(env)) Refused(session, "Seznam katalogů chybí");
        Check(!File.Exists(index), "started over");
        File.WriteAllBytes(index, list);

        // A healthy store offers the first free name, and a name that another catalogue has is refused in the dialog.
        using (var session = new Session(env))
        {
            string? offered = null;
            session.Dialog<NameDialog>(dialog =>
            {
                offered = Find<TextBox>(dialog, "ArchivistNameBox").Text;
                Find<TextBox>(dialog, "ArchivistNameBox").Text = "katalog";
                Check(!Find<FluentButton>(dialog, "ArchivistNameOk").Enabled, "a taken name");
                Find<TextBox>(dialog, "ArchivistNameBox").Text = offered;
                Find<FluentButton>(dialog, "ArchivistNameOk").PerformClick();
            });
            session.Await(session.View.CreateNew());
            Check(offered == "Katalog 2" && session.View.Catalog?.Name == "Katalog 2", $"{offered} {session.View.Catalog?.Name} {session.View.NoticeText}");
        }
        while (store.CreationProblem() == null) store.CreateEmpty(store.SuggestName());
        using (var session = new Session(env)) Refused(session, "nejvýš 64 souborů");
        Check(Directory.GetFiles(Held(env)).Length is 63 or 64, "the limit of the host stays");
    }

    private static void UnfinishedRename()
    {
        using var env = new Env();
        string media = Path.Combine(env.Root, "originály");
        Directory.CreateDirectory(media);
        File.WriteAllText(Path.Combine(media, "stará.jpg"), "synthetic 1");
        File.WriteAllText(Path.Combine(media, "P000002_front.JPG"), "synthetic 2");
        string Digests() => string.Join('|', Directory.GetFiles(media).Select(p => StrictJson.Sha256(File.ReadAllBytes(p))).Order(StringComparer.Ordinal));
        string originals = Digests(), source = Path.Combine(env.Root, "sken.json");
        File.WriteAllText(source, """{"version":"1.7.0","postcards":[{"id":"P000001","title":"A","imageFrontRelativePath":"stará.jpg","imageFrontFileName":"stará.jpg"},{"id":"P000002","title":"B","imageFrontRelativePath":"P000002_front.JPG","imageFrontFileName":"P000002_front.JPG"}]}""");
        var store = new CatalogStore(env.Module);
        OpenCatalog Interrupted(string name)
        {
            var plan = ImportPlan.Create(CatalogFolder.ReadSource(source));
            var open = store.Import(source, plan, plan.Id, name);
            store.SetMediaFolder(name, media);
            try { ImageRenameEngine.ExecuteCore(store, open, media, ImageRenamePlan.Build(open.Catalog, media), null, default, null, new((step, _) => { if (step == "beforeCaseSecondMove") throw new CrashException(); })); }
            catch (CrashException) { }
            Check(ImageRenameEngine.HasPendingJournal(open), "the rename was interrupted");
            return open;
        }

        // The catalogue is healthy: one button finishes the rename, also when it first has to wait for a backup.
        var first = Interrupted("Sbírka pohlednic");
        using (var session = new Session(env))
        {
            var view = session.View;
            Check(view.NoticeText?.Contains("stránce Nastavení", StringComparison.Ordinal) == true, "the notice " + view.NoticeText);
            foreach (bool dark in new[] { true, false })
                foreach (var size in new[] { new Size(1280, 860), new Size(840, 600) })
                {
                    session.Shell.SetTheme(dark ? HubTheme.Dark : HubTheme.Light);
                    session.Shell.Size = size;
                    view.Navigate(ArchivistWorkspace.Place.Catalog);
                    var page = OpenSettings(session);
                    var state = All(page).Single(c => c.Name == "ArchivistSettingsRenamesState");
                    Check(page.Resolve.Visible && page.Resolve.Enabled && !SidewaysBar(page) && state.Text == "Katalog „Sbírka pohlednic“ · 2 soubory" && Contrast(state.BackColor, state.ForeColor) >= 4.5, $"{size}: {state.Text}");
                    var bounds = page.RectangleToClient(page.Resolve.RectangleToScreen(page.Resolve.ClientRectangle));
                    Check(bounds.Left >= 0 && bounds.Right <= page.ClientSize.Width, $"{size}: the button {bounds}");
                    foreach (var other in page.Resolve.Parent!.Controls.Cast<Control>().Where(c => c != page.Resolve)) Check(!other.Bounds.IntersectsWith(page.Resolve.Bounds), $"{size}: {other.Text} covers the button");
                    var painted = Stopwatch.StartNew(); while (painted.ElapsedMilliseconds < 300) { Application.DoEvents(); Thread.Sleep(5); }
                    Capture(session.Shell, $"ar07a-fix-prejmenovani-{(dark ? "dark" : "light")}-{size.Width}x{size.Height}");
                }
            view.ShowOverride = form => throw new InvalidOperationException("a question that was not needed: " + form.Name);
            Task resolving;
            using (StoreTurn.Enter(store.Root))
            {
                view.SettingsPage.Resolve.PerformClick();
                Pump(() => view.Busy);
                int alive = 0;
                var watch = Stopwatch.StartNew();
                while (watch.ElapsedMilliseconds < 300) { Application.DoEvents(); alive++; Thread.Sleep(5); }
                Check(alive >= 5 && view.Busy && File.Exists(first.Place.Beside(ImageRenameEngine.JournalFileName)), $"the window while waiting: {alive}");
                resolving = view.ResolveRenamesAsync(); // a second press does nothing
                Check(resolving.IsCompleted, "two recoveries at once");
            }
            Pump(() => !view.Busy && !view.SettingsPage.Resolve.Visible && !view.SettingsPage.Reading);
            Check(view.NoticeText?.StartsWith("Zotavení dokončeno", StringComparison.Ordinal) == true && view.Shown == ArchivistWorkspace.Place.Settings, "the result " + view.NoticeText);
            Check(view.Catalog!.Catalog.Items.Count() == 2 && MediaSlot.Declared(view.Catalog.Catalog).Where(s => s.Path.Length > 0).All(s => File.Exists(Path.Combine(media, s.Path))) && Digests() == originals, "the catalogue and the originals");
        }

        // The catalogue is damaged: the journal stays until the user confirms that it is set aside. Nothing else changes.
        foreach (string file in Directory.GetFiles(media)) File.Delete(file);
        File.WriteAllText(Path.Combine(media, "stará.jpg"), "synthetic 1");
        File.WriteAllText(Path.Combine(media, "P000002_front.JPG"), "synthetic 2");
        var second = Interrupted("Poškozený");
        string journal = second.Place.Beside(ImageRenameEngine.JournalFileName), damaged = second.Place.At(CatalogFolder.CatalogName);
        byte[] evidence = File.ReadAllBytes(journal);
        File.WriteAllBytes(damaged, File.ReadAllBytes(damaged)[..^9]);
        string catalogs = Snapshot(store.Root), files = Snapshot(media);
        using (var session = new Session(env))
        {
            var view = session.View;
            var page = OpenSettings(session);
            Check(page.Resolve.Visible, "the section without its catalogue");
            void Press(string button, bool shot = false)
            {
                int asked = 0;
                session.Dialog<ConfirmDialog>(dialog =>
                {
                    asked++;
                    Check(dialog.Facts.Any(f => f.Contains("Záznam se nesmaže", StringComparison.Ordinal)) && dialog.AcceptButton == (IButtonControl)Find<FluentButton>(dialog, "ArchivistConfirmCancel"), string.Join('\n', dialog.Facts));
                    foreach (var label in All(dialog).OfType<Label>().Where(l => l.Text.Length > 0)) Check(label.PreferredHeight <= label.Height + 1 && label.Bottom <= label.Parent!.ClientSize.Height, "cut off: " + label.Text);
                    if (shot) Capture(dialog, "ar07a-fix-odlozit-zaznam");
                    Find<FluentButton>(dialog, button).PerformClick();
                });
                session.Await(view.ResolveRenamesAsync());
                Pump(() => !page.Reading);
                Check(asked == 1, "asked " + asked);
            }
            Press("ArchivistConfirmCancel", shot: true);
            Check(File.ReadAllBytes(journal).AsSpan().SequenceEqual(evidence) && page.Resolve.Visible && view.NoticeText!.Contains("zůstalo nedokončené", StringComparison.Ordinal), "after a refusal: " + view.NoticeText);
            Press("ArchivistConfirmOk");
            Check(!File.Exists(journal) && !page.Resolve.Visible && view.NoticeText!.Contains("můžete obnovit ze zálohy", StringComparison.Ordinal), "after the consent: " + view.NoticeText);
            Check(File.ReadAllBytes(Directory.GetFiles(PendingRenames.AsideFolder(store)).Single()).AsSpan().SequenceEqual(evidence), "the kept journal");
            Check(Snapshot(store.Root) == catalogs && Snapshot(media) == files, "the catalogue or the originals changed");
            Capture(session.Shell, "ar07a-fix-po-odlozeni");
        }

        // AR07A-RV-04: the catalogue is healthy and the journal has lost its list. It is no empty one: the user is told why it
        // cannot be used and decides. The journal goes aside as it is.
        foreach (string file in Directory.GetFiles(media)) File.Delete(file);
        File.WriteAllText(Path.Combine(media, "stará.jpg"), "synthetic 1");
        File.WriteAllText(Path.Combine(media, "P000002_front.JPG"), "synthetic 2");
        var third = Interrupted("Třetí");
        journal = third.Place.Beside(ImageRenameEngine.JournalFileName);
        var doc = StrictJson.Parse(File.ReadAllBytes(journal)).AsObject();
        doc.Remove("entries");
        File.WriteAllBytes(journal, evidence = StrictJson.Write(doc));
        (catalogs, files) = (Snapshot(store.Root), Snapshot(media));
        using (var session = new Session(env))
        {
            var view = session.View;
            foreach (bool dark in new[] { true, false })
            {
                session.Shell.SetTheme(dark ? HubTheme.Dark : HubTheme.Light);
                var page = OpenSettings(session);
                int asked = 0;
                session.Dialog<ConfirmDialog>(dialog =>
                {
                    asked++;
                    Check(dialog.Facts.Any(f => f.Contains("Chybí seznam položek", StringComparison.Ordinal)) && dialog.AcceptButton == (IButtonControl)Find<FluentButton>(dialog, "ArchivistConfirmCancel"), string.Join('\n', dialog.Facts));
                    foreach (var label in All(dialog).OfType<Label>().Where(l => l.Text.Length > 0)) Check(label.PreferredHeight <= label.Height + 1 && label.Bottom <= label.Parent!.ClientSize.Height, "cut off: " + label.Text);
                    Capture(dialog, $"ar07a-rv04-poskozeny-zaznam-{(dark ? "dark" : "light")}");
                    Find<FluentButton>(dialog, dark ? "ArchivistConfirmCancel" : "ArchivistConfirmOk").PerformClick();
                });
                session.Await(view.ResolveRenamesAsync());
                Pump(() => !page.Reading);
                Check(asked == 1 && File.Exists(journal) == dark && page.Resolve.Visible == dark, $"asked {asked}: {view.NoticeText}");
                if (dark) Check(File.ReadAllBytes(journal).AsSpan().SequenceEqual(evidence), "the journal after a refusal");
            }
            Check(Directory.GetFiles(PendingRenames.AsideFolder(store)).Count(f => File.ReadAllBytes(f).AsSpan().SequenceEqual(evidence)) == 1, "the kept journal without its list");
            Check(Snapshot(store.Root) == catalogs && Snapshot(media) == files, "the catalogue or the originals changed");
        }

        // Everything agrees, only the journal is held by another program: no question, the truth, and the same button again.
        foreach (string file in Directory.GetFiles(media)) File.Delete(file);
        File.WriteAllText(Path.Combine(media, "stará.jpg"), "synthetic 1");
        File.WriteAllText(Path.Combine(media, "P000002_front.JPG"), "synthetic 2");
        var fourth = Interrupted("Čtvrtý");
        journal = fourth.Place.Beside(ImageRenameEngine.JournalFileName);
        using (var session = new Session(env))
        {
            var view = session.View;
            var page = OpenSettings(session);
            view.ShowOverride = form => throw new InvalidOperationException("a question that was not needed: " + form.Name);
            using (new FileStream(journal, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                session.Await(view.ResolveRenamesAsync());
                Pump(() => !page.Reading);
                Check(page.Resolve.Visible && File.Exists(journal) && view.NoticeText!.Contains("není dokončené", StringComparison.Ordinal) && view.NoticeText.Contains("nepodařilo smazat", StringComparison.Ordinal), "held: " + view.NoticeText);
                var painted = Stopwatch.StartNew(); while (painted.ElapsedMilliseconds < 300) { Application.DoEvents(); Thread.Sleep(5); }
                Capture(session.Shell, "ar07a-rv04-drzeny-zaznam");
            }
            session.Await(view.ResolveRenamesAsync());
            Pump(() => !page.Reading);
            Check(!page.Resolve.Visible && !File.Exists(journal) && view.NoticeText!.StartsWith("Zotavení dokončeno", StringComparison.Ordinal), "repeated: " + view.NoticeText);
            Check(MediaSlot.Declared(store.Open("Čtvrtý").Catalog).Where(s => s.Path.Length > 0).All(s => File.Exists(Path.Combine(media, s.Path))) && Digests() == originals, "the catalogue and the originals after the repetition");
        }
    }
}
