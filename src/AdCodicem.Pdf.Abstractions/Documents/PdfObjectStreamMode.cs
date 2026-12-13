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

    /// <summary>
    /// Object streams, which need a cross-reference stream: <see cref="PdfCrossReferenceFormat.Table"/> refuses them. Every
    /// object goes into one but for a stream and a signature dictionary — typed <c>/Sig</c> or <c>/DocTimeStamp</c>, or giving
    /// a <c>/ByteRange</c> —, whose <c>/Contents</c> keeps a byte position, and for the <c>/Length</c> object of a stream
    /// compressed as it is written, which follows its stream; at most 100 objects and 64 KB decoded to a
    /// stream, compressed with Flate, an object larger than that standing on its own.
    /// </summary>
    Generate,
}
