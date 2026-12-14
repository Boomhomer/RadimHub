using System.Globalization;
using RadimHub.Backup;
using RadimHub.Backup.V2;
using RadimHub.Controls;
using RadimHub.Shell.UI;

namespace RadimHub.Shell.BackupV2;

internal sealed partial class DraftPage : V2Page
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

    internal DraftPage(V2Session lab) : base(lab, lab.Live ? "Automatické zálohy" : "Plány testovacího profilu")
    {
        Note(lab.Live ? "Automatické zálohy jsou vypnuté, dokud níže nezaložíte evidenci a neuložíte povolený plán. " +
            "Dřívější automatické zálohy formátu V1 se už nevytvářejí; jejich soubory zůstávají na disku beze změny."
            : "Návrh se uloží až po potvrzení. Plánovač běží jen na výslovný pokyn v tomto okně.");
        // SPB-V2-CLEANUP: an enabled V1 plan without V2 evidence is explained once here; only its interval is prefilled.
        var former = lab.FormerPlan;
        if (former is not null)
            Note($"Dříve jste měli zapnuté automatické zálohy V1 (každých {former.IntervalDays} " +
                (former.IntervalDays == 1 ? "den" : former.IntervalDays < 5 ? "dny" : "dní") + $", uchovávat {former.Retention}" +
                (former.External ? ", s externí kopií" : "") + "). Ty se od této verze nevytvářejí a nic se nezapnulo samo. " +
                "Interval je níže předvyplněný ve vlastním návrhu; doplňte komponenty, počet a strop, založte evidenci a uložte plán. " +
                "Počet uchovávaných záloh a externí složka se nepřevádějí: automatické zálohy V2 v této verzi starší zálohy " +
                "nemažou a externí kopii nevytvářejí.", "formerPlan");
        _mode = Menu("preset", "Návrh plánu", "Konfigurační", "Kompletní", "Vlastní");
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
        bool sample = lab is V2Context { SampleEvidence: true };
        if (!sample) InitManaged();
        // Static examples belong to the synthetic test host only; without fixtures the page shows no invented inventory.
        if (lab is V2Context { SampleEvidence: true, Grant.Fixtures: true })
        {
            Note("Příklady evidence  •  syntetická data");
            foreach (var s in Samples)
                Note($"{s.Archive}  ·  pořadí {(s.Sequence is long n ? n.ToString(System.Globalization.CultureInfo.InvariantCulture) : "nedoloženo")}  ·  {s.MiB} MiB{(s.Pinned ? "  ·  připnuto" : "")}  ·  {s.Local}  /  externě {s.External}");
            Note($"Do počtu vstupují {Samples.Count(s => !s.Pinned)} položky. Do prostoru všech {Samples.Sum(s => s.MiB)} MiB. Čas manifestu nedoložen. Čas ověření nedoložen.");
        }
        Note((lab.Live ? "Pravidla" : "Budoucí pravidla") + "  •  přednost má konfigurace, nejvýše jedno dohnání na plán. Po chybě čekání 15, 30 a 60 minut. Čtvrtá chyba vyžaduje rozhodnutí. Zrušení není chyba.");
        Note("Při dosažení stropu čekání 60, 120, 240, 480, 960 a nejvýše 1 440 minut. Bez místa nebo bezpečné náhrady se plán zastaví. Rozhoduje pořadí rezervací, nikoli hodiny.");
        if (lab.Live)
            Note("Automatické odstraňování starších záloh V2 v této verzi neprobíhá: vyžaduje doklad obnovitelnosti, který lze " +
                "vytvořit jen v izolovaném testovacím prostředí. Zálohy proto zůstávají chráněné. Po dosažení počtu nebo stropu " +
                "plán nové zálohy nepořizuje a čeká na vaše rozhodnutí, například vyšší počet v novém plánu.");
        else Note("Příklady stavů  •  probíhá jiná úloha, změnil se čas, výsledek není jistý, čeká se na rozhodnutí. Přenosy probíhají jen v místní simulaci.");
        foreach (var field in new[] { _hours, _count, _budget }) field.TextChanged += (_, _) => ValidateDraft();
        foreach (var box in _items.Append(_incomplete)) box.CheckedChanged += (_, _) => ValidateDraft();
        _mode.SelectedIndexChanged += (_, _) => Preset();
        Preset();
        if (former is not null)
        {
            _mode.SelectedIndex = 2;
            _hours.Text = Math.Clamp((long)former.IntervalDays * 24, 1, 8760).ToString(CultureInfo.InvariantCulture);
        }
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
        InvalidateAction();
        var ids = _items.Where(b => b.Checked).Select(b => (string)b.Tag!).ToArray();
        _incomplete.Enabled = ids.Contains(BackupComponentIds.Kalendar);
        if (!_incomplete.Enabled) _incomplete.Checked = false;
        try
        {
            var plan = Draft(Context.Engine.Registry, (ManagedMode)_mode.SelectedIndex, ids, _hours.Text, _count.Text, _budget.Text, _incomplete.Checked);
            _feedback.Text = $"Platný návrh  •  {(Context.Live ? "spouští plánovač RadimNexusu" : "bez časovače")}  •  {plan.Bytes / (double)Budgets.GiB:0.###} GiB na plán  •  " +
                (plan.Mode == ManagedMode.Configuration ? "64 MiB" : "10 GiB") + " nejvýše na archiv v mezích plánu.";
        }
        catch (Exception e) when (e is ArgumentException or FormatException or OverflowException or InvalidDataException)
        {
            _feedback.Text = ids.Length == 0 ? "Vyberte alespoň jednu celou komponentu." :
                "Návrh není platný. Zkontrolujte rozsahy a zadejte celá čísla bez mezer.";
        }
    }
}
