using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// The bookmarks of a PDF/UA-2 document held to veraPDF's profile of it (#1212): one the library writes to a page breaks the claim,
/// which it then takes out of the metadata, and one that keeps the element it named does not.
/// </summary>
[Collection(VeraPdfCollection.Name)]
public class OutlineVeraPdfRefereeTests(VeraPdfContainer referee, RefereeOutput output)
{
    private const string Names = "/Names << /Dests << /Names [(bare) [4 0 R /Fit] (structured) << /D [4 0 R /Fit] /SD [14 0 R /Fit] >>] >> >>";

    private readonly VeraPdfReferee _veraPdf = new(referee);

    [Theory]
    [InlineData("/A << /S /GoTo /D [4 0 R /Fit] /SD [14 0 R /Fit] >>", true)]
    [InlineData("/Dest (structured)", true)]
    [InlineData("/Dest [4 0 R /Fit]", false)]
    [InlineData("/Dest (bare)", false)]
    public async Task A_bookmark_keeps_the_claim_where_it_names_an_element(string leads, bool held)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var token = TestContext.Current.CancellationToken;
        var name = $"ua2-outline-{(held ? "held" : "broken")}-{(leads.Contains('(') ? "named" : "page")}";
        var file = PdfUA2Document.Build(
            catalog: $"/Outlines 20 0 R {Names}", objects: ["<< /Type /Outlines /First 21 0 R /Last 21 0 R /Count 1 >>", $"<< /Title (Second) /Parent 20 0 R {leads} >>"]);
        var (given, put, edited) = (output.PathOf($"{name}-given.pdf"), output.PathOf($"{name}-put.pdf"), output.PathOf($"{name}-edited.pdf"));
        await File.WriteAllBytesAsync(given, file, token);

        // What the document says of its own bookmark is what the library is to say of one it writes alike.
        (await _veraPdf.FailedUaRulesAsync(given, part: 2)).Keys.Should().BeEquivalentTo(held ? [] : (string[])["8.8-1"]);

        using (var document = new PdfReader().Open(file, cancellationToken: token))
        {
            document.SetOutline(new PdfOutline([document.Outline.Items[0] with { Title = "Edited" }]));
            document.Save(edited, cancellationToken: token).Report.Entries.Should().BeEmpty();
        }

        (await _veraPdf.FailedUaRulesAsync(edited, part: 2)).Keys.Should().BeEquivalentTo(held ? [] : (string[])["8.8-1"]);

        using (var document = new PdfReader().Open(PdfUA2Document.Build(catalog: Names), cancellationToken: token))
        {
            PdfOutlineTarget written = leads.Contains('(') ? PdfOutlineTarget.ToNamedDestination(held ? "structured" : "bare") : PdfOutlineTarget.ToPage((PdfPageIndex)1);
            document.SetOutline(new PdfOutline([new PdfOutlineItem("Second", written)]));
            var claimed = !document.Save(put, cancellationToken: token).Report.Entries.Any(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved);
            claimed.Should().Be(held && leads.Contains('('));
            (await _veraPdf.FailedUaRulesAsync(put, part: 2)).Keys.Should().BeEquivalentTo(claimed ? [] : (string[])["5-1", "8.8-1"], "5-1 is the claim, which was taken out");
        }
    }

    [Theory]
    [InlineData("title")]
    [InlineData("opening")]
    [InlineData("neither")]
    public async Task An_assembly_drops_the_claim_its_own_bookmark_or_opening_breaks(string given)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var token = TestContext.Current.CancellationToken;
        using var document = new PdfReader().Open(PdfUA2Document.Build(), cancellationToken: token);
        var assembler = new PdfAssembler(new PdfAssemblyOptions { OpenAction = given == "opening" ? new PdfOpenAction(new PdfDestination((PdfPageIndex)1)) : null });
        var part = PdfAssemblyPart.FromDocument(document, new PdfAssemblyPartOptions { Title = given == "title" ? "Part" : null });
        var path = output.PathOf($"ua2-assembly-{given}.pdf");
        PdfOperationReport report;

        await using (var stream = File.Create(path))
        {
            report = await assembler.WriteAsync(assembler.Analyze([part], cancellationToken: token), stream, cancellationToken: token);
        }

        report.Entries.Select(entry => entry.Code).Should().Equal(given == "neither" ? [] : [PdfOperationCode.ConformanceClaimRemoved]);
        (await _veraPdf.FailedUaRulesAsync(path, part: 2)).Keys.Should().BeEquivalentTo(given == "neither" ? [] : (string[])["5-1", "8.8-1"], "5-1 is the claim, which was taken out");
    }

    [Fact]
    public async Task A_link_between_parts_made_internal_drops_the_claim_it_breaks()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var token = TestContext.Current.CancellationToken;
        using var first = new PdfReader().Open(
            PdfUA2Document.Build(catalog: "/Outlines 20 0 R", objects: ["<< /Type /Outlines /First 21 0 R /Last 21 0 R /Count 1 >>", "<< /Title (Other) /Parent 20 0 R /A << /S /GoToR /F (b.pdf) /D [1 /Fit] >> >>"]),
            cancellationToken: token);
        using var second = new PdfReader().Open(PdfUA2Document.Build(), cancellationToken: token);
        var assembler = new PdfAssembler();
        var path = output.PathOf("ua2-assembly-link.pdf");
        PdfOperationReport report;

        await using (var stream = File.Create(path))
        {
            var plan = assembler.Analyze(
                [PdfAssemblyPart.FromDocument(first), PdfAssemblyPart.FromDocument(second, new PdfAssemblyPartOptions { Names = ["b.pdf"] })], cancellationToken: token);
            report = await assembler.WriteAsync(plan, stream, cancellationToken: token);
        }

        report.Entries.Select(entry => entry.Code).Should().BeEquivalentTo([PdfOperationCode.LinkMadeInternal, PdfOperationCode.ConformanceClaimRemoved]);
        (await _veraPdf.FailedUaRulesAsync(path, part: 2)).Keys.Should().Contain(["5-1", "8.8-2"]);
    }
}
