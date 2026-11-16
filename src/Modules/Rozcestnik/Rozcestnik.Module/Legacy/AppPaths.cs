namespace Rozcestnik;

internal static class AppPaths
{
    public static string DataDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Rozcestnik");

    public static string LinksFilePath { get; } =
        Path.Combine(DataDirectory, "links.json");
}
