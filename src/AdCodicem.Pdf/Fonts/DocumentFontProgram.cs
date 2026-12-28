using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Fonts;

/// <summary>A font program a document embeds, as the library reads it.</summary>
/// <param name="Object">The stream that holds the program.</param>
/// <param name="Format">What the program is, by its first bytes.</param>
/// <param name="Diagnostics">What decoding the stream and reading the program met.</param>
internal sealed record DocumentFontProgram(PdfObjectId Object, FontProgramFormat Format, PdfDiagnostics Diagnostics);
