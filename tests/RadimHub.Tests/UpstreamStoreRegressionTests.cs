using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json.Nodes;
using Rozcestnik;

internal static class UpstreamStoreRegressionTests
{
    public static void Register(Action<string, Action> Run)
    {
        Run("First launch and ordinary schema 4 round trip", FirstLaunch);
        Run("First creation collision never overwrites the competing file", CreationCollision);
        Run("Current schema load leaves original bytes unchanged", CurrentRead);
        Run("Access denied blocks writes, retry recovers", AccessDenied);
        Run("Real Windows file lock blocks writes, retry recovers", Locked);
        Run("Real Windows ACL denies reading", AclDenied);
        Run("Corrupt JSON preserves original and exact backup", Corrupt);
        Run("Corrupt backup failure preserves original and blocks saving", CorruptBackupFailure);
        Run("Ordinary publication failure preserves original and UI model", SaveFailure);
        Run("Versions 5, 6 and 100 rejected before unknown enums", FutureVersions);
        Run("Case insensitive version names are accepted", VersionCasing);
        Run("Invalid and ambiguous versions are rejected unchanged", InvalidVersions);
        Run("Malformed data is not destructively normalized", InvalidModels);
        Run("Unknown enum in supported schema never resets data", UnknownEnum);
        Run("External edits after load block saving until reload", ExternalChange);
        Run("Schema-4 UTF-8 BOM remains byte-identical", Bom);
        Run("Unknown fields survive schema-4 edit, copy and save", UnknownFields);
        Run("Saving before load and normalizing future schema are refused", Guard);
        Run("Historical schemas and aliases are refused without changing bytes", () =>
        {
            foreach (int version in new[] { 1, 2, 3 })
            {
                using var box = new Sandbox(Fixture(version));
                Refused(box, StoreLoadState.InvalidData);
            }
            foreach (string json in new[] { Fixture(4).Replace("schemaVersion", "formatVersion"),
                Fixture(4).Replace("\"schemaVersion\": 4,", "") })
            {
                using var box = new Sandbox(json);
                Refused(box, StoreLoadState.InvalidData);
            }
        });
    }
    private static void Check(bool condition, string message = "Assertion failed")
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Same(byte[] expected, string path) =>
        Check(expected.AsSpan().SequenceEqual(File.ReadAllBytes(path)), "Original bytes changed: " + path);

    private static string Fixture(int version = 4) => $$"""
        {
          "schemaVersion": {{version}},
          "settings": {
            "viewMode": "list", "sortMode": "nameDescending",
            "tileColumnCount": 4, "listColumnCount": 2, "condensedColumnCount": 3
          },
          "groups": [
            { "id": "a", "name": "Práce", "icon": "work" },
            { "id": "b", "name": "Osobní", "icon": "personal" }
          ],
          "links": [
            { "id": "one", "name": "Česká položka", "path": "calc.exe",
              "groupId": "a", "iconType": "file", "colorId": "blue" }
          ]
        }
        """;

    private static void Refused(Sandbox box, StoreLoadState expected, LinkStoreFileOperations? files = null)
    {
        byte[] original = File.ReadAllBytes(box.Path);
        var store = new LinkStore(box.Path, files);
        StoreLoadResult result = store.LoadOrCreate();
        Check(result.State == expected, $"Expected {expected}, got {result.State}: {result.WarningMessage}");
        Check(!result.CanEdit && result.Data is null, "Failure exposed editable replacement data");
        Check(!store.TrySave(AppData.CreateDefault(), out _), "Data layer allowed writing after failed load");
        Same(original, box.Path);
    }

    private static void FirstLaunch()
    {
        using var box = new Sandbox();
        var store = new LinkStore(box.Path);
        StoreLoadResult result = store.LoadOrCreate();
        Check(result.State == StoreLoadState.Created && result.CanEdit);
        AppData data = result.Data!;
        data.Links[0].Name = "Změněná položka";
        data.Settings.GetGroupView(LinkGroups.AllId).ViewMode = ItemViewMode.Condensed;
        data.Settings.GetGroupView(LinkGroups.AllId).CondensedColumnCount = 3;
        data.Settings.GetGroupView(LinkGroups.WorkId).ViewMode = ItemViewMode.List;
        Check(store.TrySave(data, out _));
        StoreLoadResult reloaded = new LinkStore(box.Path).LoadOrCreate();
        Check(reloaded.State == StoreLoadState.Loaded && reloaded.Data!.Links[0].Name == "Změněná položka");
        Check(reloaded.Data!.Settings.GetGroupView(LinkGroups.AllId).ViewMode == ItemViewMode.Condensed);
        Check(reloaded.Data.Settings.GetGroupView(LinkGroups.AllId).CondensedColumnCount == 3);
        Check(reloaded.Data.Settings.GetGroupView(LinkGroups.WorkId).ViewMode == ItemViewMode.List);
        Check(!ReferenceEquals(reloaded.Data.Settings.GetGroupView(LinkGroups.AllId),
            reloaded.Data.Settings.GetGroupView(LinkGroups.WorkId)));
        Check(store.TrySave(data, out _), "Second ordinary save failed");
    }

    private static void CreationCollision()
    {
        using var box = new Sandbox();
        byte[] competing = Encoding.UTF8.GetBytes(Fixture());
        var files = new Faults { BeforePublish = (_, path, overwrite) =>
        {
            Check(!overwrite);
            File.WriteAllBytes(path, competing);
        }};
        var store = new LinkStore(box.Path, files);
        Check(store.LoadOrCreate().State == StoreLoadState.SaveError);
        Check(!store.TrySave(AppData.CreateDefault(), out _));
        Same(competing, box.Path);
    }



    private static void CurrentRead()
    {
        using var box = new Sandbox(Fixture());
        byte[] original = File.ReadAllBytes(box.Path);
        Check(new LinkStore(box.Path).LoadOrCreate().CanEdit);
        Same(original, box.Path);
        Check(Directory.GetFiles(box.Directory).Length == 1);
    }

    private static void AccessDenied()
    {
        using var box = new Sandbox(Fixture());
        byte[] original = File.ReadAllBytes(box.Path);
        var files = new Faults { ReadError = new UnauthorizedAccessException("Simulated denied read") };
        var store = new LinkStore(box.Path, files);
        Check(store.LoadOrCreate().State == StoreLoadState.AccessError);
        Check(!store.TrySave(AppData.CreateDefault(), out _));
        Same(original, box.Path);
        files.ReadError = new IOException("Simulated I/O error");
        Check(store.LoadOrCreate().State == StoreLoadState.AccessError);
        Check(!store.TrySave(AppData.CreateDefault(), out _));
        Same(original, box.Path);
        files.ReadError = null;
        StoreLoadResult loaded = store.LoadOrCreate();
        Check(loaded.CanEdit && store.TrySave(loaded.Data!, out _));
    }

    private static void Locked()
    {
        using var box = new Sandbox(Fixture());
        byte[] original = File.ReadAllBytes(box.Path);
        var store = new LinkStore(box.Path);
        using (var locked = new FileStream(box.Path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Check(store.LoadOrCreate().State == StoreLoadState.AccessError);
            Check(!store.TrySave(AppData.CreateDefault(), out _));
        }
        Same(original, box.Path);
        Check(store.LoadOrCreate().CanEdit);
    }

    private static void AclDenied()
    {
        using var box = new Sandbox(Fixture());
        byte[] original = File.ReadAllBytes(box.Path);
        var info = new FileInfo(box.Path);
        string originalAcl = info.GetAccessControl().GetSecurityDescriptorSddlForm(AccessControlSections.Access);
        try
        {
            FileSecurity denied = info.GetAccessControl();
            denied.AddAccessRule(new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!,
                FileSystemRights.ReadData, AccessControlType.Deny));
            info.SetAccessControl(denied);
            var store = new LinkStore(box.Path);
            StoreLoadResult result = store.LoadOrCreate();
            Check(result.State == StoreLoadState.AccessError, "ACL did not prevent reading");
            Check(!store.TrySave(AppData.CreateDefault(), out _));
        }
        finally
        {
            // SetAccessControl persists only modified sections, not a freshly read descriptor.
            var restore = new FileSecurity();
            restore.SetSecurityDescriptorSddlForm(originalAcl, AccessControlSections.Access);
            info.SetAccessControl(restore);
        }
        Same(original, box.Path);
    }

    private static void Corrupt()
    {
        using var box = new Sandbox("{\"links\": [ BROKEN č");
        byte[] original = File.ReadAllBytes(box.Path);
        var store = new LinkStore(box.Path);
        StoreLoadResult result = store.LoadOrCreate();
        Check(result.State == StoreLoadState.CorruptData && !result.CanEdit);
        Check(!store.TrySave(AppData.CreateDefault(), out _));
        Same(original, box.Path);
        Same(original, result.BackupPath!);
        File.WriteAllText(box.Path, Fixture(), new UTF8Encoding(false));
        Check(store.LoadOrCreate().CanEdit);
    }

    private static void CorruptBackupFailure()
    {
        using var box = new Sandbox("{broken");
        Refused(box, StoreLoadState.BackupError, new Faults { FailBackup = true });
    }



    private static void SaveFailure()
    {
        using var box = new Sandbox(Fixture());
        byte[] original = File.ReadAllBytes(box.Path);
        var files = new Faults();
        var store = new LinkStore(box.Path, files);
        AppData data = store.LoadOrCreate().Data!;
        data.Links[0].Name = "  změna  ";
        data.Settings.GroupViews.Clear();
        files.FailPublish = true;
        Check(!store.TrySave(data, out _));
        Same(original, box.Path);
        Check(data.Links[0].Name == "  změna  " && data.Settings.GroupViews.Count == 0,
            "Failed save mutated caller model");
        Check(Directory.GetFiles(box.Directory, "*.tmp").Length == 0);
        files.FailPublish = false;
        Check(store.TrySave(data, out _));
    }

    private static void FutureVersions()
    {
        foreach (int version in new[] { 5, 6, 100 })
        foreach (string property in new[] { "schemaVersion", "SchemaVersion", "FORMATVERSION" })
        {
            using var box = new Sandbox(Fixture(version).Replace("schemaVersion", property)
                .Replace("\"viewMode\": \"list\"", "\"viewMode\": \"futureView\""));
            Refused(box, StoreLoadState.UnsupportedSchema);
            Check(Directory.GetFiles(box.Directory).Length == 1);
        }
    }

    private static void VersionCasing()
    {
        using var box = new Sandbox(Fixture().Replace("schemaVersion", "SCHEMAVERSION"));
        byte[] original = File.ReadAllBytes(box.Path);
        Check(new LinkStore(box.Path).LoadOrCreate().State == StoreLoadState.Loaded);
        Same(original, box.Path);
    }

    private static void InvalidVersions()
    {
        foreach (string value in new[] { "\"4\"", "null", "true", "{}", "[]", "4.5", "-1", "0", "999999999999" })
        {
            using var box = new Sandbox(Fixture().Replace("\"schemaVersion\": 4", "\"schemaVersion\": " + value));
            Refused(box, StoreLoadState.InvalidData);
        }
        foreach (string property in new[] { "schema_version", "schemaVer", "version" })
        {
            using var box = new Sandbox(Fixture().Replace("schemaVersion", property));
            Refused(box, StoreLoadState.InvalidData);
            using var ambiguous = new Sandbox(Fixture().Replace("\"schemaVersion\": 4,",
                "\"schemaVersion\": 4,\"" + property + "\": 5,"));
            Refused(ambiguous, StoreLoadState.InvalidData);
        }
        foreach (string extra in new[] { "\"formatVersion\": 3,", "\"SchemaVersion\": 4,", "\"schemaVersion\": 5," })
        {
            using var box = new Sandbox(Fixture().Replace("\"schemaVersion\": 4,", "\"schemaVersion\": 4," + extra));
            Refused(box, StoreLoadState.InvalidData);
        }
        using var same = new Sandbox(Fixture().Replace("\"schemaVersion\": 4,", "\"schemaVersion\": 4,\"formatVersion\": 4,"));
        Refused(same, StoreLoadState.InvalidData);
    }

    private static void InvalidModels()
    {
        foreach (string json in new[]
        {
            "{}", "[]", "null", "{\"schemaVersion\":4}", "{\"schemaVersion\":4,\"links\":null}",
            Fixture().Replace("\"name\": \"Česká položka\"", "\"name\": \"\""),
            Fixture().Replace("\"groupId\": \"a\"", "\"groupId\": \"missing\""),
            Fixture().Replace("\"id\": \"b\"", "\"id\": \"a\""),
            Fixture().Replace("\"id\": \"b\"", "\"id\": \"__all\""),
            Fixture().Replace("\"settings\": {", "\"settings\": {\"groupViews\":null,"),
            Fixture().Replace("\"viewMode\": \"list\"", "\"viewMode\": \"list\",\"ViewMode\": \"tiles\"")
        })
        {
            using var box = new Sandbox(json);
            Refused(box, StoreLoadState.InvalidData);
        }
    }

    private static void UnknownEnum()
    {
        using var box = new Sandbox(Fixture().Replace("\"viewMode\": \"list\"", "\"viewMode\": \"futureView\""));
        Refused(box, StoreLoadState.InvalidData);
        Check(Directory.GetFiles(box.Directory).Length == 1);
    }

    private static void ExternalChange()
    {
        using var box = new Sandbox(Fixture());
        var store = new LinkStore(box.Path);
        AppData data = store.LoadOrCreate().Data!;
        byte[] replacement = Encoding.UTF8.GetBytes(Fixture(5));
        File.WriteAllBytes(box.Path, replacement);
        Check(!store.TrySave(data, out string? error));
        Check(error!.Contains("Ukončete a znovu spusťte aplikaci"));
        Same(replacement, box.Path);
        Check(!store.TrySave(data, out error));
        Check(error!.Contains("Ukončete a znovu spusťte aplikaci"));
        Check(store.LoadOrCreate().State == StoreLoadState.UnsupportedSchema);
        Check(!store.TrySave(data, out _));
        Same(replacement, box.Path);
    }

    private static void Bom()
    {
        using var box = new Sandbox();
        byte[] original = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes(Fixture(4))).ToArray();
        File.WriteAllBytes(box.Path, original);
        StoreLoadResult result = new LinkStore(box.Path).LoadOrCreate();
        Check(result.State == StoreLoadState.Loaded);
        Same(original, box.Path);
    }

    private static void UnknownFields()
    {
        JsonObject root = JsonNode.Parse(Fixture(4))!.AsObject();
        root["extraRoot"] = new JsonObject { ["číslo"] = 7 };
        root["appVersion"] = "1.8.0";
        root["exportVersion"] = "2026-11";
        root["settings"]!["extraSettings"] = "zachovat";
        root["settings"]!["groupViews"] = new JsonObject
        {
            ["a"] = new JsonObject { ["viewMode"] = "condensed", ["extraView"] = true }
        };
        root["groups"]![0]!["extraGroup"] = 9;
        root["links"]![0]!["extraLink"] = "obsah";
        using var box = new Sandbox(root.ToJsonString());
        var store = new LinkStore(box.Path);
        StoreLoadResult loaded = store.LoadOrCreate();
        Check(loaded.CanEdit, loaded.WarningMessage ?? "");
        AppData data = loaded.Data!;
        data.Groups[0] = data.Groups[0].CreateCopy();
        data.Links[0] = data.Links[0].CreateEditedCopy("Nový název", "calc.exe", "a", ItemIconType.File, "blue");
        data.Settings.GroupViews["a"] = data.Settings.GetGroupView("a").CreateCopy();
        Check(store.TrySave(data, out _));
        JsonNode saved = JsonNode.Parse(File.ReadAllText(box.Path))!;
        Check(saved["extraRoot"]!["číslo"]!.GetValue<int>() == 7);
        Check(saved["appVersion"]!.GetValue<string>() == "1.8.0");
        Check(saved["exportVersion"]!.GetValue<string>() == "2026-11");
        Check(saved["settings"]!["extraSettings"]!.GetValue<string>() == "zachovat");
        Check(saved["settings"]!["groupViews"]!["a"]!["extraView"]!.GetValue<bool>());
        Check(saved["groups"]![0]!["extraGroup"]!.GetValue<int>() == 9);
        Check(saved["links"]![0]!["extraLink"]!.GetValue<string>() == "obsah");
        // Current schema must also accept and preserve metadata, in either property order.
        foreach (bool metadataFirst in new[] { false, true })
        {
            string json = metadataFirst
                ? Fixture().Insert(Fixture().IndexOf('{') + 1, "\"appVersion\":\"1.8.0\",")
                : Fixture().Replace("\"schemaVersion\": 4,", "\"schemaVersion\": 4,\"appVersion\":\"1.8.0\",");
            using var current = new Sandbox(json);
            byte[] original = File.ReadAllBytes(current.Path);
            var currentStore = new LinkStore(current.Path);
            StoreLoadResult result = currentStore.LoadOrCreate();
            Check(result.State == StoreLoadState.Loaded, result.WarningMessage ?? "");
            Same(original, current.Path);
            Check(currentStore.TrySave(result.Data!, out _));
            Check(JsonNode.Parse(File.ReadAllText(current.Path))!["appVersion"]!.GetValue<string>() == "1.8.0");
        }
    }

    private static void Guard()
    {
        using var box = new Sandbox(Fixture());
        byte[] original = File.ReadAllBytes(box.Path);
        var store = new LinkStore(box.Path);
        Check(!store.TrySave(AppData.CreateDefault(), out _));
        var future = new AppData { SchemaVersion = 5 };
        try { future.Normalize(); throw new Exception("Future normalization allowed"); }
        catch (InvalidDataException) { }
        Check(future.SchemaVersion == 5);
        AppData data = store.LoadOrCreate().Data!;
        data.SchemaVersion = 5;
        Check(!store.TrySave(data, out _));
        Same(original, box.Path);
    }

    private sealed class Sandbox : IDisposable
    {
        public string Directory { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(),
            "Rozcestnik-regression-" + Guid.NewGuid().ToString("N"));
        public string Path => System.IO.Path.Combine(Directory, "links.json");
        public Sandbox(string? json = null)
        {
            System.IO.Directory.CreateDirectory(Directory);
            if (json is not null) File.WriteAllText(Path, json, new UTF8Encoding(false));
        }
        public void Dispose() => System.IO.Directory.Delete(Directory, recursive: true);
    }

    private sealed class Faults : LinkStoreFileOperations
    {
        public Exception? ReadError;
        public bool FailBackup;
        public bool FailPublish;
        public int PublishCount;
        public Action<string, string, bool>? BeforePublish;
        public override Stream OpenRead(string path)
        {
            if (ReadError is not null) throw ReadError;
            return base.OpenRead(path);
        }
        public override void WriteBackup(string path, byte[] content)
        {
            if (FailBackup) throw new UnauthorizedAccessException("Simulated backup failure");
            base.WriteBackup(path, content);
        }
        public override void Publish(string temporaryPath, string path, bool overwrite)
        {
            PublishCount++;
            BeforePublish?.Invoke(temporaryPath, path, overwrite);
            if (FailPublish) throw new IOException("Simulated failure after writing and flushing temporary file");
            base.Publish(temporaryPath, path, overwrite);
        }
    }
}
