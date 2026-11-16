// Adapted from Boomhomer/Rozcestnik d37e013; isolated temporary data.
using System.Text.Json;
using Rozcestnik;

internal static class GroupPreferencesRegressionTests
{
    public static void Register(Action<string, Action> run)
    {
        run("Groups: remove only orphaned preferences and retain __all", RemoveOrphans);
        run("Groups: rename by ID preserves preferences, new group gets independent defaults", RenameAndAdd);
        run("Groups: failed save preserves original bytes and live preferences", FailedSave);
        run("Groups: successful schema 4 save removes orphans without losing valid settings", SavedCleanup);
    }

    private static void Check(bool condition, string message = "Group preference assertion failed")
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void RemoveOrphans()
    {
        AppData data = AppData.CreateDefault();
        data.Normalize();
        ViewPreferences kept = data.Settings.GetGroupView(LinkGroups.AllId);
        kept.ViewMode = ItemViewMode.Condensed;
        data.Settings.GetGroupView(LinkGroups.WorkId).TileColumnCount = 5;
        data.Settings.GetGroupView("deleted").ViewMode = ItemViewMode.List;
        data.Groups.RemoveAll(group => group.Id == LinkGroups.WorkId);
        data.Settings.NormalizeGroups(data.Groups.Select(group => group.Id));
        Check(!data.Settings.GroupViews.ContainsKey("deleted"));
        Check(!data.Settings.GroupViews.ContainsKey(LinkGroups.WorkId));
        Check(ReferenceEquals(kept, data.Settings.GetGroupView(LinkGroups.AllId)));
        Check(kept.ViewMode == ItemViewMode.Condensed);
        Check(data.Settings.GroupViews.Count == data.Groups.Count + 1);
        // Stable second pass must not recreate or change any preference.
        ViewPreferences personal = data.Settings.GetGroupView(LinkGroups.PersonalId);
        data.Settings.NormalizeGroups(data.Groups.Select(group => group.Id));
        Check(ReferenceEquals(personal, data.Settings.GetGroupView(LinkGroups.PersonalId)));
    }

    private static void RenameAndAdd()
    {
        AppData data = AppData.CreateDefault();
        data.Normalize();
        ViewPreferences original = data.Settings.GetGroupView(LinkGroups.WorkId);
        original.ViewMode = ItemViewMode.Condensed;
        original.CondensedColumnCount = 4;
        original.AdditionalData = new() { ["custom"] = JsonSerializer.SerializeToElement("ponechat") };
        data.Groups.First(group => group.Id == LinkGroups.WorkId).Name = "Nový název";
        data.Groups.Add(LinkGroup.Create("Nová", GroupIconType.Folder, "new"));
        data.Settings.NormalizeGroups(data.Groups.Select(group => group.Id));
        Check(ReferenceEquals(original, data.Settings.GetGroupView(LinkGroups.WorkId)));
        Check(original.ViewMode == ItemViewMode.Condensed && original.CondensedColumnCount == 4);
        Check(original.AdditionalData["custom"].GetString() == "ponechat");
        ViewPreferences added = data.Settings.GetGroupView("new");
        Check(added.ViewMode == data.Settings.ViewMode && added.TileColumnCount == data.Settings.TileColumnCount);
        Check(!ReferenceEquals(added, original));
        added.CondensedColumnCount = 6;
        Check(original.CondensedColumnCount == 4);
    }

    private static void FailedSave()
    {
        WithStore((path, store, data, files) =>
        {
            byte[] original = File.ReadAllBytes(path);
            Dictionary<string, ViewPreferences> preferences = data.Settings.GroupViews;
            ViewPreferences work = preferences[LinkGroups.WorkId];
            data.Groups.RemoveAll(group => group.Id == LinkGroups.WorkId);
            foreach (LinkItem item in data.Links.Where(item => item.GroupId == LinkGroups.WorkId))
                item.GroupId = LinkGroups.PersonalId;
            files.Fail = true;
            Check(!store.TrySave(data, out _));
            Check(original.AsSpan().SequenceEqual(File.ReadAllBytes(path)), "Failed save changed original bytes");
            Check(ReferenceEquals(preferences, data.Settings.GroupViews) &&
                ReferenceEquals(work, data.Settings.GroupViews[LinkGroups.WorkId]),
                "Candidate normalization mutated live preferences");
            Check(work.ViewMode == ItemViewMode.Condensed && work.CondensedColumnCount == 4);
        });
    }

    private static void SavedCleanup()
    {
        WithStore((path, store, data, files) =>
        {
            data.Settings.GetGroupView("orphan");
            data.Groups.RemoveAll(group => group.Id == LinkGroups.WorkId);
            foreach (LinkItem item in data.Links.Where(item => item.GroupId == LinkGroups.WorkId))
                item.GroupId = LinkGroups.PersonalId;
            ViewPreferences all = data.Settings.GetGroupView(LinkGroups.AllId);
            all.ViewMode = ItemViewMode.List;
            Check(store.TrySave(data, out _));
            data.Settings.NormalizeGroups(data.Groups.Select(group => group.Id));
            AppData reloaded = new LinkStore(path).LoadOrCreate().Data!;
            Check(reloaded.SchemaVersion == 4);
            Check(!reloaded.Settings.GroupViews.ContainsKey("orphan") &&
                !reloaded.Settings.GroupViews.ContainsKey(LinkGroups.WorkId));
            Check(reloaded.Settings.GetGroupView(LinkGroups.AllId).ViewMode == ItemViewMode.List);
            Check(reloaded.Settings.GroupViews.Count == reloaded.Groups.Count + 1);
            Check(data.Settings.GroupViews.Keys.ToHashSet().SetEquals(reloaded.Settings.GroupViews.Keys));
        });
    }

    private static void WithStore(Action<string, LinkStore, AppData, Failure> test)
    {
        string directory = Path.Combine(Path.GetTempPath(), "Rozcestnik-group-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "links.json");
            var files = new Failure();
            var store = new LinkStore(path, files);
            AppData data = store.LoadOrCreate().Data!;
            data.Settings.GetGroupView(LinkGroups.WorkId).ViewMode = ItemViewMode.Condensed;
            data.Settings.GetGroupView(LinkGroups.WorkId).CondensedColumnCount = 4;
            Check(store.TrySave(data, out _));
            test(path, store, data, files);
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private sealed class Failure : LinkStoreFileOperations
    {
        public bool Fail;
        public override void Publish(string temporaryPath, string path, bool overwrite)
        {
            if (Fail) throw new IOException("Simulated failed group save");
            base.Publish(temporaryPath, path, overwrite);
        }
    }
}
