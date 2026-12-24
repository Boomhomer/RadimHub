using System.Text.Json.Nodes;
using RadimHub.Archivist;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Modules.Archivist.UI;

/// <summary>AR-07B, B-07: the backup, the check and the restore of the media in the settings, over real archives of Backup V2.</summary>
internal static partial class ArchivistTests
{
    private static readonly DateTime Taken = new(2025, 3, 4, 5, 6, 7, DateTimeKind.Utc);

    /// <summary>A catalogue with real small pictures. The names have diacritics and a subfolder on purpose.</summary>
    private static string MediaSample(Env env, Session session, int count = 4, string name = "Sbírka")
    {
        string photos = Path.Combine(env.Root, "Originály – žluťoučký kůň");
        Directory.CreateDirectory(Path.Combine(photos, "Praha"));
        var cards = new JsonArray();
        for (int i = 0; i < count; i++)
        {
            string link = (i % 2 == 0 ? "" : "Praha/") + $"pohled {i}.png";
            using (var picture = new Bitmap(60, 40))
            {
                using (var g = Graphics.FromImage(picture)) g.Clear(Color.FromArgb(40 + i * 11 % 200, 90, 140));
                picture.Save(Path.Combine(photos, link.Replace('/', '\\')));
            }
            cards.Add(new JsonObject { ["id"] = $"P{i + 1:000000}", ["title"] = "Pohlednice " + i, ["imageFrontRelativePath"] = link, ["imageFrontFileName"] = Path.GetFileName(link) });
        }
        File.WriteAllText(Path.Combine(photos, "nespárovaný.txt"), "bez záznamu");
        foreach (string file in Directory.GetFiles(photos, "*", SearchOption.AllDirectories)) File.SetLastWriteTimeUtc(file, Taken);
        string json = Path.Combine(env.Root, "in.json");
        File.WriteAllText(json, new JsonObject { ["version"] = "1.7.0", ["postcards"] = cards }.ToJsonString());
        session.Import(json, name);
        session.View.Store.SetMediaFolder(name, photos);
        session.View.CatalogBackups = null; // AR-07B legacy manual-archive flow; HER-13-02 tests the new Shell bridge flow
        return photos;
    }

    /// <summary>Answers the dialogs in their order; one more than expected is a failure.</summary>
    private static void Dialogs(Session session, params Action<Form>[] drives)
    {
        int at = 0;
        session.View.ShowOverride = Next;
        DialogResult Next(Form form)
        {
            Check(at < drives.Length, "an unexpected dialog " + form.Name);
            session.Dialog<Form>(drives[at++]);
            var one = session.View.ShowOverride!;
            try { return one(form); } finally { session.View.ShowOverride = Next; }
        }
    }
    private static Action<Form> Press(string button, Action<Form>? look = null) => form => { look?.Invoke(form); Find<FluentButton>(form, button).PerformClick(); };
    private static void Act(Session session, Task task)
    {
        Pump(() => task.IsCompleted);
        task.GetAwaiter().GetResult();
        Pump(() => !session.View.MediaBusy && !session.View.SettingsPage.ReadingMedia);
        session.Settle();
    }
    private static string Saved(Form dialog) => ((MediaReportDialog)dialog).View.Report.ToString();
    private static void Examine(MediaRestoreDialog dialog) { var check = dialog.Check(); Pump(() => check.IsCompleted); }

    /// <summary>The way through the dialog of the backup: a fresh archive in a folder, the preview and the confirmation.</summary>
    private static Action<Form> TakeBackup(Session session, string folder, Action<MediaBackupDialog>? look = null) => form =>
    {
        var dialog = (MediaBackupDialog)form;
        var made = dialog.Create(session.View.ArchiveCatalogs!, folder);
        Pump(() => made.IsCompleted);
        Check(dialog.Plan != null, "no plan: " + dialog.StatusText);
        look?.Invoke(dialog);
        Find<FluentButton>(dialog, "ArchivistMediaBackupRun").PerformClick();
    };

    private static void MediaBackupWork()
    {
        using var env = new Env();
        string repository = Path.Combine(env.Root, "Úložiště médií"), archives = Path.Combine(env.Root, "Katalogy"), foreign = Path.Combine(env.Root, "cizí"), together = Path.Combine(env.Root, "Obnova společná");
        foreach (string folder in (string[])[repository, archives, foreign, together]) Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(foreign, "x.txt"), "x");
        string photos, originals, firstArchive;
        using (var session = new Session(env))
        {
            var view = session.View;
            photos = MediaSample(env, session);
            originals = Snapshot(photos);
            var page = OpenSettings(session);
            Check(Said(page, "Mode") == "Jen katalog (výchozí)" && !page.BackUp.Visible && Said(page, "ModeNote").Contains("nezálohuje", StringComparison.Ordinal), "C: " + page.All);

            // Where a repository must not be: nothing is stored and nothing is written there.
            foreach (var (folder, reason) in new[] { (foreign, "jiné soubory"), (Path.Combine(photos, "Praha"), "překrývat se složkou originálů"), (env.Module, "v datech programu") })
            {
                string before = Snapshot(folder);
                view.PickFolder = _ => folder;
                Dialogs(session);
                Act(session, view.ChooseModeAsync(MediaBackupMode.CatalogAndMedia));
                Check(view.MediaSaid!.Contains(reason, StringComparison.Ordinal) && view.Store.MediaBackup == MediaBackupSettings.Default && Snapshot(folder) == before, $"{folder}: {view.MediaSaid}");
            }
            // Refusing the question changes nothing either, not even the shown mode.
            view.PickFolder = _ => repository;
            Dialogs(session, Press("ArchivistConfirmCancel"));
            Act(session, view.ChooseModeAsync(MediaBackupMode.CatalogAndMedia));
            Check(!Directory.EnumerateFileSystemEntries(repository).Any() && Said(page, "Mode").StartsWith("Jen katalog", StringComparison.Ordinal), "refused");
            Dialogs(session, Press("ArchivistConfirmOk"));
            Act(session, view.ChooseModeAsync(MediaBackupMode.CatalogAndMedia));
            Check(Said(page, "Mode") == "Katalog a média" && Said(page, "RepositoryState").StartsWith("Dostupné", StringComparison.Ordinal) && Said(page, "LastComplete") == "Nikdy" && Said(page, "Checked").StartsWith("Ještě neproběhlo", StringComparison.Ordinal), page.All);
            Check(Said(page, "ModeNote").Contains("Automatický plán", StringComparison.Ordinal) && Said(page, "ModeNote").Contains("není šifrovaný", StringComparison.Ordinal), page.All);

            // The first backup with a fresh archive of the catalogues, and the second one that writes no content.
            Dialogs(session, TakeBackup(session, archives, dialog =>
            {
                string text = dialog.Summary.ToString();
                Check(dialog.Plan!.Complete && text.Contains("Z toho nespárované", StringComparison.Ordinal) && text.Contains("Volné místo", StringComparison.Ordinal) && text.Contains("není šifrovaný", StringComparison.Ordinal), text);
            }));
            Act(session, view.BackUpMediaAsync());
            Check(view.MediaSaid!.StartsWith("Záloha médií je hotová", StringComparison.Ordinal) && Said(page, "LastComplete").Contains("5 souborů", StringComparison.Ordinal), view.MediaSaid + page.All);
            firstArchive = Directory.GetFiles(archives, "*.rhbackup", SearchOption.AllDirectories).Single();
            Check(Said(page, "Paired").Contains(firstArchive, StringComparison.Ordinal) && Said(page, "LastIncomplete") == "Žádná", page.All);
            Check(Snapshot(photos) == originals, "the originals changed");
            Dialogs(session, TakeBackup(session, archives));
            Act(session, view.BackUpMediaAsync());
            Check(view.MediaSaid!.Contains("Nově uložených 0 (0 B)", StringComparison.Ordinal) && view.MediaSaid.Contains("kontrolovala jen délka, ne obsah", StringComparison.Ordinal) && !view.MediaSaid.Contains("ověřený", StringComparison.Ordinal), view.MediaSaid);

            // An obstacle needs an explicit word; the incomplete one never stands as the last complete one.
            string lost = Path.Combine(photos, "pohled 0.png");
            byte[] kept = File.ReadAllBytes(lost);
            File.Delete(lost);
            string complete = Said(page, "LastComplete");
            Dialogs(session, TakeBackup(session, archives, dialog =>
            {
                Check(!dialog.Plan!.Complete && !Find<FluentButton>(dialog, "ArchivistMediaBackupRun").Enabled && dialog.Summary.ToString().Contains("chybí", StringComparison.Ordinal), dialog.Summary.ToString());
                Find<CheckBox>(dialog, "ArchivistMediaBackupAccept").Checked = true;
            }));
            Act(session, view.BackUpMediaAsync());
            Check(view.MediaSaid!.StartsWith("Neúplná záloha", StringComparison.Ordinal) && Said(page, "LastComplete") == complete && Said(page, "LastIncomplete").Contains("1 výjimka", StringComparison.Ordinal) && Said(page, "LastIncomplete").Contains("chybí", StringComparison.Ordinal), view.MediaSaid + page.All);
            File.WriteAllBytes(lost, kept);
            File.SetLastWriteTimeUtc(lost, Taken);

            // A change of the mode deletes nothing and leaves the history and the restore at hand.
            string stored = Snapshot(repository);
            Act(session, view.ChooseModeAsync(MediaBackupMode.CatalogOnly));
            Check(Snapshot(repository) == stored && !page.BackUp.Enabled && page.RestoreMedia.Enabled && page.Verify.Enabled && Said(page, "LastComplete") == complete, "C again: " + page.All);
            Act(session, view.ChooseModeAsync(MediaBackupMode.CatalogAndMedia));
            Check(Snapshot(repository) == stored && page.BackUp.Enabled, "B again");

            // A repository that went away, and an archive that went away: nothing of it is shown as a success.
            Directory.Move(repository, repository + " x");
            view.Navigate(ArchivistWorkspace.Place.Catalog); OpenSettings(session); Pump(() => !page.ReadingMedia);
            Check(Said(page, "RepositoryState").StartsWith("Teď není dostupné", StringComparison.Ordinal) && Said(page, "LastComplete") == "Teď nejde zjistit." && !page.BackUp.Enabled && !page.RestoreMedia.Enabled, page.All);
            Directory.Move(repository + " x", repository);
            Directory.Move(archives, archives + " x");
            view.Navigate(ArchivistWorkspace.Place.Catalog); OpenSettings(session); Pump(() => !page.ReadingMedia);
            Check(Said(page, "Paired").StartsWith("Chybí odpovídající katalogová záloha", StringComparison.Ordinal) && Find<Label>(page, "ArchivistSettingsPaired").Tag is true && Said(page, "LastComplete") == complete, page.All);
            Directory.Move(archives + " x", archives);
        }

        // Another session: the check, then a restore from the history.
        using (var session = new Session(env))
        {
            var view = session.View;
            var page = OpenSettings(session); Pump(() => !page.ReadingMedia);
            Dialogs(session, Press("ArchivistConfirmOk"), Press("ArchivistMediaReportClose"));
            Act(session, view.VerifyMediaAsync());
            Check(view.MediaSaid!.StartsWith("Úložiště je v pořádku", StringComparison.Ordinal) && Said(page, "Checked").EndsWith("v pořádku", StringComparison.Ordinal), view.MediaSaid + page.All);

            string target = Path.Combine(env.Root, "Obnova");
            Directory.CreateDirectory(target);
            var history = page.Media!.Snapshots;
            Check(history.Count == 3 && history[0].Snapshot is { Complete: false }, "the history");
            string root = history[2].Snapshot!.Trees.Single().Id;
            Dialogs(session, form =>
            {
                var dialog = (MediaRestoreDialog)form;
                Check(!Find<Control>(dialog, "ArchivistMediaRestoreTogether").Enabled && dialog.Report.ToString().Contains("Co v záloze není", StringComparison.Ordinal), "an incomplete one offers the common restore");
                Find<ListBox>(dialog, "ArchivistMediaRestoreSnapshots").SelectedIndex = 2;
                var (check, run) = (Find<FluentButton>(dialog, "ArchivistMediaRestoreCheck"), Find<FluentButton>(dialog, "ArchivistMediaRestoreRun"));
                Check(Find<Control>(dialog, "ArchivistMediaRestoreTogether").Enabled && !check.Enabled && !run.Enabled, "before the folder");
                dialog.SetTarget(root, photos); Examine(dialog);
                Check(dialog.Plan == null && !run.Enabled, "into the originals: " + dialog.StateText);
                dialog.SetTarget(root, target); Examine(dialog);
                Check(dialog.Plan is { Coordinated: false } && dialog.Report.ToString().Contains(target, StringComparison.Ordinal), dialog.StateText);
                run.PerformClick();
            }, Press("ArchivistMediaReportClose", f => Check(Saved(f).Contains("K žádnému katalogu nejsou připojené", StringComparison.Ordinal), "the result")));
            Act(session, view.RestoreMediaAsync());
            Check(Snapshot(target) == originals && view.MediaSaid!.StartsWith("Obrázky jsou obnovené", StringComparison.Ordinal) && MediaRestore.Pending(view.Store) == null, view.MediaSaid!);
            Check(Directory.GetFiles(target, "*", SearchOption.AllDirectories).All(f => File.GetLastWriteTimeUtc(f) == Taken), "the times");
            Check(view.Store.MediaFolder("Sbírka") == photos, "the folder of the catalogue changed by itself");

            // Together with the catalogues: the folders wait for a confirmation and are found after a restart.
            Dialogs(session, form =>
            {
                var dialog = (MediaRestoreDialog)form;
                Find<ListBox>(dialog, "ArchivistMediaRestoreSnapshots").SelectedIndex = 2;
                Find<CheckBox>(dialog, "ArchivistMediaRestoreTogether").Checked = true;
                Pump(() => !dialog.Working);
                Check(Find<TextBox>(dialog, "ArchivistMediaRestoreArchivePath").Text == firstArchive, "the archive was not found: " + dialog.StateText);
                // Another archive of the same catalogues does not belong to this backup.
                string other = Directory.GetFiles(Path.GetDirectoryName(firstArchive)!, "*.rhbackup").First(f => f != firstArchive);
                var wrong = dialog.UseArchive(other); Pump(() => wrong.IsCompleted);
                Check(dialog.StateText.Contains("nepatří", StringComparison.Ordinal) && !Find<FluentButton>(dialog, "ArchivistMediaRestoreCheck").Enabled, dialog.StateText);
                var right = dialog.UseArchive(firstArchive); Pump(() => right.IsCompleted);
                dialog.SetTarget(root, together); Examine(dialog);
                Check(dialog.Plan is { Coordinated: true }, dialog.StateText);
                Find<FluentButton>(dialog, "ArchivistMediaRestoreRun").PerformClick();
            }, Press("ArchivistMediaReportClose", f => Check(Saved(f).Contains(firstArchive, StringComparison.Ordinal), "the way on")));
            Act(session, view.RestoreMediaAsync());
            Check(page.PendingOn.Visible && Said(page, "PendingState").Contains(firstArchive, StringComparison.Ordinal) && !page.RestoreMedia.Enabled && view.Store.MediaFolder("Sbírka") == photos, page.All);
        }

        using (var session = new Session(env))
        {
            var view = session.View;
            Pump(() => view.NoticeText != null);
            Check(view.NoticeText!.Contains("čekají na připojení", StringComparison.Ordinal) && Find<Label>(view, "ArchivistNoticeText").Tag is false, "the reminder: " + view.NoticeText);
            var page = OpenSettings(session); Pump(() => !page.ReadingMedia);
            Dialogs(session, Press("ArchivistMediaReportClose"));
            Act(session, view.ContinueRestoreAsync());
            Check(view.Store.MediaFolder("Sbírka") == photos && MediaRestore.Pending(view.Store) != null, "connected without a word");
            Dialogs(session, Press("ArchivistMediaReportOk", f => Check(Saved(f).Contains(together, StringComparison.Ordinal), "the new folder is not named")));
            Act(session, view.ContinueRestoreAsync());
            Pump(() => !page.Reading);
            Check(view.Store.MediaFolder("Sbírka") == together && MediaRestore.Pending(view.Store) == null && !page.PendingOn.Visible && Said(page, "MediaPath") == together, page.All);
            view.Store.SetMediaFolder("Sbírka", photos);

            // Damage found by the check stays on the page and speaks against the last complete backup.
            string broken = Directory.GetFiles(Path.Combine(repository, "objects"), "*", SearchOption.AllDirectories)[0];
            byte[] bytes = File.ReadAllBytes(broken); bytes[^1] ^= 1; File.WriteAllBytes(broken, bytes);
            Dialogs(session, Press("ArchivistConfirmOk"), Press("ArchivistMediaReportClose", f => Check(Saved(f).Contains("Poškozené objekty", StringComparison.Ordinal), "the report")));
            Act(session, view.VerifyMediaAsync());
            Check(Find<Label>(page, "ArchivistSettingsChecked").Tag is true && Find<Label>(page, "ArchivistSettingsLastComplete").Tag is true && Said(page, "LastComplete").Contains("poškozená data", StringComparison.Ordinal), page.All);
            Check(Snapshot(photos) == originals, "the originals changed");
        }
    }

    /// <summary>AR07B-RV-01: what the page says about a quick backup, about one that verified the content and about damage of an unchanged length.</summary>
    private static void MediaBackupVerified()
    {
        using var env = new Env();
        string repository = Path.Combine(env.Root, "Úložiště médií"), archives = Path.Combine(env.Root, "Katalogy");
        foreach (string folder in (string[])[repository, archives]) Directory.CreateDirectory(folder);
        using var session = new Session(env);
        var view = session.View;
        string photos = MediaSample(env, session), originals = Snapshot(photos);
        MediaRepository.Create(repository).Dispose();
        Check(view.Store.SetMediaBackup(new(MediaBackupMode.CatalogAndMedia, repository)), "mode B");
        var page = OpenSettings(session); Pump(() => !page.ReadingMedia);
        Action<Form> thorough(string words) => TakeBackup(session, archives, dialog =>
        {
            Check(dialog.Summary.ToString().Contains("obsah uložených objektů se neověřuje", StringComparison.Ordinal), "the quick one: " + dialog.Summary);
            Find<CheckBox>(dialog, "ArchivistMediaBackupFull").Checked = true;
            Pump(() => dialog.Plan is { ReadEverything: true });
            Check(dialog.Summary.ToString().Contains(words, StringComparison.Ordinal), "the thorough one: " + dialog.Summary);
        });

        Dialogs(session, TakeBackup(session, archives));
        Act(session, view.BackUpMediaAsync());
        Dialogs(session, thorough("ověří se i všechny objekty"));
        Act(session, view.BackUpMediaAsync());
        Check(view.MediaSaid!.Contains("Obsah je ověřený: 5 objektů", StringComparison.Ordinal), view.MediaSaid);

        // One changed byte: the quick backup must not claim more than it looked at, the thorough one refuses and repairs nothing.
        string broken = Directory.GetFiles(Path.Combine(repository, "objects"), "*", SearchOption.AllDirectories)[0];
        byte[] bytes = File.ReadAllBytes(broken); bytes[^1] ^= 1; File.WriteAllBytes(broken, bytes);
        Dialogs(session, TakeBackup(session, archives));
        Act(session, view.BackUpMediaAsync());
        Check(view.MediaSaid!.Contains("kontrolovala jen délka, ne obsah", StringComparison.Ordinal) && !view.MediaSaid.Contains("ověřený", StringComparison.Ordinal), view.MediaSaid);
        int snapshots = page.Media!.Snapshots.Count;
        Dialogs(session, thorough("ověří se i všechny objekty"));
        Act(session, view.BackUpMediaAsync());
        Check(!view.MediaSaid!.Contains("hotová", StringComparison.Ordinal) && view.MediaSaid.Contains("poškozen", StringComparison.OrdinalIgnoreCase) && page.Media!.Snapshots.Count == snapshots, view.MediaSaid);
        Check(File.ReadAllBytes(broken).SequenceEqual(bytes) && Snapshot(photos) == originals, "something was written over");
    }

    /// <summary>The notes of this computer cannot be written: a backup does not begin, and a finished restore says what is missing and how to go on.</summary>
    private static void MediaNotNoted()
    {
        using var env = new Env();
        string repository = Path.Combine(env.Root, "ulozny prostor"), archives = Path.Combine(env.Root, "Katalogy"), target = Path.Combine(env.Root, "Obnova");
        foreach (string folder in (string[])[repository, archives, target]) Directory.CreateDirectory(folder);
        using var session = new Session(env, size: new(1280, 860));
        var view = session.View;
        string photos = MediaSample(env, session), originals = Snapshot(photos);
        MediaRepository.Create(repository).Dispose();
        Check(view.Store.SetMediaBackup(new(MediaBackupMode.CatalogAndMedia, repository)), "mode B");
        var page = OpenSettings(session); Pump(() => !page.ReadingMedia);
        FileStream Block() => new(Path.Combine(env.Module, "workspace.json.write.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        bool Problem() => Find<Label>(page, "ArchivistSettingsRunning").Tag is true;

        Dialogs(session, TakeBackup(session, archives));
        Act(session, view.BackUpMediaAsync());
        string stored = Snapshot(repository);
        FileStream? block = null;
        Dialogs(session, TakeBackup(session, archives, _ => block = Block()));
        Act(session, view.BackUpMediaAsync());
        block!.Dispose();
        Check(view.MediaSaid!.StartsWith("Záloha médií nezačala", StringComparison.Ordinal) && Problem() && page.Media!.Snapshots.Count == 1, "the backup: " + view.MediaSaid);
        Check(Directory.GetFiles(repository, "*", SearchOption.AllDirectories).Length == 8 && !Directory.EnumerateFileSystemEntries(Path.Combine(repository, "staging")).Any(), "something was written: " + stored);

        // The files are restored, but the end was not noted.
        var snapshot = page.Media!.Snapshots[0].Snapshot!;
        var plan = MediaRestore.Prepare(view.Store, repository, snapshot.Id, new Dictionary<string, string> { [snapshot.Trees.Single().Id] = target }, null);
        Check(!MediaRestore.Run(view.Store, plan, plan.Id, false, new MediaHooks(Step: (step, _) => { if (step == "entriesPublished") block = Block(); })).StateSaved, "the result of the data layer");
        view.Navigate(ArchivistWorkspace.Place.Catalog); page = OpenSettings(session); Pump(() => !page.ReadingMedia);
        Check(page.PendingOn.Visible && Said(page, "PendingState").Contains("není uzavřená", StringComparison.Ordinal) && !page.RestoreMedia.Enabled, page.All);
        Dialogs(session, Press("ArchivistMediaReportClose", f =>
        {
            Check(Saved(f).Contains("obnova ale není uzavřená", StringComparison.Ordinal) && Saved(f).Contains("Dokončit", StringComparison.Ordinal), "the report: " + Saved(f));
            Capture(f, "ar09-obnova-neuzavrena");
        }));
        Act(session, view.ContinueRestoreAsync());
        Check(view.MediaSaid!.StartsWith("Obrázky jsou obnovené", StringComparison.Ordinal) && view.MediaSaid.Contains("nepodařilo uložit", StringComparison.Ordinal) && Problem() && page.PendingOn.Visible, "finished without the note: " + view.MediaSaid);
        foreach (bool dark in (bool[])[true, false])
        {
            session.Shell.SetTheme(dark ? HubTheme.Dark : HubTheme.Light);
            session.Shell.Size = dark ? new(1280, 860) : new(840, 600);
            session.Settle();
            page.ScrollControlIntoView(page.PendingOn);
            var painted = System.Diagnostics.Stopwatch.StartNew(); while (painted.ElapsedMilliseconds < 350) { Application.DoEvents(); Thread.Sleep(5); }
            foreach (string name in (string[])["PendingState", "Running"]) { var label = Find<Label>(page, "ArchivistSettings" + name); Check(label.PreferredHeight <= label.Height + 1 && label.Right <= page.ClientSize.Width && Contrast(label.BackColor, label.ForeColor) >= 4.5, $"{name}: {label.Text}"); }
            Capture(session.Shell, "ar09-neulozeny-stav-" + (dark ? "dark-1280" : "light-840"));
        }
        Dialogs(session, Press("ArchivistConfirmOk"));
        Act(session, view.GiveUpRestoreAsync());
        Check(view.MediaSaid!.Contains("Obnovené soubory už byly na místě", StringComparison.Ordinal) && view.MediaSaid.Contains("Úklid zopakujte", StringComparison.Ordinal) && Problem() && page.PendingOn.Visible, "the clean-up without the note: " + view.MediaSaid);
        block!.Dispose();
        Dialogs(session, Press("ArchivistMediaReportClose", f => Check(!Saved(f).Contains("uzavřená", StringComparison.Ordinal), "the last report")));
        Act(session, view.ContinueRestoreAsync());
        Check(view.MediaSaid!.StartsWith("Obrázky jsou obnovené", StringComparison.Ordinal) && !view.MediaSaid.Contains("nepodařilo", StringComparison.Ordinal) && !Problem() && !page.PendingOn.Visible, "the repetition: " + view.MediaSaid);
        Check(Snapshot(target) == originals && Snapshot(photos) == originals, "the files");

        // The other words of the same matter.
        var result = new MediaBackupResult(snapshot, 0, 5, 5, 1, 0, 5, false, true);
        Check(MediaText.Done(result).Contains("není úplně ověřená", StringComparison.Ordinal) && !MediaText.Done(result).Contains("Obsah je ověřený", StringComparison.Ordinal) && MediaText.Done(result with { ContentVerified = true }).Contains("Obsah je ověřený", StringComparison.Ordinal), MediaText.Done(result));
        var waiting = new PendingMediaRestore(new string('a', 32), MediaRestoreStage.Writing, repository, "r", "s", DateTimeOffset.Now, null, new Dictionary<string, string>());
        Check(MediaText.RestoreStopped(null).Contains("uklidila", StringComparison.Ordinal) && MediaText.RestoreStopped(waiting).Contains("nepodařilo uzavřít", StringComparison.Ordinal) && MediaText.RestoreStopped(waiting with { Stage = MediaRestoreStage.Publishing }).Contains("zůstaly", StringComparison.Ordinal), "a cancellation");
    }

    /// <summary>A long backup holds the closing and a restore of the application, but not the work with the catalogue; the cancellation leaves no backup.</summary>
    private static void MediaBackupRuns()
    {
        using var env = new Env();
        string repository = Path.Combine(env.Root, "ulozny prostor");
        Directory.CreateDirectory(repository);
        using var session = new Session(env);
        var view = session.View;
        string photos = MediaSample(env, session);
        MediaRepository.Create(repository).Dispose();
        Check(view.Store.SetMediaBackup(new(MediaBackupMode.CatalogAndMedia, repository)), "mode B");
        var page = OpenSettings(session); Pump(() => !page.ReadingMedia);
        using (var big = new FileStream(Path.Combine(photos, "velký.bin"), FileMode.CreateNew))
        {
            var noise = new byte[1 << 20];
            var random = new Random(7);
            for (int i = 0; i < 400; i++) { random.NextBytes(noise); big.Write(noise); }
        }
        Dialogs(session, TakeBackup(session, env.Root));
        var running = view.BackUpMediaAsync();
        Pump(() => view.MediaBusy || running.IsCompleted);
        Check(view.MediaBusy && !running.IsCompleted, "the backup was too fast for the test");
        Check(view.CloseRefusal!.Contains("pracuje s médii", StringComparison.Ordinal) && session.Composition.RestoreEditors!.TryFreeze(["Shell"]) == null, "closing: " + view.CloseRefusal);
        Check(page.StopMedia.Visible && !page.BackUp.Enabled && !Find<Control>(page, "ArchivistSettingsMode").Enabled && page.Choose.Enabled, "commands during the backup");
        view.Navigate(ArchivistWorkspace.Place.Catalog);
        view.Pick("P000002");
        Check(!view.Busy && view.DetailReport.ToString().Contains("Pohlednice 1", StringComparison.Ordinal), "the catalogue waits for the backup");
        view.Navigate(ArchivistWorkspace.Place.Settings);
        page.StopMedia.PerformClick();
        Act(session, running);
        Check(view.MediaSaid!.Contains("přerušena", StringComparison.Ordinal) && page.Media!.Snapshots.Count == 0 && !page.StopMedia.Visible && view.CloseRefusal == null, $"{view.MediaSaid} {view.CloseRefusal}");
        // What was left of it is of no harm: the next backup is complete.
        Dialogs(session, TakeBackup(session, env.Root));
        Act(session, view.BackUpMediaAsync());
        Check(page.Media!.LastComplete != null, view.MediaSaid + page.All);
    }

    private static void MediaBackupLayout()
    {
        using var env = new Env();
        string repository = Path.Combine(env.Root, "Zálohy médií na jiném disku s velmi dlouhým názvem složky pro kontrolu rozložení"), archives = Path.Combine(env.Root, "Katalogové zálohy"), target = Path.Combine(env.Root, "Obnova");
        foreach (string folder in (string[])[repository, archives, target]) Directory.CreateDirectory(folder);
        using var session = new Session(env, size: new(1280, 860));
        var view = session.View;
        string photos = MediaSample(env, session, 12, "Příbor – pohlednice a dokumenty");
        MediaRepository.Create(repository).Dispose();
        Check(view.Store.SetMediaBackup(new(MediaBackupMode.CatalogAndMedia, repository)), "mode B");
        var page = OpenSettings(session); Pump(() => !page.ReadingMedia);
        Dialogs(session, TakeBackup(session, archives));
        Act(session, view.BackUpMediaAsync());
        File.Delete(Path.Combine(photos, "pohled 2.png"));
        Dialogs(session, TakeBackup(session, archives, d => Find<CheckBox>(d, "ArchivistMediaBackupAccept").Checked = true));
        Act(session, view.BackUpMediaAsync());
        foreach (string state in (string[])["zaloha", "pripojeni", "nedostupne"])
        {
            if (state == "pripojeni")
            {
                Dialogs(session, form => { FillRestore((MediaRestoreDialog)form); Find<FluentButton>(form, "ArchivistMediaRestoreRun").PerformClick(); }, Press("ArchivistMediaReportClose"));
                Act(session, view.RestoreMediaAsync());
            }
            if (state == "nedostupne") Directory.Move(repository, repository + " x");
            foreach (bool dark in (bool[])[true, false])
                foreach (var size in (Size[])[new(1280, 860), new(840, 600)])
                {
                    session.Shell.SetTheme(dark ? HubTheme.Dark : HubTheme.Light);
                    session.Shell.Size = size;
                    view.Navigate(ArchivistWorkspace.Place.Catalog);
                    page = OpenSettings(session); Pump(() => !page.ReadingMedia);
                    string look = $"{(dark ? "dark" : "light")}-{size.Width}x{size.Height}";
                    InspectPage(state + " " + look);
                    page.AutoScrollPosition = Point.Empty; Paint();
                    if (size.Width < 1000 || state == "zaloha") { page.ScrollControlIntoView(state == "pripojeni" ? page.PendingOn : page.BackUp); Paint(); }
                    Capture(session.Shell, $"ar07b-nastaveni-{state}-{look}");
                    if (state != "zaloha") continue;
                    Dialogs(session, form =>
                    {
                        var work = ((MediaBackupDialog)form).Analyze(Directory.GetFiles(archives, "*.rhbackup", SearchOption.AllDirectories).Order(StringComparer.Ordinal).Last());
                        Pump(() => work.IsCompleted);
                        Inspect(form, "zaloha", look);
                        Find<FluentButton>(form, "ArchivistMediaBackupCancel").PerformClick();
                    });
                    Act(session, view.BackUpMediaAsync());
                    Dialogs(session, form => { FillRestore((MediaRestoreDialog)form); Inspect(form, "obnova", look); Find<FluentButton>(form, "ArchivistMediaRestoreCancel").PerformClick(); });
                    Act(session, view.RestoreMediaAsync());
                }
        }

        void FillRestore(MediaRestoreDialog dialog)
        {
            Find<ListBox>(dialog, "ArchivistMediaRestoreSnapshots").SelectedIndex = 1;
            Find<CheckBox>(dialog, "ArchivistMediaRestoreTogether").Checked = true;
            Pump(() => !dialog.Working);
            dialog.SetTarget(page.Media!.Snapshots[1].Snapshot!.Trees.Single().Id, target);
            Examine(dialog);
            Check(dialog.Plan != null, dialog.StateText);
        }

        void InspectPage(string where)
        {
            Check(!SidewaysBar(page) && page.Controls[0].Width <= page.ClientSize.Width, where + ": wider than the window");
            var shown = All(page).Where(c => c.Visible && c is Label or TextBox or ButtonBase or ComboBox && c.Visible).ToArray();
            foreach (var control in shown)
            {
                page.ScrollControlIntoView(control);
                var bounds = page.RectangleToClient(control.RectangleToScreen(control.ClientRectangle));
                Check(bounds.Left >= 0 && bounds.Right <= page.ClientSize.Width && bounds.Top >= -1 && bounds.Bottom <= page.ClientSize.Height + 1, $"{where}: {control.Name} {bounds} of {page.ClientSize}");
                if (control is Label label) Check(label.PreferredHeight <= label.Height + 1 && Contrast(label.BackColor, label.ForeColor) >= 4.5, $"{where}: {label.Text}");
                if (control is ButtonBase button) Check(TextRenderer.MeasureText(button.Text, button.Font).Width <= button.Width, $"{where}: {button.Text} is cut");
            }
            for (int i = 0; i < shown.Length; i++)
                for (int j = i + 1; j < shown.Length; j++)
                    Check(!shown[i].RectangleToScreen(shown[i].ClientRectangle).IntersectsWith(shown[j].RectangleToScreen(shown[j].ClientRectangle)), $"{where}: {shown[i].Name} over {shown[j].Name}");
        }

        static void Paint() { var painted = System.Diagnostics.Stopwatch.StartNew(); while (painted.ElapsedMilliseconds < 350) { Application.DoEvents(); Thread.Sleep(5); } }
        static void Inspect(Form dialog, string name, string look)
        {
            foreach (var size in (Size[])[dialog.Size, dialog.MinimumSize])
            {
                dialog.Size = size; Paint();
                foreach (var control in All(dialog).Where(c => c.Visible && c is Label or TextBox or ButtonBase or ListBox && c.Visible))
                {
                    var bounds = dialog.RectangleToClient(control.RectangleToScreen(control.ClientRectangle));
                    Check(dialog.ClientRectangle.Contains(bounds), $"{name} {look} {size}: {control.Name} {bounds} of {dialog.ClientSize}");
                    if (control is FluentButton) Check(TextRenderer.MeasureText(control.Text, control.Font).Width <= control.Width, $"{name} {look}: {control.Text} is cut");
                    if (control is Label { AutoSize: true } label) Check(label.PreferredHeight <= label.Height + 1 && Contrast(label.BackColor, label.ForeColor) >= 4.5, $"{name} {look}: {label.Text}");
                }
                Capture(dialog, $"ar07b-dialog-{name}-{look}" + (size == dialog.MinimumSize ? "-min" : ""));
            }
        }
    }
}
