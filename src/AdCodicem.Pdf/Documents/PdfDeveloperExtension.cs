using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// One developer extension a catalog's <c>/Extensions</c> names (ISO 32000-2, 7.12): its prefix, the version it extends, its
/// level, and the dictionary it was read from, which is what a save writes.
/// </summary>
/// <param name="Prefix">The prefix the extension is registered under, such as <c>ADBE</c> or <c>ISO_</c>: its key in <c>/Extensions</c>.</param>
/// <param name="BaseVersion">The version of PDF the extension extends, its <c>/BaseVersion</c>, as written: one digit, a period and one digit.</param>
/// <param name="Level">The extension's level, its <c>/ExtensionLevel</c>.</param>
/// <param name="InArray">Whether the extension was read from an array of developer extensions dictionaries, the form PDF 2.0 added for a prefix that names several.</param>
/// <param name="Dictionary">The developer extensions dictionary the extension was read from, written as read.</param>
internal sealed record PdfDeveloperExtension(PdfName Prefix, string BaseVersion, long Level, bool InArray, PdfDictionary Dictionary)
{
    /// <summary>The prefix ISO registers its own extensions under, ISO/TS 32001 to 32005 among them, which only PDF 2.0 defines.</summary>
    public static readonly PdfName IsoPrefix = PdfName.Get("ISO_");

    /// <summary>Gets a value indicating whether the extension is one of ISO's own, registered under <see cref="IsoPrefix"/>.</summary>
    public bool IsIso => Prefix == IsoPrefix;
}
