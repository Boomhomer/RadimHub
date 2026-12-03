using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Data.Sqlite;
using RadimHub.Contracts;
using RadimHub.Core;
using RadimHub.Shell;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

public static partial class StartupHook
{
    private static async void BeginValueLengths(object? sender, EventArgs e)
    {
        if (Application.OpenForms.OfType<MainForm>().FirstOrDefault() is not {} app) return;
        Application.Idle -= BeginValueLengths;
        Control.CheckForIllegalCrossThreadCalls = true;
        var output = Path.GetFullPath(Environment.GetEnvironmentVariable("RADIMHUB_V6A")!);
        Directory.CreateDirectory(output);
        try
        {
            var journey = new MappingJourney(app, output);
            await journey.VerifyValueLengths(app);
            File.WriteAllLines(Path.Combine(output, "result.txt"), journey.Passed);
        }
        catch (Exception error)
        {
            File.WriteAllText(Path.Combine(output, "failed.txt"), error.ToString());
            Environment.ExitCode = 1;
        }
        finally { if (!app.IsDisposed) app.Close(); }
    }

    private sealed partial class MappingJourney
    {
        /// <summary>
        /// Blok 6a: naměřená délka hodnot a návrh limitu v dialogu mapovací vazby. Smyšlený feed s popisy různé délky
        /// a názvy s emoji. Snapshot nejdřív simuluje starší analýzu bez měření, aby šlo ověřit „Změřit délky“.
        /// </summary>
        internal async Task VerifyValueLengths(MainForm app)
        {
            await OpenShell();
            var catalog = _scheduler.Catalog;
            await using (var fixture = File.CreateText(_fixture))
            {
                await fixture.WriteAsync("<feed>");
                // Komentáře prodlouží běh skutečného workeru, ale do délek mapovaných hodnot nevstoupí.
                string comment = "<!--" + new string('x', 128 * 1024) + "-->";
                for (int i = 0; i < 256; i++) await fixture.WriteAsync(comment);
                for (int i = 1; i <= 12; i++)
                    await fixture.WriteAsync($"<r><EAN>85910000{i:00000}</EAN><Nazev>Svítilna {i:00} 😀</Nazev><Popis>{new string('x', 80 * i)}</Popis></r>");
                await fixture.WriteAsync("</feed>");
            }
            var structural = await _scheduler.Enqueue(new FeedScope([_feed]), UpdateOperation.IfChanged).Single().Completion;
            Check(structural.State == UpdateState.Current, "structural generation");
            var profile = await _scheduler.CreateMapping().ProfileSnapshotAsync(_feed, structural.Acquisition!.Value);
            Check(await Task.Run(() => catalog.ReadValueLengths(profile.Hash)) != null, "analysis stored value lengths");
            var schema = catalog.PrepareSemanticSchema().Fields.ToDictionary(field => field.Key);
            MappingField Bind(string key, string selector) => new(schema[key].Id, schema[key].Name, selector, schema[key].Category,
                Policy: Multiplicity.First, Type: schema[key].Type);
            var record = profile.Paths.Single(path => path.Path.Kind == NodeKind.Element && path.Path.LocalName == "r").Path.Canonical;
            var descriptionBinding = Bind("description", "Popis") with { Transforms = [new(TransformKind.Prefix, "Popis: ")] };
            await Task.Run(() => catalog.SaveEditorDraft(_feed, null, new(record, new(), [Bind("name", "Nazev"), descriptionBinding]), []));
            // Starší snapshot: analýza struktury proběhla před zavedením měření.
            await Task.Run(() =>
            {
                using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
                    { DataSource = Path.Combine(Field<string>(catalog, "Root"), "library", "feed.db"), Pooling = false }.ToString());
                connection.Open();
                using var delete = connection.CreateCommand();
                delete.CommandText = "DELETE FROM StructureValueLengths WHERE hash=$hash";
                delete.Parameters.AddWithValue("$hash", profile.Hash);
                Check(delete.ExecuteNonQuery() > 0, "simulated legacy snapshot");
            });

            Click(_screen, "MappingRefresh");
            await Until(() => HasRow(Grid(_screen, "MappingFeeds"), 2, "Koncepty · 1"), "mapping draft listed");
            Select(Grid(_screen, "MappingFeeds"), 0, "Ateliér Orion · svítidla");
            string description = schema["description"].Name, name = schema["name"].Name;
            string measured = $"Maximum před transformacemi (UTF-16): {960:N0} · návrh limitu {1200:N0}";
            var tasks = Field<TaskService>(app, "_tasks");
            await DriveModal(_screen, "MappingOpenEditor", "MappingEditor", async editor =>
            {
                await Ready(editor, true);
                Select(Grid(editor, "MappingTargets"), 1, description);
                WorkInfo? measurement = null;
                int workerId = 0;
                Check(CurrentMeasurementWorker() == 0, "no worker pending before measurement");
                await DriveModal(editor, "MappingEditBinding", "MappingBindingDialog", async binding =>
                {
                    Click(binding, "BindingMeasureLengths");
                    await Until(() => (measurement = tasks.Snapshot.SingleOrDefault(task =>
                            task.State == WorkState.Running && task.Name.EndsWith("měření délek hodnot", StringComparison.Ordinal))) != null &&
                        (workerId = CurrentMeasurementWorker()) != 0, "measurement worker running before closing the dialog");
                    Click(binding, "MappingBindingClose");
                });
                await Until(() => tasks.Snapshot.Any(task => task.Id == measurement!.Id && task.State == WorkState.Canceled),
                    "closing the dialog canceled the measurement task");
                Check(CurrentMeasurementWorker() != workerId &&
                    await Task.Run(() => catalog.ReadValueLengths(profile.Hash)) == null, "canceled worker exited without storing lengths");
                Passed.Add("Closing the binding during a running measurement cancels the Shell task, exits the worker and leaves no measurement");

                await DriveModal(editor, "MappingEditBinding", "MappingBindingDialog", async binding =>
                {
                    var status = Find<Label>(binding, "BindingMeasuredLength");
                    await Until(() => status.Text == "Délky hodnot ve snapshotu zatím nebyly změřeny.", "legacy snapshot without lengths: " + status.Text);
                    Check(Find<Button>(binding, "BindingMeasureLengths").Visible && !Find<Button>(binding, "BindingApplySuggestion").Visible,
                        "measure offered, no suggestion without measurement");
                    await Capture(binding, "01-delky-nezmerene");
                    Click(binding, "BindingMeasureLengths");
                    await Until(() => status.Text == measured, "measured maximum and suggestion: " + status.Text);
                    var limit = Find<NumericUpDown>(binding, "BindingValueLimit");
                    Check(limit.Value == 16384 && Find<Button>(binding, "BindingApplySuggestion").Enabled &&
                          !Find<Button>(binding, "BindingMeasureLengths").Visible, "suggestion offered but not applied");
                    await Capture(binding, "02-navrh-limitu");
                    Click(binding, "BindingApplySuggestion");
                    Check(limit.Value == 1200 && !Find<Button>(binding, "BindingApplySuggestion").Enabled, "suggestion fills the binding draft");
                    limit.Value = 900;
                    Check(status.Text == measured + " · nastavený limit je nižší", "lower limit warning: " + status.Text);
                    await Capture(binding, "03-limit-nizsi");
                    Click(binding, "MappingBindingClose");
                });
                Passed.Add("Legacy snapshot offers measurement; measured maximum 960 suggests 1 200 and fills only the binding dialog");

                // Zavřením bez „Použít vazbu“ se limit nezmění; měření zůstane v editoru i katalogu.
                await DriveModal(editor, "MappingEditBinding", "MappingBindingDialog", async binding =>
                {
                    var status = Find<Label>(binding, "BindingMeasuredLength");
                    await Until(() => status.Text == measured, "measurement kept for the snapshot");
                    Check(Find<NumericUpDown>(binding, "BindingValueLimit").Value == 16384, "closing without applying keeps the limit");
                    Choose(Find<ComboBox>(binding, "BindingExtraction"), "Text včetně potomků");
                    Check(status.Text == measured, "element without children has equal string value");
                    Click(binding, "MappingBindingClose");
                });
                Select(Grid(editor, "MappingTargets"), 1, name);
                await DriveModal(editor, "MappingEditBinding", "MappingBindingDialog", async binding =>
                {
                    var status = Find<Label>(binding, "BindingMeasuredLength");
                    await Until(() => status.Text == $"Maximum před transformacemi (UTF-16): {14:N0} · návrh limitu {18:N0}",
                        "emoji counted as two UTF-16 code units: " + status.Text);
                    Find<TextBox>(binding, "BindingSelector").Text = "Chybi";
                    Check(status.Text == "Cesta se ve snapshotu nevyskytuje.", "unknown path");
                    Find<TextBox>(binding, "BindingSelector").Text = "Nazev";
                    Click(binding, "MappingBindingClose");
                });
                Check(!Field<Label>(editor, "_status").Text.Contains("Neuložené", StringComparison.Ordinal), "editor draft untouched");
                Passed.Add("UTF-16 source lengths, string value and unknown path; closing the dialog leaves the draft unchanged");
                Click(editor, "MappingCloseEditor");
            });
            var draft = await Task.Run(() => catalog.Revisions(_feed).Single());
            Check(draft.Plan.Fields.All(field => field.ValueLimit == 16384) && draft.Confirmed == null, "saved draft keeps default limits");
            Check(await Task.Run(() => catalog.ReadValueLengths(profile.Hash)) is { } stored &&
                  stored.Values.Any(length => length.Text == 960), "explicit measurement stored in catalog");

            app.SetTheme(HubTheme.Dark);
            await DriveModal(_screen, "MappingOpenEditor", "MappingEditor", async editor =>
            {
                await Ready(editor, true);
                Select(Grid(editor, "MappingTargets"), 1, description);
                await DriveModal(editor, "MappingEditBinding", "MappingBindingDialog", async binding =>
                {
                    await Until(() => Find<Label>(binding, "BindingMeasuredLength").Text == measured, "dark measurement");
                    await Capture(binding, "04-navrh-limitu-tmavy");
                    Click(binding, "MappingBindingClose");
                });
                Click(editor, "MappingCloseEditor");
            });
            app.SetTheme(HubTheme.Light);
            Passed.Add("Draft and confirmation unchanged; measurement persisted; dark theme captured");
        }

        private static int CurrentMeasurementWorker()
        {
            string executable = Path.Combine(AppContext.BaseDirectory, "XmlWorker", "RadimHub.XmlWorker.exe");
            int id = 0;
            foreach (var process in Process.GetProcessesByName("RadimHub.XmlWorker"))
            {
                using (process)
                {
                    try
                    {
                        if (string.Equals(process.MainModule?.FileName, executable, StringComparison.OrdinalIgnoreCase) && !process.HasExited)
                            id = process.Id;
                    }
                    catch (InvalidOperationException) { } // Proces skončil během vyhledávání.
                    catch (Win32Exception) { } // Proces jiné relace nebo proces, který právě skončil.
                }
            }
            return id;
        }
    }
}
