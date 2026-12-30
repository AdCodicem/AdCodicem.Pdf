namespace AdCodicem.Pdf.Barcodes;

/// <summary>What checking a Swiss QR-bill gives: the bill, or all its faults.</summary>
/// <remarks>
/// Every fault is given at once, but that of a bill its code is too small for, which is looked for where nothing else is wrong. A check always gives one of the two; the default of the type is neither, which a switch meets as null.
/// </remarks>
/// <example>
/// <code>
/// switch (builder.Check())
/// {
///     case SwissQrBill bill: Draw(bill); break;
///     case SwissQrBillFaults faults: Show(faults.Items); break;
///     case null: break;
/// }
/// </code>
/// </example>
public union SwissQrBillCheck(SwissQrBill, SwissQrBillFaults);
