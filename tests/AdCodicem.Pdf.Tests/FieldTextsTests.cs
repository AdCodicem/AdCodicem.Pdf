using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>Which fields hold text a viewer draws, whatever field above them gives it.</summary>
public sealed class FieldTextsTests
{
    [Theory]
    [InlineData("/FT /Tx /V (x)", true)]
    [InlineData("/FT /Tx /V ()", false)]
    [InlineData("/FT /Tx /V null", false)]
    [InlineData("/FT /Tx /V 5", false)]
    [InlineData("/FT /Tx", false)]
    [InlineData("/FT /Ch /V (x)", true)]
    [InlineData("/FT /Ch /V [(x) (y)]", true)]
    [InlineData("/FT /Ch /V []", false)]
    [InlineData("/FT /Btn /V /On", false)]
    [InlineData("/FT /Btn /Ff 65536 /MK << /CA (Send) >>", true)]
    [InlineData("/FT /Btn /Ff 65536 /MK << /CA () >>", false)]
    [InlineData("/FT /Btn /Ff 32768 /MK << /CA (l) >>", false)]
    [InlineData("/FT /Btn /MK << /CA (4) >>", false)]
    [InlineData("/FT /Tx /MK << /CA (Send) >>", false)]
    [InlineData("/FT /Sig /V (x)", false)]
    [InlineData("/V (x)", false)]
    public void A_field_has_text_by_its_type_and_its_value(string field, bool expected) => Has($"<< {field} >>").Should().Be(expected);

    [Fact]
    public void A_long_text_is_a_stream() => Has("<< /FT /Tx /V 5 0 R >>", "<< /Length 1 >>\nstream\nx\nendstream").Should().BeTrue();

    [Theory]
    [InlineData("/Parent 5 0 R", "<< /FT /Tx /V (x) >>", "null", true)]
    [InlineData("/Parent 5 0 R", "<< /V (x) /Parent 6 0 R >>", "<< /FT /Tx >>", true)]
    [InlineData("/FT /Tx /Parent 5 0 R", "<< /Parent 6 0 R >>", "<< /FT /Sig /V (x) >>", true)]
    [InlineData("/V () /Parent 5 0 R", "<< /FT /Tx /V (x) >>", "null", false)]
    [InlineData("/FT /Tx /Parent 5 0 R", "<< /V () /Parent 6 0 R >>", "<< /V (x) >>", false)]
    [InlineData("/MK << /CA (Send) >> /Parent 5 0 R", "<< /Parent 6 0 R >>", "<< /FT /Btn /Ff 65536 >>", true)]
    [InlineData("/Ff 0 /MK << /CA (4) >> /Parent 5 0 R", "<< /FT /Btn /Ff 65536 >>", "null", false)]
    [InlineData("/FT /Tx /Parent 5 0 R", "6 0 R", "<< /V (x) >>", true)]
    [InlineData("/FT /Tx /Parent 5 0 R", "(no field)", "null", false)]
    [InlineData("/FT /Tx /V (x) /Parent 5 0 R", "(no field)", "null", true)]
    [InlineData("/Parent 5 0 R", "<< /FT /Tx /V (x) /Parent 6 0 R >>", "(no field)", true)]
    [InlineData("/FT /Tx /Parent << /V (x) >>", "null", "null", false)]
    [InlineData("/FT /Tx /Parent 5 0 R", "<< /Parent 6 0 R >>", "<< /Parent 5 0 R >>", false)]
    public void A_field_takes_what_it_lacks_from_those_above_it(string widget, string parent, string above, bool expected)
    {
        Has($"<< {widget} >>", parent, above).Should().Be(expected);
        Has($"<< {widget} >>", parent, above, times: 2).Should().Be(expected, "what is known says the same");
    }

    [Fact]
    public void A_chain_of_fields_is_climbed_once_whatever_number_of_widgets_lie_under_it()
    {
        const int Fields = 2_000;
        var source = new Counting((id, source) => Field(id < Fields ? id + 1 : 0, source));
        var texts = new FieldTexts(new ChainEnds());

        for (var id = 1; id <= Fields; id++)
        {
            texts.Has(Field(id, source)).Should().BeTrue();
        }

        source.Reads.Should().BeLessThan(4 * Fields);

        // The top of the chain alone says the type and the value.
        static PdfDictionary Field(int above, Counting source)
        {
            var field = new PdfDictionary();

            if (above == 0)
            {
                field.Set(PdfName.Get("FT"), PdfName.Get("Tx"));
                field.Set(PdfName.Get("V"), new PdfString(new byte[1]));
            }
            else
            {
                field.Set(PdfName.Parent, new PdfReference(new PdfObjectId(above), source));
            }

            return field;
        }
    }

    private static bool Has(string widget, string second = "null", string third = "null", int times = 1)
    {
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 9 9] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
            .WithObject(4, widget)
            .WithObject(5, second)
            .WithObject(6, third);
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
        var texts = new FieldTexts(new ChainEnds());
        var held = (PdfDictionary)document.GetObject(new PdfObjectId(4));
        return Enumerable.Range(0, times).Select(_ => texts.Has(held)).Last();
    }

    private sealed class Counting(Func<int, Counting, PdfObject> read) : IPdfObjectSource
    {
        public int Reads { get; private set; }

        public PdfObject GetObject(PdfObjectId id)
        {
            Reads++;
            return read(id.Number, this);
        }
    }
}
