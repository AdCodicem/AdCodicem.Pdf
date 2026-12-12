using System.Globalization;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Validation;

/// <summary>
/// Where a validation finding applies: an object of the document, a byte offset in the file, a page, or several of
/// these. The default value designates the document as a whole.
/// </summary>
/// <remarks>
/// <para>
/// A finding nobody can locate is not actionable, so every rule says where it looked. A finding about what an object holds
/// gives the page too where the object is a page of the page tree: one about the page's dictionary, or about a value
/// written directly in it, such as a font in the page's own <c>/Resources</c>; one the page tree's rules make about a page
/// written directly in a <c>/Kids</c> array, which ISO 32000 rules out, gives the page at the node that writes it.
/// </para>
/// <para>
/// An object the page names by reference — an annotation, a content stream, a font of its own, a <c>/Resources</c>
/// dictionary written as an object — is located as itself, without the page; and so is an object the cross-reference
/// rules or the stream rules name, with its offset where it has one, whatever it is. <c>object.endobj-missing</c> gives the offset and,
/// for a page, the page.
/// </para>
/// </remarks>
public readonly record struct PdfValidationLocation
{
    private PdfValidationLocation(PdfObjectId? objectId, long? position, int? pageIndex)
    {
        Object = objectId;
        Position = position;
        PageIndex = pageIndex;
    }

    /// <summary>Gets the object the finding concerns, or null when it concerns no single object.</summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage(
        "Naming",
        "CA1720:Identifiers should not contain type names",
        Justification = "The location names the object of the file a finding concerns, as ISO 32000 calls it; a member of a location cannot be mistaken for the type System.Object.")]
    public PdfObjectId? Object { get; }

    /// <summary>
    /// Gets the byte offset in the file the finding relates to, or null when it relates to no position. An
    /// offset equal to the file's length designates its end.
    /// </summary>
    public long? Position { get; }

    /// <summary>
    /// Gets the zero-based index of the page the finding concerns, in the order of the page tree, or null when it
    /// concerns no single page.
    /// </summary>
    /// <remarks>
    /// Pages are counted as the page tree lists them: a kid that is null, or that names an object the file lacks,
    /// takes the place of a page. <see cref="ToString"/> writes the page as people number it, from 1.
    /// </remarks>
    public int? PageIndex { get; }

    /// <summary>Gets a value indicating whether the location designates the document as a whole.</summary>
    public bool IsDocument => Object is null && Position is null && PageIndex is null;

    /// <inheritdoc/>
    public override string ToString()
    {
        var where = (Object, Position) switch
        {
            ({ } id, { } position) => string.Create(CultureInfo.InvariantCulture, $"object {id.Number} {id.Generation}, at offset {position}"),
            ({ } id, null) => string.Create(CultureInfo.InvariantCulture, $"object {id.Number} {id.Generation}"),
            (null, { } position) => string.Create(CultureInfo.InvariantCulture, $"offset {position}"),
            _ => null,
        };

        // A location on a page always names the object there as well.
        return PageIndex is { } page
            ? string.Create(CultureInfo.InvariantCulture, $"page {page + 1L}, {where}")
            : where ?? "the document";
    }

    /// <summary>A location at a byte offset of the file.</summary>
    /// <param name="position">The offset, from 0; the file's length designates its end.</param>
    /// <returns>The location.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="position"/> is negative.</exception>
    public static PdfValidationLocation AtPosition(long position)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(position);
        return new PdfValidationLocation(null, position, null);
    }

    /// <summary>A location at an object, and at the offset it was read from when that is known.</summary>
    /// <param name="id">The object.</param>
    /// <param name="position">The offset the object was read from, or null.</param>
    /// <returns>The location.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="position"/> is negative.</exception>
    public static PdfValidationLocation OfObject(PdfObjectId id, long? position = null)
    {
        if (position is { } offset)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(offset, nameof(position));
        }

        return new PdfValidationLocation(id, position, null);
    }

    /// <summary>A location at an object on a page — the page itself, or an object it holds.</summary>
    /// <param name="pageIndex">The page, from 0, in the order of the page tree.</param>
    /// <param name="id">The object on the page: a location on a page always names one.</param>
    /// <param name="position">The offset the object was read from, or null.</param>
    /// <returns>The location.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pageIndex"/> or <paramref name="position"/> is negative.</exception>
    public static PdfValidationLocation OnPage(int pageIndex, PdfObjectId id, long? position = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);

        if (position is { } offset)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(offset, nameof(position));
        }

        return new PdfValidationLocation(id, position, pageIndex);
    }
}
