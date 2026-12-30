namespace AdCodicem.Pdf.Barcodes;

/// <summary>Thrown when a text is no GS1 data (<see cref="Gs1Data.Parse"/>, <see cref="Gs1Data.ParseLabel"/>).</summary>
public sealed class Gs1DataException : FormatException
{
    internal Gs1DataException(Gs1Fault fault)
        : base(Describe(fault)) => Fault = fault;

    /// <summary>Gets what is wrong with the text, and where.</summary>
    public Gs1Fault Fault { get; }

    private static string Describe(Gs1Fault fault) =>
        FormattableString.Invariant($"The GS1 data is wrong at position {fault.Position}{(fault.TextIndex == 0 ? string.Empty : FormattableString.Invariant($" of the text at {fault.TextIndex}"))}: {fault.Message}");
}
