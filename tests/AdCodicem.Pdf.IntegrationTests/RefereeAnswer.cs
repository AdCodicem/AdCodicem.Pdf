namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>A referee's answer about a document, with what the referee repaired in the document to give it.</summary>
/// <typeparam name="T">The answer: a page count, a version, a text; null where the referee could not open the document.</typeparam>
/// <param name="Value">The answer.</param>
/// <param name="Repairs">The lines the referee printed on standard error about the document while answering — poppler's
/// syntax errors and warnings, MuPDF's warnings and errors, <c>trying to repair broken xref</c> among them —, in the order
/// printed; empty where it read the document as written.</param>
/// <remarks>
/// A referee answers on a file it had to repair as it answers on a sound one, with exit code 0: a test that holds an output
/// to an answer holds it to the repairs too, or a damaged table goes unseen. On a committed original a repair is recorded,
/// not a failure: the corpus holds damaged files on purpose.
/// </remarks>
public sealed record RefereeAnswer<T>(T Value, IReadOnlyList<string> Repairs);
