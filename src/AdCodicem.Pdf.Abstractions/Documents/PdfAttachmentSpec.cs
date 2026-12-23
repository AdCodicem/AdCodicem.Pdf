using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// A file to attach to a document (M06, *Attachments and associated files*): its name, where its bytes come from, and what
/// its file specification says of it. Immutable; a stream it is given stays the caller's, which each read moves.
/// </summary>
/// <remarks>
/// <para>
/// The bytes are not read when the attachment is added: <see cref="Content"/> is called by each save that writes the
/// attachment, its stream read forward once, compressed with Flate as it is read unless <see cref="Compress"/> is false, and
/// disposed of; the size and the MD5 checksum are counted on the way and written after the data. The document holds no copy
/// of the bytes, and a document saved twice calls <see cref="Content"/> twice; a stream may be given in place of a
/// callback (<see cref="PdfAttachmentSpec(string, Stream)"/>). A full rewrite gives the bytes to the output as
/// they are read; an incremental update holds the revision it writes until it is committed, so that a failure leaves the
/// output untouched, and with it the file as written, compressed or not: in memory up to
/// <see cref="PdfSaveOptions.IncrementalMemoryLimit"/>, and past it in a temporary file
/// (<see cref="PdfSaveOptions.TemporaryDirectory"/>).
/// </para>
/// <para>
/// The dates are the caller's, never the clock's (invariant 6): an attachment written without them has none.
/// </para>
/// </remarks>
public sealed record PdfAttachmentSpec
{
    /// <summary>Initializes an attachment named <paramref name="fileName"/>, whose bytes <paramref name="content"/> gives.</summary>
    /// <param name="fileName">The file's name, written as the file specification's <c>/UF</c> and <c>/F</c>.</param>
    /// <param name="content">
    /// Opens the file's bytes, at each save that writes them: a new stream each call, read forward once and disposed of by the
    /// save — <c>() =&gt; File.OpenRead(path)</c>, <c>() =&gt; new MemoryStream(bytes)</c>.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="fileName"/> or <paramref name="content"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="fileName"/> is empty, or holds a lone surrogate, which no text string encodes.
    /// </exception>
    public PdfAttachmentSpec(string fileName, Func<Stream> content)
    {
        ArgumentException.ThrowIfNullOrEmpty(fileName);
        ArgumentNullException.ThrowIfNull(content);
        _ = PdfString.FromText(fileName);
        FileName = fileName;
        Content = content;
    }

    /// <summary>
    /// Initializes an attachment named <paramref name="fileName"/>, whose bytes <paramref name="content"/> holds from the
    /// position it stands at now.
    /// </summary>
    /// <param name="fileName">The file's name, written as the file specification's <c>/UF</c> and <c>/F</c>.</param>
    /// <param name="content">
    /// The file's bytes, from the position the stream stands at now, read forward by each save that writes them — and by a
    /// read of the attachment before one —, and never disposed of by the library: the caller keeps the stream open until the
    /// document's last save has ended, and disposes of it after — or once the file is removed or replaced, which no later save
    /// writes (<see cref="IPdfAttachmentCollection.Remove"/>). A stream that seeks is sought back to that position for each read;
    /// one that does not is read once, a second read throwing <see cref="InvalidOperationException"/>, as a read of a stream
    /// disposed of or closed does: a document saved more than once from a stream that does not seek takes a callback
    /// (<see cref="PdfAttachmentSpec(string, Func{Stream})"/>).
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="fileName"/> or <paramref name="content"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="fileName"/> is empty, or holds a lone surrogate, which no text string encodes; or
    /// <paramref name="content"/> does not read.
    /// </exception>
    public PdfAttachmentSpec(string fileName, Stream content)
        : this(fileName, Lend(content))
    {
    }

    /// <summary>Gets the file's name, written as the file specification's <c>/UF</c> and <c>/F</c>.</summary>
    public string FileName { get; }

    /// <summary>
    /// Gets what opens the file's bytes, called by each save that writes them: the callback given, or, for a stream given, one
    /// that reads it as <see cref="PdfAttachmentSpec(string, Stream)"/> says, behind a view whose disposal leaves it open.
    /// </summary>
    public Func<Stream> Content { get; }

    /// <summary>
    /// Gets the key the attachment takes in the document's <c>/EmbeddedFiles</c> name tree; null, the default, for
    /// <see cref="FileName"/>. Read only for an attachment to the document.
    /// </summary>
    /// <exception cref="ArgumentException">The key set is empty, or holds a lone surrogate.</exception>
    public string? Key
    {
        get;
        init
        {
            if (value is not null)
            {
                ArgumentException.ThrowIfNullOrEmpty(value);
                _ = PdfString.FromText(value);
            }

            field = value;
        }
    }

    /// <summary>
    /// Gets the file's media type, such as <c>text/xml</c> or <c>application/pdf</c>, written as the embedded file's
    /// <c>/Subtype</c>; null, the default, for none.
    /// </summary>
    /// <exception cref="ArgumentException">
    /// The value set is not a type and a subtype separated by a slash, each a letter or a digit followed by at most 126
    /// letters, digits or <c>!#$&amp;-^_.+</c> (RFC 6838, 4.2).
    /// </exception>
    public string? MimeType
    {
        get;
        init
        {
            if (value is not null && !IsMediaType(value))
            {
                throw new ArgumentException("A media type is a type and a subtype separated by a slash, each a letter or a digit followed by letters, digits or !#$&-^_.+ (RFC 6838), such as text/xml.", nameof(value));
            }

            field = value;
        }
    }

    /// <summary>Gets the file's description, written as the file specification's <c>/Desc</c>; null, the default, for none.</summary>
    public string? Description { get; init; }

    /// <summary>
    /// Gets how the file relates to what it is attached to, written as <c>/AFRelationship</c>. Attached to the document, a
    /// relationship also lists the file in the catalog's <c>/AF</c>, as PDF/A-3 and Factur-X ask; null, the default, keeps it
    /// in <c>/EmbeddedFiles</c> alone. Attached to a page or an annotation, the file is always associated, and null writes
    /// <see cref="PdfAssociatedFileRelationship.Unspecified"/>.
    /// </summary>
    public PdfAssociatedFileRelationship? Relationship { get; init; }

    /// <summary>Gets when the file was created, written in its <c>/Params</c>; null, the default, for no date.</summary>
    public DateTimeOffset? CreationDate { get; init; }

    /// <summary>Gets when the file was last changed, written in its <c>/Params</c>; null, the default, for no date.</summary>
    public DateTimeOffset? ModificationDate { get; init; }

    /// <summary>
    /// Gets a value indicating whether the file is itself a PDF/A document, as the caller vouches; false, the default. Read only
    /// where the document claims PDF/A-2 or PDF/A-4, which admit an embedded file only where it is one — of part 1 or 2, or of
    /// part 1, 2 or 4 (<see cref="IPdfAttachmentCollection"/>); the library does not read the file to check.
    /// </summary>
    public bool IsPdfA { get; init; }

    /// <summary>
    /// Gets what adding the file to the document does when its key names an attachment already; the default refuses it.
    /// </summary>
    public PdfAttachmentCollision Collision { get; init; }

    /// <summary>
    /// Gets a value indicating whether the bytes are compressed with Flate as they are written; true, the default. A file
    /// already compressed — a ZIP archive, a JPEG image — gains nothing and costs the time of compressing it.
    /// </summary>
    public bool Compress { get; init; } = true;

    /// <summary>Gives a builder of an attachment that <see cref="PdfAttachmentSpec(string, Func{Stream})"/> initializes.</summary>
    /// <param name="fileName">The file's name.</param>
    /// <param name="content">Opens the file's bytes, at each save that writes them.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="fileName"/> or <paramref name="content"/> is null.</exception>
    /// <exception cref="ArgumentException">The constructor refuses <paramref name="fileName"/>.</exception>
    public static PdfAttachmentSpecBuilder CreateBuilder(string fileName, Func<Stream> content) => new(new PdfAttachmentSpec(fileName, content));

    /// <summary>Gives a builder of an attachment that <see cref="PdfAttachmentSpec(string, Stream)"/> initializes.</summary>
    /// <param name="fileName">The file's name.</param>
    /// <param name="content">The file's bytes, from the position the stream stands at now; the stream stays the caller's.</param>
    /// <returns>The builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="fileName"/> or <paramref name="content"/> is null.</exception>
    /// <exception cref="ArgumentException">The constructor refuses <paramref name="fileName"/> or <paramref name="content"/>.</exception>
    public static PdfAttachmentSpecBuilder CreateBuilder(string fileName, Stream content) => new(new PdfAttachmentSpec(fileName, content));

    /// <summary>Gives a builder that starts from this attachment, which stays as it is.</summary>
    /// <returns>The builder.</returns>
    public PdfAttachmentSpecBuilder ToBuilder() => new(this);

    /// <summary>Gives the callback that lends <paramref name="content"/>, once checked.</summary>
    private static Func<Stream> Lend(Stream content)
    {
        ArgumentNullException.ThrowIfNull(content);

        if (!content.CanRead)
        {
            throw new ArgumentException("The attachment's stream does not read.", nameof(content));
        }

        return new LentStreamContent(content).Open;
    }

    /// <summary>Tells whether <paramref name="value"/> is a type and a subtype, as RFC 6838 names them.</summary>
    private static bool IsMediaType(string value)
    {
        var slash = value.IndexOf('/', StringComparison.Ordinal);
        return slash > 0 && IsRestrictedName(value.AsSpan(0, slash)) && IsRestrictedName(value.AsSpan(slash + 1));
    }

    private static bool IsRestrictedName(ReadOnlySpan<char> name)
    {
        if (name.IsEmpty || name.Length > 127 || !char.IsAsciiLetterOrDigit(name[0]))
        {
            return false;
        }

        foreach (var character in name[1..])
        {
            if (!char.IsAsciiLetterOrDigit(character) && "!#$&-^_.+".IndexOf(character, StringComparison.Ordinal) < 0)
            {
                return false;
            }
        }

        return true;
    }
}
