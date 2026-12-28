using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Globalization;
using RadimHub.Archivist;
using RadimHub.Controls;

namespace RadimHub.Modules.Archivist.UI;

/// <summary>
/// Native desktop statistics screen for one catalogue version. Read-only: never mutates the catalogue.
/// Clickable rows and KPI tiles emit a <see cref="CatalogQuery"/> transform that opens the gallery with
/// visible, removable filters whose result count matches the displayed number 1:1.
/// </summary>
internal sealed class StatsView : Panel
{
    internal enum HistoryTab { Periods, Years, Post }
    internal enum TagsTab { Analytics, Library }

    private static readonly CultureInfo Cs = CultureInfo.GetCultureInfo("cs-CZ");

    private readonly Panel _content = new() { Location = Point.Empty, Margin = Padding.Empty };
    private DialogTheme _look = new(true);
    private CatalogStats? _stats;
    private HistoryTab _historyTab = HistoryTab.Periods;
    private TagsTab _tagsTab = TagsTab.Analytics;
    private int _lastLayoutWidth;

    public StatsView()
    {
        Name = "ArchivistStats";
        AccessibleName = "Statistiky katalogu";
        Dock = DockStyle.Fill;
        AutoScroll = true;
        Margin = Padding.Empty;
        DoubleBuffered = true;
        Controls.Add(_content);
        SizeChanged += (_, _) => RelayoutWidth();
        DpiChangedAfterParent += (_, _) => Rebuild();
    }

    /// <summary>Raised when the user clicks a drill-down statistic. The argument produces the target query from a reset query.</summary>
    public event Action<Func<CatalogQuery, CatalogQuery>>? DrillDownRequested;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal HistoryTab ActiveHistoryTab
    {
        get => _historyTab;
        set { if (_historyTab != value) { _historyTab = value; Rebuild(); } }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal TagsTab ActiveTagsTab
    {
        get => _tagsTab;
        set { if (_tagsTab != value) { _tagsTab = value; Rebuild(); } }
    }

    internal CatalogStats? CurrentStats => _stats;

    public void Show(CatalogStats? stats)
    {
        if (ReferenceEquals(_stats, stats) && _content.Controls.Count > 0) return;
        _stats = stats;
        Rebuild();
    }

    public void ApplyTheme(DialogTheme look)
    {
        _look = look;
        PanelScroll.ApplyTheme(this, look.Dark);
        BackColor = look.Tokens.Canvas;
        _content.BackColor = look.Tokens.Canvas;
        Rebuild();
    }

    private void RelayoutWidth()
    {
        int avail = Math.Max(320, ClientSize.Width - SystemInformation.VerticalScrollBarWidth - LogicalToDeviceUnits(4));
        if (Math.Abs(avail - _lastLayoutWidth) < LogicalToDeviceUnits(24) && _content.Controls.Count > 0) return;
        if (_stats == null) return;
        Rebuild();
        // Inside the change of the size the page still keeps the scroll range of the former width.
        if (IsHandleCreated) BeginInvoke(PerformLayout);
    }

    private void Rebuild()
    {
        int scrollY = -AutoScrollPosition.Y;
        SuspendLayout();
        _content.SuspendLayout();
        try
        {
            foreach (Control old in _content.Controls.Cast<Control>().ToArray())
            {
                _content.Controls.Remove(old);
                old.Dispose();
            }

            int pad = LogicalToDeviceUnits(16);
            int gap = LogicalToDeviceUnits(12);
            int avail = Math.Max(LogicalToDeviceUnits(320), ClientSize.Width - SystemInformation.VerticalScrollBarWidth - LogicalToDeviceUnits(4));
            _lastLayoutWidth = avail;
            int innerW = Math.Max(LogicalToDeviceUnits(280), avail - pad * 2);

            if (_stats == null || _stats.TotalRecords == 0)
            {
                var emptyCard = CreateCard(innerW, "Statistiky katalogu",
                    _stats == null ? "Nejprve otevřete nebo založte katalog."
                        : "Katalog zatím neobsahuje žádné záznamy. Statistiky a prokliky do galerie se zobrazí automaticky po přidání nebo importu záznamů.");
                emptyCard.Location = new(pad, pad);
                _content.Controls.Add(emptyCard);
                _content.Size = new(avail, emptyCard.Bottom + pad);
                return;
            }

            var s = _stats;
            int y = pad;

            // 1. KPI Summary Strip
            var kpiPanel = BuildKpiStrip(s, innerW);
            kpiPanel.Location = new(pad, y);
            _content.Controls.Add(kpiPanel);
            y = kpiPanel.Bottom + gap;

            bool twoCol = innerW >= LogicalToDeviceUnits(780);
            int colW = twoCol ? (innerW - gap) / 2 : innerW;

            // Row 1: Quality & Tasks + Geography
            var qualityCard = BuildQualityCard(s, colW);
            var geoCard = BuildGeographyCard(s, colW);
            if (twoCol)
            {
                int rowH = Math.Max(qualityCard.Height, geoCard.Height);
                qualityCard.Height = geoCard.Height = rowH;
                qualityCard.Location = new(pad, y);
                geoCard.Location = new(pad + colW + gap, y);
                _content.Controls.AddRange([qualityCard, geoCard]);
                y += rowH + gap;
            }
            else
            {
                qualityCard.Location = new(pad, y);
                _content.Controls.Add(qualityCard);
                y = qualityCard.Bottom + gap;
                geoCard.Location = new(pad, y);
                _content.Controls.Add(geoCard);
                y = geoCard.Bottom + gap;
            }

            // Row 2: History + Tags Hub
            var historyCard = BuildHistoryCard(s, colW);
            var tagsCard = BuildTagsCard(s, colW);
            if (twoCol)
            {
                int rowH = Math.Max(historyCard.Height, tagsCard.Height);
                historyCard.Height = tagsCard.Height = rowH;
                historyCard.Location = new(pad, y);
                tagsCard.Location = new(pad + colW + gap, y);
                _content.Controls.AddRange([historyCard, tagsCard]);
                y += rowH + gap;
            }
            else
            {
                historyCard.Location = new(pad, y);
                _content.Controls.Add(historyCard);
                y = historyCard.Bottom + gap;
                tagsCard.Location = new(pad, y);
                _content.Controls.Add(tagsCard);
                y = tagsCard.Bottom + gap;
            }

            _content.Size = new(avail, y + pad);
        }
        finally
        {
            _content.ResumeLayout(true);
            ResumeLayout(true);
            if (scrollY > 0) AutoScrollPosition = new(0, scrollY);
            SettingsView.HideLeftoverBar(this);
        }
    }

    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        SettingsView.HideLeftoverBar(this);
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        SettingsView.HideLeftoverBar(this);
    }

    private Panel BuildKpiStrip(CatalogStats s, int width)
    {
        var wrap = new Panel { Width = width, BackColor = _look.Tokens.Canvas };
        int gap = LogicalToDeviceUnits(8);
        int tileH = LogicalToDeviceUnits(64);

        (string Name, string Label, string Value, Func<CatalogQuery, CatalogQuery>? Action, bool Highlight)[] tiles =
        [
            ("StatKpi_Total", "Celkem záznamů", s.TotalRecords.ToString("N0", Cs), null, false),
            ("StatKpi_Cities", "Města", s.TotalCities.ToString("N0", Cs), null, false),
            ("StatKpi_Countries", "Země", s.TotalCountries.ToString("N0", Cs), null, false),
            ("StatKpi_Tags", "Štítky", s.TotalTags.ToString("N0", Cs), null, false),
            ("StatKpi_Types", "Typy dokumentů", s.TotalDocumentTypes.ToString("N0", Cs), null, false),
            ("StatKpi_Posted", "Prošlé poštou", s.PostedCount.ToString("N0", Cs), null, false),
            ("StatKpi_Wishlist", "Wishlist", s.WishlistCount.ToString("N0", Cs), s.WishlistCount > 0 ? q => q with { Wanted = true } : null, s.WishlistCount > 0),
            ("StatKpi_Incomplete", "Nekompletní", s.IncompleteCount.ToString("N0", Cs), s.IncompleteCount > 0 ? q => q with { Incomplete = true } : null, s.IncompleteCount > 0),
        ];

        int cols = width >= LogicalToDeviceUnits(900) ? 4 : width >= LogicalToDeviceUnits(520) ? 4 : 2;
        int tileW = (width - gap * (cols - 1)) / cols;
        int x = 0, y = 0;

        for (int i = 0; i < tiles.Length; i++)
        {
            var t = tiles[i];
            var tile = new StatKpiTile(_look, t.Label, t.Value, t.Action != null, t.Highlight)
            {
                Name = t.Name,
                AccessibleName = $"{t.Label}: {t.Value}",
                Size = new(tileW, tileH),
                Location = new(x, y)
            };
            if (t.Action != null)
            {
                var action = t.Action;
                tile.Activated += () => DrillDownRequested?.Invoke(action);
            }
            wrap.Controls.Add(tile);

            if ((i + 1) % cols == 0) { x = 0; y += tileH + gap; }
            else x += tileW + gap;
        }

        wrap.Height = (tiles.Length % cols == 0 ? y - gap : y + tileH);
        return wrap;
    }

    private Panel BuildQualityCard(CatalogStats s, int width)
    {
        var card = NewCardShell(width, "Kvalita a úplnost údajů", "Kliknutím na řádek otevřete odpovídající záznamy v galerii.", out int y, out int innerW, out int pad);
        int total = s.TotalRecords;

        AddBarRow(card, "StatRow_WithGps", "Se souřadnicemi GPS", s.WithGps, total, total, pad, ref y, innerW,
            _look.Accent, s.WithGps > 0 ? q => q with { Gps = true } : null);
        AddBarRow(card, "StatRow_WithoutGps", "Bez souřadnic GPS", s.WithoutGps, total, total, pad, ref y, innerW,
            _look.Tokens.Muted, s.WithoutGps > 0 ? q => q with { Gps = false } : null);
        AddBarRow(card, "StatRow_WithGermanName", "Německý název města vyplněn", s.WithGermanName, total, total, pad, ref y, innerW,
            _look.Accent, s.WithGermanName > 0 ? q => q with { GermanName = true } : null);
        AddBarRow(card, "StatRow_WithoutGermanName", "Chybí německý název", s.WithoutGermanName, total, total, pad, ref y, innerW,
            _look.Tokens.Muted, s.WithoutGermanName > 0 ? q => q with { GermanName = false } : null);
        AddBarRow(card, "StatRow_WithoutTags", "Bez štítků", s.WithoutTags, total, total, pad, ref y, innerW,
            _look.Tokens.Muted, s.WithoutTags > 0 ? q => q with { HasTags = false } : null);
        AddBarRow(card, "StatRow_WithoutCity", "Bez města", s.WithoutCity, total, total, pad, ref y, innerW,
            _look.Tokens.Muted, s.WithoutCity > 0 ? q => q with { Cities = [""] } : null);
        AddBarRow(card, "StatRow_WithoutLocationLabel", "Bez názvu místa", s.WithoutLocationLabel, total, total, pad, ref y, innerW,
            _look.Tokens.Muted, s.WithoutLocationLabel > 0 ? q => q with { LocationLabel = false } : null);
        AddBarRow(card, "StatRow_WithoutCategory", "Bez období", s.WithoutCategory, total, total, pad, ref y, innerW,
            _look.Tokens.Muted, s.WithoutCategory > 0 ? q => q with { Category = "" } : null);

        card.Height = y + pad;
        return card;
    }

    private Panel BuildGeographyCard(CatalogStats s, int width)
    {
        var card = NewCardShell(width, "Geografie sbírky",
            $"Unikátní města: {s.TotalCities.ToString("N0", Cs)} · Unikátní lokality: {s.UniqueLocations.ToString("N0", Cs)} · S GPS: {s.WithGps.ToString("N0", Cs)}",
            out int y, out int innerW, out int pad);

        AddSubheading(card, "TOP města (podíl)", pad, ref y, innerW);
        if (s.TopCities.Count == 0) AddMutedLine(card, "Žádné záznamy s vyplněným městem.", pad, ref y, innerW);
        else
        {
            int max = s.TopCities[0].Count;
            foreach (var c in s.TopCities)
            {
                string key = c.Key;
                AddBarRow(card, "StatRow_City_" + key, CatalogText.OneLine(c.Label, 48), c.Count, max, s.TotalRecords, pad, ref y, innerW,
                    _look.Accent, q => q with { Cities = [key] });
            }
        }

        y += LogicalToDeviceUnits(6);
        AddSubheading(card, "TOP země (podíl)", pad, ref y, innerW);
        if (s.TopCountries.Count == 0) AddMutedLine(card, "Žádné záznamy s vyplněnou zemí.", pad, ref y, innerW);
        else
        {
            int max = s.TopCountries[0].Count;
            foreach (var c in s.TopCountries)
                AddBarRow(card, "StatRow_Country_" + c.Key, CatalogText.OneLine(c.Label, 48), c.Count, max, s.TotalRecords, pad, ref y, innerW,
                    GalleryView.Mix(_look.Accent, _look.Tokens.Text, 25), null);
        }

        y += LogicalToDeviceUnits(6);
        AddSubheading(card, "Ojedinělá místa (long tail)", pad, ref y, innerW);
        AddBarRow(card, "StatRow_SingleCity", "Města s pouze 1 záznamem", s.SingleRecordCitiesCount, Math.Max(1, s.TotalCities), s.TotalRecords, pad, ref y, innerW,
            _look.Accent, s.SingleRecordCitiesCount > 0 ? q => q with { SingleCityOnly = true } : null, showShareOfTotal: false);
        AddBarRow(card, "StatRow_SingleLocation", "Lokality s pouze 1 záznamem", s.SingleRecordLocationsCount, Math.Max(1, s.UniqueLocations), s.TotalRecords, pad, ref y, innerW,
            _look.Tokens.Muted, null, showShareOfTotal: false);

        card.Height = y + pad;
        return card;
    }

    private Panel BuildHistoryCard(CatalogStats s, int width)
    {
        var card = NewCardShell(width, "Historie a typy dokumentů", null, out int y, out int innerW, out int pad);

        AddTabBar(card, pad, ref y, innerW,
        [
            ("ArchivistStatsHistoryObdobi", "Období", _historyTab == HistoryTab.Periods, () => ActiveHistoryTab = HistoryTab.Periods),
            ("ArchivistStatsHistoryRoky", "Roky", _historyTab == HistoryTab.Years, () => ActiveHistoryTab = HistoryTab.Years),
            ("ArchivistStatsHistoryPosta", "Pošta", _historyTab == HistoryTab.Post, () => ActiveHistoryTab = HistoryTab.Post),
        ]);

        if (_historyTab == HistoryTab.Periods)
        {
            AddSubheading(card, "Záznamy podle období", pad, ref y, innerW);
            if (s.ByCategory.Count == 0) AddMutedLine(card, "Žádné záznamy s vyplněným obdobím.", pad, ref y, innerW);
            else
            {
                int max = s.ByCategory[0].Count;
                foreach (var b in s.ByCategory)
                {
                    string cat = b.Key;
                    AddBarRow(card, "StatRow_Category_" + cat, CatalogText.Category(cat), b.Count, max, s.TotalRecords, pad, ref y, innerW,
                        _look.Accent, q => q with { Category = cat });
                }
            }

            y += LogicalToDeviceUnits(6);
            AddSubheading(card, "Dokumenty podle typu", pad, ref y, innerW);
            if (s.ByDocumentType.Count == 0) AddMutedLine(card, "Žádná data.", pad, ref y, innerW);
            else
            {
                int max = s.ByDocumentType[0].Count;
                foreach (var b in s.ByDocumentType)
                {
                    string type = b.Key;
                    AddBarRow(card, "StatRow_Type_" + type, CatalogText.TypeName(type), b.Count, max, s.TotalRecords, pad, ref y, innerW,
                        _look.Accent, q => q with { Type = type });
                }
            }
        }
        else if (_historyTab == HistoryTab.Years)
        {
            if (s.DatedTotal == 0)
            {
                AddMutedLine(card, "Žádné záznamy nemají vyplněný přesný 4místný rok.", pad, ref y, innerW);
            }
            else
            {
                AddSubheading(card, $"Časová období (datovaných: {s.DatedTotal.ToString("N0", Cs)})", pad, ref y, innerW);
                AddBarRow(card, "StatRow_Period_Before1918", "Před 1918", s.PeriodBefore1918, s.DatedTotal, s.DatedTotal, pad, ref y, innerW,
                    _look.Accent, s.PeriodBefore1918 > 0 ? q => q with { YearMax = 1917 } : null);
                AddBarRow(card, "StatRow_Period_1918_1945", "1918–1945", s.Period1918To1945, s.DatedTotal, s.DatedTotal, pad, ref y, innerW,
                    _look.Accent, s.Period1918To1945 > 0 ? q => q with { YearMin = 1918, YearMax = 1945 } : null);
                AddBarRow(card, "StatRow_Period_After1945", "Po 1945", s.PeriodAfter1945, s.DatedTotal, s.DatedTotal, pad, ref y, innerW,
                    _look.Accent, s.PeriodAfter1945 > 0 ? q => q with { YearMin = 1946 } : null);

                y += LogicalToDeviceUnits(6);
                AddSubheading(card, "Podíl podle roku (TOP 12)", pad, ref y, innerW);
                int max = Math.Max(s.TopYears.Count > 0 ? s.TopYears[0].Count : 1, s.OtherYearsCount);
                foreach (var yr in s.TopYears)
                {
                    int yearVal = int.Parse(yr.Key, CultureInfo.InvariantCulture);
                    AddBarRow(card, "StatRow_Year_" + yr.Key, yr.Label, yr.Count, max, s.DatedTotal, pad, ref y, innerW,
                        _look.Accent, q => q with { YearMin = yearVal, YearMax = yearVal });
                }
                if (s.OtherYearsCount > 0)
                    AddBarRow(card, "StatRow_Year_Other", "Ostatní roky", s.OtherYearsCount, max, s.DatedTotal, pad, ref y, innerW,
                        _look.Tokens.Muted, null);

                if (s.OldestRecord != null || s.NewestRecord != null)
                {
                    y += LogicalToDeviceUnits(6);
                    AddSubheading(card, "Extrémy (datované)", pad, ref y, innerW);
                    if (s.OldestRecord is { } old) AddMutedLine(card, "Nejstarší: " + FormatExtreme(old), pad, ref y, innerW);
                    if (s.NewestRecord is { } nw) AddMutedLine(card, "Nejmladší: " + FormatExtreme(nw), pad, ref y, innerW);
                }
            }
        }
        else // Post
        {
            AddSubheading(card, "Stav odeslání poštou", pad, ref y, innerW);
            AddBarRow(card, "StatRow_Posted", "Prošlé poštou", s.PostedCount, s.TotalRecords, s.TotalRecords, pad, ref y, innerW, _look.Accent, null);
            AddBarRow(card, "StatRow_NotPosted", "Neprošlé poštou", s.NotPostedCount, s.TotalRecords, s.TotalRecords, pad, ref y, innerW, GalleryView.Mix(_look.Accent, _look.Tokens.Muted, 40), null);
            AddBarRow(card, "StatRow_UnknownPosted", "Stav nezadán", s.UnknownPostedCount, s.TotalRecords, s.TotalRecords, pad, ref y, innerW, _look.Tokens.Muted, null);

            if (s.SentYears.Count > 0)
            {
                y += LogicalToDeviceUnits(6);
                AddSubheading(card, "Podle roku odeslání", pad, ref y, innerW);
                int max = s.SentYears.Max(b => b.Count);
                int sentTotal = s.SentYears.Sum(b => b.Count);
                foreach (var sy in s.SentYears.Take(15))
                    AddBarRow(card, "StatRow_SentYear_" + sy.Key, sy.Label, sy.Count, max, sentTotal, pad, ref y, innerW, _look.Accent, null);
                if (s.SentYears.Count > 15)
                    AddMutedLine(card, $"Zobrazeno prvních 15 z {s.SentYears.Count.ToString("N0", Cs)} let odeslání.", pad, ref y, innerW);
            }
        }

        card.Height = y + pad;
        return card;
    }

    private Panel BuildTagsCard(CatalogStats s, int width)
    {
        var card = NewCardShell(width, "Štítky", null, out int y, out int innerW, out int pad);

        AddTabBar(card, pad, ref y, innerW,
        [
            ("ArchivistStatsTagsAnalytika", "Analytika", _tagsTab == TagsTab.Analytics, () => ActiveTagsTab = TagsTab.Analytics),
            ("ArchivistStatsTagsKnihovna", "Knihovna definic", _tagsTab == TagsTab.Library, () => ActiveTagsTab = TagsTab.Library),
        ]);

        if (_tagsTab == TagsTab.Analytics)
        {
            AddSubheading(card, "Nejčastější štítky (TOP 10)", pad, ref y, innerW);
            if (s.TopTags.Count == 0) AddMutedLine(card, "V katalogu zatím nejsou použité žádné štítky.", pad, ref y, innerW);
            else
            {
                int max = s.TopTags[0].Count;
                foreach (var t in s.TopTags)
                {
                    string key = t.Key;
                    AddBarRow(card, "StatRow_Tag_" + key, CatalogText.OneLine(t.Label, 48), t.Count, max, s.TotalRecords, pad, ref y, innerW,
                        ParseHexColor(t.Color) ?? _look.Accent, q => q with { Tags = [key] });
                }
            }

            y += LogicalToDeviceUnits(6);
            AddSubheading(card, "TOP kombinace štítků (2+)", pad, ref y, innerW);
            if (s.TagPairsUnavailable) AddMutedLine(card, "Kombinace štítků nebyly vyhodnoceny kvůli mimořádně velkému počtu štítků na záznamech.", pad, ref y, innerW);
            else if (s.TopTagPairs.Count == 0) AddMutedLine(card, "Žádná kombinace dvou štítků se neopakuje alespoň dvakrát.", pad, ref y, innerW);
            else
            {
                int max = s.TopTagPairs[0].Count;
                foreach (var p in s.TopTagPairs)
                {
                    string k1 = p.FirstKey, k2 = p.SecondKey;
                    string label = $"{CatalogText.OneLine(p.FirstLabel, 22)} + {CatalogText.OneLine(p.SecondLabel, 22)}";
                    AddBarRow(card, $"StatRow_TagPair_{k1}_{k2}", label, p.Count, max, s.TotalRecords, pad, ref y, innerW,
                        _look.Accent, q => q with { Tags = [k1, k2] });
                }
            }

            y += LogicalToDeviceUnits(6);
            AddSubheading(card, "Osamělé štítky (1 záznam)", pad, ref y, innerW);
            if (s.LonelyTags.Count == 0) AddMutedLine(card, "Žádné osamělé štítky.", pad, ref y, innerW);
            else
            {
                foreach (var t in s.LonelyTags)
                {
                    string key = t.Key;
                    AddBarRow(card, "StatRow_LonelyTag_" + key, CatalogText.OneLine(t.Label, 48), 1, 1, s.TotalRecords, pad, ref y, innerW,
                        ParseHexColor(t.Color) ?? _look.Tokens.Muted, q => q with { Tags = [key] }, showShareOfTotal: false);
                }
            }
        }
        else // Library
        {
            int pct = CatalogStats.Percent(s.StyledUsedTagsCount, s.TotalTags);
            AddMutedLine(card, $"Štítky použité: {s.TotalTags.ToString("N0", Cs)} · Použité se stylem: {s.StyledUsedTagsCount.ToString("N0", Cs)} ({pct} %)", pad, ref y, innerW);
            AddMutedLine(card, $"Definice s ikonou: {s.DefinitionsWithIconCount.ToString("N0", Cs)} · Nepoužité definice: {s.TotalUnusedDefinitionsCount.ToString("N0", Cs)}", pad, ref y, innerW);

            y += LogicalToDeviceUnits(6);
            AddSubheading(card, "Nepoužité definice stylů", pad, ref y, innerW);
            if (s.UnusedDefinitions.Count == 0) AddMutedLine(card, "Všechny uložené definice štítků jsou použité.", pad, ref y, innerW);
            else
            {
                foreach (var u in s.UnusedDefinitions)
                {
                    string icon = !u.Unusual && u.Style.Icon.Length > 0 ? u.Style.Icon + " " : "";
                    string note = u.Unusual ? " (neobvyklý tvar)" : "";
                    AddMutedLine(card, $"• {icon}{CatalogText.OneLine(u.Name, 56)}{note}", pad, ref y, innerW, ParseHexColor(u.Unusual ? null : u.Style.Color));
                }
                if (s.TotalUnusedDefinitionsCount > s.UnusedDefinitions.Count)
                    AddMutedLine(card, $"A dalších {(s.TotalUnusedDefinitionsCount - s.UnusedDefinitions.Count).ToString("N0", Cs)} nepoužitých definic.", pad, ref y, innerW);
            }
        }

        card.Height = y + pad;
        return card;
    }

    // ---- Card & Row Builders -------------------------------------------------------------------------------------------

    private Panel CreateCard(int width, string title, string message)
    {
        var card = NewCardShell(width, title, message, out int y, out _, out int pad);
        card.Height = y + pad;
        return card;
    }

    private Panel NewCardShell(int width, string title, string? subtitle, out int y, out int innerW, out int pad)
    {
        pad = LogicalToDeviceUnits(14);
        innerW = Math.Max(LogicalToDeviceUnits(160), width - pad * 2);
        var card = new StatCardPanel(_look) { Width = width, Padding = Padding.Empty };

        var heading = new Label
        {
            Text = title,
            Font = new Font("Segoe UI", 11f, FontStyle.Bold),
            ForeColor = _look.Tokens.Text,
            BackColor = Color.Transparent,
            UseMnemonic = false,
            AutoSize = false,
            Location = new(pad, pad),
            Size = new(innerW, LogicalToDeviceUnits(24)),
            AutoEllipsis = true
        };
        card.Controls.Add(heading);
        y = heading.Bottom + LogicalToDeviceUnits(4);

        if (!string.IsNullOrEmpty(subtitle))
        {
            var sub = new Label
            {
                Text = subtitle,
                Font = new Font("Segoe UI", 9f),
                ForeColor = _look.Tokens.Muted,
                BackColor = Color.Transparent,
                UseMnemonic = false,
                AutoSize = true,
                MaximumSize = new(innerW, 0),
                Location = new(pad, y)
            };
            card.Controls.Add(sub);
            y = sub.Bottom + LogicalToDeviceUnits(8);
        }
        else
        {
            y += LogicalToDeviceUnits(2);
        }
        return card;
    }

    private void AddTabBar(Panel card, int pad, ref int y, int innerW, (string Name, string Text, bool Active, Action Select)[] tabs)
    {
        int x = pad;
        int h = LogicalToDeviceUnits(30);
        int gap = LogicalToDeviceUnits(6);
        foreach (var tab in tabs)
        {
            var btn = new FluentButton
            {
                Name = tab.Name,
                Text = tab.Text,
                Primary = tab.Active,
                Height = h,
                Width = TextRenderer.MeasureText(tab.Text, Font).Width + LogicalToDeviceUnits(24),
                Location = new(x, y)
            };
            _look.Apply(btn, _look.Tokens.Panel);
            var act = tab.Select;
            btn.Click += (_, _) => act();
            card.Controls.Add(btn);
            x += btn.Width + gap;
        }
        y += h + LogicalToDeviceUnits(10);
    }

    private void AddSubheading(Panel card, string text, int pad, ref int y, int innerW)
    {
        var label = new Label
        {
            Text = text,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            ForeColor = _look.Tokens.Text,
            BackColor = Color.Transparent,
            UseMnemonic = false,
            AutoSize = false,
            Location = new(pad, y),
            Size = new(innerW, LogicalToDeviceUnits(20)),
            AutoEllipsis = true
        };
        card.Controls.Add(label);
        y = label.Bottom + LogicalToDeviceUnits(4);
    }

    private void AddMutedLine(Panel card, string text, int pad, ref int y, int innerW, Color? swatch = null)
    {
        int offset = 0;
        if (swatch is { } c)
        {
            int dot = LogicalToDeviceUnits(10);
            var box = new Panel { BackColor = c, Size = new(dot, dot), Location = new(pad, y + LogicalToDeviceUnits(4)) };
            card.Controls.Add(box);
            offset = dot + LogicalToDeviceUnits(6);
        }
        var label = new Label
        {
            Text = text,
            Font = new Font("Segoe UI", 9f),
            ForeColor = _look.Tokens.Muted,
            BackColor = Color.Transparent,
            UseMnemonic = false,
            AutoSize = true,
            MaximumSize = new(Math.Max(80, innerW - offset), 0),
            Location = new(pad + offset, y)
        };
        card.Controls.Add(label);
        y = label.Bottom + LogicalToDeviceUnits(4);
    }

    private void AddBarRow(Panel card, string name, string label, int count, int barMax, int percentDenominator, int pad, ref int y, int innerW,
        Color barColor, Func<CatalogQuery, CatalogQuery>? action, bool showShareOfTotal = true)
    {
        int rowH = LogicalToDeviceUnits(28);
        int pct = CatalogStats.Percent(count, percentDenominator);
        string rightText = showShareOfTotal ? $"{count.ToString("N0", Cs)} ({pct} %)" : count.ToString("N0", Cs);
        double fillRatio = barMax > 0 ? Math.Clamp((double)count / barMax, 0, 1) : 0;

        var row = new StatBarRow(_look, label, rightText, fillRatio, barColor, action != null)
        {
            Name = name,
            AccessibleName = $"{label}: {rightText}",
            Location = new(pad, y),
            Size = new(innerW, rowH)
        };
        if (action != null)
        {
            var act = action;
            row.Activated += () => DrillDownRequested?.Invoke(act);
        }
        card.Controls.Add(row);
        y = row.Bottom + LogicalToDeviceUnits(3);
    }

    private static string FormatExtreme(DatedExtreme e)
    {
        string place = CatalogText.OneLine(e.City, 36);
        string title = CatalogText.OneLine(e.Title.Length > 0 ? e.Title : e.Notes, 48);
        string detail = string.Join(" – ", new[] { place, title }.Where(p => p.Length > 0));
        return detail.Length > 0 ? $"{e.Year} · {detail}" : e.Year.ToString(CultureInfo.InvariantCulture);
    }

    private static Color? ParseHexColor(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return null;
        try { return ColorTranslator.FromHtml(hex); }
        catch { return null; }
    }

    // ---- Custom-Painted Native Subcontrols -----------------------------------------------------------------------------

    private sealed class StatCardPanel : Panel
    {
        private readonly DialogTheme _look;
        public StatCardPanel(DialogTheme look)
        {
            _look = look;
            BackColor = look.Tokens.Panel;
            DoubleBuffered = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using var pen = new Pen(_look.Tokens.Border);
            e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }

    private sealed class StatKpiTile : Control
    {
        private readonly DialogTheme _look;
        private readonly string _label, _value;
        private readonly bool _clickable, _highlight;
        private bool _hover;

        public event Action? Activated;

        public StatKpiTile(DialogTheme look, string label, string value, bool clickable, bool highlight)
        {
            (_look, _label, _value, _clickable, _highlight) = (look, label, value, clickable, highlight);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Selectable, true);
            TabStop = clickable;
            Cursor = clickable ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); if (_clickable) { _hover = true; Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (_hover) { _hover = false; Invalidate(); } }
        protected override void OnClick(EventArgs e) { base.OnClick(e); if (_clickable) Activated?.Invoke(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (_clickable && e.KeyCode is Keys.Enter or Keys.Space) { e.Handled = true; Activated?.Invoke(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var t = _look.Tokens;
            Color bg = _hover ? GalleryView.Mix(t.Panel, _look.Accent, 14) : t.Panel;
            using (var br = new SolidBrush(bg)) g.FillRectangle(br, ClientRectangle);
            Color border = Focused ? _look.Accent : _hover && _clickable ? _look.Accent : _highlight ? GalleryView.Mix(t.Border, _look.Accent, 45) : t.Border;
            using (var pen = new Pen(border, Focused ? 2f : 1f)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);

            int pad = LogicalToDeviceUnits(10);
            using var valFont = new Font("Segoe UI", 14f, FontStyle.Bold);
            using var lblFont = new Font("Segoe UI", 8.5f);
            TextRenderer.DrawText(g, _value, valFont, new Rectangle(pad, LogicalToDeviceUnits(6), Width - pad * 2, LogicalToDeviceUnits(28)),
                _clickable ? _look.Accent : t.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, _label + (_clickable ? " ›" : ""), lblFont, new Rectangle(pad, LogicalToDeviceUnits(36), Width - pad * 2, LogicalToDeviceUnits(20)),
                t.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    private sealed class StatBarRow : Control
    {
        private readonly DialogTheme _look;
        private readonly string _label, _right;
        private readonly double _ratio;
        private readonly Color _barColor;
        private readonly bool _clickable;
        private bool _hover;

        public event Action? Activated;

        public StatBarRow(DialogTheme look, string label, string right, double ratio, Color barColor, bool clickable)
        {
            (_look, _label, _right, _ratio, _barColor, _clickable) = (look, label, right, ratio, barColor, clickable);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Selectable, true);
            TabStop = clickable;
            Cursor = clickable ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); if (_clickable) { _hover = true; Invalidate(); } }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (_hover) { _hover = false; Invalidate(); } }
        protected override void OnClick(EventArgs e) { base.OnClick(e); if (_clickable) Activated?.Invoke(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (_clickable && e.KeyCode is Keys.Enter or Keys.Space) { e.Handled = true; Activated?.Invoke(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var t = _look.Tokens;
            Color bg = _hover ? GalleryView.Mix(t.Panel, _look.Accent, 14) : t.Panel;
            using (var br = new SolidBrush(bg)) g.FillRectangle(br, ClientRectangle);
            if (Focused)
            {
                using var pen = new Pen(_look.Accent, 1.5f);
                g.DrawRectangle(pen, 1, 1, Width - 3, Height - 3);
            }

            int padX = LogicalToDeviceUnits(6);
            int rightW = LogicalToDeviceUnits(96);
            int labelW = Math.Clamp(Width * 42 / 100, LogicalToDeviceUnits(90), LogicalToDeviceUnits(190));
            int trackX = padX + labelW + LogicalToDeviceUnits(8);
            int trackW = Math.Max(LogicalToDeviceUnits(30), Width - trackX - rightW - padX * 2);
            int trackH = LogicalToDeviceUnits(8);
            int trackY = (Height - trackH) / 2;

            using var font = new Font("Segoe UI", 9f);
            TextRenderer.DrawText(g, _label, font, new Rectangle(padX, 0, labelW, Height),
                _clickable && _hover ? _look.Accent : t.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            using (var trackBr = new SolidBrush(GalleryView.Mix(t.Panel, t.Border, 60)))
                g.FillRectangle(trackBr, trackX, trackY, trackW, trackH);

            if (_ratio > 0)
            {
                int fillW = Math.Max(LogicalToDeviceUnits(3), (int)Math.Round(trackW * _ratio));
                using var fillBr = new SolidBrush(_barColor);
                g.FillRectangle(fillBr, trackX, trackY, Math.Min(trackW, fillW), trackH);
            }

            TextRenderer.DrawText(g, _right, font, new Rectangle(Width - rightW - padX, 0, rightW, Height),
                _clickable ? t.Text : t.Muted, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }
}
