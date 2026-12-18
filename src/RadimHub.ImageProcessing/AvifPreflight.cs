namespace RadimHub.ImageProcessing;

/// <summary>Bounded ISO BMFF still-image preflight. Unknown essential properties,
/// external references, encryption and timed tracks fail closed. No pixel decode.</summary>
internal static class AvifPreflight
{
    private readonly record struct Box(string Type, long Data, long End);
    private sealed record Property(string Type, int Width = 0, int Height = 0, int Depth = 0,
        bool Hdr = false, bool Icc = false, bool UnsupportedColor = false, Aperture? Clean = null, int NalLength = 0);
    private sealed record Aperture(int Width, int Height, decimal Horizontal, decimal Vertical);
    private sealed record Item(uint Id, string Type);
    private sealed record Extent(uint Item, int Method, ulong Offset, ulong Length);
    private sealed record Reference(string Type, uint From, uint To);

    internal static ContainerInfo Inspect(ContainerReader r, bool heif = false)
    {
        string codec = heif ? "hvc1" : "av01";
        bool ftyp = false, meta = false, data = false;
        var properties = new List<Property> { new("unused") };
        var associations = new Dictionary<uint, List<(int Index, bool Essential)>>();
        var items = new Dictionary<uint, Item>();
        var extents = new List<Extent>();
        var subordinate = new HashSet<uint>();
        var references = new List<Reference>();
        long metadataBytes = 0;
        uint primary = 0;
        Box? idat = null;
        var media = new List<Box>();
        while (r.Stream.Position < r.Length)
        {
            Box b = ReadBox(r, r.Length);
            switch (b.Type)
            {
                case "ftyp":
                    Validation.Require(!ftyp && b.Data == 8 && b.End - b.Data is >= 8 and <= 256 && (b.End - b.Data) % 4 == 0,
                        ImageErrorCode.InvalidImage, "Neplatný AVIF ftyp.");
                    string major = r.FourCC(); r.U32();
                    var brands = new HashSet<string> { major };
                    while (r.Stream.Position < b.End) brands.Add(r.FourCC());
                    Validation.Require(!brands.Overlaps(["avis", "msf1", "hevc", "hevx", "hevm", "hevs"]), ImageErrorCode.UnsupportedAnimation, "BMFF obsahuje značku obrazové sekvence.");
                    bool supported = heif ? brands.Overlaps(["heic", "heix"]) && !brands.Contains("avif") && major is "heic" or "heix" or "mif1" :
                        brands.Contains("avif") && major is "avif" or "mif1";
                    Validation.Require(supported,
                        ImageErrorCode.UnsupportedFormat, "Kontejner není podporovaný statický AVIF.");
                    ftyp = true;
                    break;
                case "meta":
                    Validation.Require(ftyp && !meta, ImageErrorCode.InvalidImage, "Duplicitní nebo nesprávně umístěné AVIF meta.");
                    RequireFull(r, b, 0, out _); meta = true;
                    var seen = new HashSet<string>();
                    while (r.Stream.Position < b.End)
                    {
                        Box child = ReadBox(r, b.End);
                        if (child.Type != "idat")
                        {
                            metadataBytes += child.End - child.Data + 8;
                            Validation.Require(metadataBytes <= r.Limits.MaxMetadataBytes, ImageErrorCode.ResourceLimit, "AVIF hlavičky překračují limit metadat.");
                        }
                        Validation.Require(seen.Add(child.Type), ImageErrorCode.InvalidImage, "Duplicitní AVIF meta box.");
                        switch (child.Type)
                        {
                            case "hdlr":
                                RequireFull(r, child, 0, out _); r.U32();
                                Validation.Require(r.FourCC() == "pict", ImageErrorCode.UnsupportedFeature, "AVIF nemá obrazový handler.");
                                break;
                            case "pitm":
                                int v = Full(r, child, out int flags);
                                Validation.Require(v <= 1 && flags == 0, ImageErrorCode.UnsupportedFeature, "Nepodporovaný AVIF pitm.");
                                primary = v == 0 ? r.U16() : r.U32();
                                ExactEnd(r, child);
                                break;
                            case "iinf": ReadItems(r, child, items, codec); break;
                            case "iloc": ReadLocations(r, child, extents); break;
                            case "iprp": ReadProperties(r, child, properties, associations, heif); break;
                            case "iref": ReadReferences(r, child, references); break;
                            case "idat": idat = child; data = true; break;
                            default: throw new ProcessingFailure(ImageErrorCode.UnsupportedFeature, "Nepodporovaná struktura AVIF: " + child.Type);
                        }
                        Validation.Require(r.Stream.Position <= child.End, ImageErrorCode.InvalidImage, "AVIF pole přesahuje box.");
                        r.Seek(child.End);
                    }
                    foreach (string required in new[] { "hdlr", "pitm", "iinf", "iloc", "iprp" })
                        Validation.Require(seen.Contains(required), ImageErrorCode.InvalidImage, "AVIF nemá povinný box " + required);
                    break;
                case "moov": case "moof": case "sidx":
                    throw new ProcessingFailure(ImageErrorCode.UnsupportedAnimation, "Časované AVIF sekvence nejsou podporovány.");
                case "mdat": data = true; media.Add(b); break;
                case "free": case "skip": break;
                default: throw new ProcessingFailure(ImageErrorCode.UnsupportedFeature, "Nepodporovaný horní AVIF box: " + b.Type);
            }
            Validation.Require(r.Stream.Position <= b.End, ImageErrorCode.InvalidImage, "AVIF box přesahuje svou délku.");
            r.Seek(b.End);
        }
        Validation.Require(ftyp && meta && data && primary != 0 && items.ContainsKey(primary), ImageErrorCode.InvalidImage, "AVIF nemá platný hlavní obraz.");
        Validation.Require(extents.Count > 0 && items.Keys.All(id => extents.Any(e => e.Item == id)),
            ImageErrorCode.InvalidImage, "AVIF položka nemá data.");
        Validation.Require(associations.Keys.All(items.ContainsKey), ImageErrorCode.InvalidImage, "AVIF asociace odkazuje na neexistující položku.");
        foreach (var reference in references)
        {
            Validation.Require(reference.From != reference.To && items.ContainsKey(reference.From) && items.ContainsKey(reference.To),
                ImageErrorCode.InvalidImage, "AVIF reference má neplatné položky.");
            if (reference.Type == "dimg")
            {
                Validation.Require(items[reference.From].Type == "grid" && (items[reference.To].Type == codec || items[reference.To].Type == "grid"),
                    ImageErrorCode.InvalidImage, "Neplatná reference odvozeného AVIF obrazu.");
                subordinate.Add(reference.To);
            }
            if (reference.Type is "auxl" or "thmb") subordinate.Add(reference.From);
        }
        var complete = new HashSet<uint>();
        foreach (var grid in items.Values.Where(i => i.Type == "grid"))
        {
            Validation.Require(references.Any(r => r.Type == "dimg" && r.From == grid.Id), ImageErrorCode.InvalidImage, "AVIF grid nemá zdrojové obrazy.");
            CheckGrid(grid.Id, references, complete, new HashSet<uint>(), 0);
        }
        foreach (var extent in extents)
        {
            Validation.Require(items.ContainsKey(extent.Item) && extent.Length > 0 && extent.Length <= (ulong)r.Length,
                ImageErrorCode.InvalidImage, "Neplatný AVIF extent.");
            ulong offset = extent.Offset;
            if (extent.Method == 1)
            {
                Validation.Require(idat is not null && offset <= (ulong)(idat.Value.End - idat.Value.Data) &&
                    extent.Length <= (ulong)(idat.Value.End - idat.Value.Data) - offset, ImageErrorCode.InvalidImage, "AVIF extent přesahuje idat.");
            }
            else Validation.Require(media.Any(b => offset >= (ulong)b.Data && offset <= (ulong)b.End && extent.Length <= (ulong)b.End - offset),
                ImageErrorCode.InvalidImage, "AVIF extent neleží uvnitř mdat.");
            if (items[extent.Item].Type is "Exif" or "mime")
            {
                metadataBytes += (long)extent.Length;
                Validation.Require(metadataBytes <= r.Limits.MaxMetadataBytes, ImageErrorCode.ResourceLimit, "AVIF metadata překračují limit.");
            }
        }
        foreach (var property in properties)
        {
            Validation.Require(!property.Hdr, ImageErrorCode.UnsupportedColorSpace, "HDR AVIF (PQ/HLG) není podporován.");
            Validation.Require(property.Depth <= 8, ImageErrorCode.UnsupportedBitDepth, "AVIF má vyšší než 8bitové vzorky.");
        }
        var imageItems = items.Values.Where(i => i.Type == codec || i.Type == "grid").ToArray();
        Validation.Require(imageItems.Length <= 32, ImageErrorCode.ResourceLimit, "AVIF obsahuje příliš mnoho pomocných nebo dlaždicových obrazů.");
        long decodedPixels = 0;
        foreach (var item in imageItems)
        {
            Validation.Require(associations.TryGetValue(item.Id, out var indices), ImageErrorCode.InvalidImage, "AVIF obrazu chybí vlastnosti.");
            var values = indices!.Select(a => properties[a.Index]).ToArray();
            foreach (var association in indices)
                Validation.Require(!association.Essential || KnownProperty(properties[association.Index].Type, heif),
                    ImageErrorCode.UnsupportedFeature, "Nepodporovaná povinná vlastnost AVIF: " + properties[association.Index].Type);
            var dimensions = values.Where(p => p.Type == "ispe").ToArray();
            Validation.Require(dimensions.Length == 1, ImageErrorCode.InvalidImage, "AVIF obraz nemá jednoznačné rozměry.");
            Validation.Dimensions(dimensions[0].Width, dimensions[0].Height, r.Limits);
            var clean = values.Where(property => property.Clean != null).Select(property => property.Clean!).ToArray();
            Validation.Require(clean.Length <= 1, ImageErrorCode.InvalidImage, "Duplicitní HEIF clap.");
            if (clean.Length == 1)
            {
                var aperture = clean[0];
                Validation.Require(aperture.Width + 2 * Math.Abs(aperture.Horizontal) <= dimensions[0].Width &&
                    aperture.Height + 2 * Math.Abs(aperture.Vertical) <= dimensions[0].Height,
                    ImageErrorCode.InvalidImage, "Výřez HEIF leží mimo kódované rozměry.");
            }
            decodedPixels = checked(decodedPixels + (long)dimensions[0].Width * dimensions[0].Height);
            if (item.Type == codec)
            {
                var configs = values.Where(p => p.Type == (heif ? "hvcC" : "av1C")).ToArray();
                Validation.Require(configs.Length == 1, ImageErrorCode.InvalidImage, "BMFF obrazu chybí jednoznačná konfigurace kodeku.");
                Validation.Require(values.Where(p => p.Type == "pixi").All(p => p.Depth == configs[0].Depth),
                    ImageErrorCode.InvalidImage, "AVIF má rozpornou bitovou hloubku.");
                if (heif)
                {
                    var parts = extents.Where(extent => extent.Item == item.Id).ToArray();
                    Validation.Require(parts.Length == 1, ImageErrorCode.UnsupportedFeature, "Dělený obrazový extent HEIF není podporován.");
                    var part = parts[0];
                    long offset = (long)part.Offset + (part.Method == 1 ? idat!.Value.Data : 0);
                    ValidateHevcPayload(r, offset, offset + (long)part.Length, configs[0].NalLength);
                }
            }
            Validation.Require(values.Any(p => p.Icc) || !values.Any(p => p.UnsupportedColor),
                ImageErrorCode.UnsupportedColorSpace, "AVIF vyžaduje nepodporovanou barevnou transformaci bez ICC profilu.");
        }
        var roots = imageItems.Where(i => !subordinate.Contains(i.Id)).ToArray();
        Validation.Require(roots.Length == 1 && roots[0].Id == primary, ImageErrorCode.UnsupportedAnimation, "Víceobrazový AVIF není podporován.");
        Validation.Require(associations.TryGetValue(primary, out var primaryProperties), ImageErrorCode.InvalidImage, "AVIF primary nemá vlastnosti.");
        var size = primaryProperties!.Select(a => properties[a.Index]).Single(p => p.Type == "ispe");
        Validation.Require(decodedPixels <= checked((long)size.Width * size.Height * 4L),
            ImageErrorCode.ResourceLimit, "Souhrn pomocných nebo dlaždicových AVIF obrazů překračuje pracovní pixelový limit.");
        var display = primaryProperties.Select(a => properties[a.Index].Clean).SingleOrDefault(p => p != null);
        return new(ImageFileFormat.Avif, display?.Width ?? size.Width, display?.Height ?? size.Height, 8);
    }

    private static bool KnownProperty(string type, bool heif) => (heif ? type is "hvcC" or "clap" : type == "av1C") ||
        type is "ispe" or "pixi" or "colr" or "auxC" or "irot" or "imir" or "pasp";
    private static Box ReadBox(ContainerReader r, long parentEnd)
    {
        r.Entry(); long start = r.Stream.Position;
        Validation.Require(parentEnd - start >= 8, ImageErrorCode.InvalidImage, "Zkrácená AVIF box hlavička.");
        ulong size = r.U32(); string type = r.FourCC();
        if (size == 1)
        {
            Validation.Require(parentEnd - r.Stream.Position >= 8, ImageErrorCode.InvalidImage, "Zkrácená 64bitová AVIF hlavička.");
            size = r.U64();
        }
        if (size == 0) size = (ulong)(parentEnd - start);
        Validation.Require(size >= (ulong)(r.Stream.Position - start) && size <= (ulong)(parentEnd - start),
            ImageErrorCode.InvalidImage, "AVIF box přesahuje kontejner.");
        return new(type, r.Stream.Position, start + (long)size);
    }
    private static int Full(ContainerReader r, Box b, out int flags)
    {
        Validation.Require(b.End - r.Stream.Position >= 4, ImageErrorCode.InvalidImage, "Zkrácený AVIF full box.");
        int version = r.U8(); flags = (int)r.U24(); return version;
    }
    private static void RequireFull(ContainerReader r, Box b, int version, out int flags)
    {
        int actual = Full(r, b, out flags);
        Validation.Require(actual == version && flags == 0, ImageErrorCode.UnsupportedFeature, "Nepodporovaná verze nebo flags AVIF " + b.Type);
    }
    private static void ExactEnd(ContainerReader r, Box b) => Validation.Require(r.Stream.Position == b.End, ImageErrorCode.InvalidImage, "Neplatná délka AVIF " + b.Type);

    private static void ReadItems(ContainerReader r, Box box, Dictionary<uint, Item> items, string codec)
    {
        int version = Full(r, box, out int flags);
        Validation.Require(version <= 1 && flags == 0, ImageErrorCode.UnsupportedFeature, "Nepodporované AVIF iinf.");
        uint count = version == 0 ? r.U16() : r.U32();
        Validation.Require(count <= r.Limits.MaxContainerEntries, ImageErrorCode.ResourceLimit, "Příliš mnoho AVIF položek.");
        for (uint i = 0; i < count; i++)
        {
            Box entry = ReadBox(r, box.End);
            Validation.Require(entry.Type == "infe", ImageErrorCode.InvalidImage, "Neplatná AVIF item informace.");
            int v = Full(r, entry, out _);
            Validation.Require(v is 2 or 3, ImageErrorCode.UnsupportedFeature, "Nepodporovaná AVIF infe verze.");
            uint id = v == 2 ? r.U16() : r.U32();
            Validation.Require(id != 0 && r.U16() == 0, ImageErrorCode.UnsupportedFeature, "Šifrovaná AVIF položka není podporována.");
            string type = r.FourCC(); r.CString(entry.End);
            Validation.Require(type == codec || type is "grid" or "Exif" or "mime", ImageErrorCode.UnsupportedFeature, "Nepodporovaný BMFF typ položky: " + type);
            if (type == "mime")
            {
                Validation.Require(r.CString(entry.End) == "application/rdf+xml", ImageErrorCode.UnsupportedFeature, "Nepodporované AVIF MIME metadata.");
                if (r.Stream.Position < entry.End)
                    Validation.Require(r.CString(entry.End).Length == 0, ImageErrorCode.UnsupportedFeature, "Komprimovaná AVIF metadata nejsou podporována.");
            }
            ExactEnd(r, entry);
            Validation.Require(items.TryAdd(id, new(id, type)), ImageErrorCode.InvalidImage, "Duplicitní AVIF item ID.");
        }
        ExactEnd(r, box);
    }

    private static void ReadLocations(ContainerReader r, Box box, List<Extent> extents)
    {
        int version = Full(r, box, out int flags);
        Validation.Require(version <= 2 && flags == 0, ImageErrorCode.UnsupportedFeature, "Nepodporované AVIF iloc.");
        byte sizes = r.U8(), sizes2 = r.U8();
        int offsetSize = sizes >> 4, lengthSize = sizes & 15, baseSize = sizes2 >> 4, indexSize = sizes2 & 15;
        Validation.Require(new[] { offsetSize, lengthSize, baseSize, indexSize }.All(s => s is 0 or 4 or 8),
            ImageErrorCode.UnsupportedFeature, "Nepodporovaná velikost AVIF offsetů.");
        uint count = version < 2 ? r.U16() : r.U32();
        Validation.Require(count <= r.Limits.MaxContainerEntries, ImageErrorCode.ResourceLimit, "Příliš mnoho AVIF lokací.");
        var ids = new HashSet<uint>();
        for (uint i = 0; i < count; i++)
        {
            r.Entry(); uint id = version < 2 ? r.U16() : r.U32();
            Validation.Require(ids.Add(id), ImageErrorCode.InvalidImage, "Duplicitní AVIF lokace.");
            int method = version == 0 ? 0 : r.U16();
            Validation.Require(method is 0 or 1 && r.U16() == 0, ImageErrorCode.UnsupportedFeature, "Externí nebo odvozené datové reference AVIF nejsou podporovány.");
            ulong baseOffset = Sized(r, baseSize); int n = r.U16();
            Validation.Require(n > 0, ImageErrorCode.InvalidImage, "AVIF položka nemá extenty.");
            for (int j = 0; j < n; j++)
            {
                r.Entry(); if (version != 0 && indexSize != 0) Sized(r, indexSize);
                ulong offset = Sized(r, offsetSize), length = Sized(r, lengthSize);
                Validation.Require(offset <= ulong.MaxValue - baseOffset, ImageErrorCode.InvalidImage, "AVIF offset přetéká.");
                extents.Add(new(id, method, baseOffset + offset, length));
            }
        }
        ExactEnd(r, box);
    }
    private static ulong Sized(ContainerReader r, int size) => size switch { 0 => 0, 4 => r.U32(), 8 => r.U64(), _ => throw new InvalidOperationException() };

    private static void ReadProperties(ContainerReader r, Box box, List<Property> properties,
        Dictionary<uint, List<(int, bool)>> associations, bool heif)
    {
        bool ipco = false, ipma = false;
        while (r.Stream.Position < box.End)
        {
            Box child = ReadBox(r, box.End);
            if (child.Type == "ipco")
            {
                Validation.Require(!ipco && !ipma, ImageErrorCode.InvalidImage, "Neplatné AVIF pořadí ipco."); ipco = true;
                while (r.Stream.Position < child.End)
                {
                    Box p = ReadBox(r, child.End);
                    properties.Add(ReadProperty(r, p, heif));
                    Validation.Require(r.Stream.Position <= p.End, ImageErrorCode.InvalidImage, "AVIF vlastnost přesahuje svůj box.");
                    r.Seek(p.End);
                }
            }
            else if (child.Type == "ipma")
            {
                Validation.Require(ipco && !ipma, ImageErrorCode.InvalidImage, "Neplatné AVIF ipma."); ipma = true;
                int version = Full(r, child, out int flags);
                Validation.Require(version <= 1 && flags <= 1, ImageErrorCode.UnsupportedFeature, "Nepodporované AVIF asociace.");
                uint count = r.U32();
                Validation.Require(count <= r.Limits.MaxContainerEntries, ImageErrorCode.ResourceLimit, "Příliš mnoho AVIF asociací.");
                for (uint i = 0; i < count; i++)
                {
                    r.Entry(); uint id = version == 0 ? r.U16() : r.U32(); int n = r.U8();
                    var values = new List<(int, bool)>();
                    for (int j = 0; j < n; j++)
                    {
                        r.Entry(); int encoded = flags == 0 ? r.U8() : r.U16();
                        int mask = flags == 0 ? 127 : 32767, index = encoded & mask;
                        Validation.Require(index < properties.Count, ImageErrorCode.InvalidImage, "AVIF asociace odkazuje mimo vlastnosti.");
                        if (index != 0) values.Add((index, (encoded & ~mask) != 0));
                    }
                    Validation.Require(associations.TryAdd(id, values), ImageErrorCode.InvalidImage, "Duplicitní AVIF asociace položky.");
                }
                ExactEnd(r, child);
            }
            else throw new ProcessingFailure(ImageErrorCode.UnsupportedFeature, "Nepodporovaný AVIF property box.");
            r.Seek(child.End);
        }
        Validation.Require(ipco && ipma, ImageErrorCode.InvalidImage, "AVIF nemá vlastnosti a asociace.");
    }

    private static Property ReadProperty(ContainerReader r, Box p, bool heif)
    {
        switch (p.Type)
        {
            case "ispe":
                RequireFull(r, p, 0, out _); uint w = r.U32(), h = r.U32();
                Validation.Dimensions(w, h, r.Limits); ExactEnd(r, p);
                return new(p.Type, (int)w, (int)h);
            case "pixi":
                RequireFull(r, p, 0, out _); int count = r.U8();
                Validation.Require(count is >= 1 and <= 4, ImageErrorCode.UnsupportedFeature, "Nepodporované AVIF kanály.");
                int max = 0; for (int i = 0; i < count; i++) { int d = r.U8(); Validation.Require(d > 0, ImageErrorCode.InvalidImage, "Neplatná AVIF hloubka."); max = Math.Max(max, d); }
                ExactEnd(r, p); return new(p.Type, Depth: max);
            case "av1C":
                Validation.Require(p.End - p.Data >= 4 && p.End - p.Data <= 65536 && r.U8() == 0x81, ImageErrorCode.InvalidImage, "Neplatný AV1 config.");
                int profile = r.U8() >> 5, bits = r.U8(), reserved = r.U8();
                Validation.Require(profile <= 2 && (reserved & 0xE0) == 0 && ((bits & 32) == 0 || profile == 2 && (bits & 64) != 0),
                    ImageErrorCode.InvalidImage, "Neplatné AV1 config bity.");
                return new(p.Type, Depth: (bits & 64) == 0 ? 8 : (bits & 32) == 0 ? 10 : 12);
            case "hvcC" when heif:
                Validation.Require(p.End - p.Data is >= 23 and <= 65536 && r.U8() == 1,
                    ImageErrorCode.InvalidImage, "Neplatná konfigurace HEVC.");
                r.Seek(p.Data + 16);
                int chroma = r.U8() & 3, lumaDepth = r.U8() & 7, chromaDepth = r.U8() & 7;
                Validation.Require(chroma <= 1 && lumaDepth == 0 && chromaDepth == 0,
                    ImageErrorCode.UnsupportedFeature, "Podporován je 8bitový HEIF 4:2:0 nebo monochromatický HEIF.");
                r.Seek(p.Data + 21);
                int nalLength = (r.U8() & 3) + 1;
                Validation.Require(nalLength is 1 or 2 or 4, ImageErrorCode.UnsupportedFeature, "Nepodporovaná velikost HEVC jednotky.");
                int arrays = r.U8(); var parameterSets = new HashSet<int>();
                for (int i = 0; i < arrays; i++)
                {
                    Validation.Require(p.End - r.Stream.Position >= 3, ImageErrorCode.InvalidImage, "Zkrácené pole HEVC.");
                    int kind = r.U8() & 63, entries = r.U16();
                    if (entries > 0) parameterSets.Add(kind);
                    for (int j = 0; j < entries; j++)
                    {
                        r.Entry();
                        Validation.Require(p.End - r.Stream.Position >= 4, ImageErrorCode.InvalidImage, "Zkrácená HEVC jednotka.");
                        int size = r.U16();
                        Validation.Require(size >= 2 && size <= p.End - r.Stream.Position && (r.U8() >> 1) == kind,
                            ImageErrorCode.InvalidImage, "Neplatná HEVC jednotka.");
                        r.Seek(r.Stream.Position + size - 1);
                    }
                }
                ExactEnd(r, p);
                Validation.Require(parameterSets.IsSupersetOf([32, 33, 34]), ImageErrorCode.InvalidImage, "HEVC nemá VPS, SPS nebo PPS.");
                return new(p.Type, Depth: 8, NalLength: nalLength);
            case "clap" when heif:
                Validation.Require(p.End - p.Data == 32, ImageErrorCode.InvalidImage, "Neplatná délka HEIF clap.");
                uint widthN = r.U32(), widthD = r.U32(), heightN = r.U32(), heightD = r.U32();
                int horizontalN = unchecked((int)r.U32()); uint horizontalD = r.U32();
                int verticalN = unchecked((int)r.U32()); uint verticalD = r.U32();
                Validation.Require(widthD > 0 && heightD > 0 && horizontalD > 0 && verticalD > 0 &&
                    widthN % widthD == 0 && heightN % heightD == 0, ImageErrorCode.UnsupportedFeature, "Nepodporovaný zlomkový výřez HEIF clap.");
                uint width = widthN / widthD, height = heightN / heightD;
                Validation.Dimensions(width, height, r.Limits);
                return new(p.Type, Clean: new((int)width, (int)height, (decimal)horizontalN / horizontalD, (decimal)verticalN / verticalD));
            case "colr":
                Validation.Require(p.End - p.Data >= 4, ImageErrorCode.InvalidImage, "Zkrácené AVIF colr.");
                string color = r.FourCC();
                if (color is "prof" or "rICC")
                {
                    Validation.Require(p.End - r.Stream.Position is >= 128 && p.End - r.Stream.Position <= r.Limits.MaxProfileBytes,
                        ImageErrorCode.ResourceLimit, "AVIF ICC profil překračuje limit nebo je zkrácený.");
                    return new(p.Type, Icc: true);
                }
                Validation.Require(color == "nclx" && p.End - r.Stream.Position == 7, ImageErrorCode.UnsupportedColorSpace, "Nepodporovaný barevný popis AVIF.");
                int primaries = r.U16(), transfer = r.U16(); r.U16();
                Validation.Require((r.U8() & 127) == 0, ImageErrorCode.InvalidImage, "Neplatné nclx flags.");
                return new(p.Type, Hdr: transfer is 16 or 18, UnsupportedColor: primaries is not (1 or 2) || transfer is not (2 or 13));
            case "irot": case "imir":
                Validation.Require(p.End - p.Data == 1 && r.U8() <= (p.Type == "irot" ? 3 : 1), ImageErrorCode.InvalidImage, "Neplatná AVIF orientace.");
                return new(p.Type);
            case "auxC":
                RequireFull(r, p, 0, out _);
                string auxiliary = r.CString(p.End, 256);
                Validation.Require(auxiliary == "urn:mpeg:mpegB:cicp:systems:auxiliary:alpha" ||
                    heif && auxiliary == "urn:mpeg:hevc:2015:auxid:1",
                    ImageErrorCode.UnsupportedFeature, "Nepodporovaný pomocný AVIF obraz.");
                return new(p.Type);
            case "pasp":
                Validation.Require(p.End - p.Data == 8 && r.U32() == r.U32(), ImageErrorCode.UnsupportedFeature, "Nepodporovaný poměr AVIF pixelů.");
                return new(p.Type);
            default: return new(p.Type);
        }
    }

    private static void ValidateHevcPayload(ContainerReader r, long offset, long end, int lengthSize)
    {
        r.Seek(offset);
        bool picture = false;
        while (r.Stream.Position < end)
        {
            r.Entry();
            Validation.Require(end - r.Stream.Position >= lengthSize + 2, ImageErrorCode.InvalidImage, "Zkrácená HEVC jednotka obrazu.");
            uint size = lengthSize switch { 1 => r.U8(), 2 => r.U16(), _ => r.U32() };
            Validation.Require(size >= 3 && size <= end - r.Stream.Position, ImageErrorCode.InvalidImage, "Neplatná délka HEVC obrazových dat.");
            int header = r.U16();
            Validation.Require((header & 0x8000) == 0 && (header & 7) != 0, ImageErrorCode.InvalidImage, "Neplatná HEVC hlavička.");
            picture |= (header >> 9) < 32;
            r.Seek(r.Stream.Position + size - 2);
        }
        Validation.Require(picture, ImageErrorCode.InvalidImage, "HEIF neobsahuje kódovaný obraz.");
    }

    private static void CheckGrid(uint id, List<Reference> references, HashSet<uint> complete, HashSet<uint> visiting, int depth)
    {
        if (complete.Contains(id)) return;
        Validation.Require(depth <= 16, ImageErrorCode.ResourceLimit, "AVIF odvozené obrazy jsou příliš hluboké.");
        Validation.Require(visiting.Add(id), ImageErrorCode.InvalidImage, "AVIF obsahuje cyklus obrazových referencí.");
        var children = references.Where(r => r.Type == "dimg" && r.From == id).Select(r => r.To).ToArray();
        if (depth == 0) Validation.Require(children.Length > 0, ImageErrorCode.InvalidImage, "AVIF grid nemá zdrojové obrazy.");
        foreach (uint child in children) CheckGrid(child, references, complete, visiting, depth + 1);
        visiting.Remove(id); complete.Add(id);
    }

    private static void ReadReferences(ContainerReader r, Box box, List<Reference> references)
    {
        int version = Full(r, box, out int flags);
        Validation.Require(version <= 1 && flags == 0, ImageErrorCode.UnsupportedFeature, "Nepodporované AVIF reference.");
        while (r.Stream.Position < box.End)
        {
            Box b = ReadBox(r, box.End);
            Validation.Require(b.Type is "dimg" or "auxl" or "thmb" or "cdsc" or "prem", ImageErrorCode.UnsupportedFeature, "Nepodporovaná AVIF reference.");
            uint from = version == 0 ? r.U16() : r.U32(); int count = r.U16();
            Validation.Require(count > 0, ImageErrorCode.InvalidImage, "Prázdná AVIF reference.");
            for (int i = 0; i < count; i++)
            {
                r.Entry(); uint to = version == 0 ? r.U16() : r.U32();
                references.Add(new(b.Type, from, to));
            }
            ExactEnd(r, b);
        }
    }
}
