using RadimHub.Backup;
using System.Text;

namespace RadimHub.Shell.BackupV2;

internal static class SpaceView
{
    internal static string Bytes(long n) => $"{n / 1048576m:N3} MiB ({n:N0} B)";
    internal static string Copy(MirrorState state) => state switch
    {
        MirrorState.None => "nevyžádána", MirrorState.Pending => "čeká", MirrorState.Copying => "kopíruje se",
        MirrorState.Verified => "ověřena", MirrorState.Failed => "chyba", MirrorState.Cancelled => "zrušena",
        MirrorState.Uncertain => "nejistá", MirrorState.NeedsDecision => "nutné rozhodnutí po potížích s přenosem",
        _ => "nedoloženo"
    };

    internal static string Describe(Observation<ManagedIndex> index, Observation<ManagedFootprint> space)
    {
        var t = new StringBuilder("Ukázka evidence a prostoru • čtení syntetických podkladů, bez přenosů\n");
        t.AppendLine($"Rozpočet  •  {space.At:u}");
        if (space.Value is { } f)
        {
            t.AppendLine($"Evidováno {Bytes(f.RecordedBytes)}  •  nejasné rezervace {Bytes(f.ReservedBytes)}");
            t.AppendLine($"Zůstatek podle evidence {Bytes(f.Room)}. Aktivní pořízení není v rezervacích zahrnuto.");
            t.AppendLine($"Mimo součet • nalezené doprovodné soubory {f.SidecarFiles}, {Bytes(f.SidecarBytes)}, " +
                $"pracovní bez vazby {f.UnreferencedStaging.Length}. Další režie není doložena.");
        }
        else t.AppendLine("Prostor nelze zjistit.");
        t.AppendLine("Využitelný prostor nelze potvrdit. Logický strop 32 GiB, fyzická rezerva 2 GiB. " +
            "Volné místo nebylo měřeno. Pozdní přijetí může překročit rozpočet.");
        t.AppendLine($"Záznamy  •  {index.At:u}");
        if (index.Value is not { } m) return t + "Evidence chybí nebo není ověřitelná.";
        t.AppendLine($"Revize {m.Revision}  •  nepřipnuté {m.Backups.Count(b => !b.Pinned)}. Připnuté se počítají jen do bajtů.");
        foreach (var b in m.Backups)
        {
            string local = b.Format == 1 ? "úplnost i rozsah nedoloženy" : b.Complete ? "úplná podle evidence" : "neúplná";
            t.AppendLine($"Ukázka V{b.Format}  •  místní {local}, {Bytes(b.Size)}{(b.Pinned ? ", připnuto" : "")}, " +
                $"pořadí {b.Sequence?.ToString() ?? "nedoloženo"}. Externí kopie • {Copy(b.External?.State ?? MirrorState.None)}.");
            t.AppendLine("Čas evidence • " + (b.PublishedUtc?.ToString("u") ?? "nedoloženo"));
        }
        if (m.Capture != null) t.AppendLine($"Aktivní pořízení zahájeno {m.Capture.Started:u}. Výsledek neznámý.");
        t.AppendLine($"Nejasná pořízení {m.Open.Count(u => u.Kind == UnresolvedOperation.Capture)}, " +
            $"odstranění {m.Open.Count(u => u.Kind == UnresolvedOperation.Removal)}, " +
            $"potvrzené a stále chráněné {m.Open.Count(u => u.Acknowledged)}.");
        t.Append("Neúplné a nečíslované záznamy jsou chráněné. Čas pořízení archivů, samostatného ověření a další termín " +
            "nejsou v ukázce doloženy. Pořadí neurčují hodiny. Žádné oprávnění k výmazu.");
        return t.ToString();
    }
}
