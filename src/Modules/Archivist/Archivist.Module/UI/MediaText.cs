using System.Diagnostics;
using System.Globalization;
using RadimHub.Archivist;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>AR-07B: the backup and the restore of the media in words. A quick check is never called a verification of the content.</summary>
internal static class MediaText
{
    private static readonly CultureInfo Czech = CultureInfo.GetCultureInfo("cs-CZ");
    private const int Listed = 300; // a longer list is cut, with the number of the rest

    public const string NotEncrypted = "Obsah úložiště není šifrovaný: kdo má přístup ke složce, otevře i obrázky.";
    public const string ManualOnly = "Automatický plán RadimNexusu zálohuje jen katalogy, originály obrázků nikdy.";
    public const string KeepArchive = "Katalogovou zálohu si uchovejte mimo automatické zálohy, které RadimNexus časem maže. Bez ní půjdou obnovit jen obrázky, ne katalog a obrázky společně.";

    public static string When(DateTimeOffset at) => at.ToLocalTime().ToString("d. M. yyyy H:mm", Czech);
    public static string When(DateTime utc) => When(new DateTimeOffset(utc, TimeSpan.Zero));
    public static string Size(long bytes) => bytes switch
    {
        0 => "0 B",
        < 1L << 20 => $"{Math.Max(1, bytes >> 10).ToString("N0", Czech)} kB",
        < 1L << 30 => $"{(bytes / (double)(1L << 20)).ToString("N1", Czech)} MB",
        _ => $"{(bytes / (double)(1L << 30)).ToString("N2", Czech)} GB"
    };
    public static string Files(long count) => CatalogText.Count(count, "soubor", "soubory", "souborů");
    private static string Name(string text) => "„" + CatalogText.OneLine(text, 80) + "“";
    private static string Links(int count) => CatalogText.Count(count, "vazba", "vazby", "vazeb");
    public static string Contents(MediaSnapshot snapshot) => $"{Files(snapshot.Files.Count)} · {Size(snapshot.Bytes)}";

    public static string Progress(MediaProgress p) => p.Phase
        + (p.AllFiles > 0 ? $" · {p.Files.ToString("N0", Czech)} z {p.AllFiles.ToString("N0", Czech)} souborů" : p.Files > 0 ? $" · {Files(p.Files)}" : "")
        + (p.AllBytes > 0 ? $" · {Size(p.Bytes)} z {Size(p.AllBytes)}" : "")
        + (p.Reused > 0 ? $" · už uložených {p.Reused.ToString("N0", Czech)}" : "");

    public static (string Text, bool Bad) State(MediaStatus status) => status.Look.State switch
    {
        RepositoryState.NotSet => ("Není vybrané.", false),
        RepositoryState.Ready when status.Problem != null => (status.Problem, true),
        RepositoryState.Ready => ($"Dostupné · založené {When(status.Look.CreatedUtc!.Value)} · " + (status.Snapshots.Count == 0 ? "zatím bez záloh" : CatalogText.Count(status.Snapshots.Count, "záloha", "zálohy", "záloh"))
            + (status.Snapshots.Count(s => s.Snapshot == null) is > 0 and var bad ? $", z toho nepoužitelných {bad}" : ""), status.Snapshots.Any(s => s.Snapshot == null)),
        RepositoryState.Empty => ("Složka je prázdná, úložiště v ní není. Vyberte ji znovu, pokud se má založit nové.", true),
        RepositoryState.Missing => ("Teď není dostupné. Disk nebo síť může být odpojená; nastavení zůstává.", true),
        RepositoryState.NoAccess => ("K úložišti teď není přístup; nastavení zůstává.", true),
        _ => (Refusal(status.Look.State), true)
    };

    /// <summary>Why a folder cannot become the repository.</summary>
    public static string Refusal(RepositoryState state) => state switch
    {
        RepositoryState.Foreign => "Ve složce jsou jiné soubory, proto v ní úložiště nevznikne. Nic se v ní nezměnilo. Vyberte jinou, prázdnou složku.",
        RepositoryState.Newer => "Úložiště založila novější verze Heritage. Tahle ho neumí, nic se v něm nezměnilo.",
        RepositoryState.Damaged => "Úložiště má poškozený popis, proto se nepoužije. Vraťte soubor repository.json z jeho kopie. Nic se nezměnilo.",
        RepositoryState.Refused => "Tuhle složku nejde použít. Vede k ní odkaz, nebo není na místním, výměnném ani síťovém disku.",
        RepositoryState.NoAccess => "Ke složce není přístup.",
        _ => "Složka není dostupná."
    };

    public static string Reason(string reason) => reason switch
    {
        MediaReason.Missing => "soubor, na který odkazuje katalog, chybí",
        MediaReason.OutsideScope => "vazba nevede do složky médií",
        MediaReason.NoMediaFolder => "katalog nemá nastavenou složku médií",
        MediaReason.RootMissing => "celá složka médií teď není dostupná",
        MediaReason.RootNoAccess => "ke složce médií není přístup, neví se, co v ní je",
        MediaReason.FolderNoAccess => "k podsložce není přístup, neví se, co v ní je",
        MediaReason.FolderLink => "podsložka je odkaz jinam, její obsah se nezálohuje",
        MediaReason.FileNoAccess => "soubor nejde přečíst, nebo ho používá jiný program",
        MediaReason.FileLink => "soubor je odkaz jinam",
        MediaReason.NotLocal => "soubor je jen v cloudu, není stažený",
        _ => "název, který by na jiném disku nešel bezpečně obnovit"
    };

    private static void Exceptions(ReportText text, IReadOnlyList<MediaException> exceptions, Func<string, string> root, Func<string, string> catalog)
    {
        foreach (var group in exceptions.GroupBy(e => e.Reason).OrderByDescending(g => g.Count()))
        {
            int links = group.Sum(e => e.Links);
            text.Warning($"{char.ToUpper(Reason(group.Key)[0], Czech)}{Reason(group.Key)[1..]}: {group.Count().ToString("N0", Czech)}×" + (links > 0 ? $", {Links(links)} katalogu" : ""));
            foreach (var e in group.Take(Listed))
                text.Muted("   " + string.Join(" · ", new[] { e.Root != null ? root(e.Root) : null, e.Path is { } path ? CatalogText.OneLine(path, 160) : null, e.Catalog != null ? "katalog " + catalog(e.Catalog) : null, e.Link is { } link ? "záznam " + CatalogText.OneLine(link, 60) : null }.OfType<string>()));
            if (group.Count() > Listed) text.Muted($"   a dalších {(group.Count() - Listed).ToString("N0", Czech)}");
        }
    }

    public static (string Text, bool Warn) CatalogAgeDiagnostic(CatalogStore store, MediaSnapshot? lastMedia, ICatalogBackupBridge bridge, CancellationToken token)
    {
        CatalogBackupMatch? latest;
        string? currentFp = null;
        try
        {
            latest = bridge.FindLatestArchiveAsync(token).GetAwaiter().GetResult();
            try { currentFp = MediaBackup.CurrentFingerprint(store, token); } catch (Exception) { }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception) { return ("Stav katalogové zálohy v Backup V2 se nepodařilo přečíst.", true); }

        if (latest == null)
            return ("Katalog zatím nemá zálohu v Backup V2 RadimNexusu (vytvořte ji v Nastavení RadimNexusu › Zálohování). Pouze diagnostika.", true);

        bool catalogChanged = currentFp != null && !string.Equals(latest.Fingerprint, currentFp, StringComparison.Ordinal);
        string kind = latest.IsManaged ? "automatická" : "ruční";
        if (lastMedia == null)
            return ($"Poslední záloha katalogu ({kind}): {When(latest.CreatedUtc)}" + (catalogChanged ? " · katalog se od ní změnil." : " · odpovídá aktuálnímu katalogu.") + " Pouze diagnostika.", catalogChanged);

        TimeSpan diff = (lastMedia.CreatedUtc - latest.CreatedUtc).Duration();
        bool ageMismatch = diff > TimeSpan.FromHours(1) || catalogChanged;
        string note = $"Poslední záloha katalogu ({kind}): {When(latest.CreatedUtc)}";
        if (ageMismatch)
            note += catalogChanged
                ? " · katalog se od zálohy změnil (rozdíl oproti záloze galerie – pouze diagnostika, zálohy jsou nezávislé)."
                : $" · rozdíl stáří oproti záloze galerie ({FormatAgeDiff(diff)} – pouze diagnostika, zálohy jsou nezávislé).";
        else
            note += " · časově blízká záloze galerie (pouze diagnostika, zálohy jsou nezávislé).";
        return (note, ageMismatch);
    }

    private static string FormatAgeDiff(TimeSpan diff) => diff.TotalDays >= 1
        ? CatalogText.Count((long)Math.Round(diff.TotalDays), "den", "dny", "dní")
        : CatalogText.Count(Math.Max(1, (long)Math.Round(diff.TotalHours)), "hodina", "hodiny", "hodin");

    public static ReportText Plan(MediaPlan plan, CatalogBackupMatch? latestCatalog = null, string? currentCatalogFingerprint = null)
    {
        var text = new ReportText();
        text.Title(plan.Complete ? "Náhled zálohy galerie" : "Náhled neúplné zálohy galerie");
        text.Pair("Originály", $"{Files(plan.Files)} · {Size(plan.Bytes)}");
        text.Pair("Z toho nespárované", plan.Unpaired == 0 ? "žádné" : $"{Files(plan.Unpaired)} bez záznamu v katalogu, v záloze budou také");
        text.Pair("Nově se zapíše", plan.NewBytesExact ? Size(plan.NewBytes) : $"nejvýš {Size(plan.NewBytes)}, přesně se to ukáže až po přečtení");
        text.Pair("Volné místo", plan.FreeSpace is { } free ? Size(free) : "nejde zjistit");
        text.Pair("Čtení", plan.ReadEverything ? "s ověřením obsahu: přečtou se všechny originály a ověří se i všechny objekty, které záloha použije" : "rychlé: nezměněné originály se znovu nečtou, obsah uložených objektů se neověřuje");
        if (plan.IsIndependent)
        {
            text.Pair("Rozsah", "pouze originální obrázky (galerie), bez náhledů a mezipaměti; katalog řeší Backup V2 RadimNexusu");
            if (latestCatalog == null)
                text.Warning("Diagnostika: v Backup V2 RadimNexusu zatím nebyla nalezena katalogová záloha Heritage. Záloha galerie proběhne nezávisle; katalog zazálohujte v Nastavení RadimNexusu.");
            else if (currentCatalogFingerprint != null && !string.Equals(latestCatalog.Fingerprint, currentCatalogFingerprint, StringComparison.Ordinal))
                text.Muted($"Diagnostika: poslední záloha katalogu v Backup V2 je z {When(latestCatalog.CreatedUtc)} a katalog se od ní změnil (pouze informace – zálohy jsou nezávislé).");
            else
                text.Pair("Katalog (Backup V2)", $"poslední záloha z {When(latestCatalog.CreatedUtc)} (pouze diagnostika)");
        }
        else if (plan.CatalogBackup is { } paired)
        {
            text.Pair("Katalogová záloha", $"{CatalogText.OneLine(paired.HintName, 100)} · {When(paired.CreatedUtc)}, odpovídá katalogům");
        }
        if (plan is { ReadEverything: true, HoldsObjects: false }) text.Muted("Úložiště je v síti. Heritage v něm nepozná, jestli se přečtený objekt ještě před koncem zálohy nezměnil, proto zálohu neoznačí za úplně ověřenou. Jistotu o obsahu dá Ověřit úložiště.");
        if (plan.FreeSpace is { } space && space < plan.NewBytes) text.Warning("Místa nemusí být dost. Záloha se zastaví dřív, než by něco vzniklo jen zčásti.");
        if (!plan.Complete)
        {
            text.Section("Co v záloze nebude");
            Exceptions(text, plan.Exceptions, r => plan.Roots.First(p => p.Id == r).Folder, c => Name(plan.Catalogs.First(k => k.Id == c).Name));
            text.Muted("Neúplná záloha zůstane navždy označená jako neúplná. Dostupné obrázky z ní obnovíte samostatně.");
        }
        text.Section("Složky médií");
        if (plan.Roots.Count == 0) text.Muted("Žádný katalog nemá nastavenou složku médií.");
        foreach (var root in plan.Roots) text.Text($"{root.Folder}\n   {(root.Available ? $"{Files(root.Files)} · {Size(root.Bytes)}" : "nedostupná")}" + (root.Parent != null ? " · leží uvnitř jiné zálohované složky" : ""));
        text.Section("Katalogy");
        foreach (var catalog in plan.Catalogs) Catalog(text, catalog);
        if (plan.Excluded.Count > 0)
        {
            text.Section("Vynechané mezipaměti a dočasné soubory");
            foreach (string path in plan.Excluded.Take(Listed)) text.Muted("   " + CatalogText.OneLine(path, 160));
            if (plan.Excluded.Count > Listed) text.Muted($"   a dalších {plan.Excluded.Count - Listed}");
        }
        text.Section("Než začnete");
        text.Muted(NotEncrypted);
        text.Muted("Během zálohy můžete v Heritage pracovat. Změny obrázků nebo složek během čtení Heritage pozná a zálohu bezpečně odmítne, aby nevznikl nekonzistentní záznam.");
        return text;
    }

    private static void Catalog(ReportText text, MediaCatalogEntry catalog) => text.Text(Name(catalog.Name) + " · " + (catalog.Root == null && catalog.Links == 0 ? "bez médií" : Links(catalog.Links))
        + (catalog.WithoutPath > 0 ? $", obrázků bez souboru {catalog.WithoutPath}" : ""));

    public static string Done(MediaBackupResult result) => (result.Snapshot.Complete ? "Záloha médií je hotová: " : "Neúplná záloha médií je hotová, chybějící věci jsou v jejím popisu: ")
        + $"{Contents(result.Snapshot)}. Nově uložených {result.NewObjects.ToString("N0", Czech)} ({Size(result.BytesWritten)}), už dříve uložených {result.ReusedFiles.ToString("N0", Czech)}. "
        + (result.ContentVerified ? $"Obsah je ověřený: {CatalogText.Count(result.VerifiedObjects, "objekt", "objekty", "objektů")} v úložišti."
            : result.ContentRead ? $"Přečtený obsah souhlasil ({CatalogText.Count(result.VerifiedObjects, "objekt", "objekty", "objektů")}), záloha ale není úplně ověřená: objekty nešlo až do jejího konce chránit před změnou. Obsah potvrdí Ověřit úložiště."
            : "U dříve uložených objektů se kontrolovala jen délka, ne obsah.");

    public static ReportText Snapshot(SnapshotEntry entry, MediaCheckNote? check)
    {
        var text = new ReportText();
        if (entry.Snapshot is not { } s) { text.Title("Nepoužitelná záloha"); text.Pair("Záznam", entry.Name); text.Warning(entry.Problem ?? ""); return text; }
        text.Title($"{(s.Complete ? "Úplná" : "Neúplná")} záloha z {When(s.CreatedUtc)}");
        text.Pair("Originály", Contents(s));
        Archive(text, s);
        if (check is { Healthy: false } && s.Files.Any(f => check.Damaged.Contains(f.Sha256))) text.Warning("Poslední ověření našlo v téhle záloze poškozené objekty. Obnova se u nich zastaví.");
        if (s.Complete) text.Muted("Úplná znamená, že v ní nechybí žádný soubor. Obsah uložených objektů potvrdí Ověřit úložiště.");
        else
        {
            text.Section("Co v záloze není");
            Exceptions(text, s.Exceptions, r => Name(s.Roots.First(x => x.Id == r).Label), c => Name(s.Catalogs.First(x => x.Id == c).Name));
        }
        text.Section("Složky");
        foreach (var root in s.Roots) text.Text($"{Name(root.Label)} · {Files(s.Files.Count(f => f.Root == root.Id))}" + (root.Parent is { } parent ? $" · podsložka {CatalogText.OneLine(root.Folder, 80)} ve složce {Name(s.Roots.First(x => x.Id == parent).Label)}" : ""));
        text.Section("Katalogy");
        foreach (var catalog in s.Catalogs) Catalog(text, catalog);
        return text;
    }

    private static void Archive(ReportText text, MediaSnapshot s)
    {
        if (s.CatalogBackup is not { } paired)
        {
            text.Pair("Typ zálohy", "samostatná záloha galerie (v2, nezávislá na katalogové záloze Backup V2)");
            return;
        }
        text.Pair("Katalogová záloha (R4 v1)", $"{CatalogText.OneLine(paired.HintName, 100)} · {When(paired.CreatedUtc)}");
        text.Pair("ID zálohy", paired.BackupId.ToString("D"));
        text.Pair("Otisk katalogů", paired.Fingerprint[..16] + "…");
    }

    public static ReportText Plan(MediaRestorePlan plan)
    {
        var text = new ReportText();
        text.Title(plan.Coordinated ? "Náhled společné obnovy" : "Náhled obnovy obrázků");
        text.Pair("Záloha", $"{(plan.Snapshot.Complete ? "úplná" : "neúplná")} z {When(plan.Snapshot.CreatedUtc)} · {Contents(plan.Snapshot)}");
        Archive(text, plan.Snapshot);
        text.Section("Kam se obnoví");
        foreach (var target in plan.Targets) text.Text($"{Name(target.Label)} → {target.Folder}\n   {Files(target.Files)} · {Size(target.Bytes)}");
        foreach (var space in plan.Space)
            if (space.Free is { } free) text.Pair("Místo na disku " + space.Drive, $"potřeba {Size(space.Needed)}, volných {Size(free)}");
            else text.Warning($"Na disku {space.Drive} nejde zjistit volné místo. Potřeba je {Size(space.Needed)}.");
        if (!plan.Snapshot.Complete)
        {
            text.Section("Co se neobnoví, protože to v záloze není");
            Exceptions(text, plan.Snapshot.Exceptions, r => Name(plan.Snapshot.Roots.First(x => x.Id == r).Label), c => Name(plan.Snapshot.Catalogs.First(x => x.Id == c).Name));
        }
        text.Section(plan.Coordinated ? "Jak to půjde dál" : "Co se stane");
        if (plan.Coordinated)
        {
            text.Text("1. Obrázky se obnoví do nových složek a ověří se jejich obsah.");
            text.Text("2. Katalogy potom obnovíte sami v Nastavení RadimNexusu › Zálohování › Obnova. Nahradí se tím všechny současné katalogy, neslučují se.");
            text.Text("3. Po restartu tady potvrdíte nové složky. Do té doby s obnovenými obrázky žádný katalog nepracuje.");
        }
        else text.Text("Obrázky se zapíší do vybraných složek a ověří se jejich obsah. Žádný katalog se k nim sám nepřipojí.");
        text.Muted("Původní složky, úložiště ani současné katalogy se nezmění. Nic se nepřepisuje.");
        return text;
    }

    /// <summary>The files are there, only the note is not.</summary>
    public const string RestoreNotNoted = "Stav obnovy se ale nepodařilo uložit, proto ji Heritage dál vede jako neuzavřenou. Zvolte Dokončit: soubory se jen zkontrolují a nic se nepřepíše.";

    /// <param name="left">What is still waiting after the cancellation.</param>
    public static string RestoreStopped(PendingMediaRestore? left) => left?.Stage switch
    {
        null => "Obnova médií byla přerušena. Její nedokončená data se uklidila, nic se nepřepsalo.",
        MediaRestoreStage.Publishing => "Dokončování obnovy bylo přerušeno. Soubory, které už jsou na místě, tam zůstaly a nic se nepřepsalo. Obnovu můžete dokončit nebo uklidit.",
        _ => "Obnova médií byla přerušena, ale úklid jejích dat se nepodařilo uzavřít. Nic se nepřepsalo, zvolte Uklidit nebo Dokončit."
    };

    public static string Done(RestoreCleanup done) => (done.Published.Count == 0 ? "" : done.Whole ? $"Obnovené soubory už byly na místě a zůstaly ve složce {string.Join(", ", done.Published)}. " : $"Část obnovených souborů zůstala ve složce {string.Join(", ", done.Published)}. ")
        + (done.Left.Count > 0 ? "V pracovní složce zůstaly soubory, které nejsou z obnovy nebo je někdo změnil. " : "")
        + (!done.StateSaved ? "Rozpracovaná data jsou uklizená, ale nepodařilo se to uložit, proto obnova dál čeká. Úklid zopakujte." : done.Published.Count + done.Left.Count > 0 ? "Uklizeno." : "Uklizeno, cílové složky jsou bez dat obnovy.");

    public static ReportText Done(MediaRestoreResult result, string? archive)
    {
        var text = new ReportText();
        text.Title(result.StateSaved ? "Obrázky jsou obnovené" : "Obrázky jsou obnovené, obnova ale není uzavřená");
        if (!result.StateSaved) text.Warning(RestoreNotNoted);
        text.Pair("Obnoveno", $"{Files(result.Files)} · {Size(result.Bytes)}, obsah každého je ověřený");
        foreach (var target in result.Targets) text.Text($"{Name(target.Label)} → {target.Folder}");
        if (result.InexactTimes > 0) text.Warning($"{Files(result.InexactTimes)} nemá přesně původní čas změny: cílový disk ho neuložil, nebo se změnil až na místě. Obsah je v pořádku.");
        if (!result.Snapshot.Complete) text.Warning($"Záloha byla neúplná, chybí v ní {CatalogText.Count(result.Snapshot.Exceptions.Count, "položka", "položky", "položek")}. Seznam je v popisu zálohy.");
        if (result.Foreign.Count > 0)
        {
            text.Section("Cizí soubory");
            text.Muted("Objevily se v cílových složkách během obnovy. Nejsou ze zálohy a zůstaly na místě.");
            foreach (string file in result.Foreign.Take(Listed)) text.Muted("   " + file);
        }
        if (result is { Coordinated: true, StateSaved: false }) text.Muted("Katalogy zatím neobnovujte. Další postup se ukáže, až se obnova uzavře.");
        else if (result.Coordinated)
        {
            text.Section("Teď obnovte katalogy");
            text.Text("1. Otevřete Nastavení RadimNexusu › Zálohování › Obnova.");
            text.Text($"2. Vyberte tuhle zálohu, komponentu Heritage a režim Nahradit:\n   {archive}");
            text.Text("3. Po restartu se vraťte do Nastavení Heritage a potvrďte Připojit.");
            text.Muted("Dokud to neuděláte, obrázky zůstávají nepřipojené a současné katalogy beze změny.");
        }
        else text.Muted("K žádnému katalogu nejsou připojené. Když je chcete používat, nastavte u katalogu novou složku médií.");
        return text;
    }

    public static ReportText Check(RepositoryCheck check)
    {
        var text = new ReportText();
        text.Title(check.Healthy ? "Úložiště je v pořádku" : "Úložiště má poškozená data");
        text.Pair("Ověřeno", $"{CatalogText.Count(check.Snapshots, "záloha", "zálohy", "záloh")} · {CatalogText.Count(check.Objects, "objekt", "objekty", "objektů")} · {Size(check.Bytes)}, přečtený celý obsah");
        if (check.BadSnapshots.Count > 0) { text.Section("Nepoužitelné zálohy"); foreach (var bad in check.BadSnapshots.Take(Listed)) text.Warning($"{bad.Name}: {bad.Problem}"); }
        if (check.Damaged.Count > 0)
        {
            text.Section("Poškozené objekty");
            foreach (var d in check.Damaged.Take(Listed)) text.Warning($"{d.Place} · {d.Kind switch { "missing" => "chybí", "length" => "jiná délka", "content" => "jiný obsah", _ => "nejde přečíst" }} · dotčených záloh {d.Snapshots.Count}");
            if (check.Damaged.Count > Listed) text.Warning($"a dalších {check.Damaged.Count - Listed}");
            text.Text("Jak to napravit: vraťte na jejich místo neporušenou kopii z jiné zálohy úložiště. Když ji nemáte, přesuňte poškozený soubor mimo úložiště a spusťte zálohu médií. Pokud originál ještě existuje, uloží se znovu.");
        }
        if (check.Orphans.Count + check.Unknown.Count + check.Unfinished > 0)
        {
            text.Section("Bez vlivu na zálohy");
            if (check.Orphans.Count > 0) text.Muted($"Objektů, které žádná záloha nepotřebuje: {check.Orphans.Count.ToString("N0", Czech)}. Vznikají po přerušené záloze a příští je může využít.");
            if (check.Unfinished > 0) text.Muted($"Nedokončených operací jiného počítače nebo profilu: {check.Unfinished}.");
            foreach (string unknown in check.Unknown.Take(Listed)) text.Muted("Cizí soubor: " + unknown);
        }
        text.Muted("Ověření nic neopravilo ani nesmazalo.");
        return text;
    }

    public static ReportText Connection(MediaConnection connection, bool standalone = false)
    {
        var text = new ReportText();
        text.Title(connection.Problems.Count == 0 ? "Připojit obnovená média" : "Média nejde připojit");
        text.Pair("Katalogy", standalone
            ? connection.Problems.Count == 0 ? "všechny obrazové vazby katalogů souhlasí s obnovenými soubory" : "nalezen nesoulad vazeb – původní vazby ani složky se nepřepíší"
            : "odpovídají spárované záloze");
        text.Pair("Ověřeno", Files(connection.Files) + (connection.Problems.Count == 0 ? ", všechny v pořádku" : $", problémů {connection.Problems.Count.ToString("N0", Czech)}"));
        if (connection.Problems.Count > 0)
        {
            text.Section("Problémy");
            foreach (var p in connection.Problems.Take(Listed))
                text.Warning($"{CatalogText.OneLine(p.Path, 160)} · {(p.Kind switch { "content" => "jiný obsah než v záloze", "catalogMismatch" => "nesoulad katalogu", _ => "chybí nebo nejde přečíst" })}");
            text.Text(standalone
                ? "Obnovené soubory zůstávají na disku beze změny; žádné vazby katalogu ani stávající složky médií nebyly přepsány. Pokud chcete použít obnovenou složku ručně, nastavte ji u konkrétního katalogu a spusťte Diagnostiku médií."
                : "Obnovte média znovu do jiné prázdné složky.");
        }
        text.Section("Složky médií");
        foreach (var row in connection.Rows) text.Text($"{Name(row.Name)} · {Links(row.Links)}\n   dosud: {row.Before ?? "nenastavena"}\n   nově: {row.After ?? "beze změny, katalog je bez médií"}");
        text.Muted("Zapíše se jen umístění složek na tomto počítači. Katalogy ani obrázky se nezmění.");
        return text;
    }
}

/// <summary>Passes the progress to the Shell and to the screen, but not more often than anybody can read it.</summary>
internal sealed class MediaRelay(IProgress<double> shell, IProgress<MediaProgress> screen) : IProgress<MediaProgress>
{
    private readonly Stopwatch _since = Stopwatch.StartNew();
    private string? _phase;
    public void Report(MediaProgress value)
    {
        if (value.Phase == _phase && _since.ElapsedMilliseconds < 120) return;
        _phase = value.Phase;
        _since.Restart();
        shell.Report(value.Share);
        screen.Report(value);
    }
}

/// <summary>A result or a last question with a longer text.</summary>
internal sealed class MediaReportDialog : ArchivistDialog
{
    public MediaReportDialog(DialogTheme look, string title, ReportText report, string? ok = null, bool allowed = true) : base("ArchivistMediaReport", title, look, new(700, 500), sizable: true)
    {
        MinimumSize = new(520, 380);
        View = new("ArchivistMediaReportText", title) { Dock = DockStyle.Fill };
        View.ApplyTheme(look.Tokens with { Canvas = look.Tokens.Panel }, look.Ink, look.Dark);
        View.Show(report);
        Row(View, fill: true);
        var close = new Controls.FluentButton { Name = "ArchivistMediaReportClose", Text = ok == null ? "Zavřít" : "Zrušit", DialogResult = DialogResult.Cancel };
        if (ok == null) Buttons(close);
        else
        {
            var run = new Controls.FluentButton { Name = "ArchivistMediaReportOk", Text = ok, Width = 110, Primary = true, Enabled = allowed, DialogResult = DialogResult.OK };
            Buttons(run, close);
        }
        CancelButton = close;
        Shown += (_, _) => close.Focus();
        Ready();
    }

    internal ReportView View { get; }
}
