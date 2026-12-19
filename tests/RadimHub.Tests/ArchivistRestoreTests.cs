using System.Text.Json.Nodes;
using RadimHub.Archivist;
using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Core;
using RadimHub.Integration;
using RadimHub.Modules.Archivist;
using RadimHub.Modules.Archivist.UI;
using RadimHub.Restore;
using RadimHub.Shell;
using RadimHub.Shell.UI;

/// <summary>AR-05A-FIX RV-01: a restore of the application ends by a restart, so it must not start over an unsaved draft.</summary>
internal static partial class ArchivistTests
{
    private static void RestoreKeepsDraft()
    {
        using var env = new Env();
        using (var session = new Session(env)) session.Import(env.Copy("typical.json"), "Sbírka");
        using (var session = new Session(env, open: false))
        {
            var editors = session.Composition.RestoreEditors!;
            // A tab opened only during the restore waits, and opens its catalogue when the restore did not happen.
            var frozen = editors.TryFreeze(["Shell"]);
            Check(frozen != null && editors.Refusal == null, "a closed module refused: " + editors.Refusal);
            session.Shell.OpenModule("Archivist"); Application.DoEvents();
            Check(!session.View.Enabled && session.View.Catalog == null && !session.View.Busy, "opened during the restore");
            frozen!.Dispose(); Application.DoEvents(); session.Settle();
            Check(session.View.Enabled && session.View.Catalog?.Name == "Sbírka", "not opened after the restore");
        }
        using (var session = new Session(env))
        {
            var view = session.View;
            var editors = session.Composition.RestoreEditors!;
            string file = CatalogFile(env, "Sbírka"), before = Snapshot(Path.Combine(env.Module, "catalogs"));
            void Allowed(string state, Action? meanwhile = null)
            {
                using (var frozen = editors.TryFreeze(["Shell"])) { Check(frozen != null && !view.Enabled, state + " was refused: " + editors.Refusal); meanwhile?.Invoke(); }
                Application.DoEvents();
                Check(view.Enabled && view.CloseRefusal == null, state + " stayed frozen");
            }
            void Refused(string state)
            {
                string files = view.Busy ? "" : Snapshot(Path.Combine(env.Module, "catalogs"));
                Check(editors.TryFreeze(["Shell"]) == null && editors.Refusal!.Contains("Archivist má rozepsaný záznam", StringComparison.Ordinal), state + " was not refused");
                Check(view.Enabled && (view.Busy || Snapshot(Path.Combine(env.Module, "catalogs")) == files), state + ": the refusal changed something");
                if (!view.Busy) using (session.Composition.Lifecycle.EnterWriter()) { } // the running save holds the gate itself
            }

            // Nothing to lose: a gallery, and a form without a change. No command works meanwhile, all of them do afterwards.
            view.Pick("P000001");
            Allowed("the gallery", () => { view.StartEdit(); session.Await(view.StartNew()); session.Await(view.DeleteShown()); session.Await(view.Reload()); Check(!view.Editing && !view.BuildMenu().Items["ArchivistMenuImport"]!.Enabled, "a command worked during the restore"); });
            view.StartEdit();
            Allowed("a form without a change", () => Check(view.Editing, "the form was closed"));
            Check(view.Editing && !view.Editor.IsDirty, "the form did not survive");

            // A draft with a change is the user's decision. Refusing asks nothing and loses nothing.
            view.ShowOverride = _ => throw new InvalidOperationException("the restore asked by itself");
            Input<TextBox>(session, "title").Text = "Rozepsáno";
            Refused("a draft"); Check(view.Editing && Input<TextBox>(session, "title").Text == "Rozepsáno" && view.Editor.IsDirty, "the draft was lost");
            view.Store.Hooks = new(Step: (step, _) => { if (step == "save") throw new IOException("simulovaná chyba"); });
            session.Await(view.SaveDraft());
            Refused("a draft after a failed save"); Check(view.Editor.IsDirty && Snapshot(Path.Combine(env.Module, "catalogs")) == before, "the failed save");

            // A running save is neither waited for nor cut off.
            using (var inside = new ManualResetEventSlim()) using (var go = new ManualResetEventSlim())
            {
                view.Store.Hooks = new(Step: (step, _) => { if (step == "save") { inside.Set(); go.Wait(); } });
                var save = view.SaveDraft();
                Pump(() => inside.IsSet);
                var watch = System.Diagnostics.Stopwatch.StartNew();
                try { Refused("a running save"); Check(watch.Elapsed < TimeSpan.FromSeconds(2) && !save.IsCompleted, "the restore waited for the save"); }
                finally { go.Set(); }
                session.Await(save);
                Check(save.Result && (string?)Stored(env, "Sbírka")["catalog"]!["postcards"]![0]!["title"] == "Rozepsáno", "the running save");
            }
            view.Store.Hooks = null;
            Allowed("the saved record");

            // Thrown away by the user: allowed. An open dialog of the module: refused.
            session.Await(view.StartNew()); Input<TextBox>(session, "title").Text = "Nikdy";
            Refused("a new record"); Answer(session, "Discard"); session.Await(view.LeaveDraft());
            Allowed("a discarded draft");
            session.Dialog<MediaDialog>(_ => Refused("an open dialog")); view.ChooseMedia(); session.Settle();
            Allowed("a closed dialog");
            Check(!File.ReadAllText(file).Contains("Nikdy", StringComparison.Ordinal), "the discarded draft was written");
        }
    }
}

/// <summary>AR-05A-FIX RV-02: what the user is told after a save has three answers, and none of them leads to a second record.</summary>
internal static partial class ArchivistTests
{
    private static void SaveOutcomes()
    {
        using var env = new Env();
        using var session = new Session(env);
        session.Import(env.Copy("typical.json"), "Sbírka");
        var view = session.View;
        int records = view.Catalog!.Catalog.Records.Count;
        int OnDisk(string title) => Stored(env, "Sbírka")["catalog"]!["postcards"]!.AsArray().Count(r => (string?)r!["title"] == title);
        void Write(string title) { session.Await(view.StartNew()); Input<TextBox>(session, "title").Text = title; }
        void Fail(string at, Action? how = null) { if (at == "index") view.AfterWrite = () => throw new InvalidOperationException("simulovaná chyba"); else view.Store.Hooks = new(Step: (step, _) => { if (step == at) { if (how != null) how(); else throw new IOException("simulovaná chyba"); } }); }
        bool Save() { var save = view.SaveDraft(); session.Await(save); view.Store.Hooks = null; view.AfterWrite = null; return save.Result; }
        void Reload() { Find<FluentButton>(view, "ArchivistReload").PerformClick(); session.Settle(); }

        // Before the write: not saved, the draft stays and the second attempt saves it once.
        Write("Před zápisem"); Fail("staged");
        Check(!Save() && view.Editing && view.Editor.StatusText.Contains("Neuloženo", StringComparison.Ordinal) && view.NoticeText!.Contains("nepodařilo uložit", StringComparison.Ordinal) && !Find<Control>(view, "ArchivistReload").Visible && OnDisk("Před zápisem") == 0, "before: " + view.NoticeText);
        Check(Save() && OnDisk("Před zápisem") == 1 && !view.Editing, "the second attempt");

        // After the write each of these is a save: the form closes, so it cannot be sent again, and the screen asks for a reload.
        foreach (var (at, title) in new[] { ("index", "Bez indexu"), ("saved", "Bez kontroly") })
        {
            Write(title); Fail(at);
            Check(Save() && !view.Editing && view.NoticeText!.Contains("uložen", StringComparison.Ordinal) && !view.NoticeText.Contains("nepodařilo uložit", StringComparison.Ordinal) && Find<Control>(view, "ArchivistReload").Visible && OnDisk(title) == 1, $"{at}: {view.NoticeText}");
            // Until then the older content stays safe to look at, but not to write over.
            view.StartEdit(); Input<TextBox>(session, "title").Text = "Přepis";
            Check(!Save() && OnDisk("Přepis") == 0 && OnDisk(title) == 1, at + ": a save over the unseen one");
            Answer(session, "Discard"); Reload();
            Check(view.Catalog!.Catalog.Items.Count(i => i.Title == title) == 1 && view.NoticeText == null, at + ": reload " + view.NoticeText);
        }

        // The cancellation comes after the replacement: the record exists and is shown.
        Write("Po zrušení"); Fail("saved", () => session.Tasks.Cancel(session.Tasks.Snapshot.Last(t => t.State == WorkState.Running).Id));
        Check(Save() && !view.Editing && view.NoticeText == null && view.Selection.Current is { } last && view.Catalog!.Catalog.Items.Last().Id == last && OnDisk("Po zrušení") == 1, "cancelled too late: " + view.NoticeText);

        // Nobody knows: the draft stays, and sending it again only finds out that it is already there.
        Write("Nejisté");
        FileStream? foreign = null;
        void Uncertain() => view.Store.Hooks = new(Step: (step, path) =>
        {
            if (step == "replaced") throw new IOException("simulovaná chyba");
            if (step == "where") { foreign = new(Path.Combine(Path.GetDirectoryName(path)!, "source.json"), FileMode.Open, FileAccess.Read, FileShare.Read); throw new IOException("simulovaná chyba"); }
            if (step == "ask") { foreign!.Dispose(); foreign = new(Path.Combine(path, "source.json"), FileMode.Open, FileAccess.Read, FileShare.None); }
        });
        Uncertain(); bool saved = Save(); foreign?.Dispose();
        Check(!saved && view.Editing && view.Editor.StatusText.Contains("Není jisté", StringComparison.Ordinal) && view.NoticeText!.Contains("Není jisté", StringComparison.Ordinal) && Find<Control>(view, "ArchivistReload").Visible, $"uncertain: {view.Editor.StatusText} {view.NoticeText}");
        // More was typed since: that is not on the disk, so the form must stay.
        Input<TextBox>(session, "notes").Text = "dopsáno";
        Check(!Save() && view.Editing && view.Editor.StatusText.Contains("poslední změny ne", StringComparison.Ordinal) && OnDisk("Nejisté") == 1, "typed after it: " + view.Editor.StatusText);
        Input<TextBox>(session, "notes").Text = "";
        Check(!Save() && view.Editing, "a changed draft counts as the sent one"); // the same text again, but nobody compares that
        Answer(session, "Discard"); Reload();
        Write("Nejisté dvakrát"); Uncertain(); saved = Save(); foreign?.Dispose();
        Check(!saved && OnDisk("Nejisté dvakrát") == 1, "the second uncertain save");
        Check(Save() && !view.Editing && view.NoticeText!.Contains("Předchozí uložení se povedlo", StringComparison.Ordinal) && OnDisk("Nejisté dvakrát") == 1, "the second attempt after it: " + view.NoticeText);
        Reload();

        // A deletion told the same way.
        Fail("index"); session.Dialog<DeleteDialog>(dialog => Find<FluentButton>(dialog, "ArchivistDeleteOk").PerformClick());
        view.Pick("P000002"); session.Await(view.DeleteShown()); view.AfterWrite = null;
        Check(view.NoticeText!.Contains("Změna je uložená", StringComparison.Ordinal) && Stored(env, "Sbírka")["catalog"]!["postcards"]!.AsArray().All(r => (string?)r!["id"] != "P000002"), "deletion: " + view.NoticeText);
        Reload();
        Check(view.Catalog!.Catalog.Records.Count == records + 6 - 1, "records " + view.Catalog.Catalog.Records.Count);
    }
}

/// <summary>AR-05A-FIX RV-03: tags stored otherwise than as a list of texts.</summary>
internal static partial class ArchivistTests
{
    private static void StrangeTags()
    {
        using var env = new Env();
        using var session = new Session(env);
        session.Import(env.Copy("typical.json"), "Sbírka");
        var view = session.View;
        var before = Stored(env, "Sbírka");
        var records = before["catalog"]!["postcards"]!.AsArray();
        records[0]!["tags"] = "náměstí,  Kostel ,kostel"; records[1]!["tags"] = new JsonObject { ["hlavní"] = "x" }; records[2]!["tags"] = new JsonArray("a", 5, "b", null, "a");
        string[] ids = [.. records.Take(3).Select(r => (string)r!["id"]!)];
        File.WriteAllBytes(CatalogFile(env, "Sbírka"), StrictJson.Write(before));
        session.Await(view.Reload());
        Check(view.Catalog!.Catalog.Items.First().Tags.SequenceEqual(["náměstí", "Kostel", "kostel"]), "an old text is read as 1.7.0 read it");

        // Another field: the tags stay to the last character, whatever they are.
        foreach (string id in ids) { view.Pick(id); view.StartEdit(); Check(!view.Editor.IsDirty, id + ": opening"); Input<TextBox>(session, "notes").Text = "jen poznámka"; session.Await(view.SaveDraft()); }
        string found = Differences(before, Stored(env, "Sbírka"));
        Check(!found.Contains("tags", StringComparison.Ordinal) && found.Contains("notes", StringComparison.Ordinal), found);

        // The form says what is different and offers only what loses nothing.
        Control Tag(string name) => Find<Control>(view.Editor, name);
        view.Pick(ids[1]); view.StartEdit();
        Check(Tag("ArchivistTagNote").Visible && Tag("ArchivistTagNote").Text.Contains("beze změny", StringComparison.Ordinal) && !Tag("ArchivistTagAdd").Visible && !Tag("ArchivistTagMode").Visible && !Tag("ArchivistTagConvert").Visible, "an object instead of tags");
        session.Await(view.LeaveDraft());
        view.Pick(ids[2]); view.StartEdit();
        Check(Tag("ArchivistTagNote").Visible && Tag("ArchivistTagAdd").Visible && !Tag("ArchivistTagMode").Enabled, "a list with a number");
        view.Editor.Draft!.RemoveTag(1); session.Await(view.SaveDraft());
        Check(Stored(env, "Sbírka")["catalog"]!["postcards"]![2]!["tags"]!.ToJsonString() == "[\"a\",5,null,\"a\"]", "the rest of the list");

        // The old text: shown, converted only by the button, and that is one more change that can be left.
        view.Pick(ids[0]); view.StartEdit();
        Check(Tag("ArchivistTagConvert").Visible && !Tag("ArchivistTagAdd").Visible && All(Tag("ArchivistTags")).OfType<FluentButton>().Count(b => !b.Enabled) == 3 && !view.Editor.IsDirty, "an old text");
        CheckForm(view, "old tags", 1);
        Tag("ArchivistTagConvert").Focus(); Application.DoEvents();
        if (_screenshots != null) Capture(session.Shell, "ar05a-fix-old-tags");
        ((FluentButton)Tag("ArchivistTagConvert")).PerformClick();
        Check(view.Editor.IsDirty && !Tag("ArchivistTagNote").Visible && Tag("ArchivistTagAdd").Visible, "converted");
        Answer(session, "Discard"); session.Await(view.LeaveDraft());
        Check((string?)Stored(env, "Sbírka")["catalog"]!["postcards"]![0]!["tags"] == "náměstí,  Kostel ,kostel", "a discarded conversion");
        view.StartEdit(); ((FluentButton)Tag("ArchivistTagConvert")).PerformClick(); Find<TextBox>(view.Editor, "ArchivistTagAdd").Text = "most"; session.Await(view.SaveDraft());
        Check(Stored(env, "Sbírka")["catalog"]!["postcards"]![0]!["tags"]!.AsArray().Select(t => (string?)t).SequenceEqual(["náměstí", "Kostel", "kostel", "most"]), "a saved conversion");
    }
}

/// <summary>AR-05A-FIX RV-04: what the import found is history and never sounds like a check of today's files.</summary>
internal static partial class ArchivistTests
{
    private static void HistoricalMedia()
    {
        using var env = new Env();
        using var session = new Session(env);
        session.Import(env.Copy("typical.json"), "Sbírka");
        var view = session.View;
        var content = Stored(env, "Sbírka");
        content["media"] = new JsonObject { ["media"] = new JsonArray(
            new JsonObject { ["record"] = "P000001", ["role"] = "front", ["status"] = "missing" }, new JsonObject { ["record"] = "P000001", ["role"] = "back", ["status"] = "missing" },
            new JsonObject { ["record"] = "P000002", ["role"] = "front", ["status"] = "missing" }, new JsonObject { ["record"] = "P000002", ["role"] = "back", ["status"] = "diskOnly" }) };
        File.WriteAllBytes(CatalogFile(env, "Sbírka"), StrictJson.Write(content));
        session.Await(view.Reload());
        string evidence = content["media"]!.ToJsonString();

        string[] Said()
        {
            view.Ask(new()); Pump(() => !view.Searching);
            view.Pick("P000001");
            string card = view.Gallery.AccessibilityObject.GetChild(0)!.Name!, detail = view.Detail.Report.ToString();
            Filter(session, "Images", "Nenalezené při importu");
            return [card, detail, string.Join(' ', All(Find<Control>(view, "ArchivistChips")).Select(c => c.Text)), string.Join(' ', view.Selection.Results.Select(x => x.Id))];
        }
        var before = Said();
        Check(before[0].Contains("při importu nenalezen", StringComparison.Ordinal) && before[1].Contains("stav z té doby, ne dnešní", StringComparison.Ordinal) && before[1].Contains("Dnešní stav originálů: UNKNOWN", StringComparison.Ordinal)
            && before[2].Contains("Obrázek při importu nenalezen", StringComparison.Ordinal) && before[3] == "P000001", string.Join(" | ", before));

        // Another folder, also one that holds the very files: the historical answer is the same and nothing new is claimed.
        string photos = Path.Combine(env.Root, "nová složka");
        Directory.CreateDirectory(photos);
        foreach (var slot in MediaSlot.Declared(view.Catalog!.Catalog.Items.First()).Where(s => s.Path.Length > 0)) { string file = Path.Combine(photos, slot.Path); Directory.CreateDirectory(Path.GetDirectoryName(file)!); File.WriteAllText(file, "synthetic"); }
        foreach (string? folder in (string?[])[photos, null])
        {
            view.Store.SetMediaFolder("Sbírka", folder); session.Await(view.Reload());
            Check(Said().SequenceEqual(before), "the folder " + folder + " changed the history: " + string.Join(" | ", Said()));
        }
        foreach (string text in before) Check(!text.Contains("chybí", StringComparison.Ordinal) && !text.Contains("rokazateln", StringComparison.Ordinal), "sounds like today: " + text);
        // The evidence survives work with the record.
        view.Ask(new()); Pump(() => !view.Searching); view.Pick("P000001"); view.StartEdit(); Input<TextBox>(session, "notes").Text = "x"; session.Await(view.SaveDraft());
        Check(Stored(env, "Sbírka")["media"]!.ToJsonString() == evidence && view.Catalog.Catalog.Media != null, "the evidence");
    }
}

internal static partial class XmlRestorePlanTests
{
    /// <summary>The same through the real restore page: refused, returned, and at last committed with the restart.</summary>
    private static void ArchivistDraftRestore()
    {
        using var env = new Env();
        using var c = new Composed(env);
        Assert(c.Settings.Save(new ShellSettings { Theme = HubTheme.Light }, out _), "The Shell settings were not seeded.");
        string backup = c.Export(BackupComponentIds.Shell);
        Assert(c.Settings.Save(new ShellSettings { Theme = HubTheme.Dark }, out _), "The later theme was not written.");
        c.Shell.OpenModule("Archivist"); Application.DoEvents();
        var view = Tree(c.Shell).OfType<ArchivistWorkspace>().Single();
        view.ShowOverride = form => { if (form is NameDialog name) { Named<TextBox>(name, "ArchivistNameBox").Text = "Sbírka"; return DialogResult.OK; } return DialogResult.No; };
        var creating = view.CreateNew(); Pump(() => creating.IsCompleted && !view.Busy, "The catalogue was not created.");
        Assert(view.Catalog?.Name == "Sbírka", "The catalogue was not opened: " + view.NoticeText);
        string file = Path.Combine(c.Paths.ModuleDirectory("Archivist"), "catalogs", "Sbírka", "catalog.json");
        byte[] before = File.ReadAllBytes(file);

        PreviewRestore(c.Shell, backup, RestoreMode.Replace);
        var starting = view.StartNew(); Pump(() => starting.IsCompleted, "The form did not open.");
        var title = Named<TextBox>(view, "ArchivistEdit.title");
        title.Text = "Rozepsaná pohlednice"; Application.DoEvents();
        ConfirmAndApply(c.Shell);
        Pump(() => RestoreStatus(c.Shell).Contains("Obnova se nezahájila", StringComparison.Ordinal), "The draft did not refuse the restore.");
        Assert(RestoreStatus(c.Shell).Contains("Archivist má rozepsaný záznam", StringComparison.Ordinal), "The refusal does not say what to resolve: " + RestoreStatus(c.Shell));
        Assert(view.Editing && title.Text == "Rozepsaná pohlednice" && view.Enabled && !c.Composition.RestartRequested && c.Composition.Lifecycle.CanRestore &&
            File.ReadAllBytes(file).AsSpan().SequenceEqual(before) && c.StoredTheme() == HubTheme.Dark, "The refused restore changed something.");
        Snap(c.Shell, "archivist-restore-refused");

        // Saved by the user. A restore that is rolled back lets Archivist work on.
        var saving = view.SaveDraft(); Pump(() => saving.IsCompleted && !view.Busy, "The draft was not saved.");
        Assert(saving.Result, "The save after the refusal failed: " + view.NoticeText);
        byte[] saved = File.ReadAllBytes(file);
        var coordinator = Member<RestoreCoordinator>(c.Composition.Lifecycle, "_restore");
        bool blocked = false, frozen = false;
        coordinator.Checkpoint = (point, step) =>
        {
            if (point != RestorePoint.AfterApply || step != 0) return;
            frozen = !view.Enabled;
            try { view.Store.Commit(view.Catalog!, x => x.Items.First().Set("title", "během obnovy")); }
            catch (MigrationException error) { blocked = error.Code == "writeBlocked"; }
            throw new IOException("fixture after the first publication");
        };
        PreviewRestore(c.Shell, backup, RestoreMode.Replace);
        string status;
        try { status = Finish(c.Shell); } finally { coordinator.Checkpoint = null; }
        Assert(status.StartsWith("RolledBack", StringComparison.Ordinal) && blocked && frozen, $"The rolled back restore: {status}, blocked {blocked}, frozen {frozen}");
        Pump(() => view.Enabled, "Archivist stayed frozen.");
        view.StartEdit(); Assert(view.Editing, "Archivist does not work after the rollback."); view.Editor.Draft!.SetText("title", "Rozepsaná pohlednice");

        // Without a change in the form the restore commits, and the closing window writes nothing into the catalogue.
        PreviewRestore(c.Shell, backup, RestoreMode.Replace);
        ConfirmAndApply(c.Shell);
        Pump(() => c.Shell.IsDisposed, "The restore did not commit and restart.");
        Assert(c.StoredTheme() == HubTheme.Light && File.ReadAllBytes(file).AsSpan().SequenceEqual(saved), "The committed restore lost the record or touched the catalogue.");
    }
}
