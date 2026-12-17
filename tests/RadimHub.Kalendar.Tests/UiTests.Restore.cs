using RadimHub.Modules.Kalendar.Data;
using RadimHub.Restore;

/// <summary>SPB-07B: rozepsaná poznámka a starý editor kolem obnovy dat.</summary>
internal static partial class UiTests
{
    public static void RegisterRestore(Action<string, Action> run, string? screenshots)
    {
        run("UI restore: unsaved draft refuses the freeze and stays intact", DraftRefusesFreeze);
        run("UI restore: frozen calendar opens no editor and saves nothing until released", FrozenCalendar);
        run("UI restore: week copy is blocked during the freeze and works again after release", CopyWeekWhileFrozen);
        run("UI restore: old editor cannot save original values after a committed restore", StaleEditorAfterRestore);
        if (screenshots != null) run("UI restore: screenshots in both themes", () => RestoreScreenshots(screenshots));
    }

    private static void RestoreScreenshots(string directory)
    {
        Directory.CreateDirectory(directory);
        foreach (var theme in new[] { RadimHub.Contracts.HubTheme.Dark, RadimHub.Contracts.HubTheme.Light })
        {
            using var host = new Host(theme: theme);
            Seed(host, "Porada týmu Alfa 9:00", new DateOnly(2026, 11, 30));
            Seed(host, "Zubní lékař 14:30", Wednesday, kind: NoteKind.Lekar);
            host.W.OpenNew(new DateOnly(2026, 12, 4));
            host.Type("Rozepsaná poznámka");
            Assert.True(host.Module.TryFreezeForRestore() is null);
            Pump(20);
            Capture(host.Form, Path.Combine(directory, $"restore-draft-refused-{theme}.png"));
            Key(Keys.Escape);
            using (host.Module.TryFreezeForRestore())
            {
                Pump(20);
                Capture(host.Form, Path.Combine(directory, $"restore-frozen-{theme}.png"));
            }
            Pump();
        }
    }

    private static void DraftRefusesFreeze()
    {
        using var host = new Host();
        Seed(host, "Uložená", Wednesday);
        byte[] before = File.ReadAllBytes(host.Temp.File);
        host.W.OpenNew(Wednesday);
        host.Type("Rozepsaná poznámka");
        Assert.True(host.Module.TryFreezeForRestore() is null, "Unsaved draft must refuse the restore");
        Assert.True(host.Editor.Active && host.Editor.Draft == "Rozepsaná poznámka" && host.W.MessageIsError, "Draft must stay in the editor");
        Assert.True(!host.W.Book.Frozen && host.Notes.Count == 1, "Refusal must not freeze or save");
        Assert.SameBytes(before, host.Temp.File);
        Key(Keys.Enter);
        Assert.True(host.Notes.Count == 2, "Draft must still be saveable after the refusal");
    }

    private static void FrozenCalendar()
    {
        using var host = new Host();
        var note = Seed(host, "Uložená", Wednesday);
        host.W.OpenNew(Wednesday); // prázdný editor nic neuchovává
        using (var freeze = host.Module.TryFreezeForRestore())
        {
            Assert.True(freeze is not null && !host.Editor.Active && host.W.Book.Frozen, "Empty editor must close and freeze");
            Assert.True(!host.W.DayView.AllDay.AddNote.Enabled && !host.W.DayView.Header.AddEnabled, "Frozen days must not offer adding a note");
            byte[] before = File.ReadAllBytes(host.Temp.File);
            host.W.OpenNew(Wednesday);
            host.W.OpenEdit(note.Id, Wednesday);
            Assert.True(!host.Editor.Active, "Frozen calendar must not open an editor");
            Assert.True(!host.W.Book.Add("Nová", Wednesday, null, NoteKind.Jine).Success && !host.W.Delete(note.Id),
                "Frozen calendar must not save");
            Assert.SameBytes(before, host.Temp.File);
        }
        Pump();
        Assert.True(!host.W.Book.Frozen && host.W.DayView.AllDay.AddNote.Enabled && host.W.DayView.Header.AddEnabled, "Release must unfreeze");
        host.W.OpenNew(Wednesday);
        host.Type("Po uvolnění");
        Key(Keys.Enter);
        Assert.True(host.Notes.Count == 2, "Save after release failed");
    }

    private static void CopyWeekWhileFrozen()
    {
        using var host = new Host();
        Seed(host, "Zkušební poznámka", Wednesday);
        byte[] before = File.ReadAllBytes(host.Temp.File);
        host.W.SetClipboard = host.Clipboarded.Add;
        using (var freeze = host.Module.TryFreezeForRestore())
        {
            Assert.True(freeze is not null && !host.W.CopyWeekButton.Enabled);
            Assert.True(!host.W.CopyWeek());
            host.W.CopyWeekButton.PerformClick();
            Assert.True(Shortcut(host.W, Keys.Control | Keys.Shift | Keys.C));
            Assert.Equal(0, host.Clipboarded.Count);
            Assert.True(!host.Editor.Active);
            Assert.SameBytes(before, host.Temp.File);
        }

        Assert.True(host.W.CopyWeekButton.Enabled);
        Assert.True(Shortcut(host.W, Keys.Control | Keys.Shift | Keys.C));
        Assert.True(host.Clipboarded.Single().Contains("Zkušební poznámka"));
        Assert.SameBytes(before, host.Temp.File);
    }

    private static void StaleEditorAfterRestore()
    {
        var temp = new TempFolder();
        var gate = new RestoreGate(Path.Combine(temp.Root, "Recovery"));
        using var host = new Host(temp, enterWriter: gate.EnterWriter);
        Seed(host, "Původní poznámka", Wednesday);

        string source = Path.Combine(temp.Root, "source");
        TransferTests.Save(source, CalendarDocument.Create([TransferTests.Note(1, "Obnovená poznámka")], 2));
        byte[] backup = TransferTests.Export(temp, source);

        var freeze = host.Module.TryFreezeForRestore();
        Assert.True(freeze is not null, "Freeze failed");
        var preview = TransferTests.PreviewWith(temp.Root, backup, RestoreMode.Replace);
        var result = new RestoreCoordinator(gate, preview.Planner).Apply(preview.Plan, preview.Plan.ConfirmationHash);
        Assert.Equal(RestoreOutcome.Committed, result.Outcome);
        byte[] restored = File.ReadAllBytes(host.Temp.File);

        // The old workspace still shows the original note and must never publish it again.
        Assert.True(host.Notes.Single().Text == "Původní poznámka", "Test precondition: editor holds the old document");
        Assert.True(!host.W.Book.Add("Pozdní změna", Wednesday, null, NoteKind.Jine).Success, "Frozen editor saved");
        freeze!.Dispose();
        Pump();
        Assert.True(!host.W.Book.Add("Pozdní změna", Wednesday, null, NoteKind.Jine).Success && !host.W.Book.CanSave,
            "Stale editor must be blocked by the revision check");
        Assert.True(host.Module.ShutdownAsync(CancellationToken.None).Wait(TimeSpan.FromSeconds(5)) && host.Offers.Count == 0,
            "Close must finish without saving or offering a draft");
        Assert.SameBytes(restored, host.Temp.File);
        Assert.True(CalendarTransfer.Read(temp.Root).Notes.Single().Text == "Obnovená poznámka");
    }
}
