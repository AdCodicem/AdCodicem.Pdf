---
title: Draw payment codes
description: Draw the QR code of a SEPA credit transfer and the slip of a Swiss QR-bill, check their data first, and print them so that a bank's app reads them.
---

# Draw payment codes

A payment code saves whoever pays an invoice from typing it: their bank's app reads the account, the amount and the reference. `AdCodicem.Pdf.Barcodes`
draws two: the QR code of a SEPA credit transfer, and the receipt and payment part of a Swiss QR-bill.

## Draw the code of a SEPA credit transfer

```csharp
using AdCodicem.Pdf.Barcodes;

var transfer = SepaTransfer.CreateBuilder()
    .To("Franz Mustermänn", Iban.Create("DE71 1102 2033 0123 4567 89"))
    .Amount(12.30m)
    .Reference(CreditorReference.Create("RF18 5390 0754 7034"))
    .Build();

page.DrawBarcode(transfer.ToQrCode(), x: 72, y: 72, width: 85);
```

A square of 85 points, 3 cm, suits a printed invoice. The code follows the European Payments Council's guideline EPC069-12, version 3.1; it is known as *GiroCode* in Germany.

- Give a creditor reference with `Reference`, or a text with `Message`: a transfer carries one of the two, and the last given stays.
- From the number of an invoice, `CreditorReference.Complete("INV2026118")` computes the check digits: `RF52INV2026118`. It takes 21 letters or digits at most, without hyphens.
- Leave the amount out, and whoever pays types it. The amount is in euros: the scheme has no other currency.
- `ThroughBank` adds the bank's BIC, which a transfer within the European Economic Area does not need.

Values are checked as they are made: `Iban.Create` refuses a wrong check digit, `Amount` more than 999,999,999.99 euros. For what a user typed, `Iban.TryCreate` says why it is
refused instead of throwing.

## Draw the slip of a Swiss QR-bill

The slip needs a sans-serif font with its bold face, among the families the guidelines permit. The `AdCodicem.Pdf.Fonts` package has one, Liberation Sans:

```csharp
using AdCodicem.Pdf.Barcodes;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;

var bill = SwissQrBill.CreateBuilder()
    .PaidTo(
        Iban.Create("CH44 3199 9123 0008 8901 2"),
        new SwissQrParty("Max Muster & Söhne", "8000", "Seldwyla", CountryCode.Switzerland, street: "Musterstrasse", buildingNumber: "123"))
    .OwedBy(new SwissQrParty("Simon Muster", "8000", "Seldwyla", CountryCode.Switzerland, street: "Musterstrasse", buildingNumber: "1"))
    .Amount(1949.75m)
    .Reference(SwissQrReference.Create("21 00000 00003 13947 14300 09017"))
    .Message("Order from 15.10.2020")
    .Build();

var generator = new PdfGenerator(
    options => options.ViewedWith(viewer => viewer.PrintUnscaled()),
    new PdfFontRegistry(options => options.AddLiberationFonts()));
using var output = File.Create("invoice.pdf");
using var document = generator.Begin(output);
document.AddPage(PdfPageSize.A4).DrawSwissQrBill(bill, SwissQrLanguage.German);
document.Finish();
```

The slip is 210 by 105 mm, along the bottom of an A4 page: leave that room free. It follows SIX's Implementation Guidelines for the QR-bill, version 2.4.

- The headings are in German, French, Italian, Romansh or English.
- An amount or a debtor left out becomes a box to fill in by hand.
- An alternative scheme longer than its line is printed shortened, and a receipt short of room leaves the streets out, as the guidelines have it. Any other text that does not fit is refused.
- A QR-IBAN goes with a `SwissQrReference`, another account with a `CreditorReference` or none.
- From the number of an invoice, pad it to 26 digits and have the check digit computed: `SwissQrReference.Complete(number.PadLeft(26, '0'))`.
- Lines with scissors part the slip from the page. On perforated paper, leave them out: `DrawSwissQrBill(bill, language, layout => layout.OnPerforatedPaper())`.
- `layout.At(x, y)` moves the slip's bottom left corner, for a page of another size.

## Check the data of a bill first

`Build` throws a `SwissQrBillException`, a `FormatException`, for a bill that breaks a rule. To show a user everything that is wrong at once, ask for a check instead.
The account, the reference and the countries are apart: they are checked as they are made, and `TryCreate` says what is wrong with each.

```csharp
var message = builder.Check() switch
{
    SwissQrBill valid => $"Ready: {valid.Creditor.Name}",
    SwissQrBillFaults faults => string.Join(Environment.NewLine, faults.Items.Select(fault => $"{fault.Field}: {fault.Message}")),
    SwissQrBillWithFaults or null => string.Empty, // Never what a bill being built gives.
};
```

Each fault names the field, and the section of the guidelines it breaks. An empty town or a letter the guidelines do not permit is a fault, never a silent repair.

From a shell, [`adpdf qrbill`](command-line/draw-a-qr-bill.md) checks a bill given as JSON, and draws it.

## Read a bill you received

`SwissQrBill.CheckPayload(text)` checks a bill in the same way, from the text its code holds:

```csharp
switch (SwissQrBill.CheckPayload(text))
{
    case SwissQrBill read:
        Pay(read);
        break;
    case SwissQrBillWithFaults read:
        Pay(read.Bill);
        Warn(read.Faults.Items);
        break;
    case SwissQrBillFaults faults:
        Reject(faults.Items);
        break;
}
```

A bill whose billing information or alternative schemes alone are faulty can be paid: the guidelines ask not to reject it. `SwissQrBillWithFaults` has the bill
without those lines, and what is wrong with them. `SwissQrBill.FromPayload(text)` gives the bill or throws, for such a bill too.

## Print it at its size

- Print at 100 %. "Fit to page" shrinks the code of a QR-bill below the 46 mm the guidelines ask for. `ViewedWith(viewer => viewer.PrintUnscaled())`, as above, has a viewer's print
  dialog start without scaling; whoever prints can still change it.
- Print in black on white paper, with nothing over a slip, and the white margin of a SEPA code, which `DrawBarcode` counts in the width, left empty.
- Say in plain text beside a SEPA code what it does, the account, the amount and the reference: the guideline asks for it, so that whoever pays can compare.
- Scan your first invoice with a bank's app before you send it, and have your first QR-bill checked in the validation portal SIX offers.
