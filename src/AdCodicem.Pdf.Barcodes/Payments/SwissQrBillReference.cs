namespace AdCodicem.Pdf.Barcodes;

/// <summary>
/// The reference of a <see cref="SwissQrBill"/>: a <see cref="SwissQrReference"/>, which goes with a QR-IBAN and in francs alone, or a
/// <see cref="CreditorReference"/>, which goes with any other IBAN.
/// </summary>
/// <remarks>The reference of a bill is always one of the two; the default of the type is none, which a switch meets as null.</remarks>
public union SwissQrBillReference(SwissQrReference, CreditorReference)
{
    /// <summary>Gives the reference, without spaces.</summary>
    /// <returns>The text of the one it is.</returns>
    public override string ToString() => Value?.ToString() ?? string.Empty;
}
