using System.Globalization;
using RadimHub.Controls;
using RadimHub.XmlFeeds;
using RadimHub.XmlProcessing;

namespace RadimHub.Modules.XmlFeedExplorer;

internal static class MappingPresentation
{
    public const string StalePreview = "Náhled neodpovídá uloženému konceptu, schématu nebo snapshotu. Ověřte aktuální konfiguraci znovu.";
    public static void Action(FlowLayoutPanel panel, string label, string name, int width, Action action, bool primary = false)
    {
        var button = MappingButton(label, name, width, primary);
        button.Click += (_, _) => action();
        panel.Controls.Add(button);
    }

    public static FluentButton MappingButton(string label, string name, int width, bool primary = false)
    {
        var button = ExplorerUi.Button(label, name, width, primary);
        void Fit() => button.Width = Math.Max(button.LogicalToDeviceUnits(width),
            TextRenderer.MeasureText(label, button.Font).Width + button.LogicalToDeviceUnits(label.Length == 1 ? 16 : 28));
        button.FontChanged += (_, _) => Fit();
        button.DpiChangedAfterParent += (_, _) => Fit();
        Fit();
        return button;
    }

    public static FluentTabControl MappingTabs(string name, string accessibleName, bool compact = false)
    {
        var tabs = new FluentTabControl { Name = name, AccessibleName = accessibleName, Dock = DockStyle.Fill, SizeMode = TabSizeMode.Fixed };
        void FitLater()
        {
            if (!tabs.IsHandleCreated || tabs.IsDisposed) return;
            tabs.BeginInvoke(() =>
            {
                if (tabs.IsDisposed || tabs.TabCount == 0) return;
                int width = tabs.TabPages.Cast<TabPage>().Max(page => TextRenderer.MeasureText(page.Text, tabs.Font).Width)
                    + tabs.LogicalToDeviceUnits(24);
                if (compact) width = tabs.LogicalToDeviceUnits(61);
                var size = new Size(width, tabs.ItemSize.Height);
                if (tabs.ItemSize != size) tabs.ItemSize = size;
            });
        }
        tabs.HandleCreated += (_, _) => FitLater();
        tabs.FontChanged += (_, _) => FitLater();
        tabs.DpiChangedAfterParent += (_, _) => FitLater();
        return tabs;
    }

    public static FluentComboBox Choices<T>(string name, string caption, IEnumerable<T> items, T current)
    {
        var combo = ExplorerUi.Choice(name, caption);
        combo.Items.AddRange(items.Cast<object>().ToArray());
        combo.SelectedItem = current;
        if (combo.SelectedIndex < 0 && combo.Items.Count != 0) combo.SelectedIndex = 0;
        return combo;
    }

    public sealed record Option<T>(T Value, string Caption)
    {
        public override string ToString() => Caption;
    }

    public static FluentComboBox Options<T>(string name, string caption, IEnumerable<T> items, T current, Func<T, string> label) =>
        Choices(name, caption, items.Select(x => new Option<T>(x, label(x))), new Option<T>(current, label(current)));

    public static T Value<T>(ComboBox box) => ((Option<T>)box.SelectedItem!).Value;

    public static FluentCheckBox Check(string name, string caption, bool value) => new()
        { Name = name, Text = caption, Checked = value, AutoSize = true };

    public static string Type(Interpretation type) => type switch
    {
        Interpretation.Number => "Číslo", Interpretation.Boolean => "Pravda / nepravda", _ => "Text"
    };

    public static string MultiplicityName(Multiplicity policy) => policy switch
    {
        Multiplicity.All => "Všechny hodnoty", Multiplicity.First => "První", Multiplicity.Last => "Poslední",
        Multiplicity.Join => "Spojit", Multiplicity.ExactlyOne => "Právě jedna", _ => policy.ToString()
    };

    public static string Diagnostic(string key) => UnitPresentation.Error(key) ?? (key switch
    {
        "RequiredMissing" => "Chybí povinná hodnota",
        "Cardinality" => "Počet hodnot je mimo nastavený rozsah",
        "TransformFailed" => "Hodnotu nelze převést podle konfigurace",
        "NewPath" => "Přidaná cesta",
        "ObservedAbsent" => "Odstraněná cesta",
        "CardinalityClass" or "CardinalityRange" => "Změna násobnosti",
        "ExpectedCardinality" => "Konflikt násobnosti vazby",
        "EstimatedType" => "Změna odhadovaného typu",
        "PresenceFrequency" => "Změna četnosti výskytu",
        "PossibleMove" => "Možný přesun",
        "PossibleRename" => "Možné přejmenování",
        "NamespaceChanged" => "Změna jmenného prostoru",
        "NodeKindChanged" => "Změna druhu uzlu",
        "SelectedPathMissing" or "RecordPathAbsent" => "Chybí záznamová cesta",
        _ => key
    });

    public static string Error(Exception error) => UnitPresentation.Error(error.Message) ?? (error.Message switch
    {
        "SemanticConflict" => "Identita, strojový název nebo význam pole koliduje s místním schématem. Zkontrolujte definice a identifikátory.",
        "SemanticPresentationConflict" => "Stejná identita má jiné zobrazované údaje.",
        "SemanticInUse" => "Pole používá mapovací revize nebo navazující definice.",
        "SemanticArchived" => "Význam archivovaného pole je neměnný.",
        "SemanticTextIdentifier" or "TextIdentifier" => "Identifikátory se ukládají jako text včetně počátečních nul.",
        "MappingSemanticMismatch" => "Vazba odporuje kategorii, typu, povinnosti, násobnosti nebo jednotce společného pole.",
        "MappingRecordKey" => "Klíč může obsahovat nejvýše osm různých namapovaných polí s jedinou výslednou hodnotou.",
        "MappingRequired" => "Doplňte vazby všech aktivních povinných polí.",
        "MappingPathsAbsent" => "Některá cesta nebo podmínka ve zvoleném snapshotu chybí.",
        "MappingCardinalityConflict" => "Úplná struktura snapshotu dokládá konflikt násobnosti přímé vazby.",
        "MappingPrivateConfiguration" => "Konfigurace obsahuje soukromý jmenný prostor, síťovou adresu nebo souborovou cestu.",
        "MappingPreviewRequired" => "Před potvrzením spusťte úspěšný náhled.",
        "MappingPreviewMismatch" => StalePreview,
        "MappingConfirmed" or "MappingNotConfirmed" => "Operace vyžaduje odpovídající potvrzenou revizi nebo koncept.",
        "MappingLegacyFields" => "Profil obsahuje historické identifikátory mimo společné schéma. Před exportem je nahraďte existujícími společnými poli.",
        "UnsupportedSelector" or "SelectorDepth" => "Selektor nepoužívá podporovaný tvar nebo je příliš hluboký.",
        "NamespaceBinding" => "Selektor potřebuje platný prefix a jeho jmenný prostor.",
        "CanonicalPath" or "MappingPlan" => $"Doplňte kanonickou cestu záznamu. Profil podporuje až {MappingRules.MaxFields} vazeb a {MappingRules.MaxNamespaces} prefixů.",
        "FieldLimits" => "Zkontrolujte délku selektoru, rozsah násobnosti a limity vazby.",
        "Transform" => "Zkontrolujte argumenty transformace. Vazba podporuje nejvýše osm transformací.",
        "NoSnapshot" => "Snapshot není v katalogu dostupný.",
        "SubtreeBudget" or "MappingRecordLimit" or "MappedValueLimit" or "OutputBudget" or "WorkerMemory" =>
            "Náhled je neúplný. Zpracování překročilo limit workeru.",
        _ when error is CultureNotFoundException => "Kód kultury není podporován.",
        _ when error is System.Xml.XmlException => "Cesta nebo prefix obsahuje neplatný XML název.",
        _ when error is System.Text.Json.JsonException => "Soubor nemá podporovaný formát konfigurace.",
        _ when error is Microsoft.Data.Sqlite.SqliteException { SqliteErrorCode: 19 } => "Definice koliduje s existujícím názvem nebo odkazuje na chybějící skupinu.",
        _ when error is MappingUiException => error.Message,
        _ => FeedText.Error(error)
    });

    public static bool Confirm(Control owner, string question, string title) =>
        MessageBox.Show(owner, question, title, MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2) == DialogResult.Yes;

    public static bool FinishDialog(Form dialog, TableLayoutPanel form, Label status, Func<bool> apply, bool dark,
        string applyCaption="Potvrdit",string applyName="MappingDialogApply")
    {
        var actions = ExplorerUi.Actions();
        var save = MappingButton(applyCaption, applyName, 112, primary: true);
        save.Click += (_, _) => { if (apply()) dialog.DialogResult = DialogResult.OK; };
        var cancel = MappingButton("Zrušit", "MappingDialogCancel", 90);
        cancel.DialogResult = DialogResult.Cancel;
        actions.Controls.AddRange([save, cancel]);
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        scroll.Controls.Add(form);
        dialog.Controls.Add(ExplorerUi.Rows((scroll, true), (status, false), (actions, false)));
        dialog.AcceptButton = save;
        dialog.CancelButton = cancel;
        ExplorerUi.Theme(dialog, dark);
        return dialog.ShowDialog() == DialogResult.OK;
    }

    public static string ShortId(Guid id) => id.ToString()[..8];

    internal static string CanonicalDisplay(string path,bool namespaced=false)
    {
        var pieces=new List<string>();
        int offset=0;
        while(offset<path.Length)
        {
            int kindEnd=path.IndexOf(':',offset);
            if(kindEnd<0 || !ReadLength(kindEnd+1,out int uriStart,out int uriLength) ||
                !ReadLength(uriStart+uriLength,out int nameStart,out int nameLength)) return path;
            string prefix=path.AsSpan(offset,kindEnd-offset).SequenceEqual("/Attribute")?"@":"";
            string ns=namespaced && uriLength>0?"{"+path.Substring(uriStart,uriLength)+"}":"";
            pieces.Add(prefix+ns+path.Substring(nameStart,nameLength));
            offset=nameStart+nameLength;
        }
        return "/"+string.Join('/',pieces);

        bool ReadLength(int start,out int data,out int length)
        {
            int colon=path.IndexOf(':',start);
            data=colon+1;
            length=0;
            return colon>=start && int.TryParse(path.AsSpan(start,colon-start),out length) &&
                length>=0 && length<=path.Length-data;
        }
    }

    public static async Task<string> ReadConfigurationAsync(string path, CancellationToken token)
    {
        await using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.Asynchronous);
        if (file.Length > 4 * 1024 * 1024) throw new InvalidDataException("InvalidConfiguration");
        using var input = new StreamReader(file);
        return await input.ReadToEndAsync(token);
    }

    public static string? ConfigurationFile(Control parent, bool save, string fileName = "")
    {
        using FileDialog dialog = save ? new SaveFileDialog { FileName = fileName, AddExtension = true, DefaultExt = "json" }
            : new OpenFileDialog { CheckFileExists = true };
        dialog.Filter = "Konfigurace JSON (*.json)|*.json";
        return dialog.ShowDialog(parent) == DialogResult.OK ? dialog.FileName : null;
    }
}

internal sealed class MappingUiException(string message) : Exception(message);
