using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// One page of a document, read-only: its place in the page tree, its dictionary, and the attributes it has once what it
/// inherits is resolved.
/// </summary>
/// <remarks>
/// <para>
/// The four keys ISO 32000-1 marks inheritable (7.7.3.4) — <c>/MediaBox</c>, <c>/CropBox</c>, <c>/Rotate</c> and
/// <c>/Resources</c> — are taken from the page, or else from the nearest node above it on the path the tree was walked down
/// from its root, never by following <c>/Parent</c>, which a damaged file may point anywhere. A key given <c>null</c> is
/// absent (ISO 32000-1, 7.3.7).
/// </para>
/// <para>
/// A page whose media box is missing or no rectangle has US Letter's, as readers give it, and the validation's
/// <c>page-tree.media-box-invalid</c> reports it. The crop box is intersected with the media box, and is the media box when
/// missing, no rectangle or outside it; the bleed, trim and art boxes, which a page does not inherit, are intersected with the
/// crop box, and are the crop box in the same cases. A rotation is normalized to 0, 90, 180 or 270, one that is not a multiple
/// of 90 or not an integer read as 0, as pdf.js reads it. A user unit that is not a positive number is 1.
/// </para>
/// <para>
/// A kid of the tree that is null, names an object the file lacks, or is neither a page nor a node takes the place of a
/// page, as qpdf, poppler and PDFium show it: one with nothing on it, US Letter, with no resources, whose
/// <see cref="IsStandIn"/> is set.
/// </para>
/// <para>
/// A page is made when it is asked for, and holds what it read: ask the collection again after the document changes.
/// </para>
/// </remarks>
public sealed class PdfPage
{
    // Read-only: every stand-in page of every document holds it, so that no caller's change reaches another's (invariant 8).
    private static readonly PdfDictionary NoEntries = PdfDictionary.CreateReadOnly();

    internal PdfPage(int index, PdfDictionary dictionary, Inherited inherited, PdfObjectId? id = null)
    {
        Index = PdfPageIndex.Create(index);
        Id = id;
        Dictionary = dictionary;
        IsStandIn = id is null && ReferenceEquals(dictionary, NoEntries);
        Values = inherited;
        MediaBox = Box(inherited.MediaBox) ?? PdfRectangle.Letter;
        CropBox = Within(Box(inherited.CropBox), MediaBox);
        BleedBox = Within(Box(Own(PdfName.BleedBox)), CropBox);
        TrimBox = Within(Box(Own(PdfName.TrimBox)), CropBox);
        ArtBox = Within(Box(Own(PdfName.ArtBox)), CropBox);
        Rotate = Rotation(inherited.Rotate);
        UserUnit = Own(PdfName.UserUnit)?.Resolve() switch
        {
            PdfInteger { Value: > 0 } integer => integer.Value,
            PdfReal { Value: > 0 } real when double.IsFinite(real.Value) => real.Value,
            _ => 1,
        };
        Resources = inherited.Resources?.Resolve() switch
        {
            PdfDictionary resources => resources,
            PdfStream stream => stream.Dictionary,
            _ => null,
        };

        PdfObject? Own(PdfName key) => Present(dictionary.GetRaw(key));
    }

    /// <summary>Gets the page's index in the document.</summary>
    public PdfPageIndex Index { get; }

    /// <summary>
    /// Gets the page's object, or null when the page is written in its node's array rather than referred to, or stands for a
    /// kid that is no page (<see cref="IsStandIn"/>).
    /// </summary>
    public PdfObjectId? Id { get; }

    /// <summary>Gets the page's dictionary, as read; one with no entry for a page that stands for a kid that is no page.</summary>
    public PdfDictionary Dictionary { get; }

    /// <summary>
    /// Gets a value indicating whether the page stands for a kid of the tree that is null, names an object the file lacks, or
    /// is neither a page nor a node: a page with nothing on it.
    /// </summary>
    public bool IsStandIn { get; }

    /// <summary>Gets the media box: the page's own or inherited <c>/MediaBox</c>, or US Letter where there is none.</summary>
    public PdfRectangle MediaBox { get; }

    /// <summary>Gets the crop box: the page's own or inherited <c>/CropBox</c> within the media box, or the media box.</summary>
    public PdfRectangle CropBox { get; }

    /// <summary>Gets the bleed box: the page's <c>/BleedBox</c> within the crop box, or the crop box.</summary>
    public PdfRectangle BleedBox { get; }

    /// <summary>Gets the trim box: the page's <c>/TrimBox</c> within the crop box, or the crop box.</summary>
    public PdfRectangle TrimBox { get; }

    /// <summary>Gets the art box: the page's <c>/ArtBox</c> within the crop box, or the crop box.</summary>
    public PdfRectangle ArtBox { get; }

    /// <summary>Gets the clockwise rotation the page is shown with.</summary>
    public PdfPageRotation Rotate { get; }

    /// <summary>Gets the size of a default user space unit, in multiples of 1/72 inch: the page's <c>/UserUnit</c>, or 1.</summary>
    public double UserUnit { get; }

    /// <summary>Gets the page's own or inherited resource dictionary, or null when it has none.</summary>
    public PdfDictionary? Resources { get; }

    /// <summary>Gets the values the page has for the four inheritable keys, unresolved, which a move writes as its own.</summary>
    internal Inherited Values { get; }

    /// <summary>Makes the page that stands for a kid that is no page, at <paramref name="index"/>.</summary>
    internal static PdfPage StandIn(int index) => new(index, NoEntries, default);

    /// <summary>Gives <paramref name="value"/>, or null when it is absent: missing, or <c>null</c>.</summary>
    internal static PdfObject? Present(PdfObject? value) =>
        value is null || value is PdfNull || value.Resolve() is PdfNull ? null : value;

    /// <summary>Gives the rectangle <paramref name="value"/> is, its corners in order; null for one that is none, or that covers no area.</summary>
    internal static PdfRectangle? Box(PdfObject? value)
    {
        if (value?.Resolve() is not PdfArray { Count: 4 } array)
        {
            return null;
        }

        Span<double> corners = stackalloc double[4];

        for (var index = 0; index < 4; index++)
        {
            switch (array.Resolved(index))
            {
                case PdfInteger integer:
                    corners[index] = integer.Value;
                    break;

                case PdfReal real when double.IsFinite(real.Value):
                    corners[index] = real.Value;
                    break;

                default:
                    return null;
            }
        }

        var box = new PdfRectangle(corners[0], corners[1], corners[2], corners[3]);
        return box.IsEmpty ? null : box;
    }

    private static PdfRectangle Within(PdfRectangle? box, PdfRectangle bounds) =>
        box?.IntersectionWith(bounds) ?? bounds;

    private static PdfPageRotation Rotation(PdfObject? value) =>
        value?.Resolve() is PdfInteger { Value: var degrees } && degrees % 90 == 0
            ? PdfPageRotation.Create((int)(degrees % 360))
            : PdfPageRotation.None;

    /// <summary>The values a page has for the four inheritable keys, its own or its nearest ancestor's, unresolved.</summary>
    internal readonly record struct Inherited(PdfObject? MediaBox, PdfObject? CropBox, PdfObject? Rotate, PdfObject? Resources);
}
