namespace RadimHub.Controls;

/// <summary>Where a layer takes its color from: the text color (or the icon's accent), the surface under the icon,
/// the white symbol on a colored badge, or a fixed pair for the light and dark theme.</summary>
public enum CatalogToneKind { Ink, Paper, On, Fixed }

/// <summary>The color of one layer. <see cref="Light"/> and <see cref="Dark"/> are 0xRRGGBB and apply only to a fixed tone.</summary>
public readonly record struct CatalogTone(CatalogToneKind Kind, int Light = 0, int Dark = 0);

/// <summary>One drawing step on the 16-unit grid: SVG path data, filled or stroked with round caps and joins.</summary>
public sealed record CatalogIconLayer(bool Filled, string Data, CatalogTone Tone = default, float Weight = 1f);

/// <summary>An icon of the shared catalog. Modules store only the stable <see cref="Id"/>.</summary>
public sealed record CatalogIcon(string Id, string Name, string Group, string Keywords, CatalogTone Accent,
    IReadOnlyList<CatalogIconLayer> Layers);
