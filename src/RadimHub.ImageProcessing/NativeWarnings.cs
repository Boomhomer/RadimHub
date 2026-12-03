using ImageMagick;

namespace RadimHub.ImageProcessing;

/// <summary>
/// Rozlišuje varování nativního enginu. ImageMagick při načítání kontroluje XMP vlastním zjednodušeným
/// XML parserem (<c>xml-tree.c</c>), který odmítá i platné XML, například atribut <c>stEvt:changed="/"</c>
/// v historii úprav z Photoshopu. Takové varování neříká nic o obrazových datech: XMP se při převodu buď
/// odstraní, nebo ho knihovna znovu načte bezpečným parserem .NET a skutečně neplatné XML odmítne.
/// Všechna ostatní varování zůstávají chybou vstupu.
/// </summary>
internal static class NativeWarnings
{
    internal static bool Counts(WarningEventArgs warning) => !IsXmpParser(warning.Message);

    internal static bool IsXmpParser(string? message) =>
        message?.Contains("/xml-tree.c/", StringComparison.Ordinal) == true;
}
