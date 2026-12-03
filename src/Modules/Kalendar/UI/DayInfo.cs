using RadimHub.Modules.Kalendar.Data;

namespace RadimHub.Modules.Kalendar.UI;

/// <summary>Texty o dni pro tooltipy a čtečku obrazovky: svátek a jmeniny.</summary>
internal static class DayInfo
{
    /// <summary>Popisek a tooltip mostu (pracovní den mezi nepracovními dny).</summary>
    public const string BridgeTip = "Most – vhodný den na volno";

    /// <summary>Tooltip dne v malém měsíci: datum, případný svátek nebo most, jmeniny a poznámky.</summary>
    public static string ToolTip(DateOnly day, bool hasNotes)
    {
        var lines = new List<string>(5) { DateText.DayName(day) + " " + DateText.LongDate(day) };
        if (CzechCalendar.HolidayName(day) is { } holiday) lines.Add(holiday);
        if (CzechCalendar.IsBridge(day)) lines.Add(BridgeTip);
        if (CzechNameDays.Text(day) is { } names) lines.Add("Jmeniny: " + names);
        if (hasNotes) lines.Add("Má poznámky");
        return string.Join(Environment.NewLine, lines);
    }

    /// <summary>Doplněk přístupného názvu dne: „, svátek, most …, jmeniny …“; prázdný, pokud den nic nemá.</summary>
    public static string Spoken(DateOnly day) =>
        (CzechCalendar.HolidayName(day) is { } holiday ? ", " + holiday : "") +
        (CzechCalendar.IsBridge(day) ? ", " + BridgeTip.ToLower(DateText.Czech) : "") +
        (CzechNameDays.Text(day) is { } names ? ", jmeniny " + names : "");

    /// <summary>Řádek „Dnes má svátek …“ do sidebaru, nebo null, pokud dnešek nemá jméno.</summary>
    public static string? TodayLine(DateOnly today) =>
        CzechNameDays.Text(today) is { } names ? "Dnes má svátek " + names : null;
}

/// <summary>Popisek, jehož šířku určuje rodič (sidebar) a výška se dopočítá podle zalomení textu.</summary>
internal sealed class WrapLabel : Label
{
    public WrapLabel()
    {
        AutoSize = false;
        UseMnemonic = false;
    }

    protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); FitHeight(); }
    protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); FitHeight(); }
    protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); FitHeight(); }

    private void FitHeight()
    {
        if (Width <= Padding.Horizontal) return;
        Size text = TextRenderer.MeasureText(Text.Length == 0 ? " " : Text, Font,
            new Size(Width - Padding.Horizontal, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        int height = text.Height + Padding.Vertical;
        if (Height != height) Height = height;
    }
}
