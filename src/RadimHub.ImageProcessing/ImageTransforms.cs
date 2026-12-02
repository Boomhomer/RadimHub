using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using ImageMagick;

namespace RadimHub.ImageProcessing;

internal static class ImageTransforms
{
    internal static MagickColor Color(RgbaColor color) => new(color.R, color.G, color.B, color.A);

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
                    // Ignore hidden RGB under fully transparent pixels and preserve translucent content.
                    if (opacity == 0 || (opacity == byte.MaxValue &&
                        row[offset + red] >= options.Threshold && row[offset + green] >= options.Threshold && row[offset + blue] >= options.Threshold))
                        continue;
                    left = Math.Min(left, x); right = Math.Max(right, x); top = Math.Min(top, y); bottom = y;
                }
            }
        }
        if (right < left) return; // Preserve the canvas when there is no visible content to crop around.
        left = Math.Max(0, left - options.Padding); top = Math.Max(0, top - options.Padding);
        right = Math.Min(width - 1, right + options.Padding); bottom = Math.Min(height - 1, bottom + options.Padding);
        if (left == 0 && top == 0 && right == width - 1 && bottom == height - 1) return;
        image.Crop(new MagickGeometry(left, top, (uint)(right - left + 1), (uint)(bottom - top + 1)));
        image.ResetPage(); token.ThrowIfCancellationRequested();
    }

    internal static (int Width, int Height) ScaledSize(int width, int height, ImageResizeOptions options, ImageProcessingLimits limits)
    {
        double factor = options.Mode switch
        {
            ImageResizeMode.None => 1,
            ImageResizeMode.Fit or ImageResizeMode.Pad => Math.Min(options.Width!.Value / (double)width, options.Height!.Value / (double)height),
            ImageResizeMode.FillCrop => Math.Max(options.Width!.Value / (double)width, options.Height!.Value / (double)height),
            ImageResizeMode.Width => options.Width!.Value / (double)width,
            ImageResizeMode.Height => options.Height!.Value / (double)height,
            ImageResizeMode.Percentage => options.Percent!.Value / 100,
            _ => throw new ProcessingFailure(ImageErrorCode.InvalidOptions, "Neznámý režim rozměrů."),
        };
        if (!options.AllowUpscale)
        {
            if (options.Mode is ImageResizeMode.Fit or ImageResizeMode.Pad) factor = Math.Min(1, factor);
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
        Validation.Dimensions(w, h, limits);
        return (w, h);
    }

    internal static void Resize(MagickImage image, ImageResizeOptions options, ImageProcessingLimits limits, CancellationToken token)
    {
        int width = (int)image.Width, height = (int)image.Height;
        var (w, h) = ScaledSize(width, height, options, limits);
        token.ThrowIfCancellationRequested();
        if (w != width || h != height)
        {
            image.FilterType = FilterType.Lanczos;
            image.Resize(new MagickGeometry((uint)w, (uint)h) { IgnoreAspectRatio = true });
            token.ThrowIfCancellationRequested();
        }
        if (options.Mode is ImageResizeMode.Pad or ImageResizeMode.FillCrop)
        {
            Validation.Dimensions(options.Width!.Value, options.Height!.Value, limits);
            if (options.Mode == ImageResizeMode.Pad)
            {
                if (options.PaddingColor.A < 255 && !image.HasAlpha) image.Alpha(AlphaAction.Set);
                image.Extent((uint)options.Width.Value, (uint)options.Height.Value, Gravity.Center, Color(options.PaddingColor));
            }
            else
            {
                int Offset(int excess) => options.Anchor switch { CropAnchor.TopLeft => 0, CropAnchor.BottomRight => excess, _ => excess / 2 };
                image.Crop(new MagickGeometry(Offset(w - options.Width.Value), Offset(h - options.Height.Value),
                    (uint)options.Width.Value, (uint)options.Height.Value));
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
