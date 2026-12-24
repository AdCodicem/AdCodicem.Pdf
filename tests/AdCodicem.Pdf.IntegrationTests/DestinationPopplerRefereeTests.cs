using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Destinations whose fit and operands are objects of their own (ISO 32000-1, 7.3.10), held to poppler: it opens them where the
/// library reads that they lead, which pdf.js does not (#1211).
/// </summary>
[Collection(RefereeCollection.Name)]
public class DestinationPopplerRefereeTests(RefereeContainer referee, RefereeOutput output)
{
    [Fact]
    public async Task A_destination_of_indirect_operands_leads_where_poppler_opens_it()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var token = TestContext.Current.CancellationToken;
        string[] destinations = ["[4 0 R 20 0 R 21 0 R 22 0 R 23 0 R]", "[4 0 R 24 0 R 21 0 R]", "[3 0 R 25 0 R 23 0 R 21 0 R 22 0 R 26 0 R]", "[3 0 R 27 0 R]"];
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Outlines 5 0 R /Names << /Dests << /Names [(0) 10 0 R (1) 11 0 R (2) 12 0 R (3) 13 0 R] >> >> >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 595 842] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
            .WithObject(4, "<< /Type /Page /Parent 2 0 R >>")
            .WithObject(5, "<< /Type /Outlines /First 6 0 R /Last 9 0 R /Count 4 >>");

        for (var at = 0; at < destinations.Length; at++)
        {
            var next = at + 1 < destinations.Length ? $"/Next {at + 7} 0 R" : "";
            _ = builder.WithObject(at + 6, $"<< /Title ({at}) /Parent 5 0 R {next} /Dest {at + 10} 0 R >>").WithObject(at + 10, destinations[at]);
        }

        string[] operands = ["/XYZ", "10", "20", "0", "/FitH", "/FitR", "30", "/Fit"];

        for (var at = 0; at < operands.Length; at++)
        {
            _ = builder.WithObject(at + 20, operands[at]);
        }

        var path = output.PathOf("destinations-indirect-operands.pdf");
        await File.WriteAllBytesAsync(path, builder.BuildClassic(rootNumber: 1), token);
        using var document = new PdfReader().Open(path, cancellationToken: token);

        var listed = await new PopplerReferee(referee).DestinationsAsync(path);

        listed.Repairs.Should().BeEmpty();
        listed.Value.Should().BeEquivalentTo("2 [ XYZ 10 20 null ] \"0\"", "2 [ FitH 10 ] \"1\"", "1 [ FitR 0 10 20 30] \"2\"", "1 [ Fit ] \"3\"");
        document.Outline.Items.Select(item => item.Target).Should().Equal(
            PdfOutlineTarget.ToPage(new PdfDestination((PdfPageIndex)1) { Fit = PdfDestinationFit.XYZ, Left = 10, Top = 20, Zoom = 0 }),
            PdfOutlineTarget.ToPage(new PdfDestination((PdfPageIndex)1) { Fit = PdfDestinationFit.FitH, Top = 10 }),
            PdfOutlineTarget.ToPage(new PdfDestination((PdfPageIndex)0) { Fit = PdfDestinationFit.FitR, Left = 0, Bottom = 10, Right = 20, Top = 30 }),
            PdfOutlineTarget.ToPage((PdfPageIndex)0));
    }
}
