using RadimHub.Core;

namespace RadimHub.Shell.UI;

/// <summary>The four home layouts (RH-066 RN-03.1). The stored form is the stable ID of <see cref="HomeLayouts"/>.</summary>
public enum HomeLayoutKind { ClassicGrid, DashboardWorkspace, ApplicationDock, EditorialWorkspace }

/// <summary>Names, Czech descriptions and stable IDs of the home layouts; the single source for the Shell and Settings.</summary>
internal static class HomeLayoutCatalog
{
    internal sealed record Entry(HomeLayoutKind Kind, string Id, string Name, string Description);

    public static IReadOnlyList<Entry> All { get; } =
    [
        new(HomeLayoutKind.ClassicGrid, HomeLayouts.ClassicGrid, "Classic Grid", "Klasická adaptivní mřížka modulů."),
        new(HomeLayoutKind.DashboardWorkspace, HomeLayouts.DashboardWorkspace, "Dashboard Workspace", "Aplikační panel a pracovní přehled."),
        new(HomeLayoutKind.ApplicationDock, HomeLayouts.ApplicationDock, "Application Dock", "Dashboard s kompaktním pásem aplikací."),
        new(HomeLayoutKind.EditorialWorkspace, HomeLayouts.EditorialWorkspace, "Editorial Workspace", "Minimalistické typografické rozložení.")
    ];

    public static Entry Of(HomeLayoutKind kind) => All.Single(entry => entry.Kind == kind);

    /// <summary>The layout to show for a stored ID: missing or unknown IDs give Classic Grid.</summary>
    public static HomeLayoutKind FromId(string? id) => All.Single(entry => entry.Id == HomeLayouts.Resolve(id)).Kind;
}
