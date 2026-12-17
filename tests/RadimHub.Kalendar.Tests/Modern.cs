using RadimHub.Contracts;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Modules.Kalendar.UI;

internal static partial class UiTests
{
    static void Modern(string? shots)
    {
        foreach (var theme in new[] { HubTheme.Light, HubTheme.Dark })
        {
            using var h = new Host(theme:theme, size:new Size(1400,850));
            var w = h.W;
            var e = h.Editor;
            var d = Wednesday;
            w.ShowDayOf(d);
            Assert.True(!e.Active);
            w.OpenNewTimed(d, 540);
            e.DurationField.Text = "120";
            Assert.True(!w.TryFreezeForRestore());
            w.ConfirmClose = () => DialogResult.Cancel;
            Assert.True(w.PrepareClose() != null && e.Active);
            w.ConfirmClose = () => DialogResult.No;
            Assert.True(w.PrepareClose() == null && !e.Active && h.Notes.Count == 0);
            w.OpenNew(d);
            h.Type("Vyzvednout zásilku");
            Assert.True(w.TryCommit(false));
            w.OpenNewTimed(d, 540);
            h.Type("Školení");
            e.TypeField.SelectedIndex = (int)RecordMode.AllDay;
            e.ToField.Text = "4. 12. 2026";
            e.FromField.Text = "3. 12. 2026";
            Assert.True(e.ToField.Text == "5. 12. 2026");
            e.FromField.Text = "2. 12. 2026";
            Assert.True(e.AllDay && !e.StartField.Visible && w.TryCommit(false));
            w.OpenNewTimed(d, 540);
            h.Type("Porada");
            Assert.True(w.TryCommit(false));
            w.OpenNewTimed(d, 570);
            h.Type("Kontrola návrhu");
            Assert.True(w.TryCommit(false));
            w.OpenNewTimed(d, 1410);
            h.Type("Noční spoj");
            Assert.True(e.EndField.Text == "00:30", e.EndField.Text);
            e.StartField.Text = "23:15";
            Assert.True(e.EndField.Text == "00:15");
            e.EndField.Text = "00:45";
            Assert.True(TimeText.TryParseDuration(e.DurationField.Text, out int mins) && mins == 90);
            Assert.True(!w.TryFreezeForRestore());
            Assert.True(w.TryCommit(false));
            var n = h.Notes.Last();
            Assert.True(n.To == d.AddDays(1));
            void Shot(string name)
            {
                Pump();
                if (shots == null) return;
                Directory.CreateDirectory(shots);
                Capture(h.Form,Path.Combine(shots, name + theme + ".png"));
            }
            w.DayView.Timeline.ScrollToMinute(480);
            Shot("day");
            using var timer = new System.Windows.Forms.Timer { Interval = 200 };
            bool preview = false;
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                var dialog = Application.OpenForms.Cast<Form>().Single(f => f.Text.StartsWith("Kopírovat týden"));
                preview = dialog.Controls.OfType<ListBox>().Single().Items.Count == 5;
                if (shots != null) Capture(dialog, Path.Combine(shots, "copy" + theme + ".png"));
                dialog.Close();
            };
            timer.Start();
            w.ChooseWeek();
            Assert.True(preview && h.Notes.Count == 5);
            var next = w.Book.Add(new("Ranní spoj", n.To, n.To, NoteKind.Jine, new(5, 10))).Note!;
            w.ShowWeek(w.Week, n.To);
            Assert.True(h.Row(n.To).Lines.Where(l => l.Note.IsTimed).Select(l => l.Note.Id).SequenceEqual([n.Id, next.Id]));
            w.DayView.Timeline.ScrollToMinute(0);
            Shot("continuation");
            w.SearchBox.Text = "2026-12-03..2026-12-03 noční";
            w.RunSearch();
            Assert.True(w.Results.Single().Note.Id == n.Id);
            w.OpenResult(n,n.To);
            Assert.True(e.HostDay == n.To);
            w.CancelEdit();
            w.ShowDayOf(n.To);
            Assert.True(w.DayView.Blocks.Single(b => b.Note.Id == n.Id).Placement.EndMinute == 45);
            w.OpenEdit(n.Id,n.To);
            e.DetailField.Text = "Odjezd z hlavního nádraží. Rezervace je uložená v e-mailu.";
            Shot("event");
            e.TypeField.SelectedIndex = (int)RecordMode.AllDay;
            Assert.True(!e.StartField.Visible && !e.EndField.Visible && !e.DurationField.Visible);
            Shot("allDay");
            e.TypeField.SelectedIndex = (int)RecordMode.Note;
            Assert.True(!e.StartField.Visible && e.FromField.Visible && e.ToField.Visible);
            Shot("note");
            e.TypeField.SelectedIndex = (int)RecordMode.Event;
            Assert.True(e.HostDay == n.To);
            e.EndField.Text = "xyz";
            w.ShowDayOf(d);
            Assert.True(e.Active && w.SelectedDay == n.To && !w.TryFreezeForRestore());
            w.CancelEdit();
            w.OpenEdit(n.Id, n.To);
            h.Form.ClientSize = new Size(990,650);
            Shot("small");
        }
    }
}
