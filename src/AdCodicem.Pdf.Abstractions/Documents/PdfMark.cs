using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Layers;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What an <see cref="IPdfStamper"/> puts on the pages of an existing document, around what they show already (ADR 74): a stamp
/// (<see cref="PdfStamp"/>), a header and a footer (<see cref="PdfHeaderFooter"/>), the stamp of a case file's pieces
/// (<see cref="PdfExhibitStamp"/>), or Bates numbers (<see cref="PdfBatesNumbering"/>). Immutable, and safe to share.
/// </summary>
public closed record PdfMark
{
    private protected PdfMark(PdfMarkId id) => Id = id;

    /// <summary>
    /// Gets what the mark is known by in the document. Each kind of mark has one of its own by default; two marks put on one page
    /// before a save each have theirs, or the second is refused.
    /// </summary>
    /// <exception cref="ArgumentException">The value is its type's default, which identifies nothing.</exception>
    public PdfMarkId Id
    {
        get;
        init => field = string.IsNullOrEmpty(value.Value)
            ? throw new ArgumentException("The value identifies no mark.", nameof(Id))
            : value;
    }

    /// <summary>Gets whether the mark is drawn over what the page shows, the default, or under it.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfMarkDepth"/>'s.</exception>
    public PdfMarkDepth Depth
    {
        get;
        init => field = Enum.IsDefined(value)
            ? value
            : throw new ArgumentOutOfRangeException(nameof(Depth), value, "The value is not a depth.");
    }

    /// <summary>
    /// Gets how much the mark hides of what is behind it, taken as one object: where its own parts overlap, none shows through
    /// another. <see cref="PdfOpacity.Opaque"/> by default; any other needs PDF 1.4, which the save raises the document to.
    /// </summary>
    public PdfOpacity Opacity { get; init; } = PdfOpacity.Opaque;

    /// <summary>
    /// Gets the name of the layer the mark is in, null for none. It is created, seen everywhere, in a document that has none of that name, and then leaves with the last
    /// mark in it, where one the document had stays; where several have the name, the first is taken, which is reported (<see cref="PdfOperationCode.LayerNameAmbiguous"/>).
    /// </summary>
    /// <exception cref="ArgumentException">The value is empty, or has a lone surrogate, which no text of a file writes.</exception>
    public string? Layer
    {
        get;
        init => field = value is null ? null : LayerName.Checked(value, nameof(Layer));
    }

    /// <summary>Gets where the mark is seen; <see cref="PdfVisibility.EverywhereAlike"/> by default.</summary>
    /// <remarks>
    /// The library chooses how anything else is written, from what the document is and claims. A viewer that does not know that way shows and prints the mark. No part of
    /// PDF/A before the fourth has a way to, nor has PDF/UA for a mark under the page: the mark breaks the document's claim (<see cref="PdfStampOptions.Conformance"/>).
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfVisibility"/>'s.</exception>
    public PdfVisibility Visibility
    {
        get;
        init => field = Enum.IsDefined(value)
            ? value
            : throw new ArgumentOutOfRangeException(nameof(Visibility), value, "The value is not where a mark is seen.");
    }
}
