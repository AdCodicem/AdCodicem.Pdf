using AdCodicem.Pdf.Barcodes;

namespace AdCodicem.Pdf.Cli;

/// <summary>What is wrong with a bill of <c>qrbill</c>: one rule of the guidelines it breaks.</summary>
/// <param name="Member">The member of the JSON it is about, as a path: <c>creditor.town</c>.</param>
/// <param name="Message">What is wrong.</param>
/// <param name="Section">The section of the guidelines that says the rule.</param>
internal sealed record QrBillFault(string Member, string Message, string Section);

/// <summary>Everything wrong with a bill, in the order of its members.</summary>
internal sealed record QrBillFaults(IReadOnlyList<QrBillFault> Items);

/// <summary>What the JSON of a bill gives: the bill, or all that is wrong with it.</summary>
internal union QrBillReading(SwissQrBill, QrBillFaults);
