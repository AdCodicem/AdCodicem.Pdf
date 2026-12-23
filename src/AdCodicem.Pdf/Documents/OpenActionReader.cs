using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Reads what a document does as it opens (<see cref="IPdfDocument.OpenAction"/>), and writes the destination an assembly is
/// given (<see cref="PdfAssemblyOptions.OpenAction"/>).
/// </summary>
/// <remarks>
/// The read follows what a file gives through bounded steps alone: a reference is resolved as far as
/// <see cref="PdfReference.Resolve"/> follows it, and a destination is read as <see cref="DestinationReader"/> reads one.
/// </remarks>
internal static class OpenActionReader
{
    private static readonly PdfName OpenAction = PdfName.Get("OpenAction");
    private static readonly PdfName GoTo = PdfName.Get("GoTo");
    private static readonly PdfName S = PdfName.Get("S");
    private static readonly PdfName D = PdfName.Get("D");

    /// <summary>Gives what <paramref name="document"/> does as it opens; null where it gives nothing a viewer opens at or runs.</summary>
    public static PdfOpenAction? Read(PdfDocument document)
    {
        switch (document.Catalog.GetRaw(OpenAction)?.Resolve())
        {
            case PdfArray destination:
                return new DestinationReader(document).Explicit(destination) is { } opened ? new PdfOpenAction(opened) : null;

            case PdfDictionary action:
                var type = action.GetName(S);
                return new PdfOpenAction(action, type, type == GoTo && action.GetRaw(D) is { } held ? new DestinationReader(document).Read(held) : null);

            default:
                return null;
        }
    }

    /// <summary>
    /// Gives the destination <paramref name="destination"/> as an array of the output: <paramref name="page"/> the page
    /// written at its index, its fit's name, and the numbers that fit takes, null where one is not given.
    /// </summary>
    public static PdfArray Written(PdfDestination destination, PdfObject page)
    {
        var fit = destination.Fit;
        double?[] numbers = fit.Value switch
        {
            "XYZ" => [destination.Left, destination.Top, destination.Zoom],
            "FitH" or "FitBH" => [destination.Top],
            "FitV" or "FitBV" => [destination.Left],
            "FitR" => [destination.Left, destination.Bottom, destination.Right, destination.Top],
            _ => [],
        };
        var array = new PdfArray(2 + numbers.Length) { page, PdfName.Get(fit.Value) };

        foreach (var number in numbers)
        {
            array.Add(number is { } value ? PdfPageCollection.Number(value) : PdfNull.Instance);
        }

        return array;
    }
}
