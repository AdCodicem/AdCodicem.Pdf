---
title: Draw a QR-bill from the command line
description: Add the slip of a Swiss QR-bill to an invoice with adpdf qrbill, and check the bill's data first.
---

# Draw a QR-bill from the command line

Write the bill as JSON, its values as you print them:

```json
{
  "account": "CH44 3199 9123 0008 8901 2",
  "creditor": { "name": "Max Muster & Söhne", "street": "Musterstrasse", "buildingNumber": "123", "postalCode": "8000", "town": "Seldwyla", "country": "CH" },
  "amount": 1949.75,
  "debtor": { "name": "Simon Muster", "street": "Musterstrasse", "buildingNumber": "1", "postalCode": "8000", "town": "Seldwyla", "country": "CH" },
  "reference": "21 00000 00003 13947 14300 09017"
}
```

Check it, then add its slip to the invoice:

```bash
adpdf qrbill bill.json --check
adpdf qrbill bill.json --language de --append-to invoice.pdf -o invoice.pdf
```

The check lists everything wrong with the bill, and the exit code is then 1; a script can go straight to the second line, which checks the bill too and leaves the invoice as it
was where there is a fault. The slip is at the bottom of an A4 page put after the last one, in the language of the invoice: `de`, `fr`, `it`, `rm` or `en`. An invoice that claims PDF/A keeps its claim, or the slip is refused.

For a slip on a page of its own:

```bash
adpdf qrbill bill.json --language fr -o slip-a4.pdf --perforated
adpdf qrbill bill.json --language fr -o slip.pdf --page slip
```

`--perforated` leaves out the lines and the scissors, for perforated paper; `--page slip` makes a page of the slip's own size. Both ask a viewer to print them
unscaled; an invoice a slip is added to keeps what it asks for, so print it at 100 %.

[The adpdf command](../../reference/tool/index.md#qr-bill) lists what the JSON can hold. [Draw payment codes](../payment-codes.md#print-it-at-its-size) says how to print a slip so that a bank reads it.
