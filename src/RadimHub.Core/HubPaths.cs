namespace RadimHub.Core;

public sealed class HubPaths
{
    public string Root { get; }
    public string ShellDirectory => Path.Combine(Root, "Shell");
    public HubPaths(string? root = null) => Root = Path.GetFullPath(root ??
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RadimHub"));
    public string ModuleDirectory(string id) => id switch
    {
        "Rozcestnik" => Path.Combine(Root, "Modules", "Rozcestnik"),
        "ImageConverter" => Path.Combine(Root, "Modules", "ImageConverter"),
        _ when id.Length > 0 && id.All(char.IsAsciiLetterOrDigit) => Path.Combine(Root, "Modules", id),
        _ => throw new ArgumentException("Neplatné ID modulu.", nameof(id))
    };
}
