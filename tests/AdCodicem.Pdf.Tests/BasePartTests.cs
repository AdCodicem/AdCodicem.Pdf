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
    private static readonly PdfName Preferences = PdfName.Get("ViewerPreferences");
    private static readonly PdfName PrintPageRange = PdfName.Get("PrintPageRange");

    /// <summary>The start of a PDF/A intent, then its condition identifier and one of the ends below (<see cref="Profiled"/>).</summary>
    private const string Intent = "<< /S /GTS_PDFA1 /OutputConditionIdentifier ";
    private const string OfP = " /DestOutputProfile 4 0 R >> ";
    private const string OfQ = " /DestOutputProfile 5 0 R >> ";
    private const string Bare = " >> ";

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
    public void A_later_base_that_claims_nothing_has_no_claim_removed()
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
        var alone = assembler.Analyze([PdfAssemblyPart.FromDocument(first)], cancellationToken: TestContext.Current.CancellationToken);
        FluentActions.Invoking(() => new PdfAssembler(new PdfAssemblyOptions { BasePart = 1 }).Write(alone, output, cancellationToken: TestContext.Current.CancellationToken))
            .Should().Throw<ArgumentOutOfRangeException>().WithMessage("*the plan has 1 part: name a part the plan has.*");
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

    [Fact]
    public void A_base_that_is_a_later_part_of_a_document_given_in_pieces_carries_its_open_action_unreported()
    {
        using var whole = new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /OpenAction [4 0 R /Fit] >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 100 100] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
            .WithObject(4, "<< /Type /Page /Parent 2 0 R >>")
            .BuildClassic(rootNumber: 1));
        using var other = First();
        var assembler = new PdfAssembler(Kept with { BasePart = 2 });
        var token = TestContext.Current.CancellationToken;
        var plan = assembler.Analyze(
            [
                PdfAssemblyPart.FromDocument(whole, new PdfAssemblyPartOptions { Pages = [PdfPageRange.Of((PdfPageIndex)0)] }),
                PdfAssemblyPart.FromDocument(other),
                PdfAssemblyPart.FromDocument(whole, new PdfAssemblyPartOptions { Pages = [PdfPageRange.Of((PdfPageIndex)1)] }),
            ],
            cancellationToken: token);
        using var output = new MemoryStream();

        var report = assembler.Write(plan, output, cancellationToken: token);

        using var merged = new PdfReader().Open(output.ToArray());
        merged.OpenAction!.Destination!.Page.Should().Be((PdfPageIndex)2, "the base's document opens at its second page, the third written");
        report.Entries.Where(entry => entry.Message.Contains("/OpenAction", StringComparison.Ordinal)).Select(entry => entry.Part)
            .Should().Equal([1], "the base's document carries its own action, and only the other document's is left out");
    }

    [Theory]
    [InlineData("xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx", "xxxxxxxxxxxxxxx")]
    [InlineData("xxxxxxxxxxxxxxxx", "xxxxxxxxxxxxxxx")]
    [InlineData("xxxxxxxxxxxxxx\U0001F600xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx", "xxxxxxxxxxxxxx")]
    public void A_conformance_level_past_any_PDF_A_defines_is_kept_to_its_first_characters(string past, string quoted)
    {
        using var first = Claiming($"pdfaid:part=\"2\" pdfaid:conformance=\"B{past}\"");
        using var second = Claiming($"pdfaid:part=\"2\" pdfaid:conformance=\"B{new string('x', 15)}\"");
        using var third = Claiming("pdfaid:part=\"2\" pdfaid:conformance=\"B\"");

        var (report, merged) = Assemble(Kept with { BasePart = 2 }, first, second, third);

        using (merged)
        {
            report.Entries.Where(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved).Select(entry => entry.Message)
                .Should().Equal([$"The PDF/A-2b claim was removed: part 0 claims PDF/A-2b{quoted}."], "half a character is never kept");
        }
    }

    [Theory]
    [InlineData("<< /S /GTS_PDFA1 /OutputConditionIdentifier (CGATS) >>", "<< /S /GTS_PDFA1 /OutputConditionIdentifier (CGATS) >>", "<< /S /GTS_PDFA1 /OutputConditionIdentifier (CGATS) >>", 1)]
    [InlineData("<< /S /GTS_PDFA1 /OutputConditionIdentifier (A) >>", "<< /S /GTS_PDFA1 /OutputConditionIdentifier (B) >>", "<< /S /GTS_PDFA1 /OutputConditionIdentifier (C) >>", 2)]
    [InlineData("<< /S /GTS_PDFA1 /OutputConditionIdentifier (sRGB) >>", "<< /S /GTS_PDFA1 /OutputConditionIdentifier (B) >>", "<< /S /GTS_PDFA1 /OutputConditionIdentifier (C) >>", 1)]
    [InlineData("<< /S /GTS_PDFA1 /OutputConditionIdentifier (sRGB) >>", "<< /S /GTS_PDFA1 /OutputConditionIdentifier (sRGB) >>", "<< /S /GTS_PDFA1 /OutputConditionIdentifier (C) >>", 1)]
    public void A_part_before_the_base_is_held_once_an_intent_and_two_of_a_subtype_at_most(string a, string b, string c, int conflicts)
    {
        using var first = Intents($"{a} {b} {c}");
        using var second = Intents("<< /S /GTS_PDFA1 /OutputConditionIdentifier (sRGB) >>");

        var (report, merged) = Assemble(Kept with { BasePart = 1 }, first, second);

        using (merged)
        {
            report.Entries.Where(entry => entry.Code == PdfOperationCode.OutputIntentConflict).Select(entry => entry.Part)
                .Should().Equal(Enumerable.Repeat<int?>(0, conflicts));
        }
    }

    [Theory]
    [InlineData(0, 201)]
    [InlineData(1, 201)]
    [InlineData(1, 129)]
    public void A_long_condition_identifier_is_compared_whole_and_quoted_as_its_start_and_digest(int basePart, int length)
    {
        var common = new string('I', length - 1);
        var first = Intents($"<< /S /GTS_PDFA1 /OutputConditionIdentifier ({common}a) >>");
        var second = Intents($"<< /S /GTS_PDFA1 /OutputConditionIdentifier ({common}b) >>");
        var other = Intents($"<< /S /GTS_PDFA1 /OutputConditionIdentifier ({common}b) >>");
        var same = Intents($"<< /S /GTS_PDFA1 /OutputConditionIdentifier ({common}b) >>");
        var lost = basePart == 0 ? common + "b" : common + "a";
        var digest = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Runtime.InteropServices.MemoryMarshal.AsBytes(lost.AsSpan())));

        var (report, merged) = Assemble(Kept with { BasePart = basePart }, first, second);
        var (silent, again) = Assemble(Kept with { BasePart = 1 }, other, same);

        using (merged)
        using (again)
        {
            report.Entries.Where(entry => entry.Code == PdfOperationCode.OutputIntentConflict).Select(entry => entry.Message).Should().Equal(
                $"The output intent /GTS_PDFA1 ({new string('I', 48)}… ({length} characters, SHA-256 {digest})) differs from the one kept for that subtype: it was left out.");
            silent.Entries.Should().NotContain(entry => entry.Code == PdfOperationCode.OutputIntentConflict);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void A_long_condition_identifier_never_reads_as_one_written_as_its_shortened_form(int basePart)
    {
        var identifier = new string('I', 200);
        var digest = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Runtime.InteropServices.MemoryMarshal.AsBytes(identifier.AsSpan())));
        var written = $"{new string('I', 48)}… (200 characters, SHA-256 {digest})";
        var bytes = Encoding.BigEndianUnicode.GetPreamble().Concat(Encoding.BigEndianUnicode.GetBytes(written)).ToArray();
        var shortened = Intents($"<< /S /GTS_PDFA1 /OutputConditionIdentifier <{Convert.ToHexString(bytes)}> >>");
        var whole = Intents($"<< /S /GTS_PDFA1 /OutputConditionIdentifier ({identifier}) >>");
        PdfDocument[] documents = basePart == 0 ? [whole, shortened] : [shortened, whole];

        var (report, merged) = Assemble(Kept with { BasePart = basePart }, documents);

        using (merged)
        {
            report.Entries.Where(entry => entry.Code == PdfOperationCode.OutputIntentConflict).Select(entry => entry.Part).Should().Equal(
                [basePart == 0 ? 1 : 0], "the two identifiers differ");
        }
    }

    [Fact]
    public void The_start_quoted_of_a_long_condition_identifier_never_ends_inside_a_character()
    {
        var text = new string('I', 47) + "\U0001F600" + new string('I', 100);
        var bytes = Encoding.BigEndianUnicode.GetPreamble().Concat(Encoding.BigEndianUnicode.GetBytes(text)).ToArray();
        var first = Intents($"<< /S /GTS_PDFA1 /OutputConditionIdentifier <{Convert.ToHexString(bytes)}> >>");
        var second = Intents("<< /S /GTS_PDFA1 /OutputConditionIdentifier (sRGB) >>");

        var (report, merged) = Assemble(Kept with { BasePart = 1 }, first, second);

        using (merged)
        {
            report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.OutputIntentConflict)
                .Which.Message.Should().StartWith($"The output intent /GTS_PDFA1 ({new string('I', 47)}… (149 characters, SHA-256 ");
        }
    }

    [Theory]
    [InlineData(0, Intent + "(a)" + OfP + Intent + "(b)" + OfP + Intent + "(c)" + OfQ, Intent + "(k)" + OfP, "c")]
    [InlineData(1, Intent + "(a)" + OfP + Intent + "(b)" + OfP + Intent + "(c)" + OfQ, Intent + "(k)" + OfP, "c")]
    [InlineData(1, Intent + "(sRGB)" + Bare + Intent + "(a)" + OfP, Intent + "(sRGB)" + Bare, "a")]
    public void A_part_before_the_base_holds_the_intents_its_comparison_tells_apart(int basePart, string intents, string kept, string lost)
    {
        var part = Profiled(intents);
        var keeping = Profiled(kept);
        PdfDocument[] documents = basePart == 0 ? [keeping, part] : [part, keeping];

        var (report, merged) = Assemble(Kept with { BasePart = basePart }, documents);

        using (merged)
        {
            report.Entries.Where(entry => entry.Code == PdfOperationCode.OutputIntentConflict).Select(entry => entry.Message).Should().Equal(
                $"The output intent /GTS_PDFA1 ({lost}) differs from the one kept for that subtype: it was left out.");
        }
    }

    [Fact]
    public void Each_part_before_the_base_holds_its_own_intents()
    {
        using var first = Intents("<< /S /GTS_PDFA1 /OutputConditionIdentifier (CGATS) >>");
        using var second = Intents("<< /S /GTS_PDFA1 /OutputConditionIdentifier (CGATS) >>");
        using var third = Intents("<< /S /GTS_PDFA1 /OutputConditionIdentifier (sRGB) >>");

        var (report, merged) = Assemble(Kept with { BasePart = 2 }, first, second, third);

        using (merged)
        {
            report.Entries.Where(entry => entry.Code == PdfOperationCode.OutputIntentConflict).Select(entry => entry.Part).Should().Equal(
                [0, 1], "the second part's intent is its own, whatever the first held");
        }
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(2, 0)]
    public void A_claim_the_intents_break_names_the_first_part_whose_intent_conflicts(int basePart, int part)
    {
        PdfDocument[] documents = basePart == 0
            ? [ClaimingWithProfile("profile-c"), ClaimingWithProfile("profile-a"), ClaimingWithProfile("profile-b")]
            : [ClaimingWithProfile("profile-a"), ClaimingWithProfile("profile-b"), ClaimingWithProfile("profile-c")];

        var (report, merged) = Assemble(Kept with { BasePart = basePart }, documents);

        using (merged)
        {
            report.Entries.Where(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved).Select(entry => (entry.Message, entry.Part))
                .Should().Equal(("The PDF/A-2b claim was removed: the output intents conflict.", (int?)part));
        }
    }

    [Fact]
    public void A_part_before_the_base_whose_packet_does_not_parse_breaks_its_PDF_UA_claim()
    {
        using var first = new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Metadata 4 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
            .Stream(4, "/Type /Metadata /Subtype /XML", "<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"><unclosed")
            .BuildClassic(rootNumber: 1));
        using var second = Claiming("xmlns:pdfuaid=\"http://www.aiim.org/pdfua/ns/id/\" pdfuaid:part=\"1\"");

        var (report, merged) = Assemble(Kept with { BasePart = 1 }, first, second);

        using (merged)
        {
            report.Entries.Where(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved).Select(entry => (entry.Message, entry.Part))
                .Should().Equal(("The PDF/UA-1 claim was removed: the metadata of part 0 does not parse.", (int?)0));
        }
    }

    [Fact]
    public void Intents_that_name_no_subtype_are_held_as_one_subtype_until_the_base_s_are_kept()
    {
        using var first = Intents("<< /Type /OutputIntent /OutputConditionIdentifier (A) >>");
        using var second = Intents("<< /Type /OutputIntent /OutputConditionIdentifier (B) >>");

        var (report, merged) = Assemble(Kept with { BasePart = 1 }, first, second);

        using (merged)
        {
            merged.Catalog!.GetArray(PdfName.OutputIntents)!.Resolved(0).Should().BeOfType<PdfDictionary>()
                .Which.GetText(OutputConditionIdentifier).Should().Be("B", "the base's is kept");
            report.Entries.Where(entry => entry.Code == PdfOperationCode.OutputIntentConflict).Select(entry => entry.Part).Should().Equal(0);
        }
    }

    [Theory]
    [InlineData(0, "[1 2]", "1 2", "the base is written first, whole: its range is carried as it is")]
    [InlineData(0, "[1 2 2 3]", "1 2 2 3", "each page it names is where the document written has it: it is carried as it is")]
    [InlineData(0, "[1 5]", "1 3", "the fourth and fifth pages written are the other part's")]
    [InlineData(0, "[1 1 2 2]", "1 1 2 2", "pairs that follow each other name their pages where they are written")]
    [InlineData(1, "[1 3 2 2]", "3 5", "a pair within another names no page more")]
    [InlineData(1, "[2 3]", "4 5", "the base's pages follow the two of the part before it")]
    [InlineData(1, "[3 3 1 1 2 2]", "3 5", "the pages named follow each other once written")]
    [InlineData(1, "[1 1 3 3]", "3 3 5 5", "the pages named do not follow each other")]
    [InlineData(1, "[0 0 3 2]", "0 0 3 2", "no pair names a page: there is nothing to follow")]
    public void The_base_s_print_range_names_the_pages_its_pages_are_written_as(int basePart, string range, string written, string because)
    {
        PdfDocument[] documents = basePart == 0 ? [Printing(range), Pages(2)] : [Pages(2), Printing(range)];

        var (report, merged) = Assemble(Kept with { BasePart = basePart }, documents);

        using (merged)
        {
            var numbers = merged.Catalog!.GetDictionary(Preferences)!.GetArray(PrintPageRange)!;
            string.Join(' ', numbers.Select(number => ((PdfInteger)number).Value)).Should().Be(written, because);
            report.Entries.Should().NotContain(entry => entry.Message.Contains("PrintPageRange", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void A_print_range_that_names_no_page_written_is_left_out_and_reported()
    {
        var (report, merged) = Assemble(Kept with { BasePart = 1 }, Pages(2), Printing("[4 6]"));

        using (merged)
        {
            merged.Catalog!.GetDictionary(Preferences)!.ContainsKey(PrintPageRange).Should().BeFalse();
            merged.ViewerPreferences.HideToolbar.Should().BeTrue("the base's other preferences are kept");
        }

        report.Entries.Where(entry => entry.Code == PdfOperationCode.CatalogEntryDropped).Select(entry => (entry.Message, entry.Part)).Should().Equal(
            ("/ViewerPreferences /PrintPageRange names none of the pages of the base written: it was left out.", (int?)1));
    }

    [Fact]
    public void A_print_range_follows_the_pages_of_the_base_s_document_into_each_part_that_writes_them()
    {
        using var printing = Printing("[1 2]");
        using var other = Pages(1);
        var assembler = new PdfAssembler(Kept);
        var token = TestContext.Current.CancellationToken;
        var plan = assembler.Analyze(
            [
                PdfAssemblyPart.FromDocument(printing, new PdfAssemblyPartOptions { Pages = [PdfPageRange.Of((PdfPageIndex)2), PdfPageRange.Of((PdfPageIndex)0)] }),
                PdfAssemblyPart.FromDocument(other),
                PdfAssemblyPart.FromDocument(printing, new PdfAssemblyPartOptions { Pages = [PdfPageRange.Of((PdfPageIndex)1)] }),
            ],
            cancellationToken: token);
        using var output = new MemoryStream();

        _ = assembler.Write(plan, output, cancellationToken: token);

        using var merged = new PdfReader().Open(output.ToArray());
        merged.ViewerPreferences.PrintPageRange.Should().Equal(
            [PdfPageRange.Of((PdfPageIndex)1), PdfPageRange.Of((PdfPageIndex)3)],
            "the first page is written second, and the second fourth, by the base's document's last part");
    }

    [Fact]
    public void Pages_inserted_before_the_pages_a_print_range_names_move_it()
    {
        using var document = new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /ViewerPreferences << /PrintPageRange 6 0 R >> >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 /MediaBox [0 0 100 100] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
            .WithObject(4, "<< /Type /Page /Parent 2 0 R >>")
            .WithObject(5, "<< /Type /Page /Parent 2 0 R >>")
            .WithObject(6, "[2 3]")
            .BuildClassic(rootNumber: 1));
        using var inserted = Pages(2);

        document.Pages.Insert((PdfPageIndex)1, inserted);

        using var output = new MemoryStream();
        document.Save(output, cancellationToken: TestContext.Current.CancellationToken);
        using var saved = new PdfReader().Open(output.ToArray());
        saved.ViewerPreferences.PrintPageRange.Should().Equal(
            [new PdfPageRange((PdfPageIndex)3, (PdfPageIndex)4)], "the two pages inserted at the second place push the range's two");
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

    /// <summary>A document of three pages whose viewer preferences hide the toolbar and name <paramref name="range"/> to print.</summary>
    private static PdfDocument Printing(string range) => new PdfReader().Open(new TestPdfBuilder()
        .WithObject(1, $"<< /Type /Catalog /Pages 2 0 R /ViewerPreferences << /HideToolbar true /PrintPageRange {range} >> >>")
        .WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 /MediaBox [0 0 100 100] >>")
        .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
        .WithObject(4, "<< /Type /Page /Parent 2 0 R >>")
        .WithObject(5, "<< /Type /Page /Parent 2 0 R >>")
        .BuildClassic(rootNumber: 1));

    /// <summary>A document of <paramref name="count"/> pages, with nothing else in its catalog.</summary>
    private static PdfDocument Pages(int count)
    {
        var kids = string.Join(' ', Enumerable.Range(3, count).Select(number => $"{number} 0 R"));
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, $"<< /Type /Pages /Kids [{kids}] /Count {count} /MediaBox [0 0 100 100] >>");

        for (var number = 3; number < 3 + count; number++)
        {
            builder.WithObject(number, "<< /Type /Page /Parent 2 0 R >>");
        }

        return new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
    }

    /// <summary>A document of one page whose intents may name two profiles, objects 4 and 5, whose bytes differ.</summary>
    private static PdfDocument Profiled(string intents) => new PdfReader().Open(new TestPdfBuilder()
        .WithObject(1, $"<< /Type /Catalog /Pages 2 0 R /OutputIntents [{intents}] >>")
        .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] >>")
        .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
        .Stream(4, "/N 3", Encoding.ASCII.GetBytes("profile-p"))
        .Stream(5, "/N 3", Encoding.ASCII.GetBytes("profile-q"))
        .BuildClassic(rootNumber: 1));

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

    /// <summary>A PDF/A-2b document of one page whose one intent, of <paramref name="subtype"/>, names a profile both share.</summary>
    /// <summary>A PDF/A-2b document of one page whose one intent names a profile of <paramref name="bytes"/>.</summary>
    private static PdfDocument ClaimingWithProfile(string bytes) => new PdfReader().Open(new TestPdfBuilder()
        .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Metadata 4 0 R /OutputIntents [<< /Type /OutputIntent /S /GTS_PDFA1 /OutputConditionIdentifier (sRGB) /DestOutputProfile 5 0 R >>] >>")
        .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] >>")
        .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
        .Stream(4, "/Type /Metadata /Subtype /XML", Encoding.UTF8.GetBytes("""
            <?xpacket begin="" id="W5M0MpCehiHzreSzNTczkc9d"?>
            <x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
            <rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/" pdfaid:part="2" pdfaid:conformance="B"/>
            </rdf:RDF></x:xmpmeta>
            <?xpacket end="w"?>
            """))
        .Stream(5, "/N 3", Encoding.ASCII.GetBytes(bytes))
        .BuildClassic(rootNumber: 1));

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

    /// <summary>A document of one page that draws a form XObject every such document holds alike.</summary>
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
