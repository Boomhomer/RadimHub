using RadimHub.ImageProcessing;

namespace RadimHub.Harvester;

/// <summary>Changed means that the page of an existing product no longer has the gallery where the rule expects it.</summary>
public enum SiteState { Works, Changed, Unreachable, NoSample }
public sealed record SiteCheckResult(string Name, SiteState State, string Text, string Sample);

/// <summary>Checks the supported webs with one sample product of each, without saving anything for the user.</summary>
public sealed partial class Harvest
{
    public const string EprelName = "EPREL";
    /// <summary>Everything that is checked, in the order of the results.</summary>
    public static IReadOnlyList<string> Checked { get; } = [EprelName, .. Sites.All.Select(site => site.Name), .. GalleryDetection.Verified];

    // Public pages of common products. A product downloaded by the user is newer, so it goes first.
    private static readonly string[] Samples =
    [
        "1558673", "1858775",
        "https://www.bosch-home.com/cz/cs/mkt-product/trouby/CSG7384B2", "https://www.siemens-home.bsh-group.com/cz/cs/mkt-product/SN87TX02CE",
        "https://www.samsung.com/cz/refrigerators/bottom-mount-freezer/rb7300t-wifi-390l-silver-rb38c705csr-ef/",
        "https://www.lg.com/cz/chladnicky/kombinovane-chladnicky/gbb61mcgcn1/", "https://www.lg.com/cz/tv-a-soundbars/nanocell/65nano81a6a/",
        "https://www.whirlpool.cz/w/susicka-pradla-whirlpool/859991721780",
        "https://www.indesit.cz/i/indesit-volne-stojici-vrchem-plnena-pracka-5-0-kg-ti513emtcs/f173842",
        "https://cz.gorenje.com/spotrebice/prani-a-suseni/pracky/WASHER-WFG17014P-W3NGPI74A3S-GOR/p/000000000020017326",
        "https://cz.gorenje.com/spotrebice/prani-a-suseni/susicky/DRYER-DG2P7D-GOR/p/000000000020017860",
        "https://cz.hisense.com/produkty/prani-a-suseni/pracky/WASHER-WFQE7014EVM-HSN/p/000000000020010057",
        "https://cz.hisense.com/produkty/chlazeni/lednice-hisense/lednice-multidoor/REFRIG-BCD-470W-RQ5P470SMIE-HSN/p/000000000020012846",
        "https://www.haier-europe.com/cs_CZ/products/34901663-hbw7519c", "https://www.hoover-home.com/cs_CZ/products/31019825-hdp4106ambc7-1-s",
        "https://www.liebherr.com/cs-cz/p/rbsdc-525i-3066483", "https://amica-group.cz/kombinovany-sporak-shm-51071-w",
        "https://www.mora.cz/kombinovany-sporak-k-7655-cw-740914/", "https://www.mora.cz/vtz-523-mx/",
        "https://www.lord.eu/cs_CZ/eshop/p/lord-w17/", "https://www.lord.eu/eshop/p/lord-c8/",
        "https://www.teka.com/cs-cz/produkt/neo-ms-6226-bis-l-ss_112040012/",
        "https://www.eta.cz/gril-eta-delichef-6156-90000-cerny-eta615690000/p961331/",
        "https://www.beko.com/cz-cs/produkty/pracky/pracka-7-kg-1400-ot-min-hwue77263csh2a",
        "https://www.beko.com/cz-cs/produkty/kombinovane-lednice/chladnicka-s-mraznickou-mraznicka-dole-59-5-cm-b5rcna365hw",
        "https://www.candy-home.com/cs_CZ/products/31021071-tcas-276tm6-s", "https://www.candy-home.com/cs_CZ/products/36901641-cpy5mbg",
        "https://www.miele.cz/product/12740340/pracka-s-prednim-plnenim-w1-wwd380-wcs-pwashasteama9kg", "https://www.miele.cz/product/12173850/plne-vestavna-mycka-nadobi-g-5150-scvi-active-nerezova-ocel",
        "https://www.smeg.com/cz/produkt/FAB28RWH6", "https://www.smeg.com/cz/produkt/FAB28LPB6",
        "https://www.electrolux.cz/laundry/laundry/washing-machines/front-loader-washing-machine/ew7f4692qc/", "https://www.electrolux.cz/kitchen/cooking/ovens/pyrolytic-oven/eoe7p31x/",
        "https://www.aeg.cz/laundry/laundry/washer-dryers/free-standing-washer-dryer/lwr96944bc/", "https://www.aeg.cz/laundry/laundry/washer-dryers/free-standing-washer-dryer/lwr73964bc/",
        "https://www.my-concept.cz/vestavna-trouba-s-pyrolyzou-etv8360bc-black_d152207.html", "https://www.my-concept.cz/vestavna-trouba-etv6060_d139077.html",
        "https://www.guzzanti.cz/vinoteky/115-vinoteka-guzzanti-gz-22", "https://www.guzzanti.cz/vinoteky/volne-stojici-vinoteky/1006-vinoteka-guzzanti-gz-12b",
        "https://klugepolska.pl/produkty/kluge-kld9500blg/", "https://klugepolska.pl/produkty/kluge-kcw3602b/",
        "https://www.philco.cz/vrchem-plnena-pracka/pld-127-d-qtl",
        "https://www.elica.com/CZ-cs/varne-desky/varne-desky-s-odsavacem-par/nikolatesla-one",
        "https://www.elica.com/CZ-cs/varne-desky/varne-desky-s-odsavacem-par/nikolatesla-prime-s-2",
        "https://www.home-appliances.philips/cz/cs/p/HD9285_90",
        "https://www.home-appliances.philips/cz/cs/p/NA231_00",
        "https://www.karcher.com/cz/dum-a-zahrada/okenni-vysavace/wv-2-universal-extra-black-16337210.html",
        "https://www.karcher.com/cz/dum-a-zahrada/okenni-vysavace/wv-5-ultra-care-16337140.html",
        "https://cz.russellhobbs.com/product/topinkovac-colours-plus-2-red-26554-56",
        "https://cz.russellhobbs.com/product/topinkova-honeycomb-black",
        "https://www.irobot.cz/produkt/irobot-roomba-205-combo-dustcompactor-bila/",
        "https://www.irobot.cz/produkt/irobot-roomba-705-sada-nahradnich-dilu/",
        "https://www.mi.com/cz/product/xiaomi-robot-vacuum-h50/",
        "https://www.mi.com/cz/product/xiaomi-robot-vacuum-x20-plus/",
        "https://www.tefal.cz/p/zehlicka-na-vlasy-rowenta-wet-dry-pro-sf5010f0/1830008408",
        "https://www.tefal.cz/p/horkovzdusna-friteza-tefal-easy-fry-xl-surface-fw4018e0-cerna/1510002679",
        "https://www.tefal.cz/horkovzdusna-friteza-tefal-easy-fry-pop-5l-ey2454e0-eukalyptova",
        "https://www.rowenta.cz/%C3%9Aklid-dom%C3%A1cnosti/X-Force-Flex-15-60-Auto-Aqua-4v1-230AW-RH99G1/p/2211401227",
        "https://www.rowenta.cz/%C3%9Aklid-dom%C3%A1cnosti/X-FORCE-FLEX-9-60-Auto-Allergy-AQUA-4v1-100AW/p/2211401217",
        "https://www.krups.cz/Je-%C4%8Das-na-k%C3%A1vu/Automatick%C3%A9-k%C3%A1vovary/Automatick%C3%BD-k%C3%A1vovar-KRUPS-Evidence-Hot-%26-Cold-EA898GF0-tmav%C4%9B-%C5%A1ed%C3%BD/p/8010001375",
        "https://www.krups.cz/Je-%C4%8Das-na-k%C3%A1vu/Automatick%C3%A9-k%C3%A1vovary/Automatick%C3%BD-k%C3%A1vovar-KRUPS-Sensation-Hot-&-Cold-EA913HE0-Uhl%C3%ADkov%C4%9B-%C4%8Dern%C3%A1/p/8010001535",
        "https://www.delonghi.com/cs-cz/p/autentica-automaticky-kavovar-etam29.510.b-autentica/ETAM29.510.B.html?pid=0132220005",
        "https://www.delonghi.com/cs-cz/p/magnifica-s-plnoautomaticky-kavovar-magnifica-s-ecam22.110.b/ECAM22.110.B.html?pid=0132213067",
        "https://www.braunhousehold.com/cs-cz/p/multiquick-2-tycovy-mixer-multiquick-2-mq20236mwh/MQ20236MWH.html?pid=0X22111491",
        "https://www.braunhousehold.com/cs-cz/p/multiquick-9-tycovy-mixer-multiquick-9-mq-9187xli/HB901-MQ9187XLI.html?pid=0X22111545",
        "https://www.kenwoodworld.com/cs-cz/titanium-chef-patissier-xl-kwl90-124si/p/KWL90.124SI",
        "https://www.nutribullet.com/cs-cz/nutribullet-full-size-blender-combo/p/NBF500MB",
        "https://www.nutribullet.com/cs-cz/nutribullet-portable/p/NBP003MA",
        "https://www.sencor.cz/konvice/swk-1752co",
        "https://www.sencor.cz/rychlovarna-konvice/swk-0610bk",
        "https://www.sageappliances.com/pl-pl/product/bes876",
        "https://www.sageappliances.com/en-gb/product/bes875",
        "https://eshop.tesla-electronics.eu/tesla-aircook-q45-pro-multifunkcni-digitalni-horkovzdusna-friteza",
        "https://eshop.tesla-electronics.eu/tesla-aircook-dualheat-qd65-xxl-multifunkcni-dualni-digitalni-horkovzdusna-friteza",
        "https://www.sodastream.cz/vyrobniky-perlive-vody/art-black/",
        "https://www.sodastream.cz/vyrobniky-perlive-vody/duo-black/",
        "https://www.dyson.cz/v15-detect-absolute-2026",
        "https://www.dyson.cz/vysavac-dyson-gen5detect-fialova",
        "https://www.sharkninja.cz/ninja-crispi-4-v-1-horkovzdusna-friteza-se-sklenenymi-nadobami/FN101EUYL.html",
        "https://www.sharkninja.cz/ninja-max-6-in-1-dualzone-horkovzdusna-friteza-9-5-l-cernostribrna/DZ400EU.html"
    ];

    // A platform is checked on shops that use it.
    private static readonly Dictionary<string, string[]> Shops = new()
    {
        ["Shoptet"] = ["https://www.bissell.cz/spotclean-c9-select-3989n/", "https://shop.remoska.eu/remoska-dua/remoska-d51f-10-2l-dua-glass/", "https://www.swissten.eu/en/wireless-chargers/swissten-bezdratova-nabijecka-3v1/"],
        ["WooCommerce"] = ["https://cleanit.cz/produkt/clean-it-stlaceny-plyn-600ml/", "https://amazfit.cz/produkt/amazfit-t-rex-dual-solar/"],
        ["Upgates"] = ["https://www.domo-elektro.cz/p/domo-do310kp-dvouplotynkovy-varic-elektricky", "https://www.krbylevne.cz/p/haas-sohn-krbova-kamna-nivala-s-vymenikem-antracit-seda-dlazba"],
        ["PrestaShop"] = ["https://www.orava.eu/cz/cs/32-smart-hd-televize-vidaa-lt-851-led-h95b", "https://www.kohersen.pl/blendery/1493-blender-reczny-kohersen-stainless-steel-smart-5901783990111.html"]
    };

    /// <summary>Name of the web a sample belongs to: a product page, or an EPREL number.</summary>
    private static string? NameOf(string sample) => Eprel.Number(sample) is { Length: > 0 } ? EprelName : Uri.TryCreate(sample, UriKind.Absolute, out var page) ? Sites.Find(page)?.Name : null;

    internal static IEnumerable<string> SamplesOf(string name, string? own) => Shops.TryGetValue(name, out var shops) ?
        shops.Prepend(own).OfType<string>().Distinct() : Samples.Prepend(own).OfType<string>().Where(sample => NameOf(sample) == name).Distinct();

    /// <summary>The samples completed by products whose whole download succeeded.</summary>
    public static IReadOnlyDictionary<string, string> Learn(IReadOnlyDictionary<string, string> samples, IEnumerable<(HarvestProduct Product, ProductResult Result)> results)
    {
        var next = new Dictionary<string, string>(samples);
        foreach (var (product, result) in results)
        {
            if (product.Eprel is { } number && result is { Label: "", Sheet: "" }) next[EprelName] = number;
            foreach (var link in result.Links)
                if (link is { Saved: > 0, Error: null, Detected: false } && (NameOf(link.Link) ?? link.Source) is { } name && (Shops.ContainsKey(name) || NameOf(link.Link) != null)) next[name] = link.Link;
        }
        return next;
    }

    /// <summary>Loads the sample of every web and downloads its first picture into a temporary folder. The progress gets every finished web.</summary>
    public async Task<IReadOnlyList<SiteCheckResult>> CheckSitesAsync(IReadOnlyDictionary<string, string> samples, IProgress<SiteCheckResult>? progress = null, CancellationToken cancellation = default)
    {
        string folder = Directory.CreateTempSubdirectory("harvester-kontrola-").FullName;
        try
        {
            var results = new SiteCheckResult[Checked.Count];
            await Parallel.ForEachAsync(Enumerable.Range(0, results.Length), new ParallelOptions { MaxDegreeOfParallelism = AtOnce, CancellationToken = cancellation }, async (index, token) =>
            {
                string name = Checked[index];
                SiteCheckResult? worst = null;
                int number = 0;
                // A failed sample can be only discontinued, so the web is judged after the other ones.
                foreach (string sample in SamplesOf(name, samples.GetValueOrDefault(name)))
                {
                    var (state, text) = await CheckAsync(name, sample, Path.Combine(folder, $"{index}-{number++}"), token).ConfigureAwait(false);
                    if (worst == null || state < worst.State) worst = new(name, state, text, sample);
                    if (state == SiteState.Works) break;
                }
                results[index] = worst!;
                progress?.Report(worst!);
            }).ConfigureAwait(false);
            return results;
        }
        finally
        {
            try { Directory.Delete(folder, true); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { } // only temporary pictures are left behind
        }
    }

    private async Task<(SiteState, string)> CheckAsync(string name, string sample, string folder, CancellationToken token)
    {
        Directory.CreateDirectory(folder);
        if (Eprel.Number(sample) is { Length: > 0 } number)
        {
            var label = (await _save([Request("kontrola", Eprel.LabelAddress(number), 0, null)], folder, ImageConversionPresets.EnergyLabel, token).ConfigureAwait(false))[0];
            string? wrong = Saved(label) ? null : "štítek: " + Reason(label.Diagnostic);
            if (await SheetAsync(number, Path.Combine(folder, "infolist.pdf"), token).ConfigureAwait(false) is { Length: > 0 } sheet) wrong = (wrong == null ? "" : wrong + ", ") + "infolist: " + sheet;
            token.ThrowIfCancellationRequested();
            return wrong == null ? (SiteState.Works, "štítek i infolist se stáhly") : (Gone(wrong) ? SiteState.NoSample : SiteState.Unreachable, wrong);
        }
        var page = new Uri(sample);
        var site = Sites.Find(page);
        var gallery = site != null ? await _galleries.ReadAsync(page, token).ConfigureAwait(false) : await _galleries.DetectAsync(page, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        // A shop that moved to another platform says nothing about this one.
        if (site == null && gallery.Succeeded && gallery.Source != name) return (gallery.Source == null ? SiteState.Changed : SiteState.NoSample, "ukázkový obchod " + (gallery.Source == null ? "má galerii jinak než dřív" : "je teď na platformě " + gallery.Source));
        if (!gallery.Succeeded)
        {
            string error = Reason(gallery.Error)!;
            if (gallery.Error!.Contains(GalleryReader.NotFound, StringComparison.Ordinal) || gallery.Error.Contains(GalleryReader.NoData, StringComparison.Ordinal) || gallery.Error == GalleryReader.NotFoundHere) return (SiteState.Changed, "na stránce produktu se nenašla galerie");
            return Gone(gallery.Error) ? (SiteState.NoSample, "ukázkový produkt už na webu není") : (SiteState.Unreachable, error);
        }
        var picture = (await _save([Request("kontrola", gallery.Images[0], 0, site, gallery.ImageHeaders)], folder, ImageConversionPresets.ProductPhoto, token).ConfigureAwait(false))[0];
        if (TooBig(picture) && site?.Smaller?.Invoke(gallery.Images[0]) is { } smaller)
            picture = (await _save([Request("kontrola", smaller, 0, site)], folder, ImageConversionPresets.ProductPhoto, token).ConfigureAwait(false))[0];
        token.ThrowIfCancellationRequested();
        return Saved(picture) ? (SiteState.Works, $"obrázků v galerii: {gallery.Images.Count}, první se stáhl") : (SiteState.Unreachable, "galerie se našla, ale obrázek nejde stáhnout: " + Reason(picture.Diagnostic));
    }

    private static bool Gone(string error) => error.Contains(GalleryReader.Gone, StringComparison.Ordinal) || error.Contains("HTTP 404", StringComparison.Ordinal) || error.Contains("HTTP 410", StringComparison.Ordinal);
}
