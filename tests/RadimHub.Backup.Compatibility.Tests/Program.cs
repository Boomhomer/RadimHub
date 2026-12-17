using System.IO.Compression;
using System.Security.Cryptography;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using System.Text.Json.Nodes;
using RadimHub.Backup;
using RadimHub.Backup.V2;
using RadimHub.Core;
using RadimHub.Integration;
using RadimHub.Modules.ImageConverter;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.Restore;

internal static class Program
{
    private static readonly CancellationToken Token = CancellationToken.None;

    public static async Task Main(string[] args)
    {
        if (args is ["--calendar-transaction", var directory, var action])
        {
            await CalendarTransaction.Child(directory, action);
            return;
        }
        if (args is not [var work] || !Directory.Exists(work))
            throw new ArgumentException("Expected an existing test work directory.");
        string root = Path.Combine(Path.GetFullPath(work), "compat-" + Guid.NewGuid().ToString("N"));
        string calendar = Path.Combine(root, "Calendar"), synapse = Path.Combine(root, "Synapse");
        Directory.CreateDirectory(calendar);
        Directory.CreateDirectory(synapse);
        try { await VerifyAsync(root, calendar, synapse); }
        finally
        {
            foreach (string file in new[] { "legacy.json", "new.rhbackup", "Calendar/workspace.json",
                "Calendar/calendar.json", "Synapse/workspace.json" })
                File.Delete(Path.Combine(root, file));
            Directory.Delete(calendar);
            Directory.Delete(synapse);
            if (Directory.Exists(Path.Combine(root, "Staging")))
            {
                File.Delete(Path.Combine(root, "Staging", ".v2-preview.lock"));
                Directory.Delete(Path.Combine(root, "Staging"));
            }
            if (!Directory.Exists(Path.Combine(root, "transactions"))) Directory.Delete(root);
        }
    }

    private static async Task VerifyAsync(string root, string calendar, string synapse)
    {
        File.WriteAllText(Path.Combine(calendar, "workspace.json"), "corrupt synthetic preferences");
        File.WriteAllBytes(Path.Combine(synapse, "workspace.json"),
            """{"schemaVersion":2,"section":"Overview","group":null,"search":null,"layout":null}"""u8.ToArray());
        var day = new DateOnly(2026, 12, 11);
        File.WriteAllBytes(Path.Combine(calendar, "calendar.json"), CalendarDocument.Create(
            [new(Guid.Parse("ddfed1ee-a67c-4c12-ae26-ac92ba076f96"), 1, "Synthetic event", day, day.AddDays(1),
                NoteKind.Jine, new TimeSlot(1439, 30), "Detail"),
             new(Guid.NewGuid(), 2, "All day", day, day, NoteKind.Jine, AllDay: true)], 3, CalendarDocument.CurrentSchema).ToJson());
        var registry = new BackupRegistry([
            ShellTransfer.Backup(new HubPaths(root)),
            RozcestnikTransfer.Backup(Path.Combine(root, "links.json")),
            ImageConverterTransfer.Backup(root),
            XmlFeedExplorerBackup.Create(synapse),
            CalendarTransfer.Backup(calendar)]);
        var engine = new BackupEngine(registry);
        string v1Path = Path.Combine(root, "legacy.json"), v2Path = Path.Combine(root, "new.rhbackup");
        await engine.ExportManualAsync(v1Path);
        using (var candidate = new FileStream(v2Path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            await engine.WriteV2CandidateAsync(candidate, null, Token);
        var original = engine.ValidateFile(v1Path).Components;
        var manifest = await engine.ReadInternalAsync(v2Path);
        Ensure(original.Count == 5 && manifest.Components.Count == 5 && manifest.IsIncomplete
            && manifest.Warnings is [{ Code: "calendar.layout.unreadable", TargetId: CalendarTransfer.LayoutTargetId }]);
        foreach (var component in original)
        {
            var v2 = await engine.ReadInternalAsync(v2Path, component.Id);
            Ensure(Same(component, v2.SelectedPayload));
        }
        // Independent, legacy ZIP implementation on a writer-produced fixture.
        using (var stream = File.OpenRead(v2Path))
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
        {
            Ensure(zip.Entries.Count == 6 && zip.GetEntry("manifest.json") is { } member
                && member.Length == member.CompressedLength);
            using var json = zip.GetEntry("manifest.json")!.Open();
            using var declaration = await JsonDocument.ParseAsync(json);
            Ensure(declaration.RootElement.GetProperty("format").GetString() == "radimhub.backup");
        }

        var prism = original.Single(c => c.Id == BackupComponentIds.ImageConverter);
        var calendarState = original.Single(c => c.Id == BackupComponentIds.Kalendar);
        if (Environment.GetEnvironmentVariable("CAL_EVT_OLD_DLL") is { } path)
        {
            var context = new System.Runtime.Loader.AssemblyLoadContext("calendar-062", isCollectible: true);
            var old = context.LoadFromAssemblyPath(path);
            Ensure(old.GetName().Version!.ToString(3) == "0.6.2");
            var type = old.GetType(typeof(CalendarTransfer).FullName!, true)!;
            var payload = (await engine.ReadInternalAsync(v2Path, calendarState.Id)).SelectedPayload!;
            try
            {
                type.GetMethod("Decode")!.Invoke(null, [payload.PayloadVersion, payload.Payload]);
                throw new Exception("Old Calendar accepted schema 3");
            }
            catch (System.Reflection.TargetInvocationException error) when (error.InnerException is JsonException or InvalidDataException)
            {
                Console.WriteLine("PASS Calendar 0.6.2 rejected real V2 Calendar payload: " + error.InnerException.GetType().Name);
            }
            context.Unload();
        }
        var fixtures = new BackupComponent[]
        {
            prism with { PayloadVersion = 2, Payload = LegacyPrism(prism.Payload, 2) },
            prism with { PayloadVersion = 1, Payload = LegacyPrism(prism.Payload, 1) },
            new(BackupComponentIds.Kalendar, 1, JsonSerializer.SerializeToElement(new
            {
                nextSequence = 2, notes = new[] { new { id = "32fd25bc-0099-4aea-903d-d248e37d8406", sequence = 1,
                    text = "Synthetic note", from = "2026-12-11", to = "2026-12-11", kind = "jine" } }
            }), BackupComponentStatus.Supported),
            prism with { PayloadVersion = 4, Status = BackupComponentStatus.UnsupportedPayloadVersion },
            calendarState with { PayloadVersion = 3, Status = BackupComponentStatus.UnsupportedPayloadVersion },
            new("FutureModule", 1, JsonSerializer.SerializeToElement(new { x = 1 }), BackupComponentStatus.UnknownComponent)
        };
        foreach (var fixture in fixtures)
        {
            using var output = new MemoryStream();
            await V2Writer.WriteAsync(output, Guid.NewGuid(), DateTimeOffset.UtcNow,
                [_ => ValueTask.FromResult(new V2Capture(fixture.Id, fixture.PayloadVersion, V2Writer.Json(fixture.Payload), [], []))], Token);
            var verified = await new BackupContentReader(registry).ReadStableAsync(output, fixture.Id, Token);
            Ensure(Same(fixture, verified.SelectedPayload));
            Ensure(Same(engine.Validate(TestEnvelope([fixture])).Components.Single(), verified.SelectedPayload));
            if (fixture.Id == BackupComponentIds.Kalendar && fixture.Status == BackupComponentStatus.Supported)
            {
                var planner = new RestorePlanner(engine, CalendarTransfer.RestoreTargets(root));
                _ = planner.Preview(TestEnvelope([verified.SelectedPayload!]), [fixture.Id], RestoreMode.Replace);
            }
        }
        await VerifyRealPreviewAsync(engine, v1Path, v2Path, root, calendar, synapse);
        await CalendarTransaction.Run(root, v2Path);
        Console.WriteLine("PASS five production adapters, public V1 and internal V2, Prism 1–3, Calendar 1–2, CAL-R07, unknown and unsupported states");
    }

    private static async Task VerifyRealPreviewAsync(BackupEngine engine, string v1, string v2, string root, string calendar,
        string synapse)
    {
        string staging = Path.Combine(root, "Staging");
        using (var identity = WindowsIdentity.GetCurrent())
        {
            var acl = new DirectorySecurity();
            acl.SetOwner(identity.User!);
            acl.SetAccessRuleProtection(true, false);
            acl.AddAccessRule(new FileSystemAccessRule(identity.User!, FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            new DirectoryInfo(staging).Create(acl);
            string path = Path.Combine(root, "Managed");
            new DirectoryInfo(path).Create(acl);
            var owner = new AutomaticBackups(engine, path);
            var profile = Guid.NewGuid();
            var state = owner.MigrateManaged(profile, true);
            var ids = engine.Registry.DefaultSelection.Where(id => id != BackupComponentIds.XmlFeedExplorer)
                .Order(StringComparer.Ordinal).ToArray();
            var policy = new ManagedPlan(Guid.NewGuid(), 1, ManagedMode.Configuration, ids, true, 24, 10, 1L << 30,
                false, null, ids.Select(id => engine.Registry.Find(id)!.PayloadVersion).ToArray());
            owner.ConfigureManaged(profile, state.Revision, policy);
            var refused = (await owner.RunManagedAsync(profile, null, Token)).Single();
            Ensure(refused.Outcome == LocalOutcome.NeedsDecision && refused.Artifact is { Complete: false } &&
                owner.InspectManaged(profile).Plans.Single().Verified == null);
            owner.ConfigureManaged(profile, owner.InspectManaged(profile).Revision, policy with { Revision = 2, AllowIncomplete = true });
            var allowed = (await owner.RunManagedAsync(profile, null, Token)).Single();
            Ensure(allowed.Outcome == LocalOutcome.Warning && allowed.Artifact is { Payloads.Length: 4,
                Warnings: [{ Code: "calendar.layout.unreadable", TargetId: CalendarTransfer.LayoutTargetId }] } &&
                owner.InspectManaged(profile).Plans.Single().Verified != null);
            Console.WriteLine("PASS managed four adapters and CAL-R07 cadence with and without consent");
            Directory.Delete(path, true);
        }
        var (xmlPlanner, xmlTargets) = XmlFeedExplorerRestore.Component(synapse, [root]);
        var planner = new RestorePlanner(engine, CalendarTransfer.RestoreTargets(calendar).Concat(xmlTargets), [xmlPlanner]);
        string notes = CalendarTransfer.FilePath(calendar), layout = Path.Combine(calendar, "workspace.json"),
            xml = Path.Combine(synapse, "workspace.json");
        var before = new[] { Proof(notes), Proof(layout), Proof(xml) };
        using (var locked = new FileStream(layout, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            await Reject(() => Task.FromResult(planner.Preview(File.ReadAllBytes(v1), [BackupComponentIds.Kalendar], RestoreMode.Replace)));
            await Reject(async () =>
            {
                await using var denied = await planner.PreviewV2Async(v2, staging, root, [BackupComponentIds.Kalendar], RestoreMode.Replace);
            });
            string? firstConfirmation = null;
            foreach (var mode in new[] { RestoreMode.Replace, RestoreMode.Merge })
            {
                await using var plan = await planner.PreviewV2Async(v2, staging, root,
                    [BackupComponentIds.Kalendar, BackupComponentIds.XmlFeedExplorer], mode, [CalendarTransfer.LayoutTargetId]);
                Ensure(plan.Incomplete && plan.Omitted is [{ Id: CalendarTransfer.LayoutTargetId, Reason: "explicit-user-choice" }]
                    && plan.Warnings is [{ Text: V2WarningText.CalendarLayoutUnreadable }] && !plan.LegacyProjection.CanApply
                    && plan.LegacyProjection.Preview.Count == 3 && plan.LegacyProjection.Preview.All(p => p.TargetId != CalendarTransfer.LayoutTargetId)
                    && plan.LegacyProjection.IdentityMaps.ContainsKey(BackupComponentIds.XmlFeedExplorer));
                await planner.RevalidateV2Async(plan, plan.ConfirmationHash);
                if (firstConfirmation is not null)
                    await Reject(() => planner.RevalidateV2Async(plan, firstConfirmation));
                firstConfirmation = plan.ConfirmationHash;
            }
            await Reject(async () =>
            {
                await using var mandatory = await planner.PreviewV2Async(v2, staging, root, [BackupComponentIds.Kalendar], RestoreMode.Replace,
                    [CalendarTransfer.TargetId]);
            });
        }
        Ensure(new[] { Proof(notes), Proof(layout), Proof(xml) }.SequenceEqual(before));
        Console.WriteLine("PASS Calendar CAL-R07/R09 with locked workspace, V1 fail closed, real Synapse shared projection, no changes");

        static (LocalBackupIdentity Identity, string Hash) Proof(string path)
        {
            using var file = File.OpenRead(path);
            return (LocalBackupFile.Identify(file.SafeFileHandle, path), Convert.ToHexString(SHA256.HashData(file)));
        }

        static async Task Reject(Func<Task> action)
        {
            try { await action(); }
            catch (Exception error) when (error is IOException or InvalidDataException or InvalidOperationException) { return; }
            throw new Exception("Expected a refused preview.");
        }
    }

    private static bool Same(BackupComponent original, BackupComponent? actual) =>
        actual is not null && original.Id == actual.Id && original.PayloadVersion == actual.PayloadVersion &&
        original.Status == actual.Status && JsonElement.DeepEquals(original.Payload, actual.Payload);

    private static void Ensure(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException("V1/V2 compatibility assertion failed.");
    }

    private static JsonElement LegacyPrism(JsonElement payload, int version)
    {
        var root = JsonNode.Parse(payload.GetRawText())!.AsObject();
        root.Remove("assets");
        if (version == 1)
        {
            var draft = root["workspace"]!["draft"]!.AsObject();
            var operations = draft["operations"]!.AsArray();
            var trim = operations.Single(op => (string?)op!["type"] == "whiteBorderTrim")!;
            var resize = operations.Single(op => (string?)op!["type"] == "resize")!;
            var conversion = draft["conversion"]!.AsObject();
            conversion["resize"] = resize["resize"]!.DeepClone();
            var oldTrim = trim["trim"]!.DeepClone().AsObject();
            oldTrim["enabled"] = trim["enabled"]!.DeepClone();
            conversion["trim"] = oldTrim;
            draft.Remove("operations");
        }
        return JsonSerializer.SerializeToElement(root);
    }

    private static byte[] TestEnvelope(BackupComponent[] components)
    {
        byte[] body = JsonSerializer.SerializeToUtf8Bytes(new
        {
            backupId = "826c6aae-07e5-4817-b4ec-e77d18a02e37", createdUtc = "2026-12-11T00:00:00Z", kind = "manual",
            components = components.Select(c => new { id = c.Id, payloadVersion = c.PayloadVersion, payload = c.Payload })
        });
        using var output = new MemoryStream();
        using (var json = new Utf8JsonWriter(output))
        {
            json.WriteStartObject();
            json.WriteString("format", "radimhub-backup");
            json.WriteNumber("formatVersion", 1);
            json.WritePropertyName("body");
            json.WriteRawValue(body);
            json.WriteStartObject("integrity");
            json.WriteString("algorithm", "SHA-256");
            json.WriteString("bodySha256", Convert.ToHexStringLower(SHA256.HashData(body)));
            json.WriteEndObject();
            json.WriteEndObject();
        }
        return output.ToArray();
    }
}
