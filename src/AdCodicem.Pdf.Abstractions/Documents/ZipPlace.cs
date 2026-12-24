namespace AdCodicem.Pdf.Documents;

/// <summary>Where the archive of a <see cref="PdfZipSplitOutput"/> goes: a file or a stream.</summary>
internal closed record ZipPlace;

/// <summary>A file.</summary>
/// <param name="Path">The archive's path.</param>
/// <param name="Overwrite">Whether a file already there is replaced.</param>
internal sealed record ZipFilePlace(string Path, bool Overwrite) : ZipPlace;

/// <summary>A stream, left open.</summary>
/// <param name="Stream">The stream.</param>
internal sealed record ZipStreamPlace(Stream Stream) : ZipPlace;
