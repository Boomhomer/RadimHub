using RadimHub.Controls;

namespace RadimHub.Mastermind;

internal sealed partial class Workspace
{
    // MM-NC-01: Subtitle, Status, Progress (single & multi-node bulk edit)
    private Panel nodeMetaSection = null!;
    private FluentTextBox metaSubtitle = null!;
    private ToolActionButton metaSubtitleClear = null!;
    private ComboBox metaStatus = null!;
    private ToolActionButton metaStatusClear = null!;
    private FluentToggle metaProgressEnabled = null!;
    private ThemedNumberBox metaProgressValue = null!;
    private Label metaProgressHint = null!;
    private bool metaSubtitleDirty, metaStatusDirty;
    private bool metaSubtitleMixed, metaStatusMixed, metaProgressMixed;
    private Guid[] metaBoundNodeIds = [];

    // MM-NC-01: Tags & Custom Fields (single node)
    private Panel tagsSection = null!;
    private ListBox contentTagsList = null!;
    private FluentButton tagAddBtn = null!, tagEditBtn = null!, tagRemoveBtn = null!;
    private Panel fieldsSection = null!;
    private ListBox contentFieldsList = null!;
    private FluentButton fieldAddBtn = null!, fieldEditBtn = null!, fieldRemoveBtn = null!;

    // MM-NC-03: Internal Links (single node)
    private Panel internalLinkSection = null!;
    private Label internalLinkStatus = null!;
    private FluentButton internalLinkGoBtn = null!, internalLinkPickBtn = null!, internalLinkRemoveBtn = null!;

    // MM-NC-04: Embedded Portable Attachments (single node)
    private Panel attachmentsSection = null!;
    private ListBox contentAttachmentsList = null!;
    private FluentButton attAddBtn = null!, attSaveBtn = null!, attRemoveBtn = null!;

    private void BuildNodeContentSections()
    {
        // Section: Subtitle, Status & Progress (supports multi-node bulk edit)
        var metaGrid = CreateSection(ctxNodes, "Podtitulek, stav a průběh", out nodeMetaSection);

        var subPanel = new Panel { Height = 32, Margin = new(0, 2, 0, 3) };
        metaSubtitleClear = new ToolActionButton(UiIcon.Close, "", "Vymazat podtitulek") { Dock = DockStyle.Right, Width = 30, Height = 30 };
        tips.SetToolTip(metaSubtitleClear, "Odstranit podtitulek");
        metaSubtitleClear.Click += (_, _) =>
        {
            if (syncing || selected.Count == 0) return;
            CommitMetaContent(commitSubtitle: false, commitStatus: true);
            metaSubtitleDirty = false;
            metaSubtitleMixed = false;
            Apply(Document.Change(selected, n => n with { Subtitle = "" }));
        };
        metaSubtitle = new FluentTextBox
        {
            Dock = DockStyle.Fill, MaxLength = NodeContentRules.MaxSubtitleLength,
            PlaceholderText = "Volitelný podtitulek", AccessibleName = "Podtitulek", Height = 30
        };
        metaSubtitle.TextChanged += (_, _) =>
        {
            if (syncing) return;
            metaSubtitleMixed = false;
            metaSubtitleDirty = true;
            timer.Start();
        };
        metaSubtitle.Leave += (_, _) => CommitMetaContent(commitSubtitle: true, commitStatus: false);
        metaSubtitle.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; CommitMetaContent(commitSubtitle: true, commitStatus: false); }
        };
        subPanel.Controls.Add(metaSubtitle);
        subPanel.Controls.Add(metaSubtitleClear);
        AddLabeledRow(metaGrid, "Podtitulek", subPanel);

        var statusPanel = new Panel { Height = 32, Margin = new(0, 2, 0, 3) };
        metaStatusClear = new ToolActionButton(UiIcon.Close, "", "Vymazat stav") { Dock = DockStyle.Right, Width = 30, Height = 30 };
        tips.SetToolTip(metaStatusClear, "Odstranit stav");
        metaStatusClear.Click += (_, _) =>
        {
            if (syncing || selected.Count == 0) return;
            CommitMetaContent(commitSubtitle: true, commitStatus: false);
            metaStatusDirty = false;
            metaStatusMixed = false;
            Apply(Document.Change(selected, n => n with { Status = "" }));
        };
        metaStatus = new ComboBox
        {
            Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDown,
            MaxLength = NodeContentRules.MaxStatusLength, AccessibleName = "Stav", Height = 30
        };
        metaStatus.Items.Add("");
        metaStatus.Items.AddRange(NodeContentRules.StatusPresets);
        metaStatus.SelectionChangeCommitted += (_, _) =>
        {
            if (syncing || selected.Count == 0) return;
            string chosen = (metaStatus.SelectedItem?.ToString() ?? "").Trim();
            CommitMetaContent(commitSubtitle: true, commitStatus: false);
            metaStatusDirty = false;
            metaStatusMixed = false;
            Apply(Document.Change(selected, n => n with { Status = chosen }));
        };
        metaStatus.TextChanged += (_, _) =>
        {
            if (syncing) return;
            metaStatusMixed = false;
            metaStatusDirty = true;
            timer.Start();
        };
        metaStatus.Leave += (_, _) => CommitMetaContent(commitSubtitle: false, commitStatus: true);
        metaStatus.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; CommitMetaContent(commitSubtitle: false, commitStatus: true); }
        };
        statusPanel.Controls.Add(metaStatus);
        statusPanel.Controls.Add(metaStatusClear);
        AddLabeledRow(metaGrid, "Stav", statusPanel);

        var progPanel = new Panel { Dock = DockStyle.Fill, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new(0, 2, 0, 3) };
        var progRow = new WrapRow { Dock = DockStyle.Top };
        metaProgressEnabled = new FluentToggle { Text = "", AccessibleName = "Vyplnit průběh", AutoSize = false, Width = 44, Height = 26 };
        metaProgressValue = new ThemedNumberBox(0, 100, "Průběh (%)") { Width = 78 };
        themedNumbers.Add(metaProgressValue);
        metaProgressHint = new Label { AutoSize = true, TextAlign = ContentAlignment.MiddleLeft, Padding = new(4, 5, 0, 0), Font = new Font("Segoe UI", 8.5f) };
        metaProgressEnabled.CheckedChanged += (_, _) =>
        {
            if (syncing || selected.Count == 0) return;
            bool enabled = metaProgressEnabled.Checked;
            int? nextVal = enabled ? (int)metaProgressValue.Input.Value : null;
            CommitMetaContent(commitSubtitle: true, commitStatus: true);
            metaProgressMixed = false;
            metaProgressValue.Enabled = enabled;
            Apply(Document.Change(selected, n => n with { Progress = nextVal }));
        };
        metaProgressValue.Input.ValueChanged += (_, _) =>
        {
            if (syncing || selected.Count == 0 || !metaProgressEnabled.Checked) return;
            int nextVal = (int)metaProgressValue.Input.Value;
            CommitMetaContent(commitSubtitle: true, commitStatus: true);
            metaProgressMixed = false;
            Apply(Document.Change(selected, n => n with { Progress = nextVal }));
        };
        progRow.Controls.AddRange([metaProgressEnabled, metaProgressValue, metaProgressHint]);
        progPanel.Controls.Add(progRow);
        AddLabeledRow(metaGrid, "Průběh (%)", progPanel);

        // Section: Node Tags (single node)
        var tagsGrid = CreateSection(ctxNodes, "Štítky uzlu", out tagsSection);
        contentTagsList = new ListBox
        {
            Dock = DockStyle.Fill, Height = 68, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 22,
            BorderStyle = BorderStyle.FixedSingle, IntegralHeight = false, AccessibleName = "Štítky uzlu"
        };
        contentTagsList.DrawItem += DrawTagListItem;
        contentTagsList.SelectedIndexChanged += (_, _) => SyncTagButtons();
        contentTagsList.DoubleClick += (_, _) => EditSelectedTag();
        tagsGrid.Controls.Add(contentTagsList);
        tagsGrid.SetColumnSpan(contentTagsList, 2);

        var tagButtons = new WrapRow { Dock = DockStyle.Fill, Margin = new(0, 4, 0, 0) };
        tagAddBtn = new FluentButton { Text = "Přidat…", AutoSize = true, Height = 28 };
        tagEditBtn = new FluentButton { Text = "Upravit…", AutoSize = true, Height = 28 };
        tagRemoveBtn = new FluentButton { Text = "Odebrat", AutoSize = true, Height = 28 };
        tagAddBtn.Click += (_, _) => AddTag();
        tagEditBtn.Click += (_, _) => EditSelectedTag();
        tagRemoveBtn.Click += (_, _) => RemoveSelectedTag();
        tagButtons.Controls.AddRange([tagAddBtn, tagEditBtn, tagRemoveBtn]);
        tagsGrid.Controls.Add(tagButtons);
        tagsGrid.SetColumnSpan(tagButtons, 2);

        // Section: Custom Data Fields (single node)
        var fieldsGrid = CreateSection(ctxNodes, "Vlastní pole", out fieldsSection);
        contentFieldsList = new ListBox
        {
            Dock = DockStyle.Fill, Height = 84, BorderStyle = BorderStyle.FixedSingle,
            IntegralHeight = false, AccessibleName = "Vlastní datová pole"
        };
        contentFieldsList.SelectedIndexChanged += (_, _) => SyncFieldButtons();
        contentFieldsList.DoubleClick += (_, _) => EditSelectedField();
        fieldsGrid.Controls.Add(contentFieldsList);
        fieldsGrid.SetColumnSpan(contentFieldsList, 2);

        var fieldButtons = new WrapRow { Dock = DockStyle.Fill, Margin = new(0, 4, 0, 0) };
        fieldAddBtn = new FluentButton { Text = "Přidat…", AutoSize = true, Height = 28 };
        fieldEditBtn = new FluentButton { Text = "Upravit…", AutoSize = true, Height = 28 };
        fieldRemoveBtn = new FluentButton { Text = "Odebrat", AutoSize = true, Height = 28 };
        fieldAddBtn.Click += (_, _) => AddField();
        fieldEditBtn.Click += (_, _) => EditSelectedField();
        fieldRemoveBtn.Click += (_, _) => RemoveSelectedField();
        fieldButtons.Controls.AddRange([fieldAddBtn, fieldEditBtn, fieldRemoveBtn]);
        fieldsGrid.Controls.Add(fieldButtons);
        fieldsGrid.SetColumnSpan(fieldButtons, 2);

        // Section: Internal Link (single node)
        var ilGrid = CreateSection(ctxNodes, "Interní odkaz", out internalLinkSection);
        internalLinkStatus = new WrapLabel
        {
            Dock = DockStyle.Fill, Padding = new(0, 2, 0, 4),
            AccessibleName = "Stav interního odkazu"
        };
        ilGrid.Controls.Add(internalLinkStatus);
        ilGrid.SetColumnSpan(internalLinkStatus, 2);

        var ilButtons = new WrapRow { Dock = DockStyle.Fill, Margin = new(0, 2, 0, 0) };
        internalLinkGoBtn = new FluentButton { Text = "Přejít", AutoSize = true, Height = 28 };
        internalLinkPickBtn = new FluentButton { Text = "Nastavit…", AutoSize = true, Height = 28 };
        internalLinkRemoveBtn = new FluentButton { Text = "Odebrat", AutoSize = true, Height = 28 };
        internalLinkGoBtn.Click += (_, _) =>
        {
            if (selected.Count != 1) return;
            CommitInspectorContent();
            if (scene.Boxes[Primary].Node.InternalLink is { } link) NavigateInternalLink(link);
        };
        internalLinkPickBtn.Click += (_, _) => PickInternalLink();
        internalLinkRemoveBtn.Click += (_, _) => ApplyNodeContent(n => n with { InternalLink = null });
        ilButtons.Controls.AddRange([internalLinkGoBtn, internalLinkPickBtn, internalLinkRemoveBtn]);
        ilGrid.Controls.Add(ilButtons);
        ilGrid.SetColumnSpan(ilButtons, 2);

        // Section: Embedded Portable Attachments (single node)
        var attGrid = CreateSection(ctxNodes, "Přílohy (vložené)", out attachmentsSection);
        contentAttachmentsList = new ListBox
        {
            Dock = DockStyle.Fill, Height = 76, BorderStyle = BorderStyle.FixedSingle,
            IntegralHeight = false, AccessibleName = "Vložené přílohy uzlu"
        };
        contentAttachmentsList.SelectedIndexChanged += (_, _) => SyncAttachmentButtons();
        attGrid.Controls.Add(contentAttachmentsList);
        attGrid.SetColumnSpan(contentAttachmentsList, 2);

        var attButtons = new WrapRow { Dock = DockStyle.Fill, Margin = new(0, 4, 0, 0) };
        attAddBtn = new FluentButton { Text = "Připojit…", AutoSize = true, Height = 28 };
        attSaveBtn = new FluentButton { Text = "Uložit kopii…", AutoSize = true, Height = 28 };
        attRemoveBtn = new FluentButton { Text = "Odebrat", AutoSize = true, Height = 28 };
        attAddBtn.Click += (_, _) => AddAttachment();
        attSaveBtn.Click += (_, _) => ExportSelectedAttachment();
        attRemoveBtn.Click += (_, _) => RemoveSelectedAttachment();
        attButtons.Controls.AddRange([attAddBtn, attSaveBtn, attRemoveBtn]);
        attGrid.Controls.Add(attButtons);
        attGrid.SetColumnSpan(attButtons, 2);
    }

    private void DrawTagListItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= contentTagsList.Items.Count) return;
        var t = ControlTokens.For(darkTheme);
        bool sel = (e.State & DrawItemState.Selected) != 0;
        using var bg = new SolidBrush(sel ? ModuleIdentityForMastermind() : t.Raised);
        e.Graphics.FillRectangle(bg, e.Bounds);
        if (contentTagsList.Items[e.Index] is NodeTag tag)
        {
            var dotColor = tag.Color is int rgb ? Color.FromArgb(255, Color.FromArgb(rgb)) : ModuleIdentityForMastermind();
            using var dotBrush = new SolidBrush(dotColor);
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            e.Graphics.FillEllipse(dotBrush, e.Bounds.Left + 6, e.Bounds.Top + (e.Bounds.Height - 10) / 2, 10, 10);
            TextRenderer.DrawText(e.Graphics, tag.Name, e.Font,
                new Rectangle(e.Bounds.Left + 22, e.Bounds.Top, e.Bounds.Width - 24, e.Bounds.Height),
                sel ? Color.White : t.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
        e.DrawFocusRectangle();
    }

    private void SyncNodeContentSections(bool multi)
    {
        if (nodeMetaSection == null) return;
        var nodes = selected.Where(scene.Boxes.ContainsKey).Select(id => scene.Boxes[id].Node).ToArray();
        metaBoundNodeIds = nodes.Select(n => n.Id).ToArray();
        metaSubtitleDirty = false;
        metaStatusDirty = false;

        // Subtitle
        var distinctSub = nodes.Select(n => n.Subtitle).Distinct(StringComparer.Ordinal).ToArray();
        metaSubtitleMixed = distinctSub.Length > 1;
        metaSubtitle.PlaceholderText = metaSubtitleMixed ? "Různé hodnoty" : "Volitelný podtitulek";
        string targetSub = metaSubtitleMixed ? "" : (distinctSub.Length == 1 ? distinctSub[0] : "");
        if (metaSubtitle.Text != targetSub) metaSubtitle.Text = targetSub;
        metaSubtitleClear.Enabled = nodes.Any(n => n.Subtitle.Length > 0);

        // Status
        var distinctStatus = nodes.Select(n => n.Status).Distinct(StringComparer.Ordinal).ToArray();
        metaStatusMixed = distinctStatus.Length > 1;
        string targetStatus = metaStatusMixed ? "" : (distinctStatus.Length == 1 ? distinctStatus[0] : "");
        if (metaStatus.Text != targetStatus) metaStatus.Text = targetStatus;
        metaStatusClear.Enabled = nodes.Any(n => n.Status.Length > 0);

        // Progress
        var distinctProg = nodes.Select(n => n.Progress).Distinct().ToArray();
        metaProgressMixed = distinctProg.Length > 1;
        if (metaProgressMixed)
        {
            metaProgressEnabled.Checked = false;
            metaProgressValue.Enabled = false;
            metaProgressHint.Text = "Různé";
        }
        else if (distinctProg.Length == 1 && distinctProg[0] is int val)
        {
            metaProgressEnabled.Checked = true;
            metaProgressValue.Enabled = true;
            metaProgressValue.Input.Value = Math.Clamp(val, 0, 100);
            metaProgressHint.Text = $"{val} %";
        }
        else
        {
            metaProgressEnabled.Checked = false;
            metaProgressValue.Enabled = false;
            metaProgressValue.Input.Value = 0;
            metaProgressHint.Text = "Nevyplněno";
        }

        tagsSection.Visible = !multi;
        fieldsSection.Visible = !multi;
        internalLinkSection.Visible = !multi;
        attachmentsSection.Visible = !multi;
        if (!multi && nodes.Length == 1)
        {
            var node = nodes[0];
            contentTagsList.BeginUpdate();
            contentTagsList.Items.Clear();
            foreach (var tag in node.Tags) contentTagsList.Items.Add(tag);
            contentTagsList.EndUpdate();
            SyncTagButtons();

            contentFieldsList.BeginUpdate();
            contentFieldsList.Items.Clear();
            foreach (var field in node.Fields)
                contentFieldsList.Items.Add(new FieldListEntry(field));
            contentFieldsList.EndUpdate();
            SyncFieldButtons();

            SyncInternalLinkUi(node.InternalLink);

            contentAttachmentsList.BeginUpdate();
            contentAttachmentsList.Items.Clear();
            foreach (var att in node.Attachments)
                contentAttachmentsList.Items.Add(new AttachmentListEntry(att));
            contentAttachmentsList.EndUpdate();
            SyncAttachmentButtons();
        }
    }

    private sealed record FieldListEntry(CustomField Field)
    {
        public override string ToString() => $"{Field.Name}: {Field.FormatDisplay()} ({CustomField.TypeDisplayName(Field.Type)})";
    }

    private void SyncTagButtons()
    {
        bool hasSel = contentTagsList.SelectedIndex >= 0;
        tagAddBtn.Enabled = contentTagsList.Items.Count < NodeTag.MaxPerNode;
        tagEditBtn.Enabled = hasSel;
        tagRemoveBtn.Enabled = hasSel;
    }

    private void SyncFieldButtons()
    {
        bool hasSel = contentFieldsList.SelectedIndex >= 0;
        fieldAddBtn.Enabled = contentFieldsList.Items.Count < CustomField.MaxPerNode;
        fieldEditBtn.Enabled = hasSel;
        fieldRemoveBtn.Enabled = hasSel;
    }

    internal Map PendingMetaInspector(Map map)
    {
        if (metaBoundNodeIds.Length == 0) return map;
        bool applySub = metaSubtitleDirty && !metaSubtitleMixed;
        bool applyStatus = metaStatusDirty && !metaStatusMixed;
        if (!applySub && !applyStatus) return map;
        var ids = metaBoundNodeIds.Where(id => map.Nodes.Any(n => n.Id == id)).ToArray();
        if (ids.Length == 0) return map;
        string cleanSub = SanitizeSingleLine(metaSubtitle.Text, NodeContentRules.MaxSubtitleLength);
        string cleanStatus = SanitizeSingleLine(metaStatus.Text, NodeContentRules.MaxStatusLength);
        bool changed = ids.Any(id =>
        {
            var n = map.Nodes.First(x => x.Id == id);
            return (applySub && n.Subtitle != cleanSub) || (applyStatus && n.Status != cleanStatus);
        });
        if (!changed) return map;
        return map.Change(ids, n => n with
        {
            Subtitle = applySub ? cleanSub : n.Subtitle,
            Status = applyStatus ? cleanStatus : n.Status
        });
    }

    internal void CommitMetaContent(bool commitSubtitle = true, bool commitStatus = true)
    {
        if (syncing || metaBoundNodeIds.Length == 0) return;
        bool applySub = commitSubtitle && metaSubtitleDirty && !metaSubtitleMixed;
        bool applyStatus = commitStatus && metaStatusDirty && !metaStatusMixed;
        if (!applySub && !applyStatus) return;

        if (applySub) metaSubtitleDirty = false;
        if (applyStatus) metaStatusDirty = false;

        var ids = metaBoundNodeIds.Where(id => Document.Nodes.Any(n => n.Id == id)).ToArray();
        if (ids.Length == 0) return;
        string cleanSub = SanitizeSingleLine(metaSubtitle.Text, NodeContentRules.MaxSubtitleLength);
        string cleanStatus = SanitizeSingleLine(metaStatus.Text, NodeContentRules.MaxStatusLength);

        bool changed = ids.Any(id =>
        {
            var n = Document.Nodes.First(x => x.Id == id);
            return (applySub && n.Subtitle != cleanSub) || (applyStatus && n.Status != cleanStatus);
        });
        if (!changed) return;

        var next = Document.Change(ids, n => n with
        {
            Subtitle = applySub ? cleanSub : n.Subtitle,
            Status = applyStatus ? cleanStatus : n.Status
        });
        try
        {
            MapFile.CheckContentSize(next, source);
            Apply(next);
        }
        catch (Exception e) when (MapFile.Expected(e)) { Warn(e.Message); SyncInspector(); }
    }

    private static string SanitizeSingleLine(string raw, int maxLen)
    {
        if (string.IsNullOrEmpty(raw)) return "";
        var chars = raw.Replace('\r', ' ').Replace('\n', ' ').Where(c => !char.IsControl(c)).ToArray();
        string s = new string(chars).Trim();
        return s.Length > maxLen ? s[..maxLen].TrimEnd() : s;
    }

    private void AddTag()
    {
        if (selected.Count != 1) return;
        CommitInspectorContent();
        var node = scene.Boxes[Primary].Node;
        if (node.Tags.Length >= NodeTag.MaxPerNode) { Warn($"Uzel může mít nejvýše {NodeTag.MaxPerNode} štítků."); return; }
        var created = EditTagDialog(null, node.Tags);
        if (created == null) return;
        ApplyNodeContent(n => n with { Tags = [.. n.Tags, created] });
    }

    private void EditSelectedTag()
    {
        if (selected.Count != 1 || contentTagsList.SelectedIndex < 0) return;
        CommitInspectorContent();
        int idx = contentTagsList.SelectedIndex;
        var node = scene.Boxes[Primary].Node;
        if (idx >= node.Tags.Length) return;
        var existing = node.Tags[idx];
        var others = node.Tags.Where((_, i) => i != idx).ToArray();
        var updated = EditTagDialog(existing, others);
        if (updated == null || updated == existing) return;
        ApplyNodeContent(n => n with { Tags = n.Tags.Select((t, i) => i == idx ? updated : t).ToArray() });
    }

    private void RemoveSelectedTag()
    {
        if (selected.Count != 1 || contentTagsList.SelectedIndex < 0) return;
        int idx = contentTagsList.SelectedIndex;
        ApplyNodeContent(n => n with { Tags = n.Tags.Where((_, i) => i != idx).ToArray() });
    }

    private NodeTag? EditTagDialog(NodeTag? existing, NodeTag[] others)
    {
        using var dialog = Dialog(existing == null ? "Přidat štítek" : "Upravit štítek", new(380, 175));
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new(10), ColumnCount = 2 };
        grid.ColumnStyles.Add(new(SizeType.Absolute, 100));
        grid.ColumnStyles.Add(new(SizeType.Percent, 100));

        var nameBox = new FluentTextBox { Text = existing?.Name ?? "", MaxLength = NodeTag.MaxLength, Dock = DockStyle.Fill, AccessibleName = "Název štítku" };
        var useColor = new FluentToggle { Checked = existing?.Color != null, Text = "", AutoSize = false, Height = 26, AccessibleName = "Vlastní barva" };
        var colorSwatch = new ColorSwatchButton { Rgb = existing?.Color ?? 0x385ac9, Enabled = existing?.Color != null, AccessibleName = "Barva štítku" };
        useColor.CheckedChanged += (_, _) => colorSwatch.Enabled = useColor.Checked;
        colorSwatch.Click += (_, _) =>
        {
            using var picker = new ColorDialog { Color = colorSwatch.SwatchColor, FullOpen = true };
            if (picker.ShowDialog(dialog) == DialogResult.OK) colorSwatch.Rgb = picker.Color.ToArgb() & 0xffffff;
        };

        var colorRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Dock = DockStyle.Fill };
        colorRow.Controls.AddRange([useColor, colorSwatch]);

        grid.Controls.Add(new Label { Text = "Název", TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill });
        grid.Controls.Add(nameBox);
        grid.Controls.Add(new Label { Text = "Vlastní barva", TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill });
        grid.Controls.Add(colorRow);

        var ok = new FluentButton { Text = "Potvrdit", AutoSize = true, Primary = true };
        NodeTag? result = null;
        ok.Click += (_, _) =>
        {
            string trimmed = SanitizeSingleLine(nameBox.Text, NodeTag.MaxLength);
            if (trimmed.Length == 0) { Warn("Zadejte název štítku."); return; }
            if (others.Any(t => t.Name.Equals(trimmed, StringComparison.OrdinalIgnoreCase)))
            {
                Warn("Štítek s tímto názvem už na uzlu existuje.");
                return;
            }
            result = new NodeTag(trimmed, useColor.Checked ? colorSwatch.Rgb : null);
            dialog.DialogResult = DialogResult.OK;
        };
        var actions = Actions(dialog, ok);
        grid.Controls.Add(actions);
        grid.SetColumnSpan(actions, 2);
        dialog.Controls.Add(grid);
        dialog.AcceptButton = ok;
        return dialog.ShowDialog(this) == DialogResult.OK ? result : null;
    }

    private void AddField()
    {
        if (selected.Count != 1) return;
        CommitInspectorContent();
        var node = scene.Boxes[Primary].Node;
        if (node.Fields.Length >= CustomField.MaxPerNode) { Warn($"Uzel může mít nejvýše {CustomField.MaxPerNode} vlastních polí."); return; }
        var created = EditCustomFieldDialog(null, node.Fields);
        if (created == null) return;
        ApplyNodeContent(n => n with { Fields = [.. n.Fields, created] });
    }

    private void EditSelectedField()
    {
        if (selected.Count != 1 || contentFieldsList.SelectedIndex < 0) return;
        CommitInspectorContent();
        int idx = contentFieldsList.SelectedIndex;
        var node = scene.Boxes[Primary].Node;
        if (idx >= node.Fields.Length) return;
        var existing = node.Fields[idx];
        var others = node.Fields.Where((_, i) => i != idx).ToArray();
        var updated = EditCustomFieldDialog(existing, others);
        if (updated == null || updated == existing) return;
        ApplyNodeContent(n => n with { Fields = n.Fields.Select((f, i) => i == idx ? updated : f).ToArray() });
    }

    private void RemoveSelectedField()
    {
        if (selected.Count != 1 || contentFieldsList.SelectedIndex < 0) return;
        int idx = contentFieldsList.SelectedIndex;
        ApplyNodeContent(n => n with { Fields = n.Fields.Where((_, i) => i != idx).ToArray() });
    }

    private CustomField? EditCustomFieldDialog(CustomField? existing, CustomField[] others)
    {
        using var dialog = Dialog(existing == null ? "Přidat vlastní pole" : "Upravit vlastní pole", new(430, 235));
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new(10), ColumnCount = 2 };
        grid.ColumnStyles.Add(new(SizeType.Absolute, 86));
        grid.ColumnStyles.Add(new(SizeType.Percent, 100));

        var nameBox = new FluentTextBox { Text = existing?.Name ?? "", MaxLength = CustomField.MaxNameLength, Dock = DockStyle.Fill, AccessibleName = "Název pole" };
        var typeCombo = new FluentComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, AccessibleName = "Typ pole" };
        typeCombo.Items.AddRange(["Text", "Číslo", "Datum", "Ano / Ne"]);
        var currentType = existing?.Type ?? CustomFieldType.Text;
        typeCombo.SelectedIndex = (int)currentType;

        var valueHost = new Panel { Dock = DockStyle.Fill, Height = 32 };
        var textValue = new FluentTextBox
        {
            Dock = DockStyle.Fill, MaxLength = CustomField.MaxValueLength, AccessibleName = "Hodnota pole",
            Text = existing is { Type: not CustomFieldType.Boolean } ? (existing.Value.Length == 0 ? "" : existing.FormatDisplay()) : ""
        };
        var boolValue = new FluentComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, AccessibleName = "Hodnota Ano/Ne" };
        boolValue.Items.AddRange(["Nevyplněno", "Ano", "Ne"]);
        boolValue.SelectedIndex = existing?.Value switch { "true" => 1, "false" => 2, _ => 0 };
        valueHost.Controls.Add(textValue);
        valueHost.Controls.Add(boolValue);

        var typeNote = new Label { Dock = DockStyle.Fill, AutoSize = true, Font = new Font("Segoe UI", 8.5f), ForeColor = Color.DarkOrange, Visible = false };

        void UpdateValueEditor(CustomFieldType newType, bool fromSwitch)
        {
            if (fromSwitch && newType != currentType)
            {
                string rawCurrent = currentType == CustomFieldType.Boolean
                    ? (boolValue.SelectedIndex == 1 ? "true" : boolValue.SelectedIndex == 2 ? "false" : "")
                    : textValue.Text.Trim();
                if (rawCurrent.Length > 0)
                {
                    if (CustomField.TryParseUserValue(currentType, rawCurrent, out var parsedOld, out _)
                        && CustomField.TryConvertStoredValue(currentType, newType, parsedOld, out var conv))
                    {
                        if (newType == CustomFieldType.Boolean)
                            boolValue.SelectedIndex = conv == "true" ? 1 : conv == "false" ? 2 : 0;
                        else
                            textValue.Text = conv.Length == 0 ? "" : new CustomField("x", newType, conv).FormatDisplay();
                        typeNote.Visible = false;
                    }
                    else
                    {
                        // Never silently lose original value when switching type
                        typeNote.Text = $"Původní hodnota „{rawCurrent}“ neodpovídá novému typu – upravte ji nebo vraťte původní typ.";
                        typeNote.Visible = true;
                        if (newType != CustomFieldType.Boolean) textValue.Text = rawCurrent;
                    }
                }
                else typeNote.Visible = false;
            }
            currentType = newType;
            bool isBool = newType == CustomFieldType.Boolean;
            boolValue.Visible = isBool;
            textValue.Visible = !isBool;
            textValue.PlaceholderText = newType switch
            {
                CustomFieldType.Number => "např. 42 nebo 12,5",
                CustomFieldType.Date => "např. 19. 12. 2026 nebo 2026-12-19",
                _ => "Volitelná hodnota"
            };
        }

        UpdateValueEditor(currentType, false);
        typeCombo.SelectionChangeCommitted += (_, _) => UpdateValueEditor((CustomFieldType)typeCombo.SelectedIndex, true);

        grid.Controls.Add(new Label { Text = "Název", TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill });
        grid.Controls.Add(nameBox);
        grid.Controls.Add(new Label { Text = "Typ", TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill });
        grid.Controls.Add(typeCombo);
        grid.Controls.Add(new Label { Text = "Hodnota", TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill });
        grid.Controls.Add(valueHost);
        grid.Controls.Add(typeNote);
        grid.SetColumnSpan(typeNote, 2);

        var ok = new FluentButton { Text = "Potvrdit", AutoSize = true, Primary = true };
        CustomField? result = null;
        ok.Click += (_, _) =>
        {
            string trimmedName = SanitizeSingleLine(nameBox.Text, CustomField.MaxNameLength);
            if (trimmedName.Length == 0) { Warn("Zadejte název pole."); return; }
            if (others.Any(f => f.Name.Equals(trimmedName, StringComparison.OrdinalIgnoreCase)))
            {
                Warn("Pole s tímto názvem už na uzlu existuje.");
                return;
            }
            string rawVal = currentType == CustomFieldType.Boolean
                ? (boolValue.SelectedIndex == 1 ? "true" : boolValue.SelectedIndex == 2 ? "false" : "")
                : textValue.Text;
            if (!CustomField.TryParseUserValue(currentType, rawVal, out var stored, out var err))
            {
                Warn(err);
                return;
            }
            result = new CustomField(trimmedName, currentType, stored);
            dialog.DialogResult = DialogResult.OK;
        };

        var actions = Actions(dialog, ok);
        grid.Controls.Add(actions);
        grid.SetColumnSpan(actions, 2);
        dialog.Controls.Add(grid);
        dialog.AcceptButton = ok;
        return dialog.ShowDialog(this) == DialogResult.OK ? result : null;
    }

    private void ApplyNodeContentTheme(ControlTokens tokens, Color accent)
    {
        if (metaStatus != null)
        {
            metaStatus.BackColor = tokens.Raised;
            metaStatus.ForeColor = tokens.Text;
        }
        if (metaProgressHint != null) metaProgressHint.ForeColor = tokens.Muted;
        foreach (var list in new[] { contentTagsList, contentFieldsList, contentAttachmentsList })
            if (list != null) UiChrome.ThemeScrollBars(list, darkTheme);
        if (contentTagsList != null)
        {
            contentTagsList.BackColor = tokens.Raised;
            contentTagsList.ForeColor = tokens.Text;
            contentTagsList.Invalidate();
        }
        if (contentFieldsList != null)
        {
            contentFieldsList.BackColor = tokens.Raised;
            contentFieldsList.ForeColor = tokens.Text;
        }
        if (internalLinkStatus != null) internalLinkStatus.ForeColor = tokens.Text;
        if (contentAttachmentsList != null)
        {
            contentAttachmentsList.BackColor = tokens.Raised;
            contentAttachmentsList.ForeColor = tokens.Text;
        }
    }

    private sealed record AttachmentListEntry(AttachmentRef Attachment)
    {
        public override string ToString() => $"{Attachment.Name} ({AttachmentRules.FormatSize(Attachment.Size)} · {Attachment.MediaType})";
    }

    private void SyncAttachmentButtons()
    {
        bool hasSel = contentAttachmentsList.SelectedIndex >= 0;
        attAddBtn.Enabled = contentAttachmentsList.Items.Count < AttachmentRef.MaxPerNode;
        attSaveBtn.Enabled = hasSel;
        attRemoveBtn.Enabled = hasSel;
    }

    private void AddAttachment()
    {
        if (selected.Count != 1) return;
        CommitInspectorContent();
        var node = scene.Boxes[Primary].Node;
        if (node.Attachments.Length >= AttachmentRef.MaxPerNode)
        {
            Warn($"Uzel může obsahovat nejvýše {AttachmentRef.MaxPerNode} příloh.");
            return;
        }
        using var picker = new OpenFileDialog
        {
            Title = "Připojit přenosnou přílohu (do 4 MiB)",
            Filter = "Všechny soubory (*.*)|*.*"
        };
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var att = AttachmentRules.FromFile(picker.FileName);
            ApplyNodeContent(n => n with { Attachments = [.. n.Attachments, att] });
        }
        catch (Exception e) when (MapFile.Expected(e)) { Warn(e.Message); }
    }

    private void ExportSelectedAttachment()
    {
        if (selected.Count != 1 || contentAttachmentsList.SelectedItem is not AttachmentListEntry entry) return;
        string safeName = AttachmentRules.SanitizeExportFileName(entry.Attachment.Name);
        using var dialog = new SaveFileDialog
        {
            Title = "Uložit kopii přílohy",
            FileName = safeName,
            OverwritePrompt = true,
            Filter = "Všechny soubory (*.*)|*.*"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            AttachmentRules.ExportToFile(entry.Attachment, dialog.FileName, overwrite: true);
        }
        catch (Exception e) when (MapFile.Expected(e)) { Warn(e.Message); }
    }

    private void RemoveSelectedAttachment()
    {
        if (selected.Count != 1 || contentAttachmentsList.SelectedIndex < 0) return;
        int idx = contentAttachmentsList.SelectedIndex;
        ApplyNodeContent(n => n with { Attachments = n.Attachments.Where((_, i) => i != idx).ToArray() });
    }

    private void SyncInternalLinkUi(InternalLink? link)
    {
        if (link == null)
        {
            internalLinkStatus.Text = "Žádný interní odkaz";
            internalLinkGoBtn.Enabled = false;
            internalLinkRemoveBtn.Enabled = false;
            internalLinkPickBtn.Text = "Nastavit…";
            return;
        }
        internalLinkRemoveBtn.Enabled = true;
        internalLinkPickBtn.Text = "Upravit…";
        switch (link.Kind)
        {
            case InternalLinkKind.Node:
                var foundNode = InternalLinkResolver.FindNode(Document, link);
                if (foundNode is { } fn)
                {
                    string sheetName = Document.Sheets.First(s => s.SheetId == fn.SheetId).Name;
                    internalLinkStatus.Text = $"Téma: {sheetName} · {SingleLine(fn.Node.Text)}";
                    internalLinkGoBtn.Enabled = true;
                }
                else
                {
                    internalLinkStatus.Text = $"⚠ Chybějící cíl: {(link.Label.Length > 0 ? link.Label : link.TargetNodeId?.ToString("N")[..8])}";
                    internalLinkGoBtn.Enabled = true; // Clicking explains missing target & keeps ID
                }
                break;

            case InternalLinkKind.Sheet:
                var foundSheet = InternalLinkResolver.FindSheet(Document, link);
                if (foundSheet != null)
                {
                    internalLinkStatus.Text = $"List: {foundSheet.Name}";
                    internalLinkGoBtn.Enabled = true;
                }
                else
                {
                    internalLinkStatus.Text = $"⚠ Chybějící list: {(link.Label.Length > 0 ? link.Label : link.TargetSheetId?.ToString("N")[..8])}";
                    internalLinkGoBtn.Enabled = true;
                }
                break;

            case InternalLinkKind.Document:
                string fileName = Path.GetFileNameWithoutExtension(link.DocumentLocator ?? "");
                internalLinkStatus.Text = link.Label.Length > 0
                    ? $"Dokument: {fileName} · {link.Label}"
                    : $"Dokument: {fileName}";
                internalLinkGoBtn.Enabled = true;
                break;
        }
    }

    internal bool NavigateInternalLink(InternalLink link, bool silent = false)
    {
        switch (link.Kind)
        {
            case InternalLinkKind.Sheet:
                var sheet = InternalLinkResolver.FindSheet(Document, link);
                if (sheet == null)
                {
                    if (!silent) Warn("Cílový list v tomto dokumentu již neexistuje. Původní ID odkazu zůstává zachováno; můžete jej opravit nebo odstranit.");
                    return false;
                }
                PushNavLocation();
                NavigateSheet(sheet.SheetId);
                return true;

            case InternalLinkKind.Node:
                var found = InternalLinkResolver.FindNode(Document, link);
                if (found is not { } target)
                {
                    if (!silent) Warn("Cílové téma v tomto dokumentu již neexistuje. Původní ID odkazu zůstává zachováno; můžete jej opravit nebo odstranit.");
                    return false;
                }
                PushNavLocation();
                FocusTargetNode(target.SheetId, target.Node.Id);
                return true;

            case InternalLinkKind.Document:
                PushNavLocation();
                if (!NavigateExternalDocumentLink(link, silent))
                {
                    navHistory.Pop();
                    SyncToolbarState();
                    return false;
                }
                return true;

            default:
                return false;
        }
    }

    private void FocusTargetNode(Guid sheetId, Guid nodeId)
    {
        NavigateSheet(sheetId);
        if (!scene.Boxes.ContainsKey(nodeId))
        {
            var byId = Document.Nodes.ToDictionary(n => n.Id);
            if (byId.ContainsKey(nodeId))
            {
                var ancestors = new List<Guid>();
                for (var node = byId[nodeId]; node.ParentId is Guid parent; node = byId[parent])
                    if (byId[parent].Folded) ancestors.Add(parent);
                if (ancestors.Count > 0) Apply(Document.Change(ancestors, n => n with { Folded = false }), true);
            }
        }
        if (!scene.Boxes.ContainsKey(nodeId)) return;
        SelectNodes(nodeId);
        var b = scene.Boxes[nodeId];
        view.Pan(Middle.X - b.Center.X * view.Scale - view.Origin.X,
            Middle.Y - b.Center.Y * view.Scale - view.Origin.Y);
        autoFit = false;
        canvas.Invalidate();
    }

    private bool NavigateExternalDocumentLink(InternalLink link, bool silent)
    {
        if (string.IsNullOrWhiteSpace(link.DocumentLocator) || link.TargetDocumentId is not Guid expectedDocId)
        {
            if (!silent) Warn("Odkaz na jiný dokument neobsahuje platný lokátor nebo identitu.");
            return false;
        }
        string resolved = managed.Resolve(link.DocumentLocator);
        bool SameDocument(Map target)
        {
            if (target.DocumentId == expectedDocId) return true;
            if (!silent) Warn("Soubor na odkazované cestě má jinou identitu dokumentu než původní cíl. Otevření bylo zamítnuto.");
            return false;
        }
        try
        {
            RadimHub.Restore.LocalStoragePath.Require(resolved);
            if (library.At(managed.Reference(resolved)) is { State: EntryState.Trashed } && (silent || !LeavesTrash(resolved))) return false;
            if (FindSession(resolved) is { } open)
            {
                if (!SameDocument(open.Document)) return false;
                Activate(open);
            }
            else
            {
                if (!File.Exists(resolved))
                {
                    if (!silent) Warn($"Odkazovaný dokument není dostupný:\n{resolved}");
                    return false;
                }
                var targetFile = MapFile.Read(resolved, out var nextSource);
                if (!SameDocument(targetFile.Map) || !OpenSession(targetFile.Map, nextSource, false)) return false;
                ChangeLibrary(l => l.Remember(managed.Reference(resolved)), notify: false);
            }

            if (link.TargetNodeId is Guid tid)
            {
                var sub = InternalLinkResolver.FindNode(Document, new InternalLink(InternalLinkKind.Node, TargetSheetId: link.TargetSheetId, TargetNodeId: tid));
                if (sub is { } hit) FocusTargetNode(hit.SheetId, hit.Node.Id);
                else if (!silent) Warn("Cílový dokument byl otevřen, ale odkazované téma v něm již neexistuje.");
            }
            else if (link.TargetSheetId is Guid sid)
            {
                if (Document.Sheets.Any(s => s.SheetId == sid)) NavigateSheet(sid);
                else if (!silent) Warn("Cílový dokument byl otevřen, ale odkazovaný list v něm již neexistuje.");
            }
            return true;
        }
        catch (Exception e) when (MapFile.Expected(e))
        {
            if (!silent) Warn($"Nelze otevřít odkazovaný dokument.\n{e.Message}");
            return false;
        }
    }

    private sealed record InternalLinkCandidate(string Display, InternalLink Link)
    {
        public override string ToString() => Display;
    }

    private void PickInternalLink()
    {
        if (selected.Count != 1) return;
        CommitInspectorContent();
        var currentNode = scene.Boxes[Primary].Node;

        using var dialog = Dialog("Nastavit interní odkaz", new(520, 410));
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new(10), ColumnCount = 1 };
        grid.RowStyles.Add(new(SizeType.AutoSize));
        grid.RowStyles.Add(new(SizeType.AutoSize));
        grid.RowStyles.Add(new(SizeType.Percent, 100));
        grid.RowStyles.Add(new(SizeType.AutoSize));

        var modeCombo = new FluentComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top, AccessibleName = "Typ cíle" };
        modeCombo.Items.AddRange(["Téma nebo list v tomto dokumentu", "Jiný dokument Mastermind (.mmind)"]);
        modeCombo.SelectedIndex = currentNode.InternalLink?.Kind == InternalLinkKind.Document ? 1 : 0;

        var searchRow = new Panel { Dock = DockStyle.Top, Height = 32, Margin = new(0, 4, 0, 4) };
        var filterBox = new FluentTextBox { Dock = DockStyle.Fill, PlaceholderText = "Hledat list nebo téma…", AccessibleName = "Filtr cílů" };
        var browseDocBtn = new FluentButton { Text = "Vybrat soubor…", Dock = DockStyle.Right, Width = 128, Visible = false };
        searchRow.Controls.Add(filterBox);
        searchRow.Controls.Add(browseDocBtn);

        var list = new ListBox { Dock = DockStyle.Fill, AccessibleName = "Dostupné cíle" };
        var ok = new FluentButton { Text = "Použít odkaz", AutoSize = true, Primary = true, Enabled = false, DialogResult = DialogResult.OK };

        var localCandidates = new List<InternalLinkCandidate>();
        foreach (var sheet in Document.Sheets)
        {
            localCandidates.Add(new($"[List] {sheet.Name}", new(InternalLinkKind.Sheet, TargetSheetId: sheet.SheetId, Label: sheet.Name)));
            foreach (var n in sheet.Nodes)
            {
                if (n.Id == currentNode.Id) continue;
                string label = $"{sheet.Name} · {SingleLine(n.Text)}";
                localCandidates.Add(new(label, new(InternalLinkKind.Node, TargetSheetId: sheet.SheetId, TargetNodeId: n.Id,
                    Label: label.Length > InternalLink.MaxLabelLength ? label[..InternalLink.MaxLabelLength] : label)));
            }
        }

        var externalCandidates = new List<InternalLinkCandidate>();
        void LoadExternalMap(string path)
        {
            try
            {
                var f = MapFile.Read(path, out _);
                string locator = managed.Reference(path);
                string docName = Path.GetFileNameWithoutExtension(path);
                externalCandidates.Clear();
                externalCandidates.Add(new($"[Dokument] {docName}", new(InternalLinkKind.Document, TargetDocumentId: f.Map.DocumentId, DocumentLocator: locator, Label: docName)));
                foreach (var s in f.Map.Sheets)
                {
                    externalCandidates.Add(new($"[List] {docName} · {s.Name}", new(InternalLinkKind.Document, TargetDocumentId: f.Map.DocumentId, TargetSheetId: s.SheetId, DocumentLocator: locator, Label: s.Name)));
                    foreach (var n in s.Nodes)
                    {
                        string lbl = $"{s.Name} · {SingleLine(n.Text)}";
                        if (lbl.Length > InternalLink.MaxLabelLength) lbl = lbl[..InternalLink.MaxLabelLength];
                        externalCandidates.Add(new($"{docName} · {lbl}", new(InternalLinkKind.Document, TargetDocumentId: f.Map.DocumentId, TargetSheetId: s.SheetId, TargetNodeId: n.Id, DocumentLocator: locator, Label: lbl)));
                    }
                }
                RefreshList();
            }
            catch (Exception e) when (MapFile.Expected(e)) { Warn(e.Message); }
        }

        void RefreshList()
        {
            string q = filterBox.Text.Trim();
            bool external = modeCombo.SelectedIndex == 1;
            browseDocBtn.Visible = external;
            var sourceItems = external ? externalCandidates : localCandidates;
            list.BeginUpdate();
            list.Items.Clear();
            foreach (var item in sourceItems)
                if (q.Length == 0 || item.Display.Contains(q, StringComparison.CurrentCultureIgnoreCase))
                    list.Items.Add(item);
            list.EndUpdate();
            if (list.Items.Count > 0) list.SelectedIndex = 0;
            ok.Enabled = list.SelectedItem != null;
        }

        modeCombo.SelectionChangeCommitted += (_, _) =>
        {
            if (modeCombo.SelectedIndex == 1 && externalCandidates.Count == 0
                && library.Find("").FirstOrDefault() is { } recentMap)
            {
                string first = managed.Resolve(recentMap.Path);
                if (File.Exists(first)) LoadExternalMap(first);
            }
            RefreshList();
        };
        filterBox.TextChanged += (_, _) => RefreshList();
        browseDocBtn.Click += (_, _) =>
        {
            using var picker = new OpenFileDialog { Filter = Filter, InitialDirectory = managed.Folder };
            if (picker.ShowDialog(dialog) == DialogResult.OK) LoadExternalMap(picker.FileName);
        };
        list.SelectedIndexChanged += (_, _) => ok.Enabled = list.SelectedItem != null;
        list.DoubleClick += (_, _) => { if (ok.Enabled) ok.PerformClick(); };

        grid.Controls.Add(modeCombo);
        grid.Controls.Add(searchRow);
        grid.Controls.Add(list);
        grid.Controls.Add(Actions(dialog, ok));
        dialog.Controls.Add(grid);
        dialog.AcceptButton = ok;
        RefreshList();

        if (dialog.ShowDialog(this) == DialogResult.OK && list.SelectedItem is InternalLinkCandidate chosen)
            ApplyNodeContent(n => n with { InternalLink = chosen.Link });
    }
}
