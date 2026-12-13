using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using BackupV2;
using RadimHub.Backup;
using RadimHub.Core;
using RadimHub.Integration;
using RadimHub.Modules.ImageConverter;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Modules.Rozcestnik;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.Restore;
using static BackupV2.Container;

namespace BackupV2.Compatibility;

internal static class Program
{
    private static readonly CancellationToken Token = CancellationToken.None;

    public static async Task Main()
    {
        string root = Path.GetFullPath("artifacts/spb-v2-02");
        OwnedStage.RejectReparseAncestors(Path.GetDirectoryName(root)!);
        Directory.CreateDirectory(root);
        using var sandbox = new OwnedStage(root);
        using var calendar = new OwnedStage(root);
        using var synapse = new OwnedStage(root);
        using (var settings = calendar.Create("workspace.json"))
            settings.Write("broken synthetic preferences"u8);
        using (var workspace = synapse.Create("workspace.json"))
            workspace.Write("""{"schemaVersion":2,"section":"Overview","group":null,"search":null,"layout":null}"""u8);
        using (var notes = calendar.Create("calendar.json"))
        {
            var day = new DateOnly(2026, 12, 11);
            notes.Write(CalendarDocument.Create(
                [new(Guid.Parse("ddfed1ee-a67c-4c12-ae26-ac92ba076f96"), 1, "Syntetická událost", day, day,
                    NoteKind.Jine, new TimeSlot(540, 30), "Podrobnost")], 2, CalendarDocument.CurrentSchema).ToJson());
        }

        var engine = new BackupEngine(new BackupRegistry([
            ShellTransfer.Backup(new HubPaths(sandbox.DirectoryPath)),
            RozcestnikTransfer.Backup(Path.Combine(sandbox.DirectoryPath, "links.json")),
            ImageConverterTransfer.Backup(sandbox.DirectoryPath),
            XmlFeedExplorerBackup.Create(synapse.DirectoryPath),
            CalendarTransfer.Backup(calendar.DirectoryPath)]));
        // A V1 file with a V2 extension is produced by the real engine.
        string exported = Path.Combine(sandbox.DirectoryPath, "actual.rhbackup");
        await engine.ExportManualAsync(exported, cancellationToken: Token);
        using (var handle = File.OpenRead(exported))
            sandbox.TrackPublishedFile("actual.rhbackup", WindowsHandle.Inspect(handle.SafeFileHandle, exported));
        var v1 = Route(exported) == Format.V1 ? engine.ValidateFile(exported) : throw new InvalidDataException("V1 detection.");
        Require(v1.Components.Count == 5 && v1.Components.All(c => c.Status == BackupComponentStatus.Supported),
            "Actual adapters did not export all components.");

        var calendarState = v1.Components.Single(c => c.Id == BackupComponentIds.Kalendar);
        var calendarPayload = CalendarTransfer.Decode(calendarState.PayloadVersion, calendarState.Payload);
        Require(calendarPayload.Layout?.State == "unreadable" && calendarPayload.Notes.Single().Start == "09:00",
            "Actual Calendar capture did not report unreadable layout.");
        Warning[] warnings = [new(calendarState.Id, "calendar.layout.unreadable", CalendarTransfer.LayoutTargetId),
            new(calendarState.Id, "calendar.future-code")];

        await RoundTripAsync(v1.Components.ToArray(), warnings, engine, sandbox, "actual.json");

        var prism = v1.Components.Single(c => c.Id == BackupComponentIds.ImageConverter);
        BackupComponent[] histories =
        [
            prism with { PayloadVersion = 2, Payload = LegacyPrism(prism.Payload, 2) },
            prism with { PayloadVersion = 1, Payload = LegacyPrism(prism.Payload, 1) },
            new(BackupComponentIds.Kalendar, 1, JsonSerializer.SerializeToElement(new
            {
                nextSequence = 2,
                notes = new[] { new { id = "32fd25bc-0099-4aea-903d-d248e37d8406", sequence = 1, text = "Syntetická poznámka",
                    from = "2026-12-11", to = "2026-12-11", kind = "jine" } }
            }), BackupComponentStatus.Supported)
        ];
        for (int i = 0; i < histories.Length; i++)
            await RoundTripAsync([histories[i]], [], engine, sandbox, $"historical{i}.json");

        await RoundTripAsync([
            prism with { PayloadVersion = 4, Status = BackupComponentStatus.UnsupportedPayloadVersion },
            calendarState with { PayloadVersion = 3, Status = BackupComponentStatus.UnsupportedPayloadVersion },
            new("FutureModule", 1, JsonSerializer.SerializeToElement(new { x = 1 }), BackupComponentStatus.UnknownComponent)
        ], [], engine, sandbox, "unsupported.json");

        byte[] upgradedCalendar = Encoding.UTF8.GetBytes(CalendarTransfer.Upgrade(1, histories[2].Payload).GetRawText());
        var wrongUpgrade = histories[2] with { Payload = JsonSerializer.Deserialize<JsonElement>(upgradedCalendar) };
        ExpectRejected(() => engine.Validate(TestEnvelope([wrongUpgrade])), "Repeated Calendar upgrade");

        await using (var unknown = sandbox.Create("unknown.rhbackup"))
            unknown.Write("unknown content"u8);
        ExpectRejected(() => Route(Path.Combine(sandbox.DirectoryPath, "unknown.rhbackup")), "Unknown format");
        await VerifyBrokenFormatAsync(sandbox, engine, "truncated.zip", "PK\x03\x04"u8.ToArray(), Format.V2);
        await VerifyBrokenFormatAsync(sandbox, engine, "truncated.json", "{"u8.ToArray(), Format.V1);
        byte[] unsupportedEnvelope = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(TestEnvelope([calendarState]))
            .Replace("\"formatVersion\":1", "\"formatVersion\":42", StringComparison.Ordinal));
        await VerifyBrokenFormatAsync(sandbox, engine, "v1future.json", unsupportedEnvelope, Format.V1);
        Console.WriteLine("PASS 5 actual adapters, Prism 1–3, Calendar 1–2 and warnings, unknown/unsupported, content routing without retry");
    }

    private static async Task RoundTripAsync(BackupComponent[] original, Warning[] warnings, BackupEngine engine,
        OwnedStage sandbox, string name)
    {
        var old = engine.Validate(TestEnvelope(original));
        CaptureComponent[] capture = original.Select(component =>
        {
            byte[] data = Encoding.UTF8.GetBytes(component.Payload.GetRawText());
            return new CaptureComponent(component.Id, component.PayloadVersion, new(data.Length, () => new MemoryStream(data), true), []);
        }).ToArray();
        using (var output = sandbox.Create(name))
            await WriteAsync(output, capture, warnings, Token);
        string path = Path.Combine(sandbox.DirectoryPath, name);
        Require(Route(path) == Format.V2, "V2 detection depended on its filename.");
        await using var container = File.OpenRead(path);
        Dictionary<string, MemoryStream> contents = new(StringComparer.Ordinal);
        var verified = await VerifyAsync(container, Budgets.Qualification, entry =>
        {
            var stream = new MemoryStream();
            contents.Add(entry.Name, stream);
            return stream;
        }, Token);
        var imported = verified.Components.Select(component => new BackupComponent(component.Id, component.PayloadVersion,
            JsonSerializer.Deserialize<JsonElement>(contents[component.Payload].ToArray()), default)).ToArray();
        // Test harness only: route the recovered raw payload through the public V1 validator and real domain adapters.
        var validated = engine.Validate(TestEnvelope(imported));
        Require(old.Components.SequenceEqual(validated.Components, new ComponentContentComparer()) &&
            original.Select(c => c.Status).SequenceEqual(validated.Components.Select(c => c.Status)), "Domain semantics changed.");
        Require(warnings.SequenceEqual(verified.Warnings), "Structured warnings changed in capture/preview handoff.");
        if (imported.Any(c => c.Id == BackupComponentIds.Kalendar) &&
            validated.Components.Any(c => c.Id == BackupComponentIds.Kalendar && c.Status == BackupComponentStatus.Supported))
        {
            var planner = new RestorePlanner(engine, CalendarTransfer.RestoreTargets(sandbox.DirectoryPath));
            _ = planner.Preview(TestEnvelope(imported), [BackupComponentIds.Kalendar], RestoreMode.Replace);
        }
        if (warnings.Length != 0)
        {
            var localized = verified.Warnings.Select(w => w.Code == "calendar.layout.unreadable"
                ? "Preference rozložení se nepodařilo zahrnout." : "Komponenta hlásí neúplný export.").ToArray();
            Require(localized.Distinct().Count() == 2 && verified.Warnings[1].TargetId is null,
                "Known and fallback warnings must be distinct.");
        }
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

    private enum Format { V1, V2 }

    private static Format Route(string path)
    {
        using var stream = File.OpenRead(path);
        Span<byte> prefix = stackalloc byte[4];
        int read = stream.ReadAtLeast(prefix, prefix.Length, throwOnEndOfStream: false);
        if (read == 4 && prefix.SequenceEqual("PK\x03\x04"u8))
            return Format.V2;
        stream.Position = read >= 3 && prefix[..3].SequenceEqual(new byte[] { 0xef, 0xbb, 0xbf }) ? 3 : 0;
        for (int next; (next = stream.ReadByte()) != -1 && stream.Position <= BackupLimits.DocumentBytes;)
        {
            if (next == '{')
                return Format.V1;
            if (next is not (' ' or '\t' or '\n' or '\r'))
                break;
        }
        throw new InvalidDataException("Unknown backup format.");
    }

    private static async Task VerifyBrokenFormatAsync(OwnedStage stage, BackupEngine engine, string name, byte[] bytes, Format expected)
    {
        await using (var fixture = stage.Create(name))
            await fixture.WriteAsync(bytes);
        string path = Path.Combine(stage.DirectoryPath, name);
        Require(Route(path) == expected, "The fixture selected the wrong parser.");
        try
        {
            if (expected == Format.V1)
                engine.ValidateFile(path);
            else
            {
                using var input = File.OpenRead(path);
                await VerifyAsync(input, Budgets.Qualification, null, Token);
            }
        }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException("The selected parser did not refuse its invalid fixture.");
    }

    private static void ExpectRejected(Action action, string scenario)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new InvalidOperationException(scenario);
    }

    private sealed class ComponentContentComparer : IEqualityComparer<BackupComponent>
    {
        public bool Equals(BackupComponent? a, BackupComponent? b) => a is not null && b is not null && a.Id == b.Id
            && a.PayloadVersion == b.PayloadVersion && a.Status == b.Status && JsonElement.DeepEquals(a.Payload, b.Payload);
        public int GetHashCode(BackupComponent item) => HashCode.Combine(item.Id, item.PayloadVersion, item.Status);
    }
}
