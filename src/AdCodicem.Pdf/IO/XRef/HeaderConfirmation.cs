namespace AdCodicem.Pdf.IO.XRef;

/// <summary>
/// Whether the reader vouches for the header it takes for an entry, and, where it does not, why
/// (<see cref="Validation.PdfValidationRuleIds.XRefEntryUnconfirmed"/>).
/// </summary>
internal enum HeaderConfirmation : byte
{
    /// <summary>
    /// The header lies where the entry places it, or the search near the offset vouches for the one it chose: one the scan's
    /// memo counts as taken between objects there (<see cref="ScannedPlaceKind.Clean"/>), and either the only such header of
    /// the object or the one the entries next to it are shifted alike to.
    /// </summary>
    Vouched,

    /// <summary>
    /// The nearest of several headers of the object the scan's memo counts as taken between objects near the offset, none
    /// supported.
    /// </summary>
    Ambiguous,

    /// <summary>
    /// A header the scan's memo counts as taken only as the bytes give it (<see cref="ScannedPlaceKind.Raw"/>).
    /// </summary>
    Raw,

    /// <summary>A header past where the scan's memo is whole (<see cref="ScanMemo.WholeUntil"/>), taken as the bytes give it.</summary>
    PastScan,

    /// <summary>
    /// A row that cuts a number (<see cref="PdfFileReader.HeaderCutsNumber"/>) holds, read as written, a header of the object
    /// glued to the digits before it, which the bytes do not tell from the end of another object's number: the header taken,
    /// where the search near the row finds no header of the object; or the reason the reader does not vouch for the one that
    /// search takes, which it would otherwise (<see cref="PdfFileReader.PlaceHeader"/>).
    /// </summary>
    Glued,
}
