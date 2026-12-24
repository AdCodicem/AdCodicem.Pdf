using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>Where a destination lands in a document written from pages (<see cref="DestinationMap.Resolve"/>).</summary>
/// <param name="Fate">Whether it lands, or goes nowhere and why.</param>
/// <param name="Written">
/// The value it is written as when it lands, where it is not the source's own, or the action that opens it in another part's
/// file (<see cref="DestinationFate.Remote"/>); null otherwise.
/// </param>
/// <param name="Page">The index in its document of the page it went to, copied or not; null for a named destination that lands, or for no page.</param>
/// <param name="Name">
/// The key of the named destination it named and that goes nowhere, a name or a string as the source holds it, for a report's
/// message (<see cref="DestinationMap.Quote"/>).
/// </param>
/// <param name="Target">
/// The page of the document written it lands on, where it lands on a page copied; none otherwise, or where it lands on no
/// page at all.
/// </param>
internal readonly record struct Landing(DestinationFate Fate, PdfObject? Written = null, int? Page = null, PdfObject? Name = null, PdfObjectId Target = default)
{
    /// <summary>Gets the name of the file it opens, another part's; null where it opens none.</summary>
    public string? File { get; init; }

    /// <summary>Gets a value indicating whether what opens another part's file (<see cref="File"/>) named its page as an object, which a copy writes as nothing.</summary>
    public bool OfPageObject { get; init; }

    /// <summary>Gets what the PDF file it opens is to the volume (<see cref="PieceLinks"/>); null where it opens none, or none is looked for.</summary>
    public PieceLanding? Piece { get; init; }

    /// <summary>Gets the landing of a destination written as the source holds it.</summary>
    public static Landing AsItIs => default;
}
