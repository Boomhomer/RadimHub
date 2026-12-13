using RadimHub.Backup;
using RadimHub.Backup.V2;
using System.Text;
using static RadimHub.Backup.AutomaticEvidence;

namespace RadimHub.Shell.BackupV2;

/// <summary>
/// SPB-V2-07B-INT-3: the capacity overview of one managed profile, built only from the engine's own read-only probes
/// (<c>InspectManaged</c>, <c>DescribeManaged</c>) and the volume's free space. Every figure stays separate; nothing is
/// netted against another unless the engine does the same, and every gap in the evidence is named as uncertainty. No
/// path, reason text, exception or user data is shown, and nothing is repaired, exported or written.
/// </summary>
internal static class SpaceView
{
    internal sealed record Capacity(
        long Recorded, long ReservedUnresolved, long? ActiveCapture, bool ActiveUnknown, long? Room,
        int Pinned, long PinnedBytes, int Unnumbered, long UnnumberedBytes, int Historical, long HistoricalBytes,
        int Removals, int SidecarFiles, long SidecarBytes, int UnreferencedStaging, long? PhysicalFree,
        string[] Uncertain);

    internal static string Bytes(long n) => $"{n / 1048576m:N3} MiB ({n:N0} B)";
    internal static string Copy(MirrorState state) => state switch
    {
        MirrorState.LocalOnly => "výslovně jen místní", MirrorState.None => "nevyžádána", MirrorState.Pending => "čeká", MirrorState.Copying => "kopíruje se",
        MirrorState.Verified => "ověřena", MirrorState.Failed => "chyba", MirrorState.Cancelled => "zrušena",
        MirrorState.Uncertain => "nejistá", MirrorState.NeedsDecision => "nutné rozhodnutí po potížích s přenosem",
        _ => "nedoloženo"
    };

    /// <summary>The separate figures; null when the evidence itself cannot be read.</summary>
    internal static Capacity? Measure(ManagedIndex? m, ManagedFootprint? f, long? physicalFree)
    {
        if (m == null || f == null) return null;
        var uncertain = new List<string>();
        long? active = null;
        bool unknown = false;
        if (m.Capture is { } capture)
        {
            // The running capture is not among the unresolved reservations; its limit is the engine's own reservation.
            if (capture.Limit is long limit) active = limit;
            else { unknown = true; uncertain.Add("Aktivní pořízení nemá doloženou rezervaci; zůstatek nelze určit."); }
            uncertain.Add("Výsledek aktivního pořízení není znám.");
        }
        long? room = unknown ? null : f.Room - (active ?? 0);
        if (room < 0) uncertain.Add($"Rezervace aktivního pořízení přesahuje zůstatek o {Bytes(-room.Value)}.");
        var pinned = m.Backups.Where(b => b.Pinned).ToArray();
        var unnumbered = m.Backups.Where(b => b.Sequence == null).ToArray();
        var historical = m.Backups.Where(b => b.HistoricalRevision != null).ToArray();
        int removals = m.Open.Count(u => u.Kind == UnresolvedOperation.Removal) + (m.Deleting == null ? 0 : 1);
        if (m.Open.Any(u => u.Kind == UnresolvedOperation.Capture)) uncertain.Add("Nejasná pořízení drží rezervaci do rozhodnutí.");
        if (removals > 0) uncertain.Add("Odstranění není doloženo; dotčené zálohy zůstávají v součtu.");
        if (f.SidecarFiles > 0 || f.UnreferencedStaging.Length > 0)
            uncertain.Add("Doprovodné a pracovní soubory nejsou v rozpočtu; jejich vlastnictví není doloženo.");
        if (physicalFree == null) uncertain.Add("Volné místo svazku nebylo zjištěno.");
        else if (physicalFree < Budgets.GiB * 2) uncertain.Add("Na svazku zbývá méně než fyzická rezerva 2 GiB.");
        return new(f.RecordedBytes, f.ReservedBytes, active, unknown, room is < 0 ? 0 : room,
            pinned.Length, pinned.Sum(b => b.Size), unnumbered.Length, unnumbered.Sum(b => b.Size),
            historical.Length, historical.Sum(b => b.Size), removals, f.SidecarFiles, f.SidecarBytes,
            f.UnreferencedStaging.Length, physicalFree, [.. uncertain]);
    }

    internal static string Describe(Observation<ManagedIndex> index, Observation<ManagedFootprint> space,
        Observation<V2Context.FreeSpace>? volume = null, bool sample = true)
    {
        var t = new StringBuilder(sample
            ? "Ukázka evidence a prostoru • čtení syntetických podkladů, bez přenosů\n"
            : "Evidence a prostor profilu • pouze čtení, bez přenosů\n");
        t.AppendLine($"Rozpočet  •  {RestorePage.Utc(space.At)}");
        var c = Measure(index.Value, space.Value, volume?.Value?.Bytes);
        if (c == null) t.AppendLine("Prostor nelze zjistit. Evidence chybí, je cizí nebo není ověřitelná.");
        else
        {
            t.AppendLine($"Evidováno  •  {Bytes(c.Recorded)}");
            t.AppendLine($"Rezervováno nejasnými pořízeními  •  {Bytes(c.ReservedUnresolved)}");
            t.AppendLine("Rezervace aktivního pořízení  •  " +
                (c.ActiveUnknown ? "neznámá rezervace" : c.ActiveCapture is long a ? Bytes(a) : "žádné aktivní pořízení"));
            t.AppendLine("Zůstatek v logickém stropu 32 GiB  •  " + (c.Room is long r ? Bytes(r) : "nelze určit"));
            t.AppendLine($"Připnuté  •  {c.Pinned}, {Bytes(c.PinnedBytes)}  (do počtu nevstupují, do bajtů ano)");
            t.AppendLine($"Nečíslované  •  {c.Unnumbered}, {Bytes(c.UnnumberedBytes)}  (chráněné, mimo retenci)");
            t.AppendLine($"Historické  •  {c.Historical}, {Bytes(c.HistoricalBytes)}");
            t.AppendLine($"Nedoložená odstranění  •  {c.Removals}");
            t.AppendLine($"Mimo rozpočet  •  doprovodné soubory {c.SidecarFiles}, {Bytes(c.SidecarBytes)}, pracovní bez vazby {c.UnreferencedStaging}");
            t.AppendLine("Volné místo svazku  •  " + (c.PhysicalFree is long p ? $"{Bytes(p)} k {RestorePage.Utc(volume!.At)}" : "nezjištěno") +
                ". Fyzická rezerva 2 GiB.");
            t.AppendLine(c.Uncertain.Length == 0 ? "Nejistota  •  v této kontrole žádná zjištěná" : "Nejistota v této kontrole:");
            foreach (var u in c.Uncertain) t.AppendLine("  – " + u);
            t.AppendLine("Využitelný prostor nelze potvrdit. Pozdní přijetí může překročit rozpočet.");
        }
        t.AppendLine($"Záznamy  •  {RestorePage.Utc(index.At)}");
        if (index.Value is not { } m) return t + "Evidence chybí nebo není ověřitelná.";
        t.AppendLine($"Revize {m.Revision}  •  nepřipnuté {m.Backups.Count(b => !b.Pinned)}.");
        foreach (var b in m.Backups)
        {
            string local = b.Format == 1 ? "úplnost i rozsah nedoloženy" : b.Complete ? "úplná podle evidence" : "neúplná";
            t.AppendLine($"{(sample ? "Ukázka " : "")}V{b.Format}  •  místní {local}, {Bytes(b.Size)}{(b.Pinned ? ", připnuto" : "")}" +
                $"{(b.HistoricalRevision != null ? ", historická" : "")}, " +
                $"pořadí {b.Sequence?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "nedoloženo"}. " +
                $"Externí kopie • {Copy(b.External?.State ?? MirrorState.None)}.");
            t.AppendLine($"  Čas manifestu • {RestorePage.Utc(b.CapturedUtc)}  •  zapsáno do evidence • {RestorePage.Utc(b.PublishedUtc)}");
        }
        if (m.Capture != null) t.AppendLine($"Aktivní pořízení zahájeno {RestorePage.Utc(m.Capture.Started)}. Výsledek neznámý.");
        t.AppendLine($"Nejasná pořízení {m.Open.Count(u => u.Kind == UnresolvedOperation.Capture)}, " +
            $"odstranění {m.Open.Count(u => u.Kind == UnresolvedOperation.Removal)}, " +
            $"potvrzené a stále chráněné {m.Open.Count(u => u.Acknowledged)}.");
        t.Append("Neúplné a nečíslované záznamy jsou chráněné. Pořadí neurčují hodiny. Žádné oprávnění k výmazu.");
        return t.ToString();
    }
}
