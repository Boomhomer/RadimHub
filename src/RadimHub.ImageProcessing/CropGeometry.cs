namespace RadimHub.ImageProcessing;

/// <summary>A cut-out in whole pixels of the input of a crop step.</summary>
public readonly record struct ImageCropArea(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;
}

/// <summary>
/// The manual crop in pixels of its input (IC-E2): the area the engine cuts for a crop and, the other way round, the
/// values of a crop of the same mode and unit that cut exactly a given area. Both use the validation and the rounding of
/// the conversion, so a graphic editor never keeps a second geometry. Percentages get the fewest decimals (2 to 6) that
/// reproduce every pixel with the rounding of the engine; ratio crops are placed by their anchor and have no free area.
/// </summary>
public static class CropGeometry
{
    private const int MinPlaces = 2, MaxPlaces = 6;

    /// <summary>The area the conversion cuts from an input of <paramref name="width"/> × <paramref name="height"/>, or null with the reason.</summary>
    public static ImageCropArea? Area(CropOperation crop, int width, int height, out ImageProcessingError? problem)
    {
        ArgumentNullException.ThrowIfNull(crop);
        problem = null;
        try
        {
            Validation.Require(width >= 1 && height >= 1, ImageErrorCode.InvalidOptions, "Rozměry vstupu ořezu musí být kladné.");
            crop.Validate();
            var (x, y, w, h) = crop.Area(width, height);
            return new(x, y, w, h);
        }
        catch (Exception e) when (ImageProcessor.Handleable(e)) { problem = ImageProcessor.Map(e); return null; }
    }

    /// <summary>
    /// The crop with its mode, unit, identity and state, cutting exactly <paramref name="area"/>; null for a ratio crop or an
    /// area outside the input.
    /// </summary>
    public static CropOperation? FromArea(CropOperation crop, ImageCropArea area, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(crop);
        if (crop.Mode is not (CropMode.Margins or CropMode.Rectangle) || !Enum.IsDefined(crop.Unit) || width < 1 || height < 1 ||
            area.X < 0 || area.Y < 0 || area.Width < 1 || area.Height < 1 || area.Right > width || area.Bottom > height)
            return null;
        if (crop.Unit == GeometryUnit.Pixels) return Checked(Build(crop, area, width, height, 0), area, width, height);
        for (int places = MinPlaces; places <= MaxPlaces; places++)
            if (Checked(Build(crop, area, width, height, places), area, width, height) is { } found) return found;
        return null;
    }

    private static CropOperation? Build(CropOperation crop, ImageCropArea area, int width, int height, int places)
    {
        bool percent = crop.Unit == GeometryUnit.Percent;
        double? Value(int pixels, int size) => percent ? Percent(pixels, size, places) : pixels;
        if (crop.Mode == CropMode.Margins)
        {
            if (Value(area.X, width) is not { } left || Value(area.Y, height) is not { } top ||
                Value(width - area.Right, width) is not { } right || Value(height - area.Bottom, height) is not { } bottom) return null;
            return crop with { Margins = new(left, top, right, bottom), X = 0, Y = 0, Width = 0, Height = 0, Ratio = null, Anchor = CropAnchor.Center };
        }
        if (Value(area.X, width) is not { } x || Value(area.Y, height) is not { } y ||
            Value(area.Width, width) is not { } w || Value(area.Height, height) is not { } h) return null;
        return crop with { Margins = default, X = x, Y = y, Width = w, Height = h, Ratio = null, Anchor = CropAnchor.Center };
    }

    /// <summary>A percentage of <paramref name="places"/> decimals that the engine rounds back to <paramref name="pixels"/>.</summary>
    private static double? Percent(int pixels, int size, int places)
    {
        decimal exact = pixels * 100m / size;
        decimal rounded = Math.Round(exact, places, MidpointRounding.AwayFromZero);
        decimal step = 1m / (decimal)Math.Pow(10, places);
        foreach (var candidate in new[] { rounded, rounded - step, rounded + step })
            if (candidate is >= 0 and <= 100 && ImageGeometry.Pixels((double)candidate, size, GeometryUnit.Percent) == pixels) return (double)candidate;
        return null;
    }

    /// <summary>The candidate only when it passes the validation of the conversion and cuts exactly the area.</summary>
    private static CropOperation? Checked(CropOperation? candidate, ImageCropArea area, int width, int height) =>
        candidate is not null && Area(candidate, width, height, out _) == area ? candidate : null;
}
