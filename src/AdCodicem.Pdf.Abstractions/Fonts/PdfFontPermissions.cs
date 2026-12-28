namespace AdCodicem.Pdf.Fonts;

/// <summary>What a face states of its embedding in a document (OpenType, <c>OS/2</c>, <c>fsType</c>): its license's terms, not a technical limit.</summary>
/// <param name="Embedding">What a document that embeds the face may be used for.</param>
/// <param name="AllowsSubsetting">Whether a document may embed the glyphs it uses alone, rather than the whole face.</param>
/// <param name="AllowsOutlines">Whether a document may embed the face's outlines, rather than its bitmaps alone.</param>
public sealed record PdfFontPermissions(PdfFontEmbedding Embedding, bool AllowsSubsetting, bool AllowsOutlines);
