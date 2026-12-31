using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Documents;

/// <summary>How documents are generated. Immutable, and safe to share.</summary>
public sealed record PdfGenerationOptions
{
    /// <summary>Gets the options a generator takes when given none.</summary>
    public static PdfGenerationOptions Default { get; } = new();

    /// <summary>Gets the version of PDF written; <see cref="PdfOutputVersion.Pdf17"/> by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfOutputVersion"/>'s.</exception>
    public PdfOutputVersion Version
    {
        get;
        init => field = Enum.IsDefined(value)
            ? value
            : throw new ArgumentOutOfRangeException(nameof(Version), value, "The value is not a version.");
    }

    /// <summary>
    /// Gets what the documents say of themselves, or null, the default, for nothing. It is written as XMP metadata and, in PDF 1.7, in the
    /// document information dictionary as well, of which PDF 2.0 keeps the two dates alone. No date is the clock's: a document has those
    /// given here.
    /// </summary>
    public PdfDocumentInformation? Information { get; init; }

    /// <summary>
    /// Gets the language of the documents, which a screen reader says them in but where a
    /// text says its own (<see cref="PdfTextStyle.Language"/>); null, not said, by default.
    /// </summary>
    /// <exception cref="ArgumentException">The value is the default one, which is no language.</exception>
    public PdfLanguage? Language
    {
        get;
        init => field = value is not { Value.Length: 0 } ? value : throw new ArgumentException("The value is the default one, which is no language.", nameof(Language));
    }

    /// <summary>
    /// Gets how the documents ask a viewer to present them, and its print dialog to start; <see cref="PdfViewerPreferences.None"/> by default, which
    /// writes nothing.
    /// </summary>
    /// <remarks>
    /// Give <see cref="PdfViewerPreferences.PrintScaling"/> as <see cref="PdfPrintScaling.None"/> where a page has something to print at its size, such as the
    /// slip of a Swiss QR-bill.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public PdfViewerPreferences ViewerPreferences
    {
        get;
        init => field = value ?? throw new ArgumentNullException(nameof(ViewerPreferences));
    } = PdfViewerPreferences.None;

    /// <summary>
    /// Gets the file identifier written, or null, the default, for one computed from the bytes written: the same for the same document.
    /// </summary>
    public PdfDocumentId? DocumentId { get; init; }

    /// <summary>
    /// Gets a value indicating whether the content of the pages and the forms, and the objects that describe them, are compressed, without loss; true
    /// by default. When false, the file can be read with a text editor.
    /// </summary>
    public bool Compress { get; init; } = true;

    /// <summary>Gets what becomes of a character no font given has; <see cref="PdfMissingCharacterPolicy.Draw"/> by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfMissingCharacterPolicy"/>'s.</exception>
    public PdfMissingCharacterPolicy MissingCharacters
    {
        get;
        init => field = Enum.IsDefined(value)
            ? value
            : throw new ArgumentOutOfRangeException(nameof(MissingCharacters), value, "The value is not a policy for missing characters.");
    }

    /// <summary>Gets the standard the documents are written to hold to.</summary>
    internal ConformanceTarget Target { get; init; }

    /// <summary>Gives a builder that starts from <see cref="Default"/>.</summary>
    /// <returns>The builder.</returns>
    public static PdfGenerationOptionsBuilder CreateBuilder() => new(Default);

    /// <summary>Gives a builder that starts from these options, which stay as they are.</summary>
    /// <returns>The builder.</returns>
    public PdfGenerationOptionsBuilder ToBuilder() => new(this);
}
