using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Metadata;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The destination a split makes in one part for the links of the others, where the document claims PDF/UA-2, which asks that a
/// destination name a structure element (#1161).
/// </summary>
public class SplitPdfUA2Tests
{
    private static readonly PdfName S = PdfName.Get("S");

    [Fact]
    public void A_destination_made_for_another_part_names_the_first_element_of_its_page_as_well()
    {
        var (part, report) = Second(PdfUA2Document.Build());

        using (part)
        {
            var made = Made(part).Should().BeOfType<PdfDictionary>().Which;
            made.GetArray(PdfName.Get("D"))![0].Should().BeOfType<PdfReference>().Which.Id.Should().Be(part.Pages[(PdfPageIndex)0].Id!.Value);
            var structured = made.GetArray(PdfName.Get("SD"))!;
            structured[0].AsDictionary()!.GetName(S)!.Value.Should().Be("Figure");
            structured[1].Should().Be(PdfName.Get("Fit"));
            Claims(part).Should().BeTrue();
            report.Entries.Should().NotContain(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved);
        }
    }

    [Fact]
    public void A_claim_falls_and_is_reported_where_no_element_has_content_on_the_page()
    {
        var (part, report) = Second(PdfUA2Document.Build(tagged: false));

        using (part)
        {
            Made(part).Should().BeOfType<PdfArray>();
            Claims(part).Should().BeFalse();
            report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved)
                .Which.Message.Should().Contain("PDF/UA-2").And.Contain("a link of another part leads to page 1 of the document, which no structure element has content on");
        }
    }

    [Fact]
    public void A_document_that_claims_another_standard_is_given_a_page_destination_alone()
    {
        var file = Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(PdfUA2Document.Build()).Replace("<pdfuaid:part>2<", "<pdfuaid:part>3<", StringComparison.Ordinal));

        var (part, _) = Second(file);

        using (part)
        {
            Made(part).Should().BeOfType<PdfArray>();
        }
    }

    /// <summary>Splits <paramref name="file"/> a page at a time, and gives its second part.</summary>
    private static (PdfDocument Part, PdfOperationReport Report) Second(byte[] file)
    {
        using var document = new PdfReader().Open(file);
        var splitter = new PdfSplitter();
        var written = new List<MemoryStream>();
        var result = splitter.Write(splitter.Analyze(document), PdfSplitOutput.To(_ =>
        {
            written.Add(new MemoryStream());
            return written[^1];
        }));
        return (new PdfReader().Open(written[1].ToArray()), result.Parts[1].Report);
    }

    /// <summary>Gives the value of the one named destination of <paramref name="part"/>.</summary>
    private static PdfObject Made(PdfDocument part)
    {
        var names = part.Catalog!.GetDictionary(PdfName.Names)!.GetDictionary(PdfName.Dests)!.GetArray(PdfName.Names)!;
        names.Count.Should().Be(2);
        ((PdfString)names[0]).ToText().Should().Be("page-2");
        return names[1];
    }

    private static bool Claims(PdfDocument part) =>
        Encoding.UTF8.GetString(((PdfStream)part.Catalog!.Get(PdfName.Metadata)!).Decode().Span).Contains("<pdfuaid:part>2<", StringComparison.Ordinal);
}
