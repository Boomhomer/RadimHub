namespace RadimHub.Mastermind;

internal sealed partial class Workspace
{
    internal const int MaxOpenMaps = 8;
    private readonly List<MapSession> sessions = [];
    private MapSession active;
    private readonly DocumentTabStrip documentTabs = new();

    private History history => active.History;
    private Source? source { get => active.Source; set => active.Source = value; }

    internal IReadOnlyList<MapSession> Sessions => sessions;
    internal MapSession ActiveSession => active;

    /// <summary>Testy zde odpovídají na dotazy, aby se nezastavily na modálním okně.</summary>
    internal static Func<string, MessageBoxButtons, DialogResult>? Prompt { get; set; }

    internal DialogResult Ask(string message, MessageBoxButtons buttons, MessageBoxIcon icon = MessageBoxIcon.Question,
        MessageBoxDefaultButton preselected = MessageBoxDefaultButton.Button1)
    {
        if (Prompt is { } prompt) return prompt(message, buttons);
        IWin32Window owner = Form.ActiveForm is { } front ? front : this;
        return IsHandleCreated
            ? MessageBox.Show(owner, message, "Mastermind", buttons, icon, preselected)
            : MessageBox.Show(message, "Mastermind", buttons, icon, preselected);
    }

    private void Warn(string message) => Ask(message, MessageBoxButtons.OK, MessageBoxIcon.Warning);

    private void BuildDocumentTabs()
    {
        documentTabs.Activated += index =>
        {
            Activate(sessions[index]);
            canvas.Focus();
        };
        documentTabs.CloseRequested += index =>
        {
            CloseSession(sessions[index]);
            canvas.Focus();
        };
        documentTabs.NewRequested += () => { Replace(false); canvas.Focus(); };
    }

    private MapSession NewSession(Map map, Source? origin, bool dirty) =>
        new(new History(map, dirty), origin, RecoveryFiles.Free(directory, sessions.Select(s => s.Recovery)));

    private MapSession? FindSession(string path) =>
        sessions.FirstOrDefault(s => s.Source is { } open && FileIdentity.Same(open.Path, path));

    /// <summary>Otevře mapu v nové záložce; nedotčenou novou mapu nahradí. Bez volného místa nic nezavře.</summary>
    private bool OpenSession(Map map, Source? origin, bool dirty, bool keepUntouched = false)
    {
        map.Validate();
        LeaveMap();
        bool replace = !keepUntouched && active.Untouched;
        if (!replace && !HasRoom()) return false;
        var next = NewSession(map, origin, dirty);
        if (replace)
        {
            next.Recovery = active.Recovery;
            sessions[sessions.IndexOf(active)] = next;
        }
        else sessions.Insert(sessions.IndexOf(active) + 1, next);
        EnterMap(next);
        return true;
    }

    private bool HasRoom()
    {
        if (sessions.Count < MaxOpenMaps) return true;
        Warn($"Otevřených může být nejvýše {MaxOpenMaps} map. Nejdřív některou zavřete.");
        return false;
    }

    internal void Activate(MapSession next)
    {
        if (ReferenceEquals(next, active)) return;
        LeaveMap();
        EnterMap(next);
    }

    /// <summary>Dokončí rozepsané úpravy a uloží stav editoru do opouštěné mapy.</summary>
    private void LeaveMap()
    {
        if (marquee) EndMarquee(true);
        if (dragging || pan || draggingCallout) { ResetDrag(); canvas.Capture = false; }
        Finish();
        CommitInspectorContent();
        active.Selected = [.. selected];
        active.Relation = selectedRelation;
        active.Graphic = selectedGraphic;
        active.AutoFit = autoFit;
        active.Scale = view.Scale;
        active.Center = view.World(Middle);
    }

    private void EnterMap(MapSession next)
    {
        CloseSearchBar();
        active = next;
        preview = null;
        focusedBranchId = null;
        hoveredNode = dropTargetNode = hoveredLinkNode = null;
        hoveredRelation = null;
        selected.Clear();
        selected.UnionWith(next.Selected);
        selectedRelation = next.Relation;
        selectedGraphic = next.Graphic;
        autoFit = next.AutoFit;
        if (!autoFit) view.Restore(next.Scale, next.Center, Middle);
        RefreshMap();
    }

    private void StepSession(int step)
    {
        if (sessions.Count < 2) return;
        Activate(sessions[(sessions.IndexOf(active) + step + sessions.Count) % sessions.Count]);
        canvas.Focus();
    }

    /// <summary>Zavře mapu po vyřešení neuložených změn. Vrací false, když zůstala otevřená.</summary>
    internal bool CloseSession(MapSession session)
    {
        if (!sessions.Contains(session)) return true;
        var previous = active;
        Activate(session);
        if (!Confirm()) return false;
        ClearDraft(session);
        int index = sessions.IndexOf(session);
        sessions.RemoveAt(index);
        if (sessions.Count == 0) sessions.Add(NewSession(Map.New(), null, false));
        EnterMap(sessions.Contains(previous) ? previous : sessions[Math.Min(index, sessions.Count - 1)]);
        return true;
    }

    private LibraryEntry? EntryOf(MapSession session) =>
        session.Source is { } open ? library.At(managed.Reference(open.Path)) : null;

    /// <summary>Název z knihovny, jinak název souboru bez přípony.</summary>
    private string DisplayName(MapSession session) => EntryOf(session)?.Name
        ?? (session.Source == null ? session.FileName : Path.GetFileNameWithoutExtension(session.FileName));

    private void RefreshDocumentTabs() => documentTabs.SetTabs(sessions.Select(s =>
        (DisplayName(s), s.Source?.Path ?? "", s.History.Dirty)).ToArray(), sessions.IndexOf(active));
}
