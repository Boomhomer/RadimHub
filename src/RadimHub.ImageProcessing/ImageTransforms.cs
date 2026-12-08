using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using ImageMagick;

namespace RadimHub.ImageProcessing;

internal static class ImageTransforms
{
    internal static MagickColor Color(RgbaColor color) => new(color.R, color.G, color.B, color.A);

    /// <summary>
    /// Composes a graphic asset over the image (IC-D): own native copy of the asset, resampled only when its size changes,
    /// alpha multiplied by the opacity, <see cref="CompositeOperator.Over"/> at the computed position. The canvas never
    /// changes; a graphic reaching outside the image fails unless clipping was chosen explicitly.
    /// </summary>
    /// <returns>False when a clipped graphic lies entirely outside the image, so nothing of it is visible.</returns>
    internal static bool Overlay(MagickImage image, OverlayOperation step, ImageAsset asset, ImageProcessingLimits limits, CancellationToken token)
    {
        int width = (int)image.Width, height = (int)image.Height;
        var (w, h) = step.Size(width, height, asset.Width, asset.Height, limits);
        var (x, y) = step.Position(width, height, w, h);
        Validation.Require(step.Overflow == OverlayOverflow.Clip || x >= 0 && y >= 0 && (long)x + w <= width && (long)y + h <= height,
            ImageErrorCode.InvalidOptions,
            $"Vkládaná grafika {w} × {h} px na pozici {x}, {y} přesahuje obrázek {width} × {height} px; zmenšete ji, upravte odsazení nebo zvolte oříznutí přesahu.");
        if (x >= width || y >= height || (long)x + w <= 0 || (long)y + h <= 0) return false;
        if (step.Opacity == 0) return true;
        token.ThrowIfCancellationRequested();
        using var graphic = asset.CreateImage();
        if (w != asset.Width || h != asset.Height)
        {
            graphic.FilterType = ImageGeometry.Filter(step.Filter);
            graphic.Resize(new MagickGeometry((uint)w, (uint)h) { IgnoreAspectRatio = true });
            token.ThrowIfCancellationRequested();
        }
        if (step.Opacity < 100)
        {
            if (!graphic.HasAlpha) graphic.Alpha(AlphaAction.Opaque);
            graphic.Evaluate(Channels.Alpha, EvaluateOperator.Multiply, step.Opacity / 100.0);
        }
        image.Composite(graphic, x, y, CompositeOperator.Over);
        token.ThrowIfCancellationRequested();
        return true;
    }

    internal static void NormalizeColors(MagickImage image, ImageProcessingLimits limits)
    {
        var profile = image.GetColorProfile();
        if (profile is not null)
        {
            Validation.Require(profile.ToByteArray().Length <= limits.MaxProfileBytes, ImageErrorCode.ResourceLimit, "ICC profil překračuje limit.");
            image.RenderingIntent = RenderingIntent.Relative;
            Validation.Require(image.TransformColorSpace(ColorProfiles.SRGB), ImageErrorCode.UnsupportedColorSpace, "ICC transformaci do sRGB nelze provést.");
        }
        else
        {
            Validation.Require(image.ColorSpace != ColorSpace.CMYK, ImageErrorCode.MissingColorProfile,
                "CMYK JPEG nemá ICC profil; bezpečný převod barev nelze určit.");
            Validation.Require(image.ColorSpace is ColorSpace.sRGB or ColorSpace.RGB or ColorSpace.Gray or ColorSpace.LinearGray,
                ImageErrorCode.UnsupportedColorSpace, "Nepodporovaný barevný prostor bez ICC profilu.");
            // For unprofiled sRGB/Gray, sRGB is the documented assumption. The
            // ColorSpace setter transforms linear RGB/Gray rather than attaching a tag.
            if (image.ColorSpace != ColorSpace.sRGB) image.ColorSpace = ColorSpace.sRGB;
            image.SetProfile(ColorProfiles.SRGB);
        }
        image.ColorType = image.HasAlpha ? ColorType.TrueColorAlpha : ColorType.TrueColor;
        // A neutral raster may keep Magick's Gray marker until true-color channels are materialized.
        if (image.ColorSpace is ColorSpace.Gray or ColorSpace.LinearGray) image.ColorSpace = ColorSpace.sRGB;
        Validation.Require(image.ColorSpace == ColorSpace.sRGB, ImageErrorCode.UnsupportedColorSpace, "Výsledný barevný prostor není sRGB.");
    }

    internal static void Trim(MagickImage image, WhiteBorderTrimOptions options, CancellationToken token)
    {
        if (!options.Enabled) return;
        // Ignore hidden RGB under fully transparent pixels and preserve translucent content.
        if (Bounds(image, new WhiteBorder(options.Threshold), token) is { } bounds) CropTo(image, bounds, options.Padding, token);
        // Without visible content the canvas is preserved.
    }

    /// <summary>
    /// Automatic crop of uniform borders. Returns false when the whole image is border; the image then stays unchanged.
    /// </summary>
    internal static bool AutoCrop(MagickImage image, AutoCropOperation operation, CancellationToken token)
    {
        var bounds = operation.Mode switch
        {
            AutoCropMode.Transparent => Bounds(image, new TransparentBorder(operation.Tolerance), token),
            AutoCropMode.ReferenceColor => Bounds(image, new ColorBorder(operation.Color, operation.Tolerance), token),
            _ => Bounds(image, new ColorBorder(Corner(image), operation.Tolerance), token),
        };
        if (bounds is null) return false;
        CropTo(image, bounds.Value, operation.Padding, token);
        return true;
    }

    private static RgbaColor Corner(MagickImage image)
    {
        using var pixels = image.GetPixelsUnsafe();
        var color = pixels.GetPixel(0, 0).ToColor()!;
        return new(color.R, color.G, color.B, image.HasAlpha ? color.A : byte.MaxValue);
    }

    /// <summary>Bounding box (left, top, right, bottom) of the pixels that are not border; null when every pixel is border.</summary>
    private static (int Left, int Top, int Right, int Bottom)? Bounds<T>(MagickImage image, T test, CancellationToken token) where T : struct, IBorderTest
    {
        int width = (int)image.Width, height = (int)image.Height;
        int left = width, right = -1, top = height, bottom = -1;
        using (var pixels = image.GetPixelsUnsafe())
        {
            int channels = (int)image.ChannelCount;
            int red = (int)(pixels.GetChannelIndex(PixelChannel.Red) ?? 0);
            int green = (int)(pixels.GetChannelIndex(PixelChannel.Green) ?? (uint)red);
            int blue = (int)(pixels.GetChannelIndex(PixelChannel.Blue) ?? (uint)red);
            int? alpha = (int?)pixels.GetChannelIndex(PixelChannel.Alpha);
            for (int y = 0; y < height; y++)
            {
                token.ThrowIfCancellationRequested();
                ReadOnlySpan<byte> row = pixels.GetReadOnlyArea(0, y, image.Width, 1);
                for (int x = 0; x < width; x++)
                {
                    int offset = x * channels;
                    byte opacity = alpha.HasValue ? row[offset + alpha.Value] : byte.MaxValue;
                    if (test.IsBorder(row[offset + red], row[offset + green], row[offset + blue], opacity)) continue;
                    left = Math.Min(left, x); right = Math.Max(right, x); top = Math.Min(top, y); bottom = y;
                }
            }
        }
        return right < left ? null : (left, top, right, bottom);
    }

    /// <summary>Crops to the bounds widened by <paramref name="padding"/>, limited by the image; nothing happens for the whole image.</summary>
    private static void CropTo(MagickImage image, (int Left, int Top, int Right, int Bottom) bounds, int padding, CancellationToken token)
    {
        int width = (int)image.Width, height = (int)image.Height;
        int left = Math.Max(0, bounds.Left - padding), top = Math.Max(0, bounds.Top - padding);
        int right = Math.Min(width - 1, bounds.Right + padding), bottom = Math.Min(height - 1, bounds.Bottom + padding);
        if (left == 0 && top == 0 && right == width - 1 && bottom == height - 1) return;
        image.Crop(new MagickGeometry(left, top, (uint)(right - left + 1), (uint)(bottom - top + 1)));
        image.ResetPage(); token.ThrowIfCancellationRequested();
    }

    /// <summary>Cuts out an area that lies inside the image (checked by the caller).</summary>
    internal static void Cut(MagickImage image, (int X, int Y, int Width, int Height) area, CancellationToken token)
    {
        if (area.X == 0 && area.Y == 0 && area.Width == image.Width && area.Height == image.Height) return;
        image.Crop(new MagickGeometry(area.X, area.Y, (uint)area.Width, (uint)area.Height));
        image.ResetPage(); token.ThrowIfCancellationRequested();
    }

    internal static (int Width, int Height) ScaledSize(int width, int height, ImageResizeOptions options, ImageProcessingLimits limits)
    {
        if (options.Mode == ImageResizeMode.Stretch)
        {
            // Explicit distortion: the box is the result; enlarging either axis needs the explicit upscale permission.
            Validation.Require(options.AllowUpscale || options.Width!.Value <= width && options.Height!.Value <= height,
                ImageErrorCode.InvalidOptions, "Zadané přesné rozměry vyžadují výslovné povolení zvětšení.");
            Validation.Dimensions(options.Width!.Value, options.Height!.Value, limits);
            return (options.Width.Value, options.Height.Value);
        }
        double factor = options.Mode switch
        {
            ImageResizeMode.None => 1,
            ImageResizeMode.Fit or ImageResizeMode.Pad => Math.Min(options.Width!.Value / (double)width, options.Height!.Value / (double)height),
            ImageResizeMode.FillCrop or ImageResizeMode.Cover => Math.Max(options.Width!.Value / (double)width, options.Height!.Value / (double)height),
            ImageResizeMode.Width => options.Width!.Value / (double)width,
            ImageResizeMode.Height => options.Height!.Value / (double)height,
            ImageResizeMode.Percentage => options.Percent!.Value / 100,
            _ => throw new ProcessingFailure(ImageErrorCode.InvalidOptions, "Neznámý režim rozměrů."),
        };
        bool capped = false;
        if (!options.AllowUpscale)
        {
            if (options.Mode is ImageResizeMode.Fit or ImageResizeMode.Pad or ImageResizeMode.Cover) { capped = factor > 1; factor = Math.Min(1, factor); }
            else Validation.Require(factor <= 1, ImageErrorCode.InvalidOptions, "Zadané přesné rozměry vyžadují výslovné povolení zvětšení.");
        }
        Validation.Require(double.IsFinite(factor) && factor > 0 && width * factor <= limits.MaxDimension && height * factor <= limits.MaxDimension,
            ImageErrorCode.ResourceLimit, "Vypočtený rozměr překračuje limit.");
        int w = Math.Max(1, (int)(options.Mode == ImageResizeMode.FillCrop ? Math.Ceiling(width * factor) : Math.Round(width * factor, MidpointRounding.AwayFromZero)));
        int h = Math.Max(1, (int)(options.Mode == ImageResizeMode.FillCrop ? Math.Ceiling(height * factor) : Math.Round(height * factor, MidpointRounding.AwayFromZero)));
        if (options.Mode == ImageResizeMode.FillCrop)
        {
            // Exact rational ceil avoids floating-point +1 pixel errors at integer ratios.
            if ((long)options.Width!.Value * height >= (long)options.Height!.Value * width)
            { w = options.Width.Value; h = (int)(((long)height * w + width - 1) / width); }
            else
            { h = options.Height.Value; w = (int)(((long)width * h + height - 1) / height); }
        }
        else if (options.Mode == ImageResizeMode.Cover && !capped)
        {
            // Exact rational rounding: the side that defines the scale matches the box, the other never falls below it.
            if ((long)options.Width!.Value * height >= (long)options.Height!.Value * width)
            { w = options.Width.Value; h = (int)Math.Max(1, ((long)height * w * 2 + width) / (2L * width)); }
            else
            { h = options.Height.Value; w = (int)Math.Max(1, ((long)width * h * 2 + height) / (2L * height)); }
        }
        Validation.Dimensions(w, h, limits);
        return (w, h);
    }

    /// <summary>Output size of a resize: the scaled size, or the target box for the modes that end on an exact canvas.</summary>
    internal static (int Width, int Height) ResizedSize(int width, int height, ImageResizeOptions options, ImageProcessingLimits limits)
    {
        var size = ScaledSize(width, height, options, limits);
        return options.Mode is ImageResizeMode.FillCrop or ImageResizeMode.Pad ? (options.Width!.Value, options.Height!.Value) : size;
    }

    /// <param name="padAnchor">Placement of Pad (pipeline steps, F-10); fixed options keep the historical centre.</param>
    internal static void Resize(MagickImage image, ImageResizeOptions options, ImageProcessingLimits limits, CancellationToken token,
        ResampleFilter filter = ResampleFilter.Lanczos, CropAnchor padAnchor = CropAnchor.Center)
    {
        int width = (int)image.Width, height = (int)image.Height;
        var (w, h) = ScaledSize(width, height, options, limits);
        token.ThrowIfCancellationRequested();
        if (w != width || h != height)
        {
            image.FilterType = ImageGeometry.Filter(filter);
            image.Resize(new MagickGeometry((uint)w, (uint)h) { IgnoreAspectRatio = true });
            token.ThrowIfCancellationRequested();
        }
        if (options.Mode is ImageResizeMode.Pad or ImageResizeMode.FillCrop)
        {
            Validation.Dimensions(options.Width!.Value, options.Height!.Value, limits);
            if (options.Mode == ImageResizeMode.Pad && padAnchor == CropAnchor.Center)
            {
                if (options.PaddingColor.A < 255 && !image.HasAlpha) image.Alpha(AlphaAction.Set);
                image.Extent((uint)options.Width.Value, (uint)options.Height.Value, Gravity.Center, Color(options.PaddingColor));
            }
            else if (options.Mode == ImageResizeMode.Pad)
            {
                ImageGeometry.Place(image, options.Width.Value, options.Height.Value, padAnchor, options.PaddingColor, limits, flatten: true);
            }
            else
            {
                var (x, y) = ImageGeometry.Offset(options.Anchor, w - options.Width.Value, h - options.Height.Value);
                image.Crop(new MagickGeometry(x, y, (uint)options.Width.Value, (uint)options.Height.Value));
            }
            image.ResetPage(); token.ThrowIfCancellationRequested();
        }
    }

    internal static void Metadata(MagickImage image, ImageConversionOptions options, List<string> warnings)
    {
        if (options.Metadata == ImageMetadataMode.Remove) image.Strip();
        else
        {
            foreach (string name in image.ProfileNames.Where(n => n is not ("icc" or "icm" or "exif" or "iptc" or "xmp")).ToArray())
                image.RemoveProfile(name);
            var exif = image.GetExifProfile();
            if (exif is not null)
            {
                exif.RemoveThumbnail();
                foreach (var value in exif.Values.ToArray())
                {
                    string tag = value.Tag.ToString();
                    if (tag is "Orientation" or "ImageWidth" or "ImageLength" or "PixelXDimension" or "PixelYDimension" ||
                        !options.PreserveGps && (tag.StartsWith("GPS", StringComparison.Ordinal) || tag == "MakerNote"))
                        exif.RemoveValue(value.Tag);
                }
                image.SetProfile(exif);
            }
            var iptc = image.GetIptcProfile();
            if (iptc is not null)
            {
                iptc.RemoveValue(IptcTag.ImageOrientation);
                image.SetProfile(iptc);
            }
            if (!options.PreserveGps)
            {
                if (image.HasProfile("xmp") || image.HasProfile("iptc"))
                    warnings.Add("Kvůli bezpečnému odstranění GPS byla vynechána XMP/IPTC metadata; standardní EXIF byl zachován bez GPS/MakerNote.");
                image.RemoveProfile("xmp"); image.RemoveProfile("iptc");
            }
            else if (image.GetXmpProfile() is { } xmp)
            {
                using var input = new MemoryStream(xmp.ToByteArray(), writable: false);
                using var reader = XmlReader.Create(input, new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 4 * 1024 * 1024 });
                var xml = XDocument.Load(reader);
                string[] geometry = ["Orientation", "ImageWidth", "ImageLength", "PixelXDimension", "PixelYDimension"];
                foreach (var element in xml.Descendants().ToArray())
                {
                    if (geometry.Contains(element.Name.LocalName)) element.Remove();
                    else foreach (var attribute in element.Attributes().Where(a => geometry.Contains(a.Name.LocalName)).ToArray()) attribute.Remove();
                }
                image.SetProfile(new XmpProfile(Encoding.UTF8.GetBytes(xml.ToString(SaveOptions.DisableFormatting))));
            }
        }
        image.Orientation = Orientation.TopLeft;
        image.SetProfile(ColorProfiles.SRGB); // Strip removes ICC as well; restore the actual target space.
        image.Depth = 8;
    }

    internal static void ConfigureEncoding(MagickImage image, ImageConversionOptions options)
    {
        if (ImageFormats.UsesQuality(options.Format)) image.Quality = (uint)options.Quality;
        switch (options.Format)
        {
            case ImageFileFormat.Jpeg:
                if (options.JpegProgressive) image.Settings.Interlace = Interlace.Jpeg;
                image.BackgroundColor = Color(options.JpegBackground);
                image.Alpha(AlphaAction.Remove);
                break;
            case ImageFileFormat.Png:
                image.Settings.SetDefine(MagickFormat.Png, "compression-level", options.PngCompression.ToString(CultureInfo.InvariantCulture));
                image.Settings.SetDefine(MagickFormat.Png, "preserve-iCCP", true);
                image.Settings.SetDefine(MagickFormat.Png, "exclude-chunk", "date,tIME");
                break;
            case ImageFileFormat.WebP:
                image.Settings.SetDefine(MagickFormat.WebP, "lossless", options.WebPLossless);
                image.Settings.SetDefine(MagickFormat.WebP, "exact", true);
                image.Settings.SetDefine(MagickFormat.WebP, "thread-level", false);
                break;
            case ImageFileFormat.Tiff:
                image.Settings.Compression = options.TiffCompression switch {
                    TiffCompression.None => CompressionMethod.NoCompression,
                    TiffCompression.Zip => CompressionMethod.Zip,
                    _ => CompressionMethod.LZW
                };
                break;
            case ImageFileFormat.Avif:
                image.Settings.SetDefine(MagickFormat.Heic, "speed", options.AvifSpeed.ToString(CultureInfo.InvariantCulture));
                break;
            case ImageFileFormat.Gif when options.GifColors < 256:
                image.Quantize(new QuantizeSettings { Colors = (uint)options.GifColors });
                break;
        }

    }
}
