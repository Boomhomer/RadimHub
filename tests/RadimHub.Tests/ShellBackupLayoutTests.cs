using RadimHub.Backup;
using RadimHub.Contracts;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Restore;
using RadimHub.Shell;
using RadimHub.Shell.UI;

internal static partial class XmlRestorePlanTests
{
    internal static void BackupPageLayout(string? screenshots)
    {
        foreach (int? percent in new int?[] { null, 100, 125, 150, 200 })
        {
            using var env = new Env();
            using var c = new Composed(env);
            FreeText(env, c.Paths);
            var book = c.Book();
            Assert(book.Add("Poznámka v záloze", NoteDay, null, NoteKind.Jine).Success, "The calendar was not seeded.");
            string input = c.Export(BackupComponentIds.Kalendar);
            Assert(book.Add("Poznámka mimo zálohu", NoteDay, null, NoteKind.Jine).Success, "The calendar was not updated.");
            var form = c.Shell;
            form.ShowHome();

            ShowBackups(form, 0);
            Press(form, "XmlReview");
            Pump(() => Named<HubButton>(form, "XmlApprove").Enabled, "The XML review did not finish.");
            Assert(ManualBackup(form, Path.Combine(env.Root, "manual.json")).StartsWith("Záloha nevznikla:", StringComparison.Ordinal),
                "The manual backup did not explain its refusal.");
            Assert(new[] { "Nastavení RadimHubu", "Rozcestník", "Image Converter", "XML Feed Explorer", "Kalendář" }.SequenceEqual(
                HubComponents.Required.Select(id => Named<CheckBox>(form, "BackupComponent" + id).Text)),
                "The backup component names do not match the visible module names.");

            ShowBackups(form, 1);
            Named<CheckBox>(form, "ScheduleEnabled").Checked = true;
            Press(form, "ScheduleSave");
            Press(form, "ScheduleCheck");
            Pump(() => Named<Label>(form, "ScheduleApproval").Visible && Named<HubButton>(form, "ScheduleCheck").Enabled,
                "The missing approval was not announced.");

            PreviewRestore(form, input, RestoreMode.Replace);
            var calendar = Named<CheckBox>(form, "RestoreComponentKalendar");
            Assert(calendar.Text == "Kalendář" && calendar.AccessibleName == calendar.Text &&
                Named<TextBox>(form, "RestoreChanges").Text.Contains("Kalendář · Odstranit", StringComparison.Ordinal),
                "The restore does not use the friendly name of the Calendar.");
            var confirmed = Named<CheckBox>(form, "RestoreConfirmed");
            confirmed.Checked = true;

            int dpi = form.DeviceDpi;
            Console.WriteLine(percent is null ? $"Native window DPI: {dpi}" : $"Logical scale: {percent} % (window DPI: {dpi})");
            float windowScale = percent is int logical ? logical / 100f : dpi / 96f;
            float simulation = windowScale * 96 / dpi;
            var workspace = Named<SettingsWorkspace>(form, "SettingsWorkspace");
            Font originalFont = workspace.Font;
            using var scaledFont = new Font(originalFont.FontFamily, originalFont.Size * simulation);
            if (simulation != 1)
            {
                form.Scale(new SizeF(simulation, simulation));
                // The Shell chrome still measures its labels against the native DeviceDpi.
                workspace.Font = scaledFont;
            }
            try
            {
                foreach (var theme in Enum.GetValues<HubTheme>())
                {
                    form.SetTheme(theme);
                    foreach (bool minimum in new[] { false, true })
                    {
                        form.Size = new Size((int)((minimum ? 840 : 1180) * windowScale),
                            (int)((minimum ? 600 : 780) * windowScale));
                        form.PerformLayout();
                        Application.DoEvents();
                        string name = (percent is null ? $"native-{dpi}" : $"logical-{percent}") +
                            $"-{theme}-{(minimum ? "minimum" : "standard")}";
                        Console.WriteLine($"{name}: {form.Width} × {form.Height}");

                        CheckPage(0, "BackupRun", "manual", name, requireScroll: minimum);
                        CheckPage(1, "ScheduleStatus", "scheduled", name, requireScroll: minimum);
                        CheckPage(2, "RestoreApply", "restore", name, requireScroll: minimum);
                    }
                }
            }
            finally { workspace.Font = originalFont; }

            void CheckPage(int tab, string anchorName, string pageName, string name, bool requireScroll)
            {
                ShowBackups(form, tab);
                var anchor = Named<Control>(form, anchorName);
                var viewport = ShellUiTests.SettingsViewport(anchor);
                Assert(!requireScroll || viewport.VerticalScroll.Visible, $"The {pageName} page has no vertical scroll bar.");
                Assert(!viewport.HorizontalScroll.Visible, $"The {pageName} page needs horizontal scrolling.");
                ShellUiTests.CheckPage(anchor);
                if (tab == 2)
                {
                    Assert(confirmed.Focus(), "The restore confirmation cannot receive focus.");
                    ShellUiTests.FocusByTab(confirmed, anchor);
                }
                else if (tab == 0)
                {
                    var browse = Named<HubButton>(form, "BackupExternalBrowse");
                    Assert(browse.Focus(), "The external backup action cannot receive focus.");
                    ShellUiTests.FocusByTab(browse, anchor);
                }
                else
                {
                    var save = Named<HubButton>(form, "ScheduleSave");
                    Assert(save.Focus(), "Save Schedule cannot receive focus.");
                    ShellUiTests.FocusByTab(save, Named<HubButton>(form, "ScheduleCheck"));
                    viewport.ScrollControlIntoView(anchor);
                }
                if (screenshots is not null)
                {
                    Directory.CreateDirectory(screenshots);
                    ShellUiTests.Capture(form, Path.Combine(screenshots, name + "-" + pageName + ".png"));
                    if (requireScroll && percent is null or 200)
                    {
                        viewport.AutoScrollPosition = Point.Empty;
                        ShellUiTests.Capture(form, Path.Combine(screenshots, name + "-" + pageName + "-top.png"));
                    }
                }
            }
        }
    }
}
