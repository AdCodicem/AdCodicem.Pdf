using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06's base part and deduplication switch (#1037): <see cref="PdfAssemblyOptions.BasePart"/> names the part whose catalog
/// leads where one part's entry stands alone, whatever its place, and <see cref="PdfAssemblyOptions.Deduplicate"/> turns off
/// the sharing of equal resources.
/// </summary>
public class BasePartTests
{
    private static readonly PdfName Title = PdfName.Get("Title");
    private static readonly PdfName OpenAction = PdfName.Get("OpenAction");
    private static readonly PdfName OutputConditionIdentifier = PdfName.Get("OutputConditionIdentifier");

    /// <summary>Options that keep what the base gives: no page mode nor viewer preferences of the assembly's own.</summary>
    private static readonly PdfAssemblyOptions Kept = new() { PageMode = null, ViewerPreferences = null };

    [Fact]
    public void A_later_base_gives_the_entries_one_part_alone_gives()
    {
        var first = First();
        var second = Second();

        var (report, merged) = Assemble(Kept with { BasePart = 1 }, first, second);

        using (merged)
        {
            merged.Info!.GetText(Title).Should().Be("Base part");
            merged.Catalog!.GetText(PdfName.Lang).Should().Be("en-US");
            merged.Catalog!.GetDictionary(PdfName.Get("ViewerPreferences")).Should().BeNull("the base gives none");
            merged.Catalog!.ContainsKey(PdfName.Get("AA")).Should().BeFalse("the first part's document actions are not the base's");
            merged.OpenAction.Should().BeEquivalentTo(new PdfOpenAction(new PdfDestination((PdfPageIndex)1) { Fit = PdfDestinationFit.FitH, Top = 500 }));
            report.Entries.Select(entry => (entry.Code, entry.Part)).Should().Contain(
            [
                (PdfOperationCode.CatalogEntryDropped, 0),
                (PdfOperationCode.DocumentActionDropped, 0),
            ]);
        }
    }

    [Fact]
    public void The_first_part_is_the_base_by_default()
    {
        var (report, merged) = Assemble(Kept, First(), Second());

        using (merged)
        {
            merged.Info!.GetText(Title).Should().Be("Part zero");
            merged.Catalog!.GetText(PdfName.Lang).Should().Be("fr-FR");
            merged.OpenAction!.Destination!.Page.Should().Be((PdfPageIndex)0);
            report.Entries.Should().Contain(entry => entry.Code == PdfOperationCode.CatalogEntryDropped && entry.Part == 1);
        }
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public void The_base_decides_the_cross_reference_format_and_whether_a_raise_of_the_version_is_reported(int basePart, bool stream)
    {
        var (report, merged) = Assemble(Kept with { BasePart = basePart }, out var bytes, First(), Second());

        using (merged)
        {
            Encoding.Latin1.GetString(bytes).Contains("/Type /XRef", StringComparison.Ordinal).Should().Be(stream);
            merged.Version.Should().Be(PdfVersion.Pdf17, "the highest version a part needs is written whatever the base");
            report.Diagnostics.Any(diagnostic => diagnostic.Diagnostic.Code == PdfDiagnosticCode.WriteVersionRaised).Should().Be(!stream, "a raise is from the base's version");
        }
    }

    [Fact]
    public void A_base_given_as_a_stream_is_read_once_more_for_what_its_file_decides()
    {
        var bytes = SecondBytes();
        using var first = First();
        var parts = new[] { PdfAssemblyPart.FromDocument(first), PdfAssemblyPart.FromStream(() => new MemoryStream(bytes)) };
        var assembler = new PdfAssembler(Kept with { BasePart = 1 });
        var plan = assembler.Analyze(parts, cancellationToken: TestContext.Current.CancellationToken);
        using var output = new MemoryStream();

        _ = assembler.Write(plan, output, cancellationToken: TestContext.Current.CancellationToken);

        using var merged = new PdfReader().Open(output.ToArray(), cancellationToken: TestContext.Current.CancellationToken);
        merged.Info!.GetText(Title).Should().Be("Base part");
        Encoding.Latin1.GetString(output.ToArray()).Should().Contain("/Type /XRef");
    }

    [Theory]
    [InlineData(1, "sRGB", 0)]
    [InlineData(0, "CGATS", 1)]
    public void The_base_s_output_intent_is_kept_and_another_part_s_reported_whatever_its_place(int basePart, string kept, int conflicting)
    {
        using var first = Intents("<< /S /GTS_PDFA1 /OutputConditionIdentifier (CGATS) >> << /S /GTS_PDFX /OutputConditionIdentifier (FOGRA39) >>");
        using var second = Intents("<< /S /GTS_PDFA1 /OutputConditionIdentifier (sRGB) >>");

        var (report, merged) = Assemble(Kept with { BasePart = basePart }, first, second);

        using (merged)
        {
            var intents = merged.Catalog!.GetArray(PdfName.OutputIntents)!;
            intents.Select((_, i) => ((PdfDictionary)intents.Resolved(i)!).GetText(OutputConditionIdentifier))
                .Should().BeEquivalentTo([kept, "FOGRA39"], "an intent of a subtype the base gives none of is kept from the part that gives it");
            report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.OutputIntentConflict).Which.Part.Should().Be(conflicting);
        }
    }

    [Fact]
    public void A_part_before_the_base_with_the_base_s_intent_is_left_out_silently()
    {
        using var first = Intents("<< /S /GTS_PDFA1 /OutputConditionIdentifier (sRGB) >>");
        using var second = Intents("<< /S /GTS_PDFA1 /OutputConditionIdentifier (sRGB) >>");

        var (report, merged) = Assemble(Kept with { BasePart = 1 }, first, second);

        using (merged)
        {
            merged.Catalog!.GetArray(PdfName.OutputIntents)!.Count.Should().Be(1);
            report.Entries.Should().NotContain(entry => entry.Code == PdfOperationCode.OutputIntentConflict);
        }
    }

    [Theory]
    [InlineData(1, "The PDF/A-2b claim was removed: part 0 claims none.", 0)]
    [InlineData(0, null, null)]
    public void A_later_base_s_claims_are_held_to_the_parts_before_it(int basePart, string? removed, int? part)
    {
        using var first = Claiming(null);
        using var second = Claiming("pdfaid:part=\"2\" pdfaid:conformance=\"B\"");

        var (report, merged) = Assemble(Kept with { BasePart = basePart }, first, second);

        using (merged)
        {
            var entries = report.Entries.Where(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved).Select(entry => (entry.Message, entry.Part));
            entries.Should().BeEquivalentTo(removed is null ? [] : new[] { (removed, part) });
        }
    }

    [Fact]
    public void A_later_base_that_claims_nothing_reads_no_part_s_claims()
    {
        using var first = Claiming("pdfaid:part=\"2\" pdfaid:conformance=\"B\"");
        using var second = Claiming(null);
        using var third = Claiming("pdfaid:part=\"1\" pdfaid:conformance=\"A\"");

        var (report, merged) = Assemble(Kept with { BasePart = 1 }, first, second, third);

        using (merged)
        {
            report.Entries.Should().NotContain(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved);
            merged.Catalog!.ContainsKey(PdfName.Metadata).Should().BeFalse("the base has no metadata");
        }
    }

    [Fact]
    public void A_later_base_s_claim_holds_where_every_part_makes_it()
    {
        const string Claims = "pdfaid:part=\"2\" pdfaid:conformance=\"B\"";
        using var first = Claiming(Claims);
        using var second = Claiming(Claims);
        using var third = Claiming(Claims);

        var (report, merged) = Assemble(Kept with { BasePart = 1 }, first, second, third);

        using (merged)
        {
            report.Entries.Should().NotContain(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved);
            merged.Catalog!.ContainsKey(PdfName.Metadata).Should().BeTrue();
        }
    }

    [Fact]
    public void A_base_past_the_last_part_is_refused_before_anything_is_written()
    {
        var assembler = new PdfAssembler(new PdfAssemblyOptions { BasePart = 2 });
        using var first = First();
        using var second = Second();
        var plan = assembler.Analyze([PdfAssemblyPart.FromDocument(first), PdfAssemblyPart.FromDocument(second)], cancellationToken: TestContext.Current.CancellationToken);
        using var output = new MemoryStream();

        var write = () => assembler.Write(plan, output, cancellationToken: TestContext.Current.CancellationToken);

        write.Should().Throw<ArgumentOutOfRangeException>().WithParameterName("plan").WithMessage(
            "PdfAssemblyOptions.BasePart is part 2, counted from 0, and the plan has 2 parts: name a part the plan has.*");
        output.Length.Should().Be(0);
        FluentActions.Invoking(() => new PdfAssemblyOptions { BasePart = -1 }).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("BasePart");
        new PdfAssemblyOptions { BasePart = 1 }.BasePart.Should().Be(1);
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 2)]
    public void Equal_resources_are_written_once_unless_deduplication_is_off(bool deduplicate, int copies)
    {
        var (_, merged) = Assemble(Kept with { Deduplicate = deduplicate }, out var bytes, Drawing(), Drawing());

        using (merged)
        {
            Count(bytes, "shared-drawing-5c1e").Should().Be(copies);
            new PdfAssemblyOptions().Deduplicate.Should().BeTrue();
        }
    }

    [Theory]
    [InlineData(true, null)]
    [InlineData(false, "The PDF/A-2b claim was removed: the output intents name two profiles.")]
    public void Two_intents_naming_one_profile_name_two_once_deduplication_is_off_and_the_PDF_A_claim_falls(bool deduplicate, string? removed)
    {
        using var first = ClaimingWithIntent("GTS_PDFA1");
        using var second = ClaimingWithIntent("GTS_PDFX");

        var (report, merged) = Assemble(Kept with { Deduplicate = deduplicate }, first, second);

        using (merged)
        {
            var intents = merged.Catalog!.GetArray(PdfName.OutputIntents)!;
            var profiles = intents.Select(intent => ((PdfReference)intent.Resolve().AsDictionary()!.GetRaw(PdfName.Get("DestOutputProfile"))!).Id).Distinct();
            profiles.Should().HaveCount(deduplicate ? 1 : 2);
            report.Entries.Where(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved).Select(entry => (entry.Message, entry.Part))
                .Should().BeEquivalentTo(removed is null ? [] : new[] { (removed, (int?)1) });
            report.Entries.Should().NotContain(entry => entry.Code == PdfOperationCode.OutputIntentConflict, "the intents are of two subtypes");
        }
    }

    private static int Count(byte[] bytes, string text)
    {
        var span = bytes.AsSpan();
        var needle = Encoding.ASCII.GetBytes(text);
        var count = 0;

        for (var at = span.IndexOf(needle); at >= 0; at = span.IndexOf(needle))
        {
            count++;
            span = span[(at + needle.Length)..];
        }

        return count;
    }

    /// <summary>
    /// A document of one page, PDF 1.4 in a classic table, that gives every entry a base alone carries: its title, its
    /// language, viewer preferences, document actions and an open action.
    /// </summary>
    private static PdfDocument First() => new PdfReader().Open(new TestPdfBuilder()
        .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Lang (fr-FR) /ViewerPreferences << /HideToolbar true >> /AA << /WC 5 0 R >> /OpenAction [3 0 R /Fit] >>")
        .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] >>")
        .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
        .WithObject(4, "<< /Title (Part zero) >>")
        .WithObject(5, "<< /S /JavaScript /JS (1) >>")
        .BuildClassic(rootNumber: 1, trailerEntries: "/Info 4 0 R", version: "1.4"));

    /// <summary>A document of one page, PDF 1.5 declaring 1.7, in a cross-reference stream, with its own title, language and open action.</summary>
    private static PdfDocument Second() => new PdfReader().Open(SecondBytes());

    private static byte[] SecondBytes() => new TestPdfBuilder()
        .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Version /1.7 /Lang (en-US) /OpenAction [3 0 R /FitH 500] >>")
        .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] >>")
        .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
        .WithObject(4, "<< /Title (Base part) >>")
        .BuildWithXRefStream(rootNumber: 1, trailerEntries: "/Info 4 0 R");

    private static PdfDocument Intents(string intents) => new PdfReader().Open(new TestPdfBuilder()
        .WithObject(1, $"<< /Type /Catalog /Pages 2 0 R /OutputIntents [{intents}] >>")
        .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] >>")
        .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
        .BuildClassic(rootNumber: 1));

    /// <summary>A document of one page whose packet makes <paramref name="claims"/>, or that has no metadata.</summary>
    private static PdfDocument Claiming(string? claims)
    {
        var builder = new TestPdfBuilder()
            .WithObject(1, $"<< /Type /Catalog /Pages 2 0 R {(claims is null ? string.Empty : "/Metadata 4 0 R")} >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>");

        if (claims is not null)
        {
            builder.Stream(4, "/Type /Metadata /Subtype /XML", Encoding.UTF8.GetBytes($"""
                <?xpacket begin="" id="W5M0MpCehiHzreSzNTczkc9d"?>
                <x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
                <rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/" {claims}/>
                </rdf:RDF></x:xmpmeta>
                <?xpacket end="w"?>
                """));
        }

        return new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
    }

    /// <summary>A document of one page that draws a form XObject every such document holds alike.</summary>
    /// <summary>A PDF/A-2b document of one page whose one intent, of <paramref name="subtype"/>, names a profile both share.</summary>
    private static PdfDocument ClaimingWithIntent(string subtype) => new PdfReader().Open(new TestPdfBuilder()
        .WithObject(1, $"<< /Type /Catalog /Pages 2 0 R /Metadata 4 0 R /OutputIntents [<< /Type /OutputIntent /S /{subtype} /OutputConditionIdentifier (sRGB) /DestOutputProfile 5 0 R >>] >>")
        .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] >>")
        .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
        .Stream(4, "/Type /Metadata /Subtype /XML", Encoding.UTF8.GetBytes("""
            <?xpacket begin="" id="W5M0MpCehiHzreSzNTczkc9d"?>
            <x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
            <rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/" pdfaid:part="2" pdfaid:conformance="B"/>
            </rdf:RDF></x:xmpmeta>
            <?xpacket end="w"?>
            """))
        .Stream(5, "/N 3", Encoding.ASCII.GetBytes("one-shared-profile"))
        .BuildClassic(rootNumber: 1));

    private static PdfDocument Drawing() => new PdfReader().Open(new TestPdfBuilder()
        .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
        .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] >>")
        .WithObject(3, "<< /Type /Page /Parent 2 0 R /Resources << /XObject << /X 4 0 R >> >> /Contents 5 0 R >>")
        .Stream(4, "/Type /XObject /Subtype /Form /BBox [0 0 10 10]", "% shared-drawing-5c1e\n0 0 10 10 re f")
        .Stream(5, string.Empty, "/X Do")
        .BuildClassic(rootNumber: 1));

    private static (PdfOperationReport Report, PdfDocument Merged) Assemble(PdfAssemblyOptions options, params PdfDocument[] documents) =>
        Assemble(options, out _, documents);

    private static (PdfOperationReport Report, PdfDocument Merged) Assemble(PdfAssemblyOptions options, out byte[] bytes, params PdfDocument[] documents)
    {
        var assembler = new PdfAssembler(options);
        var plan = assembler.Analyze([.. documents.Select(document => PdfAssemblyPart.FromDocument(document))], cancellationToken: TestContext.Current.CancellationToken);
        using var output = new MemoryStream();
        var report = assembler.Write(plan, output, cancellationToken: TestContext.Current.CancellationToken);
        bytes = output.ToArray();

        foreach (var document in documents)
        {
            document.Dispose();
        }

        return (report, new PdfReader().Open(bytes, cancellationToken: TestContext.Current.CancellationToken));
    }
}
