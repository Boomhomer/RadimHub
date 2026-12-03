using RadimHub.XmlProcessing;

namespace RadimHub.XmlFeeds;

/// <summary>
/// Naměřené největší délky hodnot cest snapshotu (blok 6). Měření patří obsahu snapshotu, proto je klíčem hash,
/// a jeho životní cyklus kopíruje retenci snapshotů: když retence soubor snapshotu odstraní (stav Missing),
/// trigger smaže i jeho měření a pro nedostupný snapshot se nové měření neuloží.
/// </summary>
public sealed partial class FeedCatalog
{
    private static void MigrateValueLengths(Session s) => s.Exec("""
        CREATE TABLE StructureValueLengths(hash TEXT NOT NULL REFERENCES Snapshots(hash) ON DELETE CASCADE,
          algorithm TEXT NOT NULL,path TEXT NOT NULL,text INTEGER NOT NULL,deep INTEGER NOT NULL,
          PRIMARY KEY(hash,algorithm,path)) WITHOUT ROWID;
        CREATE TRIGGER StructureValueLengthsRetention AFTER UPDATE OF state ON SnapshotFiles WHEN NEW.state='Missing'
        BEGIN DELETE FROM StructureValueLengths WHERE hash=NEW.hash; END;
        CREATE TRIGGER StructureValueLengthsAvailable BEFORE INSERT ON StructureValueLengths
        WHEN EXISTS(SELECT 1 FROM SnapshotFiles WHERE hash=NEW.hash AND state='Missing')
        BEGIN SELECT RAISE(IGNORE); END;
        PRAGMA user_version=13;
        """);

    /// <summary>Uloží měření z analýzy struktury. Výsledek jiného režimu workeru měření nenese a nic nemění.</summary>
    internal static void StoreValueLengths(Session s, string hash, IReadOnlyList<PathValueLength> lengths)
    {
        // Stejný hash znamená stejný obsah, takže uložené měření platí; opakovaná indexace ho jen nepřepisuje.
        if (lengths.Count == 0 || s.One("SELECT 1 FROM StructureValueLengths WHERE hash=$p0 AND algorithm=$p1 LIMIT 1",
                hash, ValueLength.Algorithm) != null) return;
        using var insert = s.Command("INSERT INTO StructureValueLengths VALUES($p0,$p1,$p2,$p3,$p4)",
            hash, ValueLength.Algorithm, "", 0L, 0L);
        insert.Prepare();
        foreach (var length in lengths)
        {
            insert.Parameters["$p2"].Value = length.Canonical;
            insert.Parameters["$p3"].Value = length.Text;
            insert.Parameters["$p4"].Value = length.Deep;
            insert.ExecuteNonQuery();
        }
    }

    internal void RecordValueLengths(string hash, MappingResult result) => Use(s =>
    {
        Policy.Check(hash == result.Footer.Hash);
        StoreValueLengths(s, hash, result.ValueLengths);
        return true;
    });

    /// <summary>
    /// Naměřené délky snapshotu podle kanonické cesty, nebo null, pokud snapshot dosud změřen nebyl
    /// (starší analýza, nebo měření smazané retencí).
    /// </summary>
    public IReadOnlyDictionary<string, PathValueLength>? ReadValueLengths(string hash) => Use(s =>
    {
        using var query = s.Command("SELECT path,text,deep FROM StructureValueLengths WHERE hash=$p0 AND algorithm=$p1",
            hash, ValueLength.Algorithm);
        using var rows = query.ExecuteReader();
        var result = new Dictionary<string, PathValueLength>(StringComparer.Ordinal);
        while (rows.Read())
        {
            string path = rows.GetString(0);
            result[path] = new(path, rows.GetInt64(1), rows.GetInt64(2));
        }
        return result.Count == 0 ? null : (IReadOnlyDictionary<string, PathValueLength>)result;
    }, false);
}
