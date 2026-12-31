namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>pikepdf's walk of a document's marked content (<see cref="PikepdfReferee.MarkedContentAsync"/>).</summary>
/// <param name="Marked">How many marked-content identifiers the content streams hold.</param>
/// <param name="Unnamed">Each identifier no parent tree entry names an element for, as <c>holder, MCID n</c>.</param>
/// <param name="Unreached">Each identifier whose element, as the parent tree names it, the structure tree does not reach it from.</param>
/// <param name="Twice">Each identifier the structure tree reaches more than once.</param>
/// <param name="Dangling">Each identifier the structure tree names that no content holds.</param>
/// <param name="Warnings">What qpdf repaired to read the document, empty for a sound file.</param>
public sealed record PikepdfMarkedContent(
    int Marked,
    IReadOnlyList<string> Unnamed,
    IReadOnlyList<string> Unreached,
    IReadOnlyList<string> Twice,
    IReadOnlyList<string> Dangling,
    IReadOnlyList<string> Warnings);
