namespace AdCodicem.Pdf.Diagnostics;

/// <summary>Thrown when an object cannot be written as PDF, which no output would read back as it.</summary>
/// <remarks>
/// The values refused are a real that is not finite, which PDF has no notation for; a name holding a character past
/// U+00FF, which no byte carries — <see cref="Objects.PdfName.FromText"/> builds a name from text —; a reference a reader
/// would not read as one, its number negative or its generation outside 0 to 65,535; containers nested past the bound a
/// reader follows, <see cref="Documents.PdfReaderLimits.MaxNestingDepth"/>, or holding themselves; and a stream where a
/// direct value stands, since a stream is written only as an indirect object. A save refuses besides a reference that
/// resolves through another source than the document saved — another document's —, whose object it cannot write as this
/// one's, stream data of the caller's own whose bytes and <see cref="Objects.PdfStreamData.Length"/> disagree, and a
/// document with no catalog — its trailer's <c>/Root</c> naming none, an object it does not hold, or one that is no
/// dictionary —, which would be written as a file no reader opens, and an incremental update whose revision, held whole
/// in memory until it is written, holds more bytes than an array can; it
/// leaves a reference to nothing, an invalid one included, out of the dictionary that holds it and writes it elsewhere as
/// <see cref="PdfDiagnosticCode.WriteDanglingReference"/> says, and a stream that holds itself as an object that refers to
/// itself. Nothing else the reader reads is refused: a full rewrite and an update write a stream an invalid file holds
/// inside an array, a dictionary or its trailer as an object of its own (#613). A refusal has no cause of its own to carry, which is why it takes
/// no inner exception.
/// </remarks>
public sealed class PdfWriteException : PdfException
{
    /// <summary>Initializes a new instance.</summary>
    public PdfWriteException(string message)
        : base(message)
    {
    }
}
