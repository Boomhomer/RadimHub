using RadimHub.Backup;
using RadimHub.Core;
using RadimHub.Modules.Kalendar.Data;
using RadimHub.Shell.BackupV2;
using RadimHub.XmlFeeds;

// The explicit test entry of the internal V2 composition (SPB-V2-07B-INT-1). It chooses the private parent next to the test
// build and seeds invented fixture data; everything else lives in RadimHub.Shell.BackupV2.V2Context.
internal static class Lab
{
    internal static string Output
    {
        get
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            foreach (var name in new[] { "release", "RadimHub.Tests", "bin", "build" })
            {
                if (dir.Name != name) throw new InvalidOperationException("Použijte sestavení laboratoře 07A.");
                dir = dir.Parent!;
            }
            if (dir.Name is not ("spb-v2-07a" or "spb-v2-07b-ro" or "spb-v2-07b-fix" or "spb-v2-07b-int" or "spb-v2-07b-final" or "spb-v2-07b-close" or "spb-v2-08-final" or "spb-v2-activate-release" or "spb-v2-cleanup") || dir.Parent?.Name != "artifacts" ||
                !File.Exists(Path.Combine(dir.Parent.Parent!.FullName, "tests", "RadimHub.Tests", "RadimHub.Tests.csproj")))
                throw new InvalidOperationException("Neznámé umístění laboratoře.");
            return dir.FullName;
        }
    }

    internal static V2Grant Grant => V2Grant.ForSyntheticParent(Output, fixtures: true);

    /// <summary>A new synthetic profile with invented Calendar notes, layout and one XML catalog group.</summary>
    /// <param name="fixtures">False hides the fixture-only controls (simulated lock, example inventory) of the window.</param>
    internal static V2Context Create(bool fixtures = true)
    {
        var context = V2Context.Create(fixtures ? Grant : V2Grant.ForSyntheticParent(Output));
        try
        {
            Seed(context);
            context.Check();
            return context;
        }
        catch { context.Dispose(); throw; }
    }

    private static void Seed(V2Context lab)
    {
        new FeedCatalog(lab.Xml).SaveGroup(new FeedGroup(Guid.NewGuid(), "Ukázka katalogu"));
        var day = new DateOnly(2026, 12, 12);
        Guid shared = Guid.NewGuid();
        File.WriteAllBytes(lab.Calendar, CalendarDocument.Create(
            [new(shared, 1, "Zkouška", day, day, NoteKind.Jine, new TimeSlot(540, 30), "Ukázka")],
            2, CalendarDocument.CurrentSchema).ToJson());
        File.WriteAllBytes(lab.Notes, CalendarDocument.Create(
            [new(shared, 1, "Místní úprava", day, day, NoteKind.Jine, null, null),
             new(Guid.NewGuid(), 2, "Další poznámka", day, day, NoteKind.Jine, null, null)],
            3, CalendarDocument.CurrentSchema).ToJson());
        File.WriteAllBytes(lab.Layout, CalendarLayoutStore.Encode(CalendarLayout.Default));
        // INT-6: the located Pathfinder target refuses a missing document, so both profiles carry the same invented store.
        string links = Path.Combine(lab.Source, "links.json");
        RozcestnikIntegrationTests.CreateFile(links);
        File.Copy(links, Path.Combine(lab.Target, "links.json"));
    }
}
