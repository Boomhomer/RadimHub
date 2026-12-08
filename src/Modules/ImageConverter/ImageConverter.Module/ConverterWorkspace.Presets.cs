using System.Globalization;
using RadimHub.ImageProcessing;

namespace RadimHub.Modules.ImageConverter;

/// <summary>A factory preset of the image engine: fixed, never edited or deleted, never stored as a profile by itself.</summary>
internal sealed record PrismPreset(string Id, string Name, Func<ImageConversionOptions> Options)
{
    /// <summary>The parameters in the terms of the settings panel, read from the engine's definition.</summary>
    internal string Description
    {
        get
        {
            var o = Options();
            var culture = CultureInfo.GetCultureInfo("cs-CZ");
            var parts = new List<string> { ImageFormats.Label(o.Format) + (ImageFormats.UsesQuality(o.Format) ? $" kvalita {o.Quality}" : "") };
            if (o.WhiteBorderTrim.Enabled) parts.Add($"ořez bílých okrajů (práh {o.WhiteBorderTrim.Threshold}, okraj {o.WhiteBorderTrim.Padding} px)");
            parts.Add(ImageConverterServices.Size(o.Resize, culture));
            return string.Join(" · ", parts);
        }
    }
}

// IC-E5 (RH-073): the factory presets of ImageConversionPresets. Applying one changes only the conversion of the working
// settings (format, quality, trim, size; the editing steps return to the default order); output, names and collisions stay.
// An attached profile then has unsaved changes, which the user saves, saves as a new profile or discards as any other edit.
internal sealed partial class ConverterWorkspace
{
    internal static readonly PrismPreset[] Presets =
    [
        new("ProductPhoto", "Produktová fotografie", () => ImageConversionPresets.ProductPhoto),
        new("EnergyLabel", "Energetický štítek", () => ImageConversionPresets.EnergyLabel),
    ];

    private ToolStripItem[] _presetItems = [];
    private (string Name, ImageBatchSettings Settings)? _appliedPreset;

    /// <summary>Test hook: answers the question whether a preset may replace settings not stored in a profile.</summary>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal Func<string, bool>? PresetConfirmForTest { get; set; }

    /// <summary>The preset the working settings follow unchanged, or null.</summary>
    internal string? AppliedPreset => _appliedPreset is { } applied && applied.Settings == Settings ? applied.Name : null;

    private void InitializePresets()
    {
        var items = new List<ToolStripItem> { new ToolStripSeparator() };
        foreach (var preset in Presets)
        {
            var item = MenuItem("Preset" + preset.Id, $"Použít předvolbu „{preset.Name}“");
            item.ToolTipText = "Tovární předvolba: " + preset.Description + ". Změní jen pracovní nastavení konverze; profil se nemění, dokud ho neuložíte.";
            item.Click += (_, _) => ApplyPreset(preset.Id);
            items.Add(item);
        }
        _presetItems = [.. items];
        _profileMenu.Items.AddRange(_presetItems);
    }

    /// <summary>Applies a factory preset to the working settings; settings not stored in a profile are replaced only after a question.</summary>
    internal bool ApplyPreset(string id)
    {
        if (Presets.FirstOrDefault(p => p.Id == id) is not { } preset || !_settings.Enabled || _advancedOpen || _restoreFrozen) return false;
        var current = Settings;
        var next = current with { Conversion = preset.Options(), Pipeline = null, TargetSize = null };
        if (next == current) { _appliedPreset = (preset.Name, current); UpdateProfileControls(); SetStatus($"Nastavení už odpovídá předvolbě „{preset.Name}“."); return true; }
        bool unsaved = _draft is null || ProfileDirty;
        if (unsaved)
        {
            string question = (_draft is null
                ? "Aktuální nastavení konverze není uložené v žádném profilu."
                : $"Profil „{ActiveProfileName}“ má neuložené změny.") +
                $" Předvolba „{preset.Name}“ nahradí formát, kvalitu, ořez a rozměry ({preset.Description}). Pokračovat?";
            bool confirmed = PresetConfirmForTest is { } test ? test(question)
                : MessageBox.Show(FindForm(), question, "Použít tovární předvolbu", MessageBoxButtons.OKCancel, MessageBoxIcon.Question,
                    MessageBoxDefaultButton.Button2) == DialogResult.OK;
            if (!confirmed) { SetStatus("Předvolba nebyla použita; nastavení zůstalo beze změny."); return false; }
        }
        _settings.Restore(next);
        _appliedPreset = (preset.Name, Settings);
        PersistDraft();
        UpdateSummary(); UpdateActions(); UpdateOutputLocation(); UpdateProfileControls();
        SetStatus($"Použita tovární předvolba „{preset.Name}“: {preset.Description}." +
            (_draft is null ? " Nastavení můžete uložit jako nový profil." : " Profil se změní až uložením."));
        return true;
    }
}
