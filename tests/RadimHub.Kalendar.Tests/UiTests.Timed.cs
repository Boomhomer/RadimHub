using RadimHub.Modules.Kalendar.Data;
using RadimHub.Restore;

/// <summary>RH-077 CAL-S1, CAL-R05: stávající editor nesmí ztratit skrytý čas a podrobnosti. Jen smyšlená data.</summary>
internal static partial class UiTests
{
    private static readonly TimeSlot Meeting = new(9 * 60, 90);

    private static void RegisterTimed(Action<string, Action> run, string? screenshots)
    {
        run("RV-02: stale outside click must not submit the next generation", DeferredClick);
        run("RV-02: Enter dispatch after focus change and deactivation", EnterDispatch);
        run("UI CAL-S1: legacy editor keeps hidden time and details of a restored entry", LegacyEditorKeepsHidden);
        run("UI CAL-S1: editor refuses a reversed range for a timed entry and keeps the draft open", EditorRange);
        if (screenshots != null) run("UI CAL-S1: refused range screenshots in both themes", () => TimedScreenshots(screenshots));
    }

    /// <summary>Kalendář obnovený ze zálohy s časovanou poznámkou a podrobnostmi, otevřený v UI.</summary>
    private static (Host Host, CalendarNote Timed, CalendarNote Detailed) RestoredHost(RadimHub.Contracts.HubTheme theme = RadimHub.Contracts.HubTheme.Dark)
    {
        var temp = new TempFolder();
        string source = Path.Combine(temp.Root, "source");
        var timed = new CalendarNote(Guid.NewGuid(), 1, "Porada týmu", Wednesday, Wednesday, NoteKind.Jine, Meeting, "Agenda: rozpočet\nZápis pošle Alfa");
        var detailed = new CalendarNote(Guid.NewGuid(), 2, "Volno", Wednesday.AddDays(1), Wednesday.AddDays(2), NoteKind.Volno, null, "Hory");
        TransferTests.Save(source, CalendarDocument.Create([timed, detailed], 3));
        byte[] backup = TransferTests.Export(temp, source);
        var preview = TransferTests.PreviewWith(temp.Root, backup, RestoreMode.Replace);
        Assert.Equal(RestoreOutcome.Committed, TransferTests.Apply(temp, preview).Outcome);
        return (new Host(temp, theme: theme), timed, detailed);
    }

    private static void DeferredClick()
    {
        using var host = new Host();
        host.W.OpenNew(Wednesday);
        host.Type("first");
        var down = typeof(Control).GetMethod("OnMouseDown", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        down.Invoke(host.W.DayView.AllDay, [new MouseEventArgs(MouseButtons.Left, 1, 2, 2, 0)]);
        int generation = host.Editor.Generation;
        Assert.True(host.W.TryCommit(true) && host.Editor.Generation != generation);
        host.Editor.TextField.Text = "second";
        Pump();
        Assert.True(host.Editor.Active && host.Editor.Draft == "second" && host.Notes.Single().Text == "first",
            "Queued click committed the next draft");
        host.W.CancelEdit();
    }

    private static void EnterDispatch()
    {
        var (host, timed, _) = RestoredHost();
        using (host)
        {
            host.W.OpenEdit(timed.Id, Wednesday);
            int generation = host.Editor.Generation, submits = 0, writes = 0;
            host.Editor.Submit += (_, _) => submits++;
            host.W.Book.Changed += (_, _) => writes++;
            host.Type("new title");
            host.Editor.DetailField.Focus();
            Pump();
            Assert.True(Focused() == host.Editor.DetailField);
            Key(Keys.Enter);
            Assert.True(submits == 0 && writes == 0 && host.Editor.Generation == generation &&
                host.W.Book.Document.Find(timed.Id) == timed && host.Editor.Draft == "new title");
            host.Editor.TextField.Focus();
            SetFocus(0);
            Application.DoEvents();
            Assert.True(Focused() == host.Editor.TextField);
            Key(Keys.Enter);
            Assert.True(submits == 1 && writes == 1 && host.Editor.Generation != generation &&
                host.W.Book.Document.Find(timed.Id) == timed with { Text = "new title" });
        }
    }

    private static void LegacyEditorKeepsHidden()
    {
        var (host, timed, detailed) = RestoredHost();
        using (host)
        {
            host.W.OpenEdit(timed.Id, Wednesday);
            Pump();
            int generation = host.Editor.Generation, submits = 0, writes = 0;
            host.Editor.Submit += (_, _) => submits++;
            host.W.Book.Changed += (_, _) => writes++;
            host.Type("Porada týmu – posunuto");
            Assert.True(host.Editor.Generation == generation && host.Editor.NoteId == timed.Id);
            var modifiers = Control.ModifierKeys;
            Key(Keys.Enter, host.Editor.TextField);
            Assert.True(submits == 1 && writes == 1 && !host.Editor.Active,
                $"Enter: modifiers={modifiers}, submits={submits}, writes={writes}, generation={generation}->{host.Editor.Generation}, notice={host.W.NoticeText}");
            Assert.Equal(timed with { Text = "Porada týmu – posunuto" }, host.W.Book.Document.Find(timed.Id));

            host.W.OpenEdit(timed.Id, Wednesday);
            host.Editor.FromField.Text = "4. 12. 2026";
            host.Editor.TextField.Focus();
            Key(Keys.Enter);
            CalendarNote moved = host.W.Book.Document.Find(timed.Id)!;
            Assert.True(moved.From == new DateOnly(2026, 12, 4) && moved.To == moved.From && moved.Time == Meeting && moved.Detail == timed.Detail,
                "Moving to another day must keep time and details");

            host.W.OpenEdit(detailed.Id, detailed.From);
            host.Editor.ToField.Text = "6. 12. 2026";
            host.Editor.TextField.Focus();
            Key(Keys.Enter);
            Assert.True(host.W.Book.Document.Find(detailed.Id) is { Detail: "Hory", To.Day: 6 }, "Range edit lost details");
            var reloaded = CalendarTransfer.Read(host.Temp.Root);
            Assert.True(reloaded.Schema == 2 && reloaded.Find(timed.Id)!.Time == Meeting, "Saved file lost time");
        }
    }

    private static void EditorRange()
    {
        var (host, timed, _) = RestoredHost();
        using (host)
        {
            byte[] before = File.ReadAllBytes(host.Temp.File);
            host.W.OpenEdit(timed.Id, Wednesday);
            host.Type("Porada týmu – dva dny");
            host.Editor.ToField.Text = "1. 12. 2026";
            host.Editor.TextField.Focus();
            Key(Keys.Enter);
            Assert.True(host.Editor.Active && host.W.MessageIsError && host.W.NoticeText!.Contains("Konec"),
                "Range for a timed entry must be refused with an explanation");
            Assert.Equal("Porada týmu – dva dny", host.Editor.TextField.Text);
            Assert.SameBytes(before, host.Temp.File);
            host.Editor.ToField.Text = "3. 12. 2026";
            host.Editor.TextField.Focus();
            Key(Keys.Enter);
            Assert.Equal(timed with { Text = "Porada týmu – dva dny", To = Wednesday.AddDays(1), Time = new(Meeting.StartMinute, Meeting.DurationMinutes + 1440) }, host.W.Book.Document.Find(timed.Id));
        }
    }

    private static void TimedScreenshots(string directory)
    {
        Directory.CreateDirectory(directory);
        foreach (var theme in new[] { RadimHub.Contracts.HubTheme.Dark, RadimHub.Contracts.HubTheme.Light })
        {
            var (host, timed, _) = RestoredHost(theme);
            using (host)
            {
                host.W.OpenEdit(timed.Id, Wednesday);
                host.Editor.ToField.Text = "1. 12. 2026";
                host.Editor.TextField.Focus();
                Key(Keys.Enter);
                Pump(20);
                Capture(host.Form, Path.Combine(directory, $"cal-s1-timed-range-refused-{theme}.png"));
                // Zavření přímo, ne klávesou: bez popředí okna by Esc nedošel a neuložitelný koncept by zablokoval Dispose.
                host.W.CancelEdit();
                Pump();
            }
        }
    }
}
