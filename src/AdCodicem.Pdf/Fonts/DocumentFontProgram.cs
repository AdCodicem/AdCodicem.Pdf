using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Fonts;

/// <summary>A font program a document embeds, as the library reads it.</summary>
/// <param name="Object">The stream that holds the program.</param>
/// <param name="Format">What the program is, by its first bytes; unknown for one not read, the guard on what is decoded spent.</param>
/// <param name="Diagnostics">What decoding the stream and reading the program met.</param>
/// <param name="GlyphCount">How many glyphs the program says it holds; null for a Type 1 program, for one that holds no font, and for one left unread.</param>
internal sealed record DocumentFontProgram(PdfObjectId Object, FontProgramFormat Format, PdfDiagnostics Diagnostics, int? GlyphCount = null);
