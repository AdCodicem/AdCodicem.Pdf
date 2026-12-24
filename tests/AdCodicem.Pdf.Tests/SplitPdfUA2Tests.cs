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
        var (part, report) = Last(PdfUA2Document.Build());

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
        var (part, report) = Last(PdfUA2Document.Build(tagged: false));

        using (part)
        {
            Made(part).Should().BeOfType<PdfArray>();
            Claims(part).Should().BeFalse();
            report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved)
                .Which.Message.Should().Contain("PDF/UA-2").And.Contain("a link of another part leads to page 1 of the document, on which no structure element a destination can name has content");
        }
    }

    [Theory]
    [InlineData("14 0 R 15 0 R", "2-3", "14", "an element that begins on the page is taken, the first of them")]
    [InlineData("12 0 R 14 0 R", "2-3", "14", "an element that begins on the page before is passed over")]
    [InlineData("12 0 R 14 0 R", "1-2", "14", "the page before may be the document's first")]
    [InlineData("12 0 R 14 0 R", "3", "12", "it begins on the page in a part without the page before")]
    [InlineData("12 0 R", "2-3", "12", "one that begins on the page before is better than none")]
    [InlineData("<< /S /P /P 11 0 R /Pg 4 0 R /K 0 >>", "2-3", "11", "an element written in its parent leaves its place to it")]
    public void The_element_a_destination_names_begins_on_its_page_where_one_does(string kids, string pages, string named, string because)
    {
        // Each element's title is its number; the link leads to page 4 0, where all have content, 12 on 8 0 before it as well.
        const string Packet = "<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"><rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\"><rdf:Description rdf:about=\"\" xmlns:pdfuaid=\"http://www.aiim.org/pdfua/ns/id/\" pdfuaid:part=\"2\"/></rdf:RDF></x:xmpmeta>";
        var linksLast = pages == "1-2";
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /MarkInfo << /Marked true >> /Metadata 9 0 R /StructTreeRoot 10 0 R >>")
            .WithObject(2, $"<< /Type /Pages /Kids [{(linksLast ? "8 0 R 4 0 R 3 0 R" : "3 0 R 8 0 R 4 0 R")}] /Count 3 /MediaBox [0 0 100 100] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Annots [7 0 R] >>")
            .WithObject(4, "<< /Type /Page /Parent 2 0 R >>")
            .WithObject(7, "<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest [4 0 R /Fit] >>")
            .WithObject(8, "<< /Type /Page /Parent 2 0 R >>")
            .WithObject(9, $"<< /Type /Metadata /Subtype /XML /Length {Packet.Length} >>\nstream\n{Packet}\nendstream")
            .WithObject(10, "<< /Type /StructTreeRoot /K 11 0 R >>")
            .WithObject(11, $"<< /S /Document /T (11) /P 10 0 R /K [{kids}] >>")
            .WithObject(12, "<< /S /P /T (12) /P 11 0 R /K [<< /Type /MCR /Pg 8 0 R /MCID 0 >> << /Type /MCR /Pg 4 0 R /MCID 1 >>] >>")
            .WithObject(14, "<< /S /P /T (14) /P 11 0 R /Pg 4 0 R /K 2 >>")
            .WithObject(15, "<< /S /P /T (15) /P 11 0 R /Pg 4 0 R /K 3 >>")
            .BuildClassic(rootNumber: 1);

        var (part, _) = Last(file, split => split.SplitByRanges(linksLast ? "3" : "1", pages));

        using (part)
        {
            var element = Made(part, linksLast ? "page-2" : "page-3").Should().BeOfType<PdfDictionary>().Which.GetArray(PdfName.Get("SD"))![0].AsDictionary()!;
            ((PdfString)element.Get(PdfName.Get("T"))!).ToText().Should().Be(named, because);
        }
    }

    [Fact]
    public void A_document_that_claims_another_standard_is_given_a_page_destination_alone()
    {
        var file = Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(PdfUA2Document.Build()).Replace("<pdfuaid:part>2<", "<pdfuaid:part>3<", StringComparison.Ordinal));

        var (part, _) = Last(file);

        using (part)
        {
            Made(part).Should().BeOfType<PdfArray>();
        }
    }

    /// <summary>Splits <paramref name="file"/>, a page at a time unless told otherwise, and gives its last part.</summary>
    private static (PdfDocument Part, PdfOperationReport Report) Last(byte[] file, Action<PdfSplitOptionsBuilder>? configure = null)
    {
        using var document = new PdfReader().Open(file);
        var splitter = new PdfSplitter(configure ?? (split => split.SplitByPageCount(1)));
        var written = new List<MemoryStream>();
        var result = splitter.Write(splitter.Analyze(document), PdfSplitOutput.To(_ =>
        {
            written.Add(new MemoryStream());
            return written[^1];
        }));
        return (new PdfReader().Open(written[^1].ToArray()), result.Parts[^1].Report);
    }

    /// <summary>Gives the value of the one named destination of <paramref name="part"/>.</summary>
    private static PdfObject Made(PdfDocument part, string name = "page-2")
    {
        var names = part.Catalog!.GetDictionary(PdfName.Names)!.GetDictionary(PdfName.Dests)!.GetArray(PdfName.Names)!;
        names.Count.Should().Be(2);
        ((PdfString)names[0]).ToText().Should().Be(name);
        return names[1];
    }

    private static bool Claims(PdfDocument part) =>
        Encoding.UTF8.GetString(((PdfStream)part.Catalog!.Get(PdfName.Metadata)!).Decode().Span).Contains("<pdfuaid:part>2<", StringComparison.Ordinal);
}
