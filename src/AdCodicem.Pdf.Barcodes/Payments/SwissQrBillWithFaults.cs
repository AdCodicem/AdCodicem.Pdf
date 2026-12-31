namespace AdCodicem.Pdf.Barcodes;

/// <summary>
/// A <see cref="SwissQrBill"/> read from a code whose additional lines alone, the billing information and the alternative schemes, are faulty: the bill can be
/// paid, and those lines are left out of it.
/// </summary>
/// <remarks>
/// The guidelines have a bill with an error in those lines not rejected for it (4.2.1, table 7, status A). <see cref="SwissQrBill.CheckPayload"/> gives it;
/// a bill that is built has no fault.
/// </remarks>
public sealed class SwissQrBillWithFaults
{
    internal SwissQrBillWithFaults(SwissQrBill bill, SwissQrBillFaults faults) => (Bill, Faults) = (bill, faults);

    /// <summary>
    /// Gets the bill, without the lines that are faulty. An alternative scheme that is not stays. Where the message and the billing information are too long
    /// together, the message stays.
    /// </summary>
    public SwissQrBill Bill { get; }

    /// <summary>Gets what is wrong with the lines left out, in the order the faults of a bill have. That of a message and billing information too long together is under <see cref="SwissQrBillField.Message"/>.</summary>
    public SwissQrBillFaults Faults { get; }
}
