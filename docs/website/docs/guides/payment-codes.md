---
title: Draw payment codes
description: Draw the QR code of a SEPA credit transfer, check its data first, and print it so that a bank's app reads it.
---

# Draw payment codes

A payment code saves whoever pays an invoice from typing it: their bank's app reads the account, the amount and the reference. `AdCodicem.Pdf.Barcodes`
draws the QR code of a SEPA credit transfer.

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

A square of 85 points, 3 cm, suits a printed invoice. The code follows the European Payments Council's guideline EPC069-12, version 3.0; it is known as *GiroCode* in Germany.

- Give a creditor reference with `Reference`, or a text with `Message`: a transfer carries one of the two, and the last given stays.
- From the number of an invoice, `CreditorReference.Complete("INV2026118")` computes the check digits: `RF52INV2026118`. It takes 21 letters or digits at most, without hyphens.
- Leave the amount out, and whoever pays types it. The amount is in euros: the scheme has no other currency.
- `ThroughBank` adds the bank's BIC, which a transfer within the European Economic Area does not need.

Values are checked as they are made: `Iban.Create` refuses a wrong check digit, `Amount` more than 999,999,999.99 euros. For what a user typed, `Iban.TryCreate` says why it is
refused instead of throwing.

## Print it

- Print the code in black on white, with its white margin, which `DrawBarcode` counts in the width, left empty.
- Say in plain text beside it what the code does, the account, the amount and the reference: the guideline asks for it, so that whoever pays can compare.
- Scan your first invoice with a bank's app before you send it.
