using AdCodicem.Pdf.Barcodes;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests.Barcodes;

/// <summary>
/// The codes the builders of the marks add: each is the drawing a caller would write with <see cref="BarcodeCanvasExtensions"/>, on white, so that what
/// <see cref="PerPageDrawingTests"/> holds of a drawing holds of it.
/// </summary>
public sealed class BarcodeMarkTests
{
    private static readonly Code128 Bars = Code128.Create("ABC-1");
    private static readonly Pdf417 Rows = Pdf417.Create("ABC-1", options => options.InColumns(2));
    private static readonly LinearBarcodeStyle OnWhite = LinearBarcodeStyle.CreateBuilder().OnBackground(PdfColor.White).Build();
    private static readonly MatrixBarcodeStyle RowsOnWhite = MatrixBarcodeStyle.CreateBuilder().OnBackground(PdfColor.White).Build();
    private static readonly PdfStamper Stamper = new();

    [Fact]
    public void A_code_of_a_stamp_is_drawn_on_white_and_written_once()
    {
        var height = Rows.HeightForWidth(90);
        Stamped(stamp => stamp.Barcode(Bars, 100, 40)).Should().Equal(Stamped(stamp => stamp.Drawing(100, 40, canvas => canvas.DrawBarcode(Bars, 0, 0, 100, 40, OnWhite))));
        Stamped(stamp => stamp.Barcode(Rows, 90)).Should().Equal(Stamped(stamp => stamp.Drawing(90, height, canvas => canvas.DrawBarcode(Rows, 0, 0, 90, RowsOnWhite))));

        using var document = new PdfReader().Open(Stamped(stamp => stamp.Barcode(Bars, 100, 40)));
        StampedPage.OperatorsOf(StampedPage.Of((PdfDocument)document).Suffix).Should().Contain(" Do ").And.NotContain(" re ");
    }

    [Fact]
    public void Each_page_of_a_stamp_has_the_code_made_for_it()
    {
        Stamped(stamp => stamp.Barcode(page => Code128.Create($"{page.Label}/{page.Count}"), 100, 40))
            .Should().Equal(Stamped(stamp => stamp.Drawing(100, 40, (canvas, page) => canvas.DrawBarcode(Code128.Create($"{page.Label}/{page.Count}"), 0, 0, 100, 40, OnWhite))));
        Stamped(stamp => stamp.Barcode(page => Pdf417.Create(page.Label), 100, 200, style => style.WithoutBackground()))
            .Should().Equal(Stamped(stamp => stamp.Drawing(100, 200, (canvas, page) =>
            {
                var code = Pdf417.Create(page.Label);
                canvas.DrawBarcode(code, 0, (200 - code.HeightForWidth(100)) / 2, 100);
            })));
    }

    [Fact]
    public void A_matrix_code_higher_than_its_place_is_made_to_fit()
    {
        var tall = Pdf417.Create(new string('A', 60), options => options.InColumns(1));
        var width = 100 * 50 / tall.HeightForWidth(100);
        tall.HeightForWidth(100).Should().BeGreaterThan(50);

        Stamped(stamp => stamp.Barcode(_ => tall, 100, 50))
            .Should().Equal(Stamped(stamp => stamp.Drawing(100, 50, (canvas, _) => canvas.DrawBarcode(tall, (100 - width) / 2, 0, width, RowsOnWhite))));
    }

    [Fact]
    public void The_codes_of_an_exhibit_stamp_lie_under_its_lines()
    {
        Exhibited(stamp => stamp.Barcode(Bars, 100, 40)).Should().Equal(Exhibited(stamp => stamp.Drawing(100, 40, (canvas, _) => canvas.DrawBarcode(Bars, 0, 0, 100, 40, OnWhite))));
        Exhibited(stamp => stamp.Barcode(Rows, 90))
            .Should().Equal(Exhibited(stamp => stamp.Drawing(90, Rows.HeightForWidth(90), (canvas, _) => canvas.DrawBarcode(Rows, 0, 0, 90, RowsOnWhite))));
        Exhibited(stamp => stamp.Barcode(page => Code128.Create($"{page.Piece.Number}-{page.PiecePage}"), 100, 40))
            .Should().Equal(Exhibited(stamp => stamp.Drawing(100, 40, (canvas, page) => canvas.DrawBarcode(Code128.Create($"{page.Piece.Number}-{page.PiecePage}"), 0, 0, 100, 40, OnWhite))));
        Exhibited(stamp => stamp.Barcode(_ => Rows, 90, Rows.HeightForWidth(90))).Should().Equal(Exhibited(stamp => stamp.Barcode(Rows, 90)));
    }

    [Fact]
    public void The_codes_of_a_numbering_lie_above_its_number()
    {
        Numbered(numbering => numbering.Barcode(page => Code128.Create(page.Bates), width: 120, height: 24))
            .Should().Equal(Numbered(numbering => numbering.Drawing(120, 24, (canvas, page) => canvas.DrawBarcode(Code128.Create(page.Bates), 0, 0, 120, 24, OnWhite))));
        Numbered(numbering => numbering.Barcode(Bars, 100, 40)).Should().Equal(Numbered(numbering => numbering.Barcode(_ => Bars, 100, 40)));
        Numbered(numbering => numbering.Barcode(Rows, 90)).Should().Equal(Numbered(numbering => numbering.Barcode(_ => Rows, 90, Rows.HeightForWidth(90))));
    }

    [Fact]
    public void A_style_is_kept_and_its_background_too()
    {
        var hidden = LinearBarcodeStyle.CreateBuilder().HideText().OnBackground(PdfColor.White).Build();
        var narrow = MatrixBarcodeStyle.CreateBuilder().NarrowBars(0.1).OnBackground(PdfColor.White).Build();
        var height = Rows.HeightForWidth(90);

        Stamped(stamp => stamp.Barcode(Bars, 100, 40, style => style.HideText())).Should().Equal(Stamped(stamp => stamp.Barcode(Bars, 100, 40, hidden)));
        Stamped(stamp => stamp.Barcode(_ => Bars, 100, 40, style => style.HideText())).Should().Equal(Stamped(stamp => stamp.Barcode(_ => Bars, 100, 40, hidden)));
        Stamped(stamp => stamp.Barcode(Rows, 90, style => style.NarrowBars(0.1))).Should().Equal(Stamped(stamp => stamp.Barcode(Rows, 90, narrow)));
        Exhibited(stamp => stamp.Barcode(Bars, 100, 40, style => style.HideText())).Should().Equal(Exhibited(stamp => stamp.Barcode(_ => Bars, 100, 40, hidden)));
        Exhibited(stamp => stamp.Barcode(_ => Bars, 100, 40, style => style.HideText())).Should().Equal(Exhibited(stamp => stamp.Barcode(_ => Bars, 100, 40, hidden)));
        Exhibited(stamp => stamp.Barcode(Rows, 90, style => style.NarrowBars(0.1))).Should().Equal(Exhibited(stamp => stamp.Barcode(_ => Rows, 90, height, style => style.NarrowBars(0.1))));
        Numbered(stamp => stamp.Barcode(Bars, 100, 40, style => style.HideText())).Should().Equal(Numbered(stamp => stamp.Barcode(_ => Bars, 100, 40, hidden)));
        Numbered(stamp => stamp.Barcode(_ => Bars, 100, 40, style => style.HideText())).Should().Equal(Numbered(stamp => stamp.Barcode(_ => Bars, 100, 40, hidden)));
        Numbered(stamp => stamp.Barcode(Rows, 90, style => style.NarrowBars(0.1))).Should().Equal(Numbered(stamp => stamp.Barcode(_ => Rows, 90, height, style => style.NarrowBars(0.1))));

        var tint = new PdfGrayColor(0.9);
        Stamped(stamp => stamp.Barcode(Bars, 100, 40, style => style.OnBackground(tint)))
            .Should().Equal(Stamped(stamp => stamp.Drawing(100, 40, canvas => canvas.DrawBarcode(Bars, 0, 0, 100, 40, style => style.OnBackground(tint)))));
        Stamped(stamp => stamp.Barcode(Bars, 100, 40, style => style.WithoutBackground()))
            .Should().Equal(Stamped(stamp => stamp.Drawing(100, 40, canvas => canvas.DrawBarcode(Bars, 0, 0, 100, 40))));
    }

    [Fact]
    public void What_no_code_is_drawn_with_is_refused_as_the_mark_is_built()
    {
        var stamp = PdfStamp.CreateBuilder();

        foreach (var (build, name) in new (Action, string)[]
        {
            (() => stamp.Barcode((Code128)null!, 100, 40), "code"),
            (() => stamp.Barcode((Pdf417)null!, 100), "code"),
            (() => stamp.Barcode((Func<PdfMarkPage, LinearBarcode>)null!, 100, 40), "code"),
            (() => stamp.Barcode((Func<PdfMarkPage, MatrixBarcode>)null!, 100, 40), "code"),
            (() => stamp.Barcode(Bars, 100, 40, (Action<LinearBarcodeStyleBuilder>)null!), "style"),
            (() => stamp.Barcode(Rows, 100, (Action<MatrixBarcodeStyleBuilder>)null!), "style"),
            (() => ((PdfStampBuilder)null!).Barcode(Bars, 100, 40), "builder"),
            (() => ((PdfStampBuilder)null!).Barcode(_ => Bars, 100, 40), "builder"),
            (() => ((PdfStampBuilder)null!).Barcode(Rows, 100), "builder"),
            (() => ((PdfStampBuilder)null!).Barcode(_ => Rows, 100, 40), "builder"),
            (() => ((PdfExhibitStampBuilder)null!).Barcode(Bars, 100, 40), "builder"),
            (() => ((PdfExhibitStampBuilder)null!).Barcode(_ => Bars, 100, 40), "builder"),
            (() => ((PdfExhibitStampBuilder)null!).Barcode(Rows, 100), "builder"),
            (() => ((PdfExhibitStampBuilder)null!).Barcode(_ => Rows, 100, 40), "builder"),
            (() => ((PdfBatesNumberingBuilder)null!).Barcode(Bars, 100, 40), "builder"),
            (() => ((PdfBatesNumberingBuilder)null!).Barcode(_ => Bars, 100, 40), "builder"),
            (() => ((PdfBatesNumberingBuilder)null!).Barcode(Rows, 100), "builder"),
            (() => ((PdfBatesNumberingBuilder)null!).Barcode(_ => Rows, 100, 40), "builder"),
        })
        {
            build.Should().Throw<ArgumentNullException>().WithParameterName(name);
        }

        foreach (var size in new[] { 0, -1, 0.0005, double.NaN, double.PositiveInfinity })
        {
            foreach (var (build, name) in new (Action, string)[]
            {
                (() => stamp.Barcode(Bars, size, 40), "width"),
                (() => stamp.Barcode(Bars, 100, size), "height"),
                (() => stamp.Barcode(Rows, size), "width"),
                (() => stamp.Barcode(_ => Bars, size, 40), "width"),
                (() => stamp.Barcode(_ => Bars, 100, size), "height"),
                (() => stamp.Barcode(_ => Rows, size, 40), "width"),
                (() => stamp.Barcode(_ => Rows, 100, size), "height"),
            })
            {
                build.Should().Throw<ArgumentOutOfRangeException>().WithParameterName(name);
            }
        }

        // Wider than the standard of a retail code allows.
        FluentActions.Invoking(() => stamp.Barcode(Ean13.Create("4006381333931"), 300, 60)).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("width");

        // Too narrow for the modules of the code given, which a code of each page's own is not known to be.
        FluentActions.Invoking(() => stamp.Barcode(Bars, 0.01, 40)).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("width");
        FluentActions.Invoking(() => stamp.Barcode(Rows, 0.01)).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("width");
    }

    [Fact]
    public void A_page_whose_code_cannot_be_made_ends_the_save()
    {
        FluentActions.Invoking(() => Stamped(stamp => stamp.Barcode(page => Code128.Create("é" + page.Label), 100, 40))).Should().Throw<ArgumentException>().WithParameterName("text");
        FluentActions.Invoking(() => Stamped(stamp => stamp.Barcode(LinearBarcode (_) => null!, 100, 40))).Should().Throw<InvalidOperationException>().WithMessage("*no code*");
        FluentActions.Invoking(() => Stamped(stamp => stamp.Barcode(MatrixBarcode (_) => null!, 100, 40))).Should().Throw<InvalidOperationException>().WithMessage("*no code*");
    }

    private static byte[] Stamped(Action<PdfStampBuilder> add) => Saved(document =>
    {
        var stamp = PdfStamp.CreateBuilder();
        add(stamp);
        Stamper.Stamp(document, stamp.Build());
    });

    private static byte[] Exhibited(Action<PdfExhibitStampBuilder> add) => Saved(document =>
    {
        var stamp = PdfExhibitStamp.CreateBuilder().Line("Exhibit {piece}").OnEveryPage();
        add(stamp);
        Stamper.Stamp(document, stamp.Build(), [new PdfPiece(PdfExhibitNumber.Create("2.1"), PdfPageSelection.Create(0..2))]);
    });

    private static byte[] Numbered(Action<PdfBatesNumberingBuilder> add) => Saved(document =>
    {
        var numbering = PdfBatesNumbering.CreateBuilder().Prefixed("ABC");
        add(numbering);
        _ = Stamper.Number(document, numbering.Build(), PdfBatesNumber.First);
    });

    private static byte[] Saved(Action<IPdfDocument> mark)
    {
        using var document = new PdfReader().Open(ImposedDocument.Of(2));
        mark(document);
        using var output = new MemoryStream();
        document.Save(output);
        return output.ToArray();
    }
}
