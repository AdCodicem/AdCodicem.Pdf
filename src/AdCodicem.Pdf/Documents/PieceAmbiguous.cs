namespace AdCodicem.Pdf.Documents;

/// <summary>A link to a file whose name several files have, parts or members of a portfolio left attached: it is left as it is.</summary>
/// <param name="File">The name of the file the link opens; null where none is known.</param>
internal sealed record PieceAmbiguous(string? File) : PieceLanding(File);
