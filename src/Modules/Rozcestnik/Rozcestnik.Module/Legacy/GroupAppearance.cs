namespace Rozcestnik;

internal sealed record GroupIconOption(
    GroupIconType Icon,
    string DisplayName)
{
    public override string ToString()
    {
        return DisplayName;
    }
}

internal static class GroupIconCatalog
{
    public static IReadOnlyList<GroupIconOption> All { get; } =
    [
        new(GroupIconType.Work, "Aktovka"),
        new(GroupIconType.Feeds, "Signál"),
        new(GroupIconType.Tools, "Nástroje"),
        new(GroupIconType.Personal, "Hvězda"),
        new(GroupIconType.Folder, "Složka"),
        new(GroupIconType.Home, "Domov"),
        new(GroupIconType.Document, "Dokument"),
        new(GroupIconType.Code, "Kód"),
        new(GroupIconType.Globe, "Web"),
        new(GroupIconType.Mail, "E-mail"),
        new(GroupIconType.Calendar, "Kalendář"),
        new(GroupIconType.Clock, "Čas"),
        new(GroupIconType.Bookmark, "Záložka"),
        new(GroupIconType.Heart, "Srdce"),
        new(GroupIconType.Music, "Hudba"),
        new(GroupIconType.Image, "Fotografie"),
        new(GroupIconType.Video, "Video"),
        new(GroupIconType.Game, "Hry"),
        new(GroupIconType.Shopping, "Nákupy"),
        new(GroupIconType.Finance, "Finance"),
        new(GroupIconType.School, "Studium"),
        new(GroupIconType.Travel, "Cestování"),
        new(GroupIconType.Health, "Zdraví"),
        new(GroupIconType.Cloud, "Cloud"),
        new(GroupIconType.Database, "Databáze"),
        new(GroupIconType.Team, "Tým"),
        new(GroupIconType.Idea, "Nápad")
    ];

    public static UiIcon ToUiIcon(GroupIconType icon)
    {
        return icon switch
        {
            GroupIconType.Work => UiIcon.Work,
            GroupIconType.Feeds => UiIcon.Feeds,
            GroupIconType.Tools => UiIcon.Tools,
            GroupIconType.Personal => UiIcon.Personal,
            GroupIconType.Folder => UiIcon.Folder,
            GroupIconType.Home => UiIcon.Home,
            GroupIconType.Document => UiIcon.Document,
            GroupIconType.Code => UiIcon.Code,
            GroupIconType.Globe => UiIcon.Globe,
            GroupIconType.Mail => UiIcon.Mail,
            GroupIconType.Calendar => UiIcon.Calendar,
            GroupIconType.Clock => UiIcon.Clock,
            GroupIconType.Bookmark => UiIcon.Bookmark,
            GroupIconType.Heart => UiIcon.Heart,
            GroupIconType.Music => UiIcon.Music,
            GroupIconType.Image => UiIcon.Image,
            GroupIconType.Video => UiIcon.Video,
            GroupIconType.Game => UiIcon.Game,
            GroupIconType.Shopping => UiIcon.Shopping,
            GroupIconType.Finance => UiIcon.Finance,
            GroupIconType.School => UiIcon.School,
            GroupIconType.Travel => UiIcon.Travel,
            GroupIconType.Health => UiIcon.Health,
            GroupIconType.Cloud => UiIcon.Cloud,
            GroupIconType.Database => UiIcon.Database,
            GroupIconType.Team => UiIcon.Team,
            GroupIconType.Idea => UiIcon.Idea,
            _ => UiIcon.Folder
        };
    }
}
