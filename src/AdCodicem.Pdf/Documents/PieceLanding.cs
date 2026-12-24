namespace AdCodicem.Pdf.Documents;

/// <summary>What the PDF file a link opens is to the volume its document goes into (<see cref="PieceLinks"/>).</summary>
/// <param name="File">The name of the file the link opens; null where none is known.</param>
internal closed record PieceLanding(string? File);
