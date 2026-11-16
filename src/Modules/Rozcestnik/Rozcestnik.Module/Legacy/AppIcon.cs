namespace Rozcestnik;

internal static class AppIcon
{
    private const string IconResourceName =
        "Rozcestnik.Resources.Rozcestnik.ico";
    private const string ImageResourceName =
        "Rozcestnik.Resources.Rozcestnik.png";

    public static Icon Create()
    {
        using Stream stream = typeof(AppIcon).Assembly
            .GetManifestResourceStream(IconResourceName)
            ?? throw new InvalidOperationException(
                $"Vložený prostředek {IconResourceName} nebyl nalezen.");
        using var resourceIcon = new Icon(stream);
        return (Icon)resourceIcon.Clone();
    }

    public static Bitmap CreateBitmap()
    {
        using Stream stream = typeof(AppIcon).Assembly
            .GetManifestResourceStream(ImageResourceName)
            ?? throw new InvalidOperationException(
                $"Vložený prostředek {ImageResourceName} nebyl nalezen.");
        using Image resourceImage = Image.FromStream(stream);
        return new Bitmap(resourceImage);
    }
}
