namespace AdCodicem.Pdf.Documents;

/// <summary>A link to a file that is none of the parts.</summary>
/// <param name="File">The name of the file the link opens; null where none is known.</param>
/// <param name="IsEmbedded">Whether the file is embedded in a document, which the volume may carry with it: a link to it is never removed.</param>
internal sealed record PieceElsewhere(string? File, bool IsEmbedded = false) : PieceLanding(File);
