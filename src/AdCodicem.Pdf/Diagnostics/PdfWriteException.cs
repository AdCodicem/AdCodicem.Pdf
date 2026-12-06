namespace AdCodicem.Pdf.Diagnostics;

/// <summary>Thrown when an object cannot be written as PDF, which no output would read back as it.</summary>
/// <remarks>
/// The values refused are a real that is not finite, which PDF has no notation for; a name holding a character past
/// U+00FF, which no byte carries — <see cref="Objects.PdfName.FromText"/> builds a name from text —; a reference to an
/// object no file can number; containers nested past the bound a reader follows,
/// <see cref="Documents.PdfReaderLimits.MaxNestingDepth"/>, or holding themselves; and a stream where a direct value
/// stands, since a stream is written only as an indirect object. Of what the reader reads, only such a stream, which an
/// invalid file can write inside an array or a dictionary, is one of them (#613).
/// </remarks>
public sealed class PdfWriteException : PdfException
{
    /// <summary>Initializes a new instance.</summary>
    public PdfWriteException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance whose cause is <paramref name="innerException"/>.</summary>
    public PdfWriteException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
