using RadimHub.Controls;
using RadimHub.XmlFeeds;

namespace RadimHub.Modules.XmlFeedExplorer;

internal sealed record SourceDraft(Source Source, SourceSecret? Secret = null);

internal static class SourceEditor
{
    public static SourceDraft? Show(Control parent, SourceDraft? draft, bool dark, SourceKind initial = SourceKind.File)
    {
        Source? old = draft?.Source;
        using Form dialog = ExplorerUi.Dialog(parent, old is null ? "Přidat zdroj" : "Upravit zdroj", new(710, 570));
        dialog.Name = "SourceEditor";
        var kind = ExplorerUi.Choice("SourceKind", "Typ zdroje");
        kind.Items.AddRange(["Soubor", "Složka", "HTTP / HTTPS"]);
        kind.SelectedIndex = (int)(old?.Kind ?? initial);
        var path = new SourceLocationBox { Name = "SourceLocation", Text = old?.Location ?? "", MaxLength = 8192 };
        var browse = ExplorerUi.Button("Procházet…", "BrowseSource", 110);
        var location = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, AutoSize = true, Margin = Padding.Empty };
        location.ColumnStyles.Add(new(SizeType.Percent, 100));
        location.ColumnStyles.Add(new(SizeType.AutoSize));
        path.Dock = DockStyle.Fill;
        path.AccessibleName = "Cesta nebo URL";
        location.Controls.Add(path, 0, 0);
        location.Controls.Add(browse, 1, 0);
        var archive = ExplorerUi.Choice("SourceArchive", "Archiv");
        archive.Items.AddRange(["Bez archivu", "ZIP", "GZIP"]);
        archive.SelectedIndex = (int)(old?.Archive ?? ArchiveKind.None);
        var entry = ExplorerUi.TextBox("ArchiveEntry", old?.Entry, 1024);
        var pattern = ExplorerUi.TextBox("FolderPattern", old?.Pattern ?? "*.xml", 255);
        var oldest = Check("Nejstarší odpovídající soubor první", old?.OldestFirst == true);
        var trust = Check("Vyžádat schválení síťového nebo privátního přístupu", old?.TrustNetwork == true);
        var publicHttp = Check("Vyžádat povolení veřejného HTTP bez přihlášení", old?.PublicHttp == true);
        var origins = ExplorerUi.TextBox("RedirectOrigins", string.Join(Environment.NewLine, old?.RedirectOrigins ?? []), height: 68);
        var addresses = ExplorerUi.TextBox("TrustedAddresses", string.Join(Environment.NewLine, old?.TrustedAddresses ?? []), height: 62);
        var auth = ExplorerUi.Choice("Authentication", "Přihlášení");
        auth.Items.AddRange(["Bez přihlášení", "Basic", "Bearer"]);
        auth.SelectedIndex = (int)(old?.Auth ?? Authentication.None);
        var privateQuery = Check("Použít neveřejný parametr nebo cestu v HTTPS", old?.PrivateQuery == true);
        var user = ExplorerUi.TextBox("SourceUser", maxLength: 1024);
        var password = ExplorerUi.TextBox("SourcePassword", maxLength: 8192);
        var token = ExplorerUi.TextBox("SourceToken", maxLength: 8192);
        var query = ExplorerUi.TextBox("SourceQuery", maxLength: 8192);
        var secretPath = ExplorerUi.TextBox("SourcePrivatePath", maxLength: 8192);
        foreach (TextBox box in new[] { user, password, token, query, secretPath }) box.UseSystemPasswordChar = true;
        var note = ExplorerUi.Label(old?.SecretId is not null || draft?.Secret is not null
            ? "Uložené údaje zůstanou u stejné konfigurace. Vyplněním údajů je nahradíte."
            : "Údaje se ukládají šifrovaně pro aktuální účet Windows.");
        var fields = ExplorerUi.FormFields();
        ExplorerUi.Field(fields, "Typ zdroje", kind);
        ExplorerUi.Field(fields, "Cesta nebo URL", location);
        ExplorerUi.Field(fields, "Archiv", archive);
        ExplorerUi.Field(fields, "Položka ZIP (volitelná)", entry);
        ExplorerUi.Field(fields, "Vzor názvu souboru", pattern);
        ExplorerUi.Field(fields, "Výběr ve složce", oldest);
        ExplorerUi.Field(fields, "Síťový přístup", trust);
        ExplorerUi.Field(fields, "Veřejné HTTP", publicHttp);
        ExplorerUi.Field(fields, "Povolené originy", origins);
        ExplorerUi.Field(fields, "Schválené IP adresy", addresses);
        var credentials = ExplorerUi.FormFields();
        ExplorerUi.Field(credentials, "Přihlášení", auth);
        ExplorerUi.Field(credentials, "Neveřejná část adresy", privateQuery);
        ExplorerUi.Field(credentials, "Uživatel", user);
        ExplorerUi.Field(credentials, "Heslo", password);
        ExplorerUi.Field(credentials, "Bearer token", token);
        ExplorerUi.Field(credentials, "Parametry za otazníkem", query);
        ExplorerUi.Field(credentials, "Neveřejná cesta", secretPath);
        ExplorerUi.Field(credentials, "", note);
        var tabs = new FluentTabControl { Dock = DockStyle.Fill, AccessibleName = "Nastavení zdroje" };
        tabs.TabPages.Add(ExplorerUi.Tab("Zdroj a důvěra", fields, scroll: true));
        tabs.TabPages.Add(ExplorerUi.Tab("Citlivé údaje", credentials, scroll: true));
        var save = ExplorerUi.Button("Potvrdit zdroj", "SaveSource", primary: true);
        var cancel = ExplorerUi.Button("Zrušit", "CancelSource", 100);
        cancel.DialogResult = DialogResult.Cancel;
        var actions = ExplorerUi.Actions();
        actions.Controls.AddRange([save, cancel]);
        dialog.Controls.Add(ExplorerUi.Rows((tabs, true), (actions, false)));
        dialog.CancelButton = cancel;
        dialog.AcceptButton = save;

        void Availability()
        {
            bool http = kind.SelectedIndex == (int)SourceKind.Http;
            bool folder = kind.SelectedIndex == (int)SourceKind.Folder;
            browse.Enabled = !http;
            pattern.Enabled = oldest.Enabled = folder;
            entry.Enabled = archive.SelectedIndex == (int)ArchiveKind.Zip;
            publicHttp.Enabled = origins.Enabled = addresses.Enabled = auth.Enabled = privateQuery.Enabled = http;
            user.Enabled = password.Enabled = http && auth.SelectedIndex == (int)Authentication.Basic;
            token.Enabled = http && auth.SelectedIndex == (int)Authentication.Bearer;
            query.Enabled = secretPath.Enabled = http && privateQuery.Checked;
        }
        kind.SelectedIndexChanged += (_, _) => Availability();
        archive.SelectedIndexChanged += (_, _) => Availability();
        auth.SelectedIndexChanged += (_, _) => Availability();
        privateQuery.CheckedChanged += (_, _) => Availability();
        browse.Click += (_, _) =>
        {
            if (kind.SelectedIndex == (int)SourceKind.Folder)
            {
                using var picker = new FolderBrowserDialog { Description = "Složka XML zdroje", UseDescriptionForTitle = true };
                if (picker.ShowDialog(dialog) == DialogResult.OK) path.Text = picker.SelectedPath;
            }
            else
            {
                using var picker = new OpenFileDialog { Filter = "XML a archivy|*.xml;*.zip;*.gz;*.gzip|Všechny soubory|*.*" };
                if (picker.ShowDialog(dialog) == DialogResult.OK)
                {
                    path.Text = picker.FileName;
                    archive.SelectedIndex = Path.GetExtension(picker.FileName).ToLowerInvariant() switch
                    { ".zip" => (int)ArchiveKind.Zip, ".gz" or ".gzip" => (int)ArchiveKind.Gzip, _ => (int)ArchiveKind.None };
                }
            }
        };

        SourceDraft? result = null;
        path.SplitPaste = pasted =>
        {
            if (!pasted.StartsWith("https://", StringComparison.OrdinalIgnoreCase) &&
                !pasted.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) return false;
            int question = pasted.IndexOf('?');
            bool parsed = Uri.TryCreate(pasted, UriKind.Absolute, out var url);
            if (!parsed || url!.UserInfo.Length != 0 || pasted.Contains('#') ||
                question >= 0 && (url.Scheme != "https" || !SourceQuery.IsEscaped(pasted[(question + 1)..])))
            {
                Explain("Zkontrolujte adresu. Je nutná platná URL bez přihlašovacích údajů a fragmentu. Neveřejná query vyžaduje HTTPS a platné kódování.");
                return true;
            }
            if (question < 0) return false;
            if (MessageBox.Show(dialog, "Vložit veřejnou část adresy do zdroje a parametry do chráněného pole na záložce Citlivé údaje?",
                "Rozdělit HTTPS adresu", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
            {
                kind.SelectedIndex = (int)SourceKind.Http;
                path.Text = pasted[..question];
                privateQuery.Checked = true;
                query.Text = pasted[(question + 1)..];
            }
            return true;
        };
        save.Click += (_, _) =>
        {
            var media = (SourceKind)kind.SelectedIndex;
            bool http = media == SourceKind.Http;
            bool folder = media == SourceKind.Folder;
            var archiveKind = (ArchiveKind)archive.SelectedIndex;
            string address = path.Text.Trim();
            if (http && (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") ||
                         uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0 ||
                         (uri.Scheme == "http" && (!publicHttp.Checked || auth.SelectedIndex != 0 || privateQuery.Checked))))
            {
                Explain("Zadejte HTTPS URL bez přihlašovacích údajů, parametrů a fragmentu. Veřejné HTTP vyžaduje zvláštní schválení.");
                return;
            }
            if (!http && !Path.IsPathFullyQualified(address))
            {
                Explain("Zadejte úplnou cestu k souboru nebo složce.");
                return;
            }
            if (!http && address.StartsWith(@"\\", StringComparison.Ordinal) && !trust.Checked)
            {
                Explain("Pro UNC zdroj vyžádejte schválení síťového přístupu.");
                return;
            }
            var authentication = http ? (Authentication)auth.SelectedIndex : Authentication.None;
            bool useQuery = http && privateQuery.Checked;
            bool hasSecrets = authentication != Authentication.None || useQuery;
            bool sameBinding = old?.Kind == media && old.Location == address && old.Auth == authentication && old.PrivateQuery == useQuery;
            SourceSecret? secret = hasSecrets && sameBinding ? draft?.Secret : null;
            Guid? secretId = hasSecrets && sameBinding ? old?.SecretId : null;
            bool entered = user.Enabled && (user.TextLength != 0 || password.TextLength != 0) ||
                           token.Enabled && token.TextLength != 0 || query.Enabled && (query.TextLength != 0 || secretPath.TextLength != 0);
            if (entered)
            {
                if ((authentication == Authentication.Basic && (user.TextLength == 0 || password.TextLength == 0)) ||
                    (authentication == Authentication.Bearer && token.TextLength == 0) ||
                    (useQuery && query.TextLength == 0 && secretPath.TextLength == 0))
                {
                    Explain("Při výměně zadejte všechny údaje vyžadované zvoleným přihlášením a neveřejnou částí adresy.");
                    return;
                }
                if (useQuery && query.TextLength > 0 && !SourceQuery.IsEscaped(query.Text))
                {
                    Explain("Zadejte parametry v přesném URL kódování za prvním otazníkem.");
                    return;
                }
                secret = new(user.Enabled ? user.Text : null, password.Enabled ? password.Text : null,
                    token.Enabled ? token.Text : null, query.Enabled ? Empty(query.Text) : null,
                    secretPath.Enabled ? Empty(secretPath.Text) : null);
                secretId = null;
            }
            result = new(new Source(old?.Id ?? Guid.NewGuid(), media, address, archiveKind,
                archiveKind == ArchiveKind.Zip ? Empty(entry.Text.Trim()) : null, folder ? pattern.Text.Trim() : "*.xml",
                folder && oldest.Checked, trust.Checked, http && publicHttp.Checked, http ? Split(origins.Text) : null,
                authentication, useQuery, secretId, old?.ApprovalRequired == true,
                http && trust.Checked ? Split(addresses.Text) : null), secret);
            dialog.DialogResult = DialogResult.OK;
        };
        void Explain(string message) => MessageBox.Show(dialog, message, "Nastavení zdroje", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        Availability();
        ExplorerUi.Theme(dialog, dark);
        return dialog.ShowDialog(parent) == DialogResult.OK ? result : null;
    }

    private static FluentCheckBox Check(string text, bool value) => new() { Text = text, AutoSize = true, Checked = value };
    private static string? Empty(string value) => value.Length == 0 ? null : value;
    private static string[]? Split(string value) => ExplorerUi.Lines(value) is { Length: > 0 } lines ? lines : null;

    private sealed class SourceLocationBox : FluentTextBox
    {
        internal Func<string, bool>? SplitPaste;

        private bool TrySplitPaste()
        {
            string value;
            try { value = Clipboard.GetText().Trim(); }
            catch (System.Runtime.InteropServices.ExternalException) { return false; }
            return SplitPaste?.Invoke(value) == true;
        }

        protected override bool ProcessCmdKey(ref Message message, Keys keyData) =>
            ((keyData == (Keys.Control | Keys.V) || keyData == (Keys.Shift | Keys.Insert)) && TrySplitPaste()) ||
            base.ProcessCmdKey(ref message, keyData);

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == 0x0302 && TrySplitPaste()) return; // WM_PASTE
            base.WndProc(ref message);
        }
    }
}
