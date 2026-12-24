namespace AdCodicem.Pdf.Documents;

/// <summary>What becomes of a destination in a document written from pages (<see cref="DestinationMap"/>).</summary>
internal enum DestinationFate
{
    /// <summary>It lands where its source went: on a page copied, or on whatever else it named, written as it is.</summary>
    Kept,

    /// <summary>
    /// It went to a page that was not copied, through a named destination or a page index, or to a named destination left out:
    /// it goes nowhere.
    /// </summary>
    PageLeftOut,

    /// <summary>
    /// It names, as an object, a page that was not copied: it goes nowhere. Where it is written, the copier writes the page
    /// as nothing, and counts it.
    /// </summary>
    PageObjectLeftOut,

    /// <summary>
    /// It named a destination its document does not hold, a page index past its last page, or an object its page tree does not
    /// list: it goes nowhere.
    /// </summary>
    Missing,

    /// <summary>
    /// It went to a page another part of a split holds: it opens that part's file (<see cref="CrossPartTargets"/>). A link or
    /// an action is written as the go-to of another file; anything else that names it goes nowhere.
    /// </summary>
    Remote,
}
