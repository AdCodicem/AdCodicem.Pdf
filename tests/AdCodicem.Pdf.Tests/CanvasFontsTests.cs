using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Tests;

/// <summary>The fonts a canvas gives a drawing to measure with (<see cref="IPdfCanvas.Fonts"/>): those it draws with, whatever it is a canvas of.</summary>
public sealed class CanvasFontsTests
{
    [Fact]
    public void A_new_document_s_canvases_give_its_fonts_even_once_finished()
    {
        var fonts = new PdfFontRegistry();
        using var output = new MemoryStream();
        using var document = new PdfGenerator(fonts: fonts).Begin(output);
        IPdfFontRegistry? ofForm = null;
        _ = document.AddForm(new PdfRectangle(0, 0, 10, 10), canvas => ofForm = canvas.Fonts);
        var page = document.AddPage(PdfPageSize.A4);
        page.Fonts.Should().BeSameAs(fonts);
        ofForm.Should().BeSameAs(fonts);
        document.Finish();

        page.Fonts.Should().BeSameAs(fonts);
    }

    [Fact]
    public void A_drawing_on_a_page_and_one_in_a_stamp_are_given_the_fonts_of_the_stamper()
    {
        var fonts = new PdfFontRegistry();
        var stamper = new PdfStamper(fonts);
        using var document = new PdfReader().Open(ImposedDocument.Of(1));
        var given = new List<IPdfFontRegistry>();
        stamper.Draw(document, (PdfPageIndex)0, canvas => given.Add(canvas.Fonts));
        stamper.Stamp(document, PdfStamp.CreateBuilder().Drawing(1, 1, canvas => given.Add(canvas.Fonts)).Build());

        OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written.Dispose();

        given.Should().HaveCount(2).And.OnlyContain(registry => ReferenceEquals(registry, fonts));
    }
}
