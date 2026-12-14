using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>Where a destination lands in a document written from pages (<see cref="DestinationMap.Resolve"/>).</summary>
/// <param name="Fate">Whether it lands, or goes nowhere and why.</param>
/// <param name="Written">The value it is written as when it lands, where it is not the source's own; null otherwise.</param>
/// <param name="Page">The index in its document of the page not copied it went to.</param>
/// <param name="Name">
/// The key of the named destination it named and that goes nowhere, a name or a string as the source holds it, for a report's
/// message (<see cref="DestinationMap.Quote"/>).
/// </param>
internal readonly record struct Landing(DestinationFate Fate, PdfObject? Written, int? Page, PdfObject? Name)
{
    /// <summary>Gets the landing of a destination written as the source holds it.</summary>
    public static Landing AsItIs => default;
}
