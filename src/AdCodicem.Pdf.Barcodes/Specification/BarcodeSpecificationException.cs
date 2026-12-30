namespace AdCodicem.Pdf.Barcodes;

/// <summary>Thrown when a text is no <see cref="BarcodeSpecification"/> (<see cref="BarcodeSpecification.Parse"/>).</summary>
public sealed class BarcodeSpecificationException : FormatException
{
    internal BarcodeSpecificationException(BarcodeSpecificationFault fault)
        : base(FormattableString.Invariant($"The barcode specification is wrong at position {fault.Position}: {fault.Message}")) => Fault = fault;

    /// <summary>Gets what is wrong with the text, and where.</summary>
    public BarcodeSpecificationFault Fault { get; }
}
