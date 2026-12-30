using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Tests;

/// <summary>M08's third slice: what content leaves open, or takes from before it, on each shape the corpus has.</summary>
public class ContentBalanceTests
{
    [Theory]
    [InlineData("", 0, 0, false, 0, 0, false)]
    [InlineData("q 1 0 0 1 0 0 cm Q", 0, 0, false, 0, 0, false)]
    [InlineData("0.24 0 0 -0.24 0 841.92 cm q Q", 0, 0, false, 0, 0, true, "as Chromium and ReportLab open a page")]
    [InlineData("q q Q 1 0 0 1 0 0 cm Q 1 0 0 1 0 0 cm", 0, 0, false, 0, 0, true)]
    [InlineData("q", 0, 1, false, 0, 0, false, "as PDFKit leaves a page")]
    [InlineData("q q Q q", 0, 2, false, 0, 0, false)]
    [InlineData("Q Q q Q Q", 3, 0, false, 0, 0, false)]
    [InlineData("Q q", 1, 1, false, 0, 0, false, "a q does not answer the Q before it")]
    [InlineData("BT (a) Tj", 0, 0, true, 0, 0, false)]
    [InlineData("BT ET BT", 0, 0, true, 0, 0, false)]
    [InlineData("BT ET", 0, 0, false, 0, 0, false)]
    [InlineData("/P BMC /P <<>> BDC EMC", 0, 0, false, 0, 1, false)]
    [InlineData("EMC /P /M BDC EMC EMC", 0, 0, false, 2, 0, false)]
    [InlineData("(q Q cm BT) Tj /q gs % q\n BI /F /Fl ID q\nEI", 0, 0, false, 0, 0, false, "operators alone count")]
    [InlineData("/P MP /P <<>> DP BX EX qq cmx BMX", 0, 0, false, 0, 0, false)]
    public void What_content_leaves_open_is_told(
        string content, int unansweredRestores, int openSaves, bool endsInText, int unansweredMarkEnds, int openMarkedContent, bool transformsOutsideSaves, string because = "")
    {
        (PdfContentBalance.Of(Encoding.Latin1.GetBytes(content), new PdfDiagnostics()) with { IsGuessed = false })
            .Should().Be(new PdfContentBalance(unansweredRestores, openSaves, endsInText, unansweredMarkEnds, openMarkedContent, transformsOutsideSaves), because);
    }

    [Theory]
    [InlineData("/P BMC BT /S BMC /T BMC", 3, 2)]
    [InlineData("/P BMC BT EMC", 0, 0)]
    [InlineData("/P BMC BT /S BMC EMC EMC", 0, 0)]
    [InlineData("BT /S BMC ET", 1, 0)]
    [InlineData("BT /S BMC ET BT /T BMC", 2, 1)]
    [InlineData("BT /P BMC EMC EMC /Q BMC", 1, 1)]
    [InlineData("/P BMC BT EMC /Q BMC", 1, 1)]
    [InlineData("BT /S BMC BT /T BMC", 2, 2, "a text object nests in none, and one begun again is the same")]
    public void Marked_content_open_in_the_text_object_it_ends_in_is_told_apart(string content, int open, int inText, string because = "")
    {
        var balance = PdfContentBalance.Of(Encoding.Latin1.GetBytes(content), new PdfDiagnostics());

        (balance.OpenMarkedContent, balance.OpenMarksInText).Should().Be((open, inText), because);
    }

    /// <summary>Every sequence of operators, cut wherever content may be: what the parts leave open is what the whole does.</summary>
    [Fact]
    public void Parts_read_alone_leave_open_together_what_the_whole_does()
    {
        string[] operators = ["q", "Q", "1 0 0 1 0 0 cm", "BT", "ET", "/P BMC", "EMC", "/P << /BBox [1 2 3 4] >> BDC", "/P << /MCID 0 >> DP"];
        var random = new Random(1338);

        for (var round = 0; round < 50_000; round++)
        {
            var content = Enumerable.Range(0, random.Next(1, 14)).Select(_ => operators[random.Next(operators.Length)]).ToArray();
            var parts = new[] { random.Next(content.Length + 1), random.Next(content.Length + 1) }.Order().ToArray();
            var balances = new[] { content[..parts[0]], content[parts[0]..parts[1]], content[parts[1]..] }.Select(Of).ToArray();

            if (balances[0].EndsInText || balances[0].Then(balances[1]).EndsInText)
            {
                continue;
            }

            balances[0].Then(balances[1]).Then(balances[2]).Should().Be(Of(content), string.Join(' ', content));
        }

        static PdfContentBalance Of(string[] content) => PdfContentBalance.Of(Encoding.Latin1.GetBytes(string.Join('\n', content)), new PdfDiagnostics());
    }

    [Fact]
    public void An_image_whose_end_was_guessed_is_told()
    {
        PdfContentBalance.Of("BI /F /Fl ID a EI"u8.ToArray(), new PdfDiagnostics()).Then(PdfContentBalance.Of("q"u8.ToArray(), new PdfDiagnostics())).IsGuessed.Should().BeTrue();
        PdfContentBalance.Of("BI /W 1 /H 1 /BPC 8 /CS /G ID a EI"u8.ToArray(), new PdfDiagnostics()).IsGuessed.Should().BeFalse();
    }

    [Theory]
    [InlineData("/Artifact << /Type /Pagination /BBox [1 2 3 4] >> BDC EMC", true)]
    [InlineData("/Artifact << /BBox [1.5 -2 .3 4] >> DP", true)]
    [InlineData("/Artifact << /#42B#6Fx [1 2 3 4] >> BDC", true)]
    [InlineData("/Artifact << /#42#42#6f#78 [1 2 3 4] >> BDC", true)]
    [InlineData("/Artifact << /BBox /None /BBox [1 2 3 4] >> BDC", true)]
    [InlineData("/Artifact << /A /BBox /BBox [1 2 3 4] >> BDC", true)]
    [InlineData("/Artifact << /A << /B [1] >> /BBox [1 2 3 4] >> BDC", true)]
    [InlineData("/Artifact << /BBox [1 2 3 4] >> BDC /P << /MCID 0 >> BDC", true, "one is enough")]
    [InlineData("/P << /MCID 0 >> BDC /Artifact << /BBox [1 2 3 4] >> BDC", true)]
    [InlineData("/Artifact /BBox BDC", false)]
    [InlineData("/Artifact << /BBox 5 >> BDC", false)]
    [InlineData("/Artifact << /BBox [1 2 3] >> BDC", false)]
    [InlineData("/Artifact << /BBox [1 2 3 4 5] >> BDC", false)]
    [InlineData("/Artifact << /BBox [1 2 3 /A] >> BDC", false)]
    [InlineData("/Artifact << /A << /BBox [1 2 3 4] >> >> BDC", false, "it is another dictionary's")]
    [InlineData("/Artifact << /A [/BBox [1 2 3 4]] >> BDC", false)]
    [InlineData("/Artifact << /A (/BBox [1 2 3 4]) >> BDC", false)]
    [InlineData("/Artifact << /BBoxes [1 2 3 4] /B#23Box [1 2 3 4] /ABBoxABBoxABBox [1 2 3 4] >> BDC", false)]
    [InlineData("<< /BBox [1 2 3 4] >> /Artifact BDC", false, "the property list comes last")]
    [InlineData("/Artifact << /BBox [1 2 3 4] >> XX /Artifact << /BBox [1 2 3 4] >> BMC", false, "neither takes a property list")]
    [InlineData("BDC DP /Artifact << /BBox [1 2", false)]
    public void A_bounding_box_a_property_list_gives_in_place_is_told(string content, bool expected, string because = "") =>
        PdfContentBalance.Of(Encoding.Latin1.GetBytes(content), new PdfDiagnostics()).HoldsBox.Should().Be(expected, because);

    [Fact]
    public void What_reading_the_content_meets_is_reported()
    {
        var diagnostics = new PdfDiagnostics();

        _ = PdfContentBalance.Of("BI /F /Fl ID a EI"u8.ToArray(), diagnostics);

        diagnostics.Should().ContainSingle().Which.Code.Should().Be(PdfDiagnosticCode.ContentInlineImageEndGuessed);
    }
}
