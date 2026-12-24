namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The streams a factory gives, one each time the file is read: a case of <see cref="PdfAssemblyPartSource"/> and of
/// <see cref="PdfImageSource"/>.
/// </summary>
public sealed record PdfStreamFactory
{
    /// <summary>Names the streams <paramref name="open"/> gives.</summary>
    /// <param name="open">Gives a readable, seekable stream of the file, with the same bytes, each time it is called.</param>
    /// <exception cref="ArgumentNullException"><paramref name="open"/> is null.</exception>
    public PdfStreamFactory(Func<Stream> open)
    {
        ArgumentNullException.ThrowIfNull(open);
        Open = open;
    }

    /// <summary>
    /// Gets the factory. It is called each time the file is read — for a part, once by the analysis and once or more by the
    /// write —, and each stream it gives is disposed once read; the one <see cref="IPdfPageCollection.InsertImage"/> takes,
    /// when the document is.
    /// </summary>
    public Func<Stream> Open { get; }

    /// <summary>
    /// Gets what gives the same bytes as a source the reader reads in place, where it would copy a stream into memory; null for
    /// a caller's factory.
    /// </summary>
    internal Func<IO.PdfFileSource>? OpenSource { get; init; }
}
