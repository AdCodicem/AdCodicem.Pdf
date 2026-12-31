namespace AdCodicem.Pdf.Barcodes;

/// <summary>
/// Everything that keeps a <see cref="SwissQrBill"/> from being one, given at once so that whoever fills it in corrects it at once; or, in a
/// <see cref="SwissQrBillWithFaults"/>, everything that is wrong with the lines left out.
/// </summary>
public sealed class SwissQrBillFaults
{
    internal SwissQrBillFaults(IReadOnlyList<SwissQrBillFault> items) => Items = items;

    /// <summary>Gets the faults, one at least, in the order of <see cref="SwissQrBillField"/>.</summary>
    public IReadOnlyList<SwissQrBillFault> Items { get; }
}
