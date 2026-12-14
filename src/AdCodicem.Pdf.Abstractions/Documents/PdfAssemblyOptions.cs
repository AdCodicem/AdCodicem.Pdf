
namespace AdCodicem.Pdf.Documents;

/// <summary>How <see cref="IPdfAssembler"/> reads its parts and writes the document they make: immutable, and safe to share.</summary>
public sealed record PdfAssemblyOptions
{
    /// <summary>Gets the options an assembler takes when none are given.</summary>
    public static PdfAssemblyOptions Default { get; } = new();

    /// <summary>Gets the options a part given as a file or a stream is opened under; <see cref="PdfReaderOptions.Default"/> by default.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public PdfReaderOptions ReaderOptions
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(ReaderOptions));
            field = value;
        }
    } = PdfReaderOptions.Default;

    /// <summary>
    /// Gets the options the document made of parts is written under — its version, its cross-reference format, its object
    /// streams, its identifier —; <see cref="PdfSaveOptions.Default"/> by default. A document made of parts is a new one: its
    /// <see cref="PdfSaveOptions.Mode"/> is <see cref="PdfSaveMode.FullRewrite"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">
    /// The value asks for <see cref="PdfSaveMode.Incremental"/>, or for object streams with a classic table, which cannot locate
    /// them.
    /// </exception>
    public PdfSaveOptions SaveOptions
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(SaveOptions));

            if (value.Mode == PdfSaveMode.Incremental)
            {
                throw new ArgumentException("PdfSaveOptions.Mode is Incremental: a document made of parts is a new one, which has no file to update.", nameof(SaveOptions));
            }

            if (value.ObjectStreams == PdfObjectStreamMode.Generate && value.CrossReference == PdfCrossReferenceFormat.Table)
            {
                throw new ArgumentException("PdfSaveOptions.ObjectStreams is Generate and PdfSaveOptions.CrossReference is Table: a classic table cannot say where in an object stream an object is.", nameof(SaveOptions));
            }

            field = value;
        }
    } = PdfSaveOptions.Default;
}
