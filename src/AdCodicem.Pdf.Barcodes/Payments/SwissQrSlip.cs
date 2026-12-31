using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>Draws the slip of a QR-bill, the receipt on the left and the payment part on its right, as version 2.4 of the guidelines lays them out (3.5, 3.6).</summary>
internal sealed class SwissQrSlip
{
    // Where Arial's letters rise to and the others' about, as a part of their size: a text hangs from the top of its section by it.
    private const double Ascent = 0.905;

    // The room above a box, under the line before it.
    private const double AboveBox = 2;

    private readonly IPdfCanvas _canvas;
    private readonly SwissQrBill _bill;
    private readonly SwissQrHeadings _headings;
    private readonly SwissQrBillLayout _layout;
    private readonly SwissQrSlipFonts _fonts;

    private SwissQrSlip(IPdfCanvas canvas, SwissQrBill bill, SwissQrLanguage language, SwissQrBillLayout layout)
    {
        (_canvas, _bill, _layout) = (canvas, bill, layout);
        _headings = SwissQrHeadings.In(language);
        _fonts = SwissQrSlipFonts.Of(canvas.Fonts);
    }

    /// <summary>Draws the slip of a bill.</summary>
    /// <param name="canvas">What it is drawn on.</param>
    /// <param name="bill">The bill.</param>
    /// <param name="language">The language of its headings.</param>
    /// <param name="layout">Where it lies.</param>
    /// <param name="code">The modules of the bill's code.</param>
    public static void Draw(IPdfCanvas canvas, SwissQrBill bill, SwissQrLanguage language, SwissQrBillLayout layout, ModuleMatrix code) =>
        new SwissQrSlip(canvas, bill, language, layout).Draw(code);

    private void Draw(ModuleMatrix code)
    {
        // Both are laid out before anything is drawn, so that a bill that does not fit leaves the canvas as it was.
        var payment = LayPaymentPart();
        var receipt = LayReceipt();

        DrawReceipt(receipt);
        DrawPaymentPart(payment, code);

        if (_layout.Scissors)
        {
            DrawSeparations();
        }
    }

    private (SwissQrSlipArea Area, SwissQrSlipSection Section) LayPaymentPart()
    {
        var area = new SwissQrSlipArea(
            Points(SwissQrGuidelines.ReceiptWidth + 46 + (2 * SwissQrGuidelines.Margin)), Points(100), Points(87), Points(85),
            Points(SwissQrGuidelines.PaymentDebtorBox.Width), Points(SwissQrGuidelines.PaymentDebtorBox.Height), _bill.AlternativeSchemes.Count > 0);
        var contents = Contents(creditorStreet: true, debtorStreet: true, additional: true);
        return (area, SwissQrSlipSection.Fit(_fonts, area, [new(8, 10, contents), new(7, 9, contents), new(6, 8, contents), new(6, 7, contents), new(6, 6, contents)], roomy: 2, "bill"));
    }

    private (SwissQrSlipArea Area, SwissQrSlipSection Section) LayReceipt()
    {
        var area = new SwissQrSlipArea(
            Points(SwissQrGuidelines.Margin), Points(93), Points(52), Points(56),
            Points(SwissQrGuidelines.ReceiptDebtorBox.Width), Points(SwissQrGuidelines.ReceiptDebtorBox.Height), EndsWithGap: true);
        var least = Contents(creditorStreet: false, debtorStreet: false, additional: false);
        return (area, SwissQrSlipSection.Fit(
            _fonts,
            area,
            [
                new(6, 8, Contents(creditorStreet: true, debtorStreet: true, additional: false)),
                new(6, 8, Contents(creditorStreet: true, debtorStreet: false, additional: false)),
                new(6, 8, least),
                new(6, 7, least),
                new(6, 6, least),
            ],
            roomy: 2,
            "bill"));
    }

    /// <summary>Gives the blocks of information in the order of the guidelines (table 4), before their lines are broken.</summary>
    private List<SwissQrSlipSection.Block> Contents(bool creditorStreet, bool debtorStreet, bool additional)
    {
        List<SwissQrSlipSection.Block> blocks = [new SwissQrSlipSection.Lines(_headings.Account, [SwissQrSlipTexts.Account(_bill.Account), .. SwissQrSlipTexts.Party(_bill.Creditor, creditorStreet)])];

        if (_bill.Reference is { } reference)
        {
            blocks.Add(new SwissQrSlipSection.Lines(_headings.Reference, [SwissQrSlipTexts.Reference(reference)]));
        }

        if (additional && (_bill.Message ?? _bill.BillingInformation) is not null)
        {
            blocks.Add(new SwissQrSlipSection.Lines(_headings.AdditionalInformation, [.. new[] { _bill.Message, _bill.BillingInformation }.OfType<string>()]));
        }

        blocks.Add(_bill.Debtor is { } debtor
            ? new SwissQrSlipSection.Lines(_headings.PayableBy, [.. SwissQrSlipTexts.Party(debtor, debtorStreet)])
            : new SwissQrSlipSection.Blank(_headings.PayableByBlank));
        return blocks;
    }

    private void DrawReceipt((SwissQrSlipArea Area, SwissQrSlipSection Section) information)
    {
        var left = Points(SwissQrGuidelines.Margin);
        var right = Points(SwissQrGuidelines.ReceiptWidth - SwissQrGuidelines.Margin);
        DrawTitle(_headings.Receipt, left);
        DrawInformation(information.Area, information.Section);
        DrawAmount(left, Points(12), information.Section);

        if (_bill.Amount is null)
        {
            var (width, height) = SwissQrGuidelines.ReceiptAmountBox;
            DrawBox(right - Points(width), Points(37 - height), Points(width), Points(height));
        }

        var acceptance = _headings.AcceptancePoint;
        var size = information.Section.HeadingSize;
        Text(acceptance, right - _fonts.Measure(acceptance, size, bold: true), Points(23) - (Ascent * size), size, bold: true);
    }

    private void DrawPaymentPart((SwissQrSlipArea Area, SwissQrSlipSection Section) information, ModuleMatrix code)
    {
        var left = Points(SwissQrGuidelines.ReceiptWidth + SwissQrGuidelines.Margin);
        DrawTitle(_headings.PaymentPart, left);
        DrawCode(code, left, Points(42));
        DrawInformation(information.Area, information.Section);
        var foot = DrawAmount(left, Points(15), information.Section);

        if (_bill.Amount is null)
        {
            var (width, height) = SwissQrGuidelines.PaymentAmountBox;
            DrawBox(left + Points(51 - width), foot + (Ascent * information.Section.ValueSize) - Points(height), Points(width), Points(height));
        }

        const double size = 7;
        var line = Points(15) - (Ascent * size);

        foreach (var scheme in _bill.AlternativeSchemes)
        {
            var (name, rest) = SwissQrSlipTexts.AlternativeScheme(scheme);
            var named = _fonts.Measure(name, size, bold: true);
            var room = Points(138);

            // A name is short. One that is not is no name, and leaves its line nothing to be bold from.
            if (named > room / 2)
            {
                (name, rest, named) = (string.Empty, scheme, 0);
            }

            Text(name, left, line, size, bold: true);
            Text(_fonts.Shorten(rest, size, room - named), left + named, line, size, bold: false);
            line -= size + 1;
        }
    }

    private void DrawTitle(string title, double left)
    {
        const double size = 11;
        Text(title, left, Points(100) - (Ascent * size), size, bold: true);
    }

    private void DrawInformation(SwissQrSlipArea area, SwissQrSlipSection section)
    {
        var baseline = area.Top - (Ascent * section.HeadingSize);

        foreach (var block in section.Blocks)
        {
            Text(block.Heading, area.Left, baseline, section.HeadingSize, bold: true);
            baseline -= section.LineHeight;

            switch (block)
            {
                case SwissQrSlipSection.Blank:
                    // The last block: nothing is under it.
                    DrawBox(area.Left, baseline + (Ascent * section.ValueSize) - AboveBox - area.BlankHeight, area.BlankWidth, area.BlankHeight);
                    break;
                case SwissQrSlipSection.Lines { Values: var lines }:
                    foreach (var line in lines)
                    {
                        Text(line, area.Left, baseline, section.ValueSize, bold: false);
                        baseline -= section.LineHeight;
                    }

                    baseline -= section.Gap;
                    break;
            }
        }
    }

    /// <summary>Draws the currency and the amount, and gives the baseline of their values.</summary>
    private double DrawAmount(double left, double column, SwissQrSlipSection section)
    {
        var heading = Points(37) - (Ascent * section.HeadingSize);
        var value = heading - section.ValueSize - 3;
        Text(_headings.Currency, left, heading, section.HeadingSize, bold: true);
        Text(_headings.Amount, left + column, heading, section.HeadingSize, bold: true);
        Text(SwissQrGuidelines.CodeOf(_bill.Currency), left, value, section.ValueSize, bold: false);

        if (_bill.Amount is { } amount)
        {
            Text(SwissQrSlipTexts.Amount(amount), left + column, value, section.ValueSize, bold: false);
        }

        return value;
    }

    /// <summary>Draws the code, 46 mm wide whatever its version, and the Swiss cross over its middle (6.4).</summary>
    private void DrawCode(ModuleMatrix code, double left, double bottom)
    {
        var content = _canvas.Content;
        var size = Points(SwissQrGuidelines.CodeSize);
        MatrixPainter.Draw(content, code, quietZone: 0, rowHeight: 1, _layout.X + left, _layout.Y + bottom, size / code.Columns, MatrixBarcodeStyle.Default);

        // Its white border, the black square, then the arms, each longer than it is wide by what the flag's are.
        var (x, y) = (_layout.X + left + (size / 2), _layout.Y + bottom + (size / 2));
        content.Save();
        Center(PdfColor.White, SwissQrGuidelines.CrossSize, SwissQrGuidelines.CrossSize);
        Center(PdfColor.Black, 6, 6);
        content.SetFillColor(PdfColor.White);
        Add(35 / 9.0, 7 / 6.0);
        Add(7 / 6.0, 35 / 9.0);
        content.Fill().Restore();

        void Center(PdfColor color, double width, double height)
        {
            content.SetFillColor(color);
            Add(width, height);
            content.Fill();
        }

        void Add(double width, double height) => content.Rectangle(x - (Points(width) / 2), y - (Points(height) / 2), Points(width), Points(height));
    }

    /// <summary>Draws the corners of a box to fill in by hand, inside its edges.</summary>
    private void DrawBox(double left, double bottom, double width, double height)
    {
        var half = SwissQrGuidelines.CornerWidth / 2;
        var arm = Points(3);
        var (x1, y1) = (_layout.X + left + half, _layout.Y + bottom + half);
        var (x2, y2) = (x1 + width - (2 * half), y1 + height - (2 * half));
        var content = SaveForLines(SwissQrGuidelines.CornerWidth);
        Corner(x1, y1, 1, 1);
        Corner(x2, y1, -1, 1);
        Corner(x2, y2, -1, -1);
        Corner(x1, y2, 1, -1);
        content.Stroke().Restore();

        void Corner(double x, double y, int right, int up) => content.MoveTo(x + (right * (arm - half)), y).LineTo(x, y).LineTo(x, y + (up * (arm - half)));
    }

    /// <summary>Draws the lines the slip is cut along, over it and between its parts, each broken by scissors 5 mm from its start (3.7).</summary>
    private void DrawSeparations()
    {
        var (x, y) = (_layout.X, _layout.Y);
        var (middle, right, top) = (x + Points(SwissQrGuidelines.ReceiptWidth), x + Points(SwissQrGuidelines.Width), y + Points(SwissQrGuidelines.Height));
        var (start, length) = (Points(SwissQrGuidelines.Margin), Points(SwissQrScissors.Length));
        var content = SaveForLines(0.5)
            .MoveTo(x, top).LineTo(x + start, top).MoveTo(x + start + length, top).LineTo(right, top)
            .MoveTo(middle, top).LineTo(middle, top - start).MoveTo(middle, top - start - length).LineTo(middle, y)
            .Stroke().SetFillColor(PdfColor.Black);
        var millimeter = Points(1);
        SwissQrScissors.Draw(content.Save().Transform(millimeter, 0, 0, millimeter, x + start, top));
        content.Restore();
        SwissQrScissors.Draw(content.Save().Transform(0, -millimeter, millimeter, 0, middle, top - start));
        content.Restore().Restore();
    }

    /// <summary>Saves the graphics state, then sets a solid black line of a width, whatever line the page left set.</summary>
    private PdfContentWriter SaveForLines(double width) => _canvas.Content.Save()
        .SetStrokeColor(PdfColor.Black).SetLineWidth(width).SetLineCap(PdfLineCap.Butt).SetLineJoin(PdfLineJoin.Miter).SetMiterLimit(10).SetDash([]);

    private void Text(string text, double x, double y, double size, bool bold)
    {
        if (text.Length > 0)
        {
            _canvas.DrawText(text, _layout.X + x, _layout.Y + y, _fonts.Style(size, bold));
        }
    }

    private static double Points(double millimeters) => millimeters * 72 / 25.4;
}
