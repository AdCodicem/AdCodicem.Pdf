namespace AdCodicem.Pdf.Diagnostics;

/// <summary>Thrown when an object cannot be written as PDF, which no output would read back as it.</summary>
/// <remarks>
/// The values refused are a real that is not finite, which PDF has no notation for; a name holding a character past
/// U+00FF, which no byte carries — <see cref="Objects.PdfName.FromText"/> builds a name from text —; a reference a reader
/// would not read as one, its number negative or its generation outside 0 to 65,535; containers nested past the bound a
/// reader follows, <see cref="Documents.PdfReaderLimits.MaxNestingDepth"/>, or holding themselves; and a stream where a
/// direct value stands, since a stream is written only as an indirect object. Of what the reader reads, only such a
/// stream, which an invalid file can write inside an array or a dictionary, is one of them (#613). A refusal has no cause
/// of its own to carry, which is why it takes no inner exception.
/// </remarks>
public sealed class PdfWriteException : PdfException
{
    /// <summary>Initializes a new instance.</summary>
    public PdfWriteException(string message)
        : base(message)
    {
    }
}
