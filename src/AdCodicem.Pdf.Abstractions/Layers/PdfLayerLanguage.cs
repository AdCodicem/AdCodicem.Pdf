using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Layers;

/// <summary>The language of what a layer holds (<c>/Language</c>, ISO 32000-1, Table 102).</summary>
/// <param name="Language">The language.</param>
/// <param name="IsPreferred">
/// Whether the layer is the one shown to a reader of the same language in another place, as <c>es-MX</c> for <c>es-ES</c>, where none has the reader's own.
/// </param>
public sealed record PdfLayerLanguage(PdfLanguage Language, bool IsPreferred);
