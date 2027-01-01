using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// A file a document carries (M06, *Attachments and associated files*): where it is held, what its file specification says
/// of it, and its bytes, read when asked for.
/// </summary>
/// <remarks>
/// <para>
/// One file specification held at one place is one attachment: a file the document's <c>/EmbeddedFiles</c> tree names and its
/// <c>/AF</c> lists too, as a Factur-X invoice's, is one attachment with a <see cref="Key"/> that <see cref="IsAssociated"/>;
/// two file specifications naming the same bytes are two. Everything is read from the file specification as the file writes
/// it, and checked against nothing: <see cref="Size"/> and <see cref="CheckSum"/> are what the file declares, which a reader
/// compares with the bytes if it cares to.
/// </para>
/// <para>
/// A file specification's related files (<c>/RF</c>, the resource forks of Mac OS files) are read as absent.
/// </para>
/// </remarks>
public sealed class PdfAttachment
{
    internal PdfAttachment(PdfDictionary fileSpecification, Func<Stream> open)
    {
        FileSpecification = fileSpecification;
        Opener = open;
    }

    /// <summary>Gets where the document holds the attachment.</summary>
    public PdfAttachmentLevel Level { get; internal init; }

    /// <summary>Gets the page that holds the attachment, or the annotation that does; null at the document's level.</summary>
    public PdfPageIndex? Page { get; internal init; }

    /// <summary>
    /// Gets the annotation that holds the attachment: the <c>FileAttachment</c> annotation whose file it is, or the annotation
    /// whose <c>/AF</c> lists it; null otherwise, and for an annotation written directly in its page's <c>/Annots</c>.
    /// </summary>
    public PdfObjectId? Annotation { get; internal init; }

    /// <summary>Gets the attachment's key in the document's <c>/EmbeddedFiles</c> name tree, as text; null when it has none.</summary>
    public string? Key { get; internal init; }

    /// <summary>Gets the file specification's object; null for one written directly where it is held.</summary>
    public PdfObjectId? Id { get; internal init; }

    /// <summary>Gets a value indicating whether an <c>/AF</c> array lists the file: it is an associated file.</summary>
    public bool IsAssociated { get; internal init; }

    /// <summary>
    /// Gets the file's name: the file specification's <c>/UF</c>, or its <c>/F</c>, then its <c>/Unix</c>, <c>/Mac</c> or
    /// <c>/DOS</c>, decoded as text; the key when none is there, and an empty text when there is no key either.
    /// </summary>
    public string FileName { get; internal init; } = string.Empty;

    /// <summary>Gets the file specification's <c>/Desc</c>, decoded; null when it has none.</summary>
    public string? Description { get; internal init; }

    /// <summary>
    /// Gets the embedded file's media type, its <c>/Subtype</c> decoded, such as <c>text/xml</c>; null when it has none, or one that is no media type, which
    /// is reported (<see cref="Diagnostics.PdfDiagnosticCode.AttachmentMediaTypeIgnored"/>).
    /// </summary>
    public PdfMediaType? MimeType { get; internal init; }

    /// <summary>Gets the size the file's <c>/Params</c> declare, in bytes; null when they declare none, or a negative one.</summary>
    public long? Size { get; internal init; }

    /// <summary>
    /// Gets when the file was created, as its <c>/Params</c> say; null when they say nothing a PDF date reads. A date without
    /// an offset from universal time is read as universal time, and a field it leaves out as its first value.
    /// </summary>
    public DateTimeOffset? CreationDate { get; internal init; }

    /// <summary>Gets when the file was last changed, as its <c>/Params</c> say, read as <see cref="CreationDate"/> is.</summary>
    public DateTimeOffset? ModificationDate { get; internal init; }

    /// <summary>Gets the checksum the file's <c>/Params</c> declare, the MD5 of its bytes in 16 bytes; empty when they declare none.</summary>
    public ReadOnlyMemory<byte> CheckSum { get; internal init; }

    /// <summary>Gets the file specification's <c>/AFRelationship</c>; null when it has none.</summary>
    public PdfAssociatedFileRelationship? Relationship { get; internal init; }

    /// <summary>Gets a value indicating whether the file specification embeds the file's bytes, in its <c>/EF</c>.</summary>
    public bool HasContent { get; internal init; }

    /// <summary>Gets the file specification, as the document holds it.</summary>
    public PdfDictionary FileSpecification { get; }

    /// <summary>Gets the collection that listed the attachment, which alone edits it.</summary>
    internal IPdfAttachmentCollection? Collection { get; init; }

    /// <summary>
    /// Gets the object whose dictionary holds the file: the catalog, a page, an annotation of its own, or the page whose
    /// <c>/Annots</c> holds the annotation directly — what tells a file specification written directly from another.
    /// </summary>
    internal PdfObjectId Holder { get; init; }

    /// <summary>Gets the annotation's index in its page's <c>/Annots</c>, for one written there directly or a file annotation; -1 otherwise.</summary>
    internal int Slot { get; init; } = -1;

    /// <summary>Gets the file's index in the <c>/AF</c> array that lists it, for one written there directly; -1 otherwise.</summary>
    internal int Position { get; init; } = -1;

    /// <summary>
    /// Gets the key as the document's name tree writes it, for an attachment listed under one: its bytes tell two keys that
    /// read alike apart, as the tree does.
    /// </summary>
    internal PdfString? TreeKey { get; init; }

    /// <summary>Gives what opens the bytes.</summary>
    private Func<Stream> Opener { get; }

    /// <summary>
    /// Opens the file's bytes, decoded, under the reader limits of the document it was read from: read forward, a piece at a
    /// time where the file stores them unfiltered or compressed with Flate alone, otherwise decoded whole as
    /// <see cref="Objects.PdfStream"/>'s decoding does, up to <see cref="PdfReaderLimits.MaxDecodedStreamLength"/>. What decoding
    /// meets — a fault in the compressed data, a guard reached — goes into the document's diagnostics, and the bytes end where
    /// it stopped. An attachment added and not saved yet gives the caller's own bytes.
    /// </summary>
    /// <returns>A stream the caller disposes of, which reads forward only.</returns>
    /// <exception cref="InvalidOperationException">The file specification embeds no bytes (<see cref="HasContent"/> is false).</exception>
    /// <exception cref="ObjectDisposedException">The document was disposed.</exception>
    public Stream OpenRead()
    {
        if (!HasContent)
        {
            throw new InvalidOperationException($"The file specification of {FileName} embeds no bytes: it names a file outside the document.");
        }

        return Opener();
    }

    /// <inheritdoc/>
    public override string ToString() => Key is null ? $"{Level} attachment {FileName}" : $"{Level} attachment {Key} ({FileName})";
}
