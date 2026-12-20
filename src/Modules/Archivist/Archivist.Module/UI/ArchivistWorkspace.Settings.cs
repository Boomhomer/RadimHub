using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>AR-07A: the settings of the module, see <see cref="SettingsView"/>.</summary>
internal sealed partial class ArchivistWorkspace
{
    private readonly ModuleNavigationItem _settingsItem = new("Nastavení", "\uE713") { Name = "ArchivistNavSettings" };
    private readonly SettingsView _settingsPage = new() { Visible = false };

    internal SettingsView SettingsPage => _settingsPage;

    private void BuildSettings()
    {
        _settingsItem.Click += (_, _) => _ = NavigateGuarded(Place.Settings);
        _settingsPage.Choose.Click += (_, _) => ChooseMedia();
    }

    private void ThemeSettings()
    {
        _settingsItem.ApplyTheme(ArchivistModule.Id, _look.Dark);
        _settingsPage.ApplyTheme(_look);
    }

    private void ShowSettings() => _settingsPage.Show(_store, _catalog?.Name, CheckMedia);
}
