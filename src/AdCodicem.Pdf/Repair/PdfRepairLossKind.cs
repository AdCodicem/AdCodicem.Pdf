namespace AdCodicem.Pdf.Repair;

/// <summary>What a repair lost, or found already lost.</summary>
public enum PdfRepairLossKind
{
    /// <summary>A stream's data is gone in part: the file was cut, or its data could not be read to its end.</summary>
    StreamData,

    /// <summary>
    /// An object could not be read whole: the reader recovered what came before the damage, and the rest is gone; or not at
    /// all, its index entry leading to nothing it can read, and the repair dropped it, every reference to it reading as
    /// <c>null</c>. The objects dropped are reported one loss an object of its own and one an object stream, which counts its
    /// members; past sixteen of either, one loss counts the rest.
    /// </summary>
    ObjectContent,

    /// <summary>
    /// References named an object the file lacks or could not read, and were written <c>null</c>, or left out of a
    /// dictionary or of the array of content streams a page's dictionary holds.
    /// </summary>
    Reference,

    /// <summary>An object was defined twice: the definition the reader kept was written, the other dropped.</summary>
    Definition,

    /// <summary>Objects nothing written refers to were left out by a rebuild.</summary>
    UnreferencedObjects,

    /// <summary>Bytes before the file's header were dropped by a rebuild.</summary>
    LeadingBytes,

    /// <summary>
    /// Pages readers count were dropped from the page tree: kids that named no page, which readers count as pages with
    /// nothing on them, or a page or a node the tree lists already, whose pages readers count again, which the tree derived
    /// again leaves out. One loss a node and a reason, which counts the kids and the pages they held, and one for a node
    /// naming as its kids an array the tree lists already; each names the first page it counts in the damaged tree.
    /// </summary>
    Page,
}
