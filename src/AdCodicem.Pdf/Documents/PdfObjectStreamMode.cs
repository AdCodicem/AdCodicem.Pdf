namespace AdCodicem.Pdf.Documents;

/// <summary>Whether a save gathers objects into object streams (<see cref="PdfSaveOptions.ObjectStreams"/>).</summary>
public enum PdfObjectStreamMode
{
    /// <summary>
    /// Object streams when the save writes a cross-reference stream, and the document does not claim PDF/A-1, which
    /// predates them; none otherwise.
    /// </summary>
    Auto,

    /// <summary>No object stream: every object is written on its own.</summary>
    Never,

    /// <summary>Object streams, which need a cross-reference stream: <see cref="PdfCrossReferenceFormat.Table"/> refuses them.</summary>
    Generate,
}
