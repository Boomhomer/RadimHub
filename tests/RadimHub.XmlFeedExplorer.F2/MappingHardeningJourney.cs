using System.Text.Json;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

public static partial class StartupHook
{
    private sealed partial class MappingJourney
    {
        public async Task VerifyHardening()
        {
            await OpenShell();
            var catalog = _scheduler.Catalog;
            var receipt = catalog.Load(_feed).LastSuccess!;
            var snapshot = receipt.AcquisitionId!.Value;
            var profile = await Task.Run(() => _scheduler.CreateMapping().ProfileSnapshotAsync(_feed, snapshot));
            var record = profile.Paths.Single(p => p.Path.Kind == NodeKind.Element && p.Path.LocalName == "product").Path;
            var group = new SemanticGroup(Guid.NewGuid(), "Kontrola mapování", 0);
            var fields = Enumerable.Range(1, 39).Select(i => new SemanticField(Guid.NewGuid(), group.Id, $"field_{i}",
                i == 1 ? "Číslo záznamu" : $"Ukázkové pole {i:00}", "", "fixture", Interpretation.Text, "",
                false, false, [], i)).ToArray();
            var archived = fields[^1] with { Id = Guid.NewGuid(), Key = "archived", Name = "Archivované pole", Archived = true, Order = 0 };
            await Task.Run(() => catalog.ImportSemanticSchema(JsonSerializer.Serialize(new SemanticSchema(1, [group], [..fields, archived]))));
            var plan = new MappingPlan(record.Canonical, new() { ["p"] = record.NamespaceUri },
                fields.Select((f, i) => new MappingField(f.Id, f.Name, i == 0 ? "@code" : "p:name",
                    f.Category, Policy: Multiplicity.First)).ToArray());
            var keys = new[] { fields[0].Id };
            var draft = await Task.Run(() => catalog.SaveEditorDraft(_feed, null, plan, keys));
            Click(_screen, "MappingRefresh");
            await Until(() => HasRow(Grid(_screen, "MappingFeeds"), 2, "Koncepty · 1"), "39-field draft loaded");
            SelectTab(_screen, "MappingTabs", "Sémantické schéma");
            // Od H3 katalog zakládá výchozí skupiny, importovaná skupina proto nemusí být zobrazená jako první.
            var schemaGroups = Grid(_screen, "MappingSchemaGroups");
            await Until(() => HasRow(schemaGroups, 0, group.Name), "imported schema group listed");
            Select(schemaGroups, 0, group.Name);
            var schema = Grid(_screen, "MappingSchemaFields");
            await Until(() => HasRow(schema, 0, archived.Name), "archived field displayed");
            Select(schema, 0, archived.Name);
            await DriveModal(_screen, "MappingEditField", "MappingSemanticFieldDialog", dialog =>
            {
                Check(!Find<ComboBox>(dialog, "SemanticType").Enabled && !Find<CheckBox>(dialog, "SemanticRequired").Enabled &&
                    !Find<CheckBox>(dialog, "SemanticMultiple").Enabled && Find<TextBox>(dialog, "SemanticCategory").ReadOnly &&
                    Find<TextBox>(dialog, "SemanticUnit").ReadOnly && !Find<TextBox>(dialog, "SemanticDisplayName").ReadOnly,
                    "archived meaning read-only, presentation editable");
                Click(dialog, "MappingDialogCancel");
                return Task.CompletedTask;
            });
            Passed.Add("Archived semantic controls read-only, presentation editable");

            SelectTab(_screen, "MappingTabs", "Mapovací profily");
            Select(Grid(_screen, "MappingFeeds"), 0, "Ateliér Orion · svítidla");
            await DriveModal(_screen, "MappingOpenEditor", "MappingEditor", async editor =>
            {
                await Ready(editor, expectProfile: true);
                var confirm = Find<Button>(editor, "MappingConfirm");
                var rows = Grid(editor, "MappingPreviewRows");
                Check(confirm.Text=="Ověřit mapování" && Descendants(editor).OfType<Label>().Any(l => l.Text.Contains("39/128 vazeb")), "shared limit and no proof");
                Click(editor, "MappingRunPreview");
                await Until(() => rows.RowCount == 117 && confirm.Enabled, "39-field worker preview permits confirmation");
                var first = Find<NumericUpDown>(editor, "MappingPreviewOrdinal");
                first.Value = 2;
                Check(confirm.Text=="Ověřit mapování" && rows.RowCount == 0, "changing ordinals invalidates preview");
                Click(editor, "MappingRunPreview");
                await Until(() => rows.RowCount == 117 && confirm.Enabled, "updated worker proof");
                await Capture(editor, "01-nahled-39-vazeb");
                var changed = plan with { Fields = [plan.Fields[0] with { Transforms = [new(TransformKind.Trim)] }, ..plan.Fields.Skip(1)] };
                await Task.Run(() => catalog.SaveEditorDraft(_feed, draft.RevisionId, changed, keys));
                Check(confirm.Text=="Uložit a indexovat", "verified draft offers one-step save and index");
                Click(editor, "MappingConfirm");
                await Until(() => Descendants(editor).OfType<Label>().Any(l =>
                    l.Text.Contains("Náhled neodpovídá uloženému konceptu")), "backend rejects stale editor proof");
                Check(catalog.LoadRevision(draft.RevisionId).Confirmed == null && confirm.Text=="Ověřit mapování" && rows.RowCount == 0,
                    "stale proof leaves draft and clears preview");
                Click(editor, "MappingCloseEditor");
            });
            await DriveModal(_screen, "MappingOpenEditor", "MappingEditor", async editor =>
            {
                await Ready(editor, expectProfile: true);
                Click(editor, "MappingRunPreview");
                await Until(() => Find<Button>(editor, "MappingConfirm").Text=="Uložit a indexovat", "new proof for current draft");
                Click(editor, "MappingUseWithoutIndex");
                await Until(() => catalog.LoadRevision(draft.RevisionId).Confirmed != null, "proof confirmed through UI");
                await Until(() => catalog.GetUpdatePolicy(_feed).Definition.Mode == IndexMode.Semantic, "saved revision selected for indexing");
                Click(editor, "MappingCloseEditor");
            });
            Passed.Add("39/128 mapped fields with real preview, ordinal change clears proof, concurrent edit rejected, current proof confirms");
        }
    }
}
