using System.Globalization;
using RadimHub.ImageProcessing;

namespace RadimHub.Modules.ImageConverter;

/// <summary>Czech names of the geometry values (IC-C), shared by the editors, the step list and the profile summary.</summary>
internal static class GeometryText
{
    internal static string Anchor(CropAnchor anchor) => anchor switch
    {
        CropAnchor.TopLeft => "vlevo nahoře", CropAnchor.Top => "nahoře", CropAnchor.TopRight => "vpravo nahoře",
        CropAnchor.Left => "vlevo", CropAnchor.Right => "vpravo",
        CropAnchor.BottomLeft => "vlevo dole", CropAnchor.Bottom => "dole", CropAnchor.BottomRight => "vpravo dole",
        _ => "střed"
    };

    internal static string Filter(ResampleFilter filter) => filter switch
    {
        ResampleFilter.Mitchell => "Mitchell", ResampleFilter.Bicubic => "bikubický", ResampleFilter.Bilinear => "bilineární",
        ResampleFilter.NearestNeighbor => "nejbližší soused", _ => "Lanczos"
    };

    internal static string Fit(AspectFit fit) => fit switch
    {
        AspectFit.Contain => "zachovat celý obsah", AspectFit.Pad => "doplnit plátno", AspectFit.Stretch => "deformovat", _ => "oříznout"
    };

    internal static string Number(double value, CultureInfo culture) => value.ToString("0.###", culture);

    /// <summary>A resize step; the texts of the modes before IC-C are unchanged, IC-C values are appended.</summary>
    internal static string Resize(ResizeOperation step, CultureInfo culture)
    {
        var r = step.Resize;
        string text = r.Mode switch
        {
            ImageResizeMode.Cover when r.Width == r.Height => $"nejkratší strana {r.Width} px",
            ImageResizeMode.Cover => $"pokrýt {r.Width} × {r.Height} px",
            ImageResizeMode.Stretch => $"přesně {r.Width} × {r.Height} px s deformací",
            ImageResizeMode.AspectRatio => $"poměr stran {Number(step.Ratio?.Width ?? 0, culture)} : {Number(step.Ratio?.Height ?? 0, culture)}, {Fit(step.Fit)}" +
                (r.Width is { } w ? $", šířka {w} px" : r.Height is { } h ? $", výška {h} px" : ""),
            _ => ImageConverterServices.Size(r, culture)
        };
        var anchor = r.Mode == ImageResizeMode.Pad ? step.PadAnchor
            : r.Mode == ImageResizeMode.FillCrop || r.Mode == ImageResizeMode.AspectRatio && step.Fit is AspectFit.Crop or AspectFit.Pad ? r.Anchor
            : CropAnchor.Center;
        if (anchor != CropAnchor.Center) text += ", " + Anchor(anchor);
        if (step.Filter != ResampleFilter.Lanczos) text += ", filtr " + Filter(step.Filter);
        return text;
    }

    internal static string Color(RgbaColor c) => c.A == 0 ? "průhledná" : c == RgbaColor.White ? "bílá" : c == new RgbaColor(0, 0, 0) ? "černá"
        : $"#{c.R:X2}{c.G:X2}{c.B:X2}" + (c.A == 255 ? "" : $" ({Math.Round(c.A * 100 / 255.0)} % krytí)");

    private static string Unit(GeometryUnit unit) => unit == GeometryUnit.Percent ? "%" : "px";

    private static string Ratio(AspectRatio? ratio, CultureInfo culture) =>
        $"{Number(ratio?.Width ?? 0, culture)} : {Number(ratio?.Height ?? 0, culture)}";

    /// <summary>The text of an IC-C step (crop, automatic crop, canvas, border); null for other steps.</summary>
    internal static string? Step(ImageEditOperation step, CultureInfo culture) => step switch
    {
        CropOperation { Mode: CropMode.Margins } c => $"ruční ořez okrajů {N(c.Margins.Left)} / {N(c.Margins.Top)} / {N(c.Margins.Right)} / {N(c.Margins.Bottom)} {Unit(c.Unit)}",
        CropOperation { Mode: CropMode.Rectangle } c => $"ruční ořez obdélníkem od {N(c.X)}, {N(c.Y)} velikosti {N(c.Width)} × {N(c.Height)} {Unit(c.Unit)}",
        CropOperation c => $"ruční ořez na poměr {Ratio(c.Ratio, culture)}, {Anchor(c.Anchor)}",
        AutoCropOperation a => a.Mode switch
        {
            AutoCropMode.Transparent => "automatický ořez průhledných okrajů",
            AutoCropMode.ReferenceColor => $"automatický ořez okrajů barvy {Color(a.Color)}",
            _ => "automatický ořez jednobarevných okrajů"
        } + $" (tolerance {a.Tolerance}, odsazení {a.Padding} px)",
        CanvasOperation c => c.Mode switch
        {
            CanvasMode.Relative => $"plátno {Signed(c.Width)} × {Signed(c.Height)} px",
            CanvasMode.Percent => $"plátno {N(c.Width)} × {N(c.Height)} %",
            CanvasMode.AspectRatio => $"plátno na poměr {Ratio(c.Ratio, culture)}",
            _ => $"plátno {N(c.Width)} × {N(c.Height)} px"
        } + $", {Anchor(c.Anchor)}, výplň {Color(c.Fill)}" + (c.Shrink == CanvasShrink.Crop ? ", menší plátno ořízne" : ""),
        BorderOperation b => $"okraje {N(b.Edges.Left)} / {N(b.Edges.Top)} / {N(b.Edges.Right)} / {N(b.Edges.Bottom)} {Unit(b.Unit)}, výplň {Color(b.Fill)}",
        OverlayOperation o => Overlay(o, null),
        _ => null
    };

    /// <summary>An inserted graphic; <paramref name="name"/> is the library name, or null when it is not known here.</summary>
    internal static string Overlay(OverlayOperation o, string? name)
    {
        string size = o.SizeMode switch
        {
            OverlaySizeMode.Pixels => o.Width is not null && o.Height is not null ? $"do {o.Width} × {o.Height} px"
                : o.Width is not null ? $"šířka {o.Width} px" : $"výška {o.Height} px",
            OverlaySizeMode.PercentOfImage => (o.Measured == OverlayDimension.Width ? "šířka " : "výška ") + N(o.Percent) + " % " + o.Reference switch
            {
                OverlayReference.ImageHeight => "výšky obrázku",
                OverlayReference.ShorterSide => "kratší strany",
                OverlayReference.LongerSide => "delší strany",
                _ => "šířky obrázku"
            },
            OverlaySizeMode.PercentOfAsset => N(o.Percent) + " % původní velikosti",
            _ => "původní velikost"
        };
        string offset = o.OffsetX == 0 && o.OffsetY == 0 ? "" : $", odsazení {N(o.OffsetX)} / {N(o.OffsetY)} " +
            (o.OffsetUnit == GeometryUnit.Pixels ? "px" : o.OffsetReference == OverlayOffsetReference.ShorterSide ? "% kratší strany" : "%");
        return $"grafika {(name is null ? "" : "„" + name + "“ ")}{size}, {Anchor(o.Anchor)}{offset}" +
            (o.Opacity == 100 ? "" : $", krytí {o.Opacity} %") + (o.Overflow == OverlayOverflow.Clip ? ", přesah oříznout" : "");
    }

    private static string N(double value) => Number(value, CultureInfo.GetCultureInfo("cs-CZ"));
    private static string Signed(double value) => (value > 0 ? "+" : "") + N(value);
}
