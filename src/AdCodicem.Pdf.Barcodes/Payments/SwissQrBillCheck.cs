namespace AdCodicem.Pdf.Barcodes;

/// <summary>What checking a Swiss QR-bill gives: the bill, all its faults, or, for a code that was read, the bill without its faulty additional lines and their faults.</summary>
/// <remarks>
/// Every fault is given at once, but that of a bill its code is too small for, which is looked for where nothing else is wrong, or the additional lines of a code alone. A check always gives one of the three; the default of the type is none, which a switch meets as null.
/// </remarks>
/// <example>
/// <code>
/// switch (SwissQrBill.CheckPayload(text))
/// {
///     case SwissQrBill bill: Pay(bill); break;
///     case SwissQrBillWithFaults read: Pay(read.Bill); Show(read.Faults.Items); break;
///     case SwissQrBillFaults faults: Show(faults.Items); break;
///     case null: break;
/// }
/// </code>
/// </example>
public union SwissQrBillCheck(SwissQrBill, SwissQrBillFaults, SwissQrBillWithFaults);
