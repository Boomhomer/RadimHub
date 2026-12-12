using System.Security.Cryptography;
using RadimHub.Backup;
using RadimHub.Backup.V2;
using RadimHub.Contracts;
using RadimHub.Controls;
using RadimHub.Core;
using RadimHub.Modules.XmlFeedExplorer;
using RadimHub.Shell.UI;
using static RadimHub.Backup.BackupComponentIds;

internal sealed partial class LabProfile
{
    internal sealed record Review(string[] Ids, string File, string Revision, XmlBackupReview? XmlSnapshot);
    private int _number;
    internal string Next => Path.Combine(Archives, $"zkouska-{_number + 1:000}.rhbackup");
    private readonly Dictionary<string, V2Receipt> _published = new(StringComparer.Ordinal);
    internal IReadOnlyCollection<string> Published => _published.Keys;

    internal Review InspectSelection(string[] ids)
    {
        Check();
        Engine.Registry.Select(ids);
        var xml = ids.Contains(XmlFeedExplorer) ? XmlFeedExplorerBackup.Review(Xml) : null;
        // Calendar has a real, published document. Never infer a revision from timestamps.
        string revision = ids.Contains(Kalendar) ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Calendar))) : "";
        return new(ids.ToArray(), Next, revision, xml);
    }

    internal async Task<V2PublicationResult> Publish(Review seen, bool acceptSaved, string? approved,
        CancellationToken token = default, Action<V2PublicationPoint>? fault = null)
    {
        if (seen.Ids.Contains(Kalendar) && !acceptSaved) throw new InvalidDataException("Neuložený koncept.");
        var now = InspectSelection(seen.Ids);
        if (seen.File != now.File || now.Revision != seen.Revision ||
            now.XmlSnapshot?.Fingerprint != seen.XmlSnapshot?.Fingerprint ||
            (now.XmlSnapshot is { Text.Count: > 0 } xml && approved != xml.Fingerprint))
            throw new InvalidDataException("Změněný výběr nebo chybějící souhlas.");
        Approval = approved;
        _number++;
        try
        {
            var result = await Engine.ExportV2InternalAsync(now.File, Guid.NewGuid(), now.Ids, token: token, fault: fault);
            if (result.Local is { State: V2PublicationState.Verified, Receipt.Completed: true, Archive: not null })
                _published.Add(now.File, result.Local.Receipt);
            return result.Local;
        }
        finally { Approval = null; }
    }
}

internal abstract class LabPage(LabProfile lab, string title) : SettingsPage(title)
{
    internal LabProfile Lab { get; } = lab ?? throw new ArgumentNullException(nameof(lab));
    internal static string Caption(string id) => id switch
    {
        Shell => "Nastavení RadimNexusu", BackupComponentIds.Rozcestnik => "Pathfinder", BackupComponentIds.ImageConverter => "Prism",
        XmlFeedExplorer => "Synapse", Kalendar => "Calendar", _ => "Neznámá komponenta"
    };
    internal static string Describe(string id) => id switch
    {
        Shell => "vzhled, okno a předvolby záloh", BackupComponentIds.Rozcestnik => "rozcestník a odkazy",
        BackupComponentIds.ImageConverter => "profily převodu, plocha a podklady", XmlFeedExplorer => "katalog a pracovní plocha",
        Kalendar => "poznámky a rozložení", _ => "rozsah nedoložen"
    };
    internal static string Warn(Warning w) => w is { ComponentId: Kalendar, Code: "calendar.layout.unreadable", TargetId: "kalendar.workspace" }
        ? "Nastavení rozložení kalendáře se nepodařilo přečíst; nebylo zahrnuto."
        : "Komponenta hlásí neúplný obsah. Zkontrolujte rozsah.";
    internal static string Summary(VerifiedBackup backup) =>
        string.Join(", ", backup.Components.Select(c => Caption(c.Id) + $" (v{c.PayloadVersion})")) +
        string.Concat(backup.Warnings.Select(w => Environment.NewLine + Warn(w)));

    protected FluentCheckBox Option(string name, string text, bool initial = false)
    {
        var box = new FluentCheckBox { Name = name, Text = text, AutoSize = true, AccessibleName = text, Checked = initial };
        Add(box);
        return box;
    }
    protected FluentComboBox Menu(string name, string caption, params string[] labels)
    {
        Note(caption);
        var combo = Choice(name, caption);
        combo.Items.AddRange(labels);
        if (labels.Length != 0) combo.SelectedIndex = 0;
        Add(combo);
        return combo;
    }
    protected void Reveal(Label label, string message)
    {
        label.Text = message;
        label.AccessibleName = message;
        ((ScrollableControl)Rows.Parent!).ScrollControlIntoView(label);
    }
    internal virtual void LeavePage() { }
}

internal sealed class ManualPage : LabPage
{
    private readonly FluentCheckBox[] _items;
    private readonly FluentCheckBox _saved;
    private readonly HubButton _approve, _publish;
    private readonly Label _detail, _result;
    private LabProfile.Review? _review;
    private string? _approved;

    internal ManualPage(LabProfile lab) : base(lab, "Co chcete zálohovat?")
    {
        Note("Zálohují se publikovaná data celých komponent. Koncepty, mezipaměť a původní externí soubory se nepřenášejí.");
        var mode = Menu("scope", "Rozsah ručního exportu", "Kompletní", "Konfigurační", "Vlastní");
        Note("I konfigurace zahrnuje nedělitelné položky níže. Volba mění výběr v návrhu, typ archivu zůstává ruční.");
        _items = lab.Engine.Registry.DefaultSelection.Select(id =>
        {
            var box = Option(id, Caption(id) + "  ·  " + Describe(id), true);
            box.Tag = id;
            return box;
        }).ToArray();
        _detail = Note("", "selection");
        _saved = Option("saved", "Pokračovat s uloženými poznámkami bez konceptu");
        _approve = Action("approve", "Posoudit obsah Synapse…", Approve);
        _publish = Action("publish", "Vytvořit zálohu", async () => await Export());
        Actions(Action("review", "Zkontrolovat výběr", Inspect), _approve, _publish);
        _result = Note("", "publication");
        Note("Místní ověření nedokládá obnovitelnost. Externí kopie se nevyžaduje a v testu není dostupná.");
        bool preset = false;
        foreach (var item in _items) item.CheckedChanged += (_, _) =>
        {
            if (preset) return;
            if (mode.SelectedIndex != 2)
            {
                preset = true;
                mode.SelectedIndex = 2;
                preset = false;
            }
            Reset();
        };
        mode.SelectedIndexChanged += (_, _) =>
        {
            if (preset) return;
            preset = true;
            foreach (var item in _items)
                item.Checked = mode.SelectedIndex == 0 || (mode.SelectedIndex == 1 && (string)item.Tag! == Shell);
            preset = false;
            Reset();
        };
        _saved.CheckedChanged += (_, _) => RefreshActions();
        Reset();
    }

    private string[] Selected => _items.Where(x => x.Checked).Select(x => (string)x.Tag!).ToArray();
    private void Reset()
    {
        _review = null;
        _approved = null;
        _saved.Checked = false;
        _saved.Visible = Selected.Contains(Kalendar);
        _detail.Text = Selected.Length == 0 ? "Vyberte alespoň jednu komponentu." :
            $"Místní soubor  •  archives\\{Path.GetFileName(Lab.Next)}" +
            (Selected.Contains(Kalendar) ? "\nCalendar má rozpracovanou poznámku. Můžete se vrátit k úpravám bez exportu." : "");
        _result.Text = "";
        RefreshActions();
    }
    private void RefreshActions()
    {
        _approve.Enabled = _review?.XmlSnapshot is { Text.Count: > 0 } && _approved == null;
        _publish.Enabled = _review != null && !_approve.Enabled && (!Selected.Contains(Kalendar) || _saved.Checked);
    }
    private void Inspect()
    {
        Reset();
        if (Selected.Length == 0) return;
        try
        {
            _review = Lab.InspectSelection(Selected);
            _detail.Text += (_review.Revision == "" ? "" : "\nOtisk uloženého kalendáře  •  " + _review.Revision[..12]) +
                "\nDalší revize nejsou doloženy. Nezaškrtnuté komponenty zůstanou mimo archiv." +
                (_review.XmlSnapshot is { Text.Count: > 0 } ? "\nSynapse vyžaduje kontrolu volného textu." : "");
            RefreshActions();
        }
        catch (Exception) { Reveal(_result, "Výběr nelze ověřit. Zkontrolujte dostupnost dat a stav zotavení."); }
    }
    private void Approve()
    {
        if (_review?.XmlSnapshot is not { } xml) return;
        if (MessageBox.Show(this, "Zahrnout tento volný text do nešifrovaného archivu?\n" +
            string.Join("\n", xml.Text.Select(t => t.Field + "  •  " + t.Value)), "Souhlas pro jediný export",
            MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        _approved = xml.Fingerprint;
        _detail.Text += "\nObsah Synapse schválen pro tento snímek.";
        RefreshActions();
    }
    internal async Task Export()
    {
        if (!_publish.Enabled || Lab.Work.Busy || _review is not { } review) return;
        bool saved = _saved.Checked;
        var approved = _approved;
        _review = null;
        RefreshActions();
        string text;
        try
        {
            var publication = await Lab.Work.Run("Ruční záloha", ct => Lab.Publish(review, saved, approved, ct),
                r => new WorkResult(r.State switch { V2PublicationState.Verified => WorkState.Completed,
                    V2PublicationState.Cancelled => WorkState.Canceled, _ => WorkState.Failed }, Present(r)));
            text = Present(publication);
        }
        catch (Exception) { text = "Záloha není potvrzena. Zkontrolujte znovu revizi, výběr a souhlas."; }
        if (IsDisposed) return;
        Reset();
        Reveal(_result, text);
    }
    internal static string Present(V2PublicationResult result) => result switch
    {
        { State: V2PublicationState.Verified, Receipt: { Completed: true } proof, Archive: { } archive } =>
            (archive.IsIncomplete ? "Záloha ověřena s upozorněním – neúplná" : "Místní záloha ověřena") +
            $"\n{proof.FileName}  •  {proof.Length:N0} B  •  {archive.CreatedUtc:u}\n" + Summary(archive),
        { State: V2PublicationState.Cancelled } => "Zrušeno před publikací.",
        { State: V2PublicationState.Conflict } => "Soubor již existuje. Nebyl přepsán.",
        { State: V2PublicationState.Failed or V2PublicationState.NotPerformed } => "Publikace se nezdařila. Ověřte prostor a zdroje.",
        _ => "Výsledek publikace je nejistý. Uchovejte důkazy pro diagnostiku."
    };
}
