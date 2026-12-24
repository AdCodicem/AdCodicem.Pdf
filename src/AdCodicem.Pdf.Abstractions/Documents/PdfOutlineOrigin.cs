using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Where an outline item was read: what lets a document take it back with all its own object says that an item does not.
/// </summary>
/// <param name="Document">What stands for the document, which it does not hold: a document disposed is not kept by its outline.</param>
/// <param name="Id">The object the item was read from.</param>
internal sealed record PdfOutlineOrigin(object Document, PdfObjectId Id)
{
    /// <summary>
    /// Gets a value indicating whether the item's action holds more than where it leads: the actions that run after it
    /// (<c>/Next</c>), whether it opens a window of its own (<c>/NewWindow</c>), the structure element it leads to
    /// (<c>/SD</c>), or where in a file it opens, which could not be read.
    /// </summary>
    public bool HoldsMore { get; init; }

    /// <summary>
    /// Gets a value indicating whether the item has a destination (<c>/Dest</c>) that could not be read, or that leads to no
    /// page: the item reads as one without a target.
    /// </summary>
    public bool IsUnread { get; init; }

    /// <summary>Gets a value indicating whether the item names an element of its document's logical structure (<c>/SE</c>).</summary>
    public bool HasStructure { get; init; }

    /// <summary>Gets the object that element is; null where the item names none, or holds it itself, which ISO 32000 does not allow.</summary>
    public PdfObjectId? Structure { get; init; }
}
