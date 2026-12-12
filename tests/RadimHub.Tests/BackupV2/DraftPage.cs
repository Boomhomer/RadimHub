using RadimHub.Shell.BackupV2;
using System.Globalization;
using RadimHub.Backup;
using RadimHub.Backup.V2;
using RadimHub.Controls;
using RadimHub.Shell.UI;

internal sealed class DraftPage : LabPage
{
    internal sealed record Sample(string Archive, int MiB, bool Pinned, long? Sequence, string Local, string External);
    internal static readonly Sample[] Samples =
    [
        new("V1", 16, true, null, "rozsah a úplnost nedoloženy", "nedoloženo"),
        new("Starší V2", 28, false, null, "pořadí nedoloženo, chráněno", "nevyžádáno"),
        new("V2", 112, false, 8, "poslední úplná ověřená", "čeká na rozhodnutí"),
        new("V2", 48, false, 9, "neúplná, chybí rozložení", "nevyžádáno")
    ];

    private readonly FluentComboBox _mode;
    private readonly FluentTextBox _hours, _count, _budget;
    private readonly FluentCheckBox[] _items;
    private readonly FluentCheckBox _incomplete;
    private readonly Label _feedback;
    private bool _changing;

    internal DraftPage(V2Context lab) : base(lab, "Automatika V2 není aktivní")
    {
        Note("Návrh platí jen v tomto okně. Zálohy se samy nespustí. Konfigurace i kompletní záloha jsou nyní ruční.");
        _mode = Menu("preset", "Předvolba pro budoucí zapnutí", "Konfigurační", "Kompletní", "Vlastní");
        Note("Rozsah po celých komponentách  •  Synapse vyžaduje ruční posouzení a do návrhu nepatří.");
        _items = lab.Engine.Registry.DefaultSelection.Where(id => id != BackupComponentIds.XmlFeedExplorer).Select(id =>
        {
            var item = Option("plan" + id, Caption(id) + "  ·  " + Describe(id));
            item.Tag = id;
            return item;
        }).ToArray();
        _hours = Field("hours", "Interval v hodinách (1–8 760)");
        _count = Field("count", "Počet nepřipnutých záloh (1–4 096)");
        _budget = Field("budget", "Strop plánu v MiB (1–32 768)");
        _incomplete = Option("incomplete", "Připustit chybějící rozložení Calendaru");
        Note("Pouze tato výjimka může v budoucnu posunout termín i při neúplnosti. Neopravňuje k odstranění zálohy.");
        _feedback = Note("", "feedback");
        Button("reset", "Obnovit návrh", Preset);
        Note("Společně nejvýše 32 GiB včetně připnutých a historických položek i nejasných rezervací. Stropy negarantují místo. Na disku musí zbýt 2 GiB a pracovní prostor.");
        Note("Příklady evidence  •  syntetická data");
        foreach (var s in Samples)
            Note($"{s.Archive}{(s.Sequence is long n ? "  ·  pořadí " + n : "")}  ·  {s.MiB} MiB{(s.Pinned ? "  ·  připnuto" : "")}  ·  {s.Local}  /  externě {s.External}");
        Note($"Do počtu vstupují {Samples.Count(s => !s.Pinned)} položky. Do prostoru všech {Samples.Sum(s => s.MiB)} MiB. Čas pořízení nedoložen. Čas ověření nedoložen.");
        Note("Budoucí pravidla  •  přednost má konfigurace, nejvýše jedno dohnání na plán. Po chybě čekání 15, 30 a 60 minut. Čtvrtá chyba vyžaduje rozhodnutí. Zrušení není chyba.");
        Note("Při dosažení stropu čekání 60, 120, 240, 480, 960 a nejvýše 1 440 minut. Bez místa nebo bezpečné náhrady se plán zastaví. Rozhoduje pořadí rezervací, nikoli hodiny.");
        Note("Příklady stavů  •  probíhá jiná úloha, změnil se čas, výsledek není jistý, čeká se na rozhodnutí. Zapnutí, migrace, přenosy a mazání jsou do vyřešení rizik nedostupné.");
        foreach (var field in new[] { _hours, _count, _budget }) field.TextChanged += (_, _) => ValidateDraft();
        foreach (var box in _items.Append(_incomplete)) box.CheckedChanged += (_, _) => ValidateDraft();
        _mode.SelectedIndexChanged += (_, _) => Preset();
        Preset();
    }

    private void Preset()
    {
        _changing = true;
        bool custom = _mode.SelectedIndex == 2, full = _mode.SelectedIndex == 1;
        foreach (var item in _items) item.Checked = full || (!custom && (string)item.Tag! == BackupComponentIds.Shell);
        _hours.Text = custom ? "" : full ? "336" : "24";
        _count.Text = custom ? "" : full ? "3" : "10";
        _budget.Text = custom ? "" : full ? "30720" : "1024";
        _hours.ReadOnly = _count.ReadOnly = _budget.ReadOnly = !custom;
        _incomplete.Checked = false;
        _changing = false;
        ValidateDraft();
    }

    internal static ManagedPlan Draft(BackupRegistry registry, ManagedMode mode, string[] ids,
        string hours, string count, string budget, bool incomplete)
    {
        static int Value(string s) => int.Parse(s, NumberStyles.None, CultureInfo.InvariantCulture);
        var adapters = registry.Select(ids).OrderBy(a => a.Id, StringComparer.Ordinal).ToArray();
        if (ids.Contains(BackupComponentIds.XmlFeedExplorer, StringComparer.OrdinalIgnoreCase) ||
            (incomplete && !ids.Contains(BackupComponentIds.Kalendar)) ||
            (mode == ManagedMode.Configuration && adapters.Any(a => a.CaptureFiles != null)))
            throw new InvalidDataException();
        var draft = new ManagedPlan(Guid.NewGuid(), 1, mode, adapters.Select(a => a.Id).ToArray(), false,
            Value(hours), Value(count), checked(long.Parse(budget, NumberStyles.None, CultureInfo.InvariantCulture) * (1L << 20)),
            incomplete, null, adapters.Select(a => a.PayloadVersion).ToArray());
        AutomaticEvidence.ValidatePlan(draft);
        return draft;
    }

    private void ValidateDraft()
    {
        if (_changing) return;
        var ids = _items.Where(b => b.Checked).Select(b => (string)b.Tag!).ToArray();
        _incomplete.Enabled = ids.Contains(BackupComponentIds.Kalendar);
        if (!_incomplete.Enabled) _incomplete.Checked = false;
        try
        {
            var plan = Draft(Lab.Engine.Registry, (ManagedMode)_mode.SelectedIndex, ids, _hours.Text, _count.Text, _budget.Text, _incomplete.Checked);
            _feedback.Text = $"Platný návrh  •  vypnuto  •  {plan.Bytes / (double)Budgets.GiB:0.###} GiB na plán  •  " +
                (plan.Mode == ManagedMode.Configuration ? "64 MiB" : "10 GiB") + " nejvýše na archiv v mezích plánu.";
        }
        catch (Exception e) when (e is ArgumentException or FormatException or OverflowException or InvalidDataException)
        {
            _feedback.Text = ids.Length == 0 ? "Vyberte alespoň jednu celou komponentu." :
                "Návrh není platný. Zkontrolujte rozsahy a zadejte celá čísla bez mezer.";
        }
    }
}

internal static partial class BackupLab
{
    private static void DraftTests()
    {
        using var lab = Lab.Create();
        var registry = lab.Engine.Registry;
        string[] selection = [BackupComponentIds.Shell];
        var config = DraftPage.Draft(registry, ManagedMode.Configuration, selection, "24", "10", "1024", false);
        var complete = DraftPage.Draft(registry, ManagedMode.Complete, selection, "336", "3", "30720", false);
        Require(!config.Enabled && !complete.Enabled && !config.AllowIncomplete && config.Maximum == 64L << 20 &&
            complete.Maximum == 10 * Budgets.GiB && complete.Bytes == 30 * Budgets.GiB, "presets");
        var max = DraftPage.Draft(registry, ManagedMode.Custom, selection, "8760", "4096", "32768", false);
        Require(max.Bytes == AutomaticEvidence.TotalBudget, "units");
        foreach (var invalid in new[] { "0", "32769", "-1", "1.5", "9223372036854775807" })
        {
            try { DraftPage.Draft(registry, ManagedMode.Custom, selection, "1", "1", invalid, false); }
            catch (Exception e) when (e is InvalidDataException or OverflowException or FormatException) { continue; }
            throw new Exception("budget");
        }
        Reject(() => DraftPage.Draft(registry, ManagedMode.Custom, [BackupComponentIds.XmlFeedExplorer], "1", "1", "1", false));
        Reject(() => DraftPage.Draft(registry, ManagedMode.Custom, selection, "0", "1", "1", false));
        Reject(() => DraftPage.Draft(registry, ManagedMode.Custom, selection, "1", "0", "1", false));
        Reject(() => DraftPage.Draft(registry, ManagedMode.Custom, selection, "1", "1", "1", true));
        Require(DraftPage.Samples.Count(s => !s.Pinned) == 3 && DraftPage.Samples.Sum(s => s.MiB) == 204 &&
            DraftPage.Samples[0].Sequence == null, "inventory");
    }
}
