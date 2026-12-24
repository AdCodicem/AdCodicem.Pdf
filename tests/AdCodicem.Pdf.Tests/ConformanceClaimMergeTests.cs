using System.IO.Compression;
using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Metadata;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06's conformance claims: the base's PDF/A and PDF/UA claims are kept only while every part makes the same, the output
/// intents agree and, where the claim asks for it, every part and the output are tagged; each claim removed is taken out of
/// the packet and reported.
/// </summary>
public class ConformanceClaimMergeTests
{
    private const string Tree = "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>";
    private const string Page = "<< /Type /Page /Parent 2 0 R >>";
    private const string Tagged = "/StructTreeRoot << /Type /StructTreeRoot >> /MarkInfo << /Marked true >>";

    /// <summary>Flate layers enough that their abbreviated names fill the diagnostics a packet is decoded into.</summary>
    private const int Layers = 1000;

    [Fact]
    public void A_claim_every_part_makes_alike_is_kept_with_the_base_s_packet()
    {
        using var first = Document(Packet("pdfaid:part=\"2\" pdfaid:conformance=\"B\"", "Base"));
        using var second = Document(Packet("pdfaid:part=\"2\" pdfaid:conformance=\"b\"", "Other"));

        var (result, merged) = Merge(first, second);

        using (merged)
        {
            var packet = PacketOf(merged);
            packet.Should().Contain("pdfaid:part=\"2\"").And.Contain("Base").And.NotContain("Other");
            merged.Catalog!.GetStream(PdfName.Metadata)!.Dictionary.ContainsKey(PdfName.Filter).Should().BeFalse("PDF/A asks for metadata unfiltered");
        }

        result.Report.Entries.Should().BeEmpty();
    }

    [Theory]
    [InlineData("pdfaid:part=\"1\" pdfaid:conformance=\"B\"", "part 1 claims PDF/A-1b")]
    [InlineData("pdfaid:part=\"2\" pdfaid:conformance=\"U\"", "part 1 claims PDF/A-2u")]
    [InlineData("pdfaid:part=\"2\"", "part 1 claims PDF/A-2")]
    [InlineData("", "part 1 claims none")]
    public void A_claim_another_part_does_not_make_is_removed_and_reported(string claim, string reason)
    {
        using var first = Document(Packet("pdfaid:part=\"2\" pdfaid:conformance=\"B\" pdfaid:amd=\"2005\"", "Base"));
        using var second = Document(Packet(claim, "Other"));

        var (result, merged) = Merge(first, second);

        using (merged)
        {
            var packet = PacketOf(merged);
            packet.Should().NotContain("pdfaid:part").And.NotContain("pdfaid:conformance").And.NotContain("pdfaid:amd");
            packet.Should().Contain("Base", "the rest of the packet is kept");
        }

        var entry = result.Report.Entries.Should().ContainSingle().Subject;
        entry.Code.Should().Be(PdfOperationCode.ConformanceClaimRemoved);
        entry.Message.Should().Be($"The PDF/A-2b claim was removed: {reason}.");
        entry.Part.Should().Be(1);
    }

    [Theory]
    [InlineData(1, "B", "PDF/A-1b", "PDF/A-1 forbids embedded files")]
    [InlineData(2, "B", "PDF/A-2b", "PDF/A-2 admits an embedded file only where it is itself PDF/A, which is not known of it")]
    [InlineData(3, "B", "PDF/A-3b", null)]
    [InlineData(4, "", "PDF/A-4", "PDF/A-4 admits an embedded file only where it is itself PDF/A, which is not known of it")]
    [InlineData(4, "E", "PDF/A-4e", null)]
    [InlineData(4, "F", "PDF/A-4f", null)]
    public void The_originals_attached_must_be_files_the_claim_admits(int part, string level, string claim, string? reason)
    {
        var claims = $"pdfaid:part=\"{part}\"{(level.Length > 0 ? $" pdfaid:conformance=\"{level}\"" : string.Empty)}";
        using var first = Claiming(string.Empty, claims: claims);
        using var second = SignedClaiming(claims);
        using var third = SignedClaiming(claims);

        var (result, merged) = Merge(AssemblySettings.Default with { SignedParts = PdfSignedPartPolicy.AttachOriginal }, first, second, third);

        using (merged)
        {
            merged.Attachments.Count(attachment => attachment.Page is null).Should().Be(2);
            PacketOf(merged).Contains("pdfaid:part", StringComparison.Ordinal).Should().Be(reason is null);
        }

        Removed(result).Should().Equal(
            reason is null ? [] : [($"The {claim} claim was removed: part-1.pdf, the original file of a signed part, is attached to the output, and {reason}.", 1)]);
    }

    [Theory]
    [InlineData(PdfSignedPartPolicy.CarryUnsigned)]
    [InlineData(PdfSignedPartPolicy.AttachOriginal)]
    public void A_PDF_A_1_claim_stays_where_no_original_is_attached(PdfSignedPartPolicy policy)
    {
        const string Claims = "pdfaid:part=\"1\" pdfaid:conformance=\"B\"";
        using var first = Claiming(string.Empty, claims: Claims);
        using var second = policy == PdfSignedPartPolicy.AttachOriginal ? Claiming(string.Empty, claims: Claims) : SignedClaiming(Claims);

        var (result, merged) = Merge(AssemblySettings.Default with { SignedParts = policy }, first, second);

        using (merged)
        {
            PacketOf(merged).Should().Contain("pdfaid:part=\"1\"");
        }

        Removed(result).Should().BeEmpty();
    }

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void Pages_inserted_with_their_original_leave_no_PDF_A_1_claim(PdfSaveMode mode)
    {
        const string Claims = "pdfaid:part=\"1\" pdfaid:conformance=\"B\"";
        using var document = Claiming(string.Empty, claims: Claims);
        using var signed = SignedClaiming(Claims);

        document.Pages.Insert((PdfPageIndex)1, signed, options: new PdfPageInsertOptions { SignedParts = PdfSignedPartPolicy.AttachOriginal });

        using var output = new MemoryStream();
        var result = document.Save(output, new PdfSaveOptions { Mode = mode }, cancellationToken: TestContext.Current.CancellationToken);
        using var saved = new PdfReader().Open(output.ToArray());
        PacketOf(saved).Should().NotContain("pdfaid:part");
        Removed(result).Should().ContainSingle().Which.Message.Should().Contain("part-1.pdf, the original file of a signed part").And.Contain("PDF/A-1 forbids embedded files");
    }

    [Fact]
    public void A_part_without_metadata_claims_none()
    {
        using var first = Document(Packet("pdfaid:part=\"1\" pdfaid:conformance=\"B\"", "Base"));
        using var second = Document(null);

        var (result, _) = Merge(first, second);

        result.Report.Entries.Should().ContainSingle().Which.Message.Should().Be("The PDF/A-1b claim was removed: part 1 claims none.");
    }

    [Fact]
    public void A_claim_written_as_elements_is_taken_out_whole()
    {
        const string Elements = "<pdfaid:part>3</pdfaid:part><pdfaid:conformance>B</pdfaid:conformance>";
        using var first = Document(Packet(string.Empty, "Base", Elements));
        using var second = Document(Packet("pdfaid:part=\"2\" pdfaid:conformance=\"B\"", "Other"));

        var (result, merged) = Merge(first, second);

        using (merged)
        {
            PacketOf(merged).Should().NotContain("pdfaid:part").And.NotContain("pdfaid:conformance").And.Contain("Base");
        }

        result.Report.Entries.Should().ContainSingle().Which.Message.Should().Be("The PDF/A-3b claim was removed: part 1 claims PDF/A-2b.");
    }

    [Fact]
    public void Output_intents_in_conflict_break_the_PDF_A_claim()
    {
        using var first = Document(Packet("pdfaid:part=\"2\" pdfaid:conformance=\"B\"", "Base"), "/OutputIntents [<< /S /GTS_PDFA1 /OutputConditionIdentifier (sRGB) >>]");
        using var second = Document(Packet("pdfaid:part=\"2\" pdfaid:conformance=\"B\"", "Other"), "/OutputIntents [<< /S /GTS_PDFA1 /OutputConditionIdentifier (CGATS) >>]");

        var (result, merged) = Merge(first, second);

        using (merged)
        {
            PacketOf(merged).Should().NotContain("pdfaid:part");
        }

        var entry = result.Report.Entries.Should().ContainSingle(item => item.Code == PdfOperationCode.ConformanceClaimRemoved).Subject;
        entry.Message.Should().Be("The PDF/A-2b claim was removed: the output intents conflict.");
        entry.Part.Should().Be(1);
    }

    [Theory]
    [InlineData("/OutputIntents [<< /S /GTS_PDFA1 /DestOutputProfile 5 0 R >>]", "/OutputIntents [<< /S /GTS_PDFX /DestOutputProfile 5 0 R >>]", "apple", "The PDF/A-2b claim was removed: the output intents name two profiles.")]
    [InlineData("/OutputIntents [<< /S /GTS_PDFA1 /DestOutputProfile 5 0 R >>]", "/OutputIntents [<< /S /GTS_PDFX /DestOutputProfile 5 0 R >>]", "adobe", null)]
    [InlineData("/OutputIntents [<< /S /GTS_PDFA1 /DestOutputProfile 5 0 R >> << /S /GTS_PDFX /DestOutputProfile 6 0 R >>]", "/OutputIntents [<< /S /GTS_PDFA1 /DestOutputProfile 5 0 R >>]", "adobe", null)]
    [InlineData("/OutputIntents [<< /S /GTS_PDFA1 /DestOutputProfile 5 0 R >>]", "/OutputIntents [<< /S /GTS_PDFX /DestOutputProfile 9 0 R >>]", "adobe", null)]
    [InlineData("/OutputIntents [<< /S /GTS_PDFA1 /DestOutputProfile 5 0 R >>]", "/OutputIntents [<< /S /GTS_PDFX /DestOutputProfile << /N 3 >> >>]", "adobe", "The PDF/A-2b claim was removed: the output intents name two profiles.")]
    public void Intents_of_two_parts_must_name_one_profile(string first, string second, string profile, string? removed)
    {
        // The base's own intents naming two profiles broke the rule before the merge; an intent whose profile the file lacks
        // names none.
        using var one = Claiming(first, builder => builder.Stream(5, "/N 3", "adobe"u8.ToArray()).Stream(6, "/N 3", "other"u8.ToArray()));
        using var two = Claiming(second, builder => builder.Stream(5, "/N 3", Encoding.ASCII.GetBytes(profile)));

        var (result, _) = Merge(one, two);

        Removed(result).Select(entry => entry.Message).Should().Equal(removed is null ? [] : [removed]);
    }

    [Fact]
    public void The_first_part_whose_intent_names_another_profile_is_the_one_reported()
    {
        using var one = Claiming("/OutputIntents [<< /S /GTS_PDFA1 /DestOutputProfile 5 0 R >>]", builder => builder.Stream(5, "/N 3", "one"u8.ToArray()));
        using var two = Claiming("/OutputIntents [<< /S /GTS_PDFX /DestOutputProfile 5 0 R >>]", builder => builder.Stream(5, "/N 3", "two"u8.ToArray()));
        using var three = Claiming("/OutputIntents [<< /S /ISO_PDFE1 /DestOutputProfile 5 0 R >>]", builder => builder.Stream(5, "/N 3", "three"u8.ToArray()));

        var (result, _) = Merge(one, two, three);

        Removed(result).Should().Equal(("The PDF/A-2b claim was removed: the output intents name two profiles.", (int?)1));
    }

    [Theory]
    [InlineData("", "/OCProperties << /OCGs [5 0 R] /D << /Name (B) >> >>", "the merged layers' default configuration has no name, the base having no layers")]
    [InlineData("/OCProperties << /OCGs [5 0 R] /D << >> >>", "", null)]
    [InlineData("/OCProperties << /OCGs [5 0 R] /D << /Name (A) >> >>", "/OCProperties << /OCGs [5 0 R] /D << /Name (A) >> >>", null)]
    [InlineData("/OCProperties << /OCGs [5 0 R] /D << /Name (A) >> >>", "/OCProperties << /OCGs [5 0 R] /D << /Name (B) >> /Configs [<< /Name (A) >>] >>", "two parts' layer configurations share a name")]
    [InlineData("/OCProperties << /OCGs [5 0 R] /D << /Name (A) >> /Configs [<< /Name (X) >> << /Name (X) >>] >>", "/OCProperties << /OCGs [5 0 R] /D << /Name (B) >> /Configs [6 0 R 7] >>", "two parts' layer configurations share a name")]
    [InlineData("/OCProperties << /OCGs [5 0 R] /D << /Name (A) >> /Configs [<< /Name (X) >> << /Name (X) >>] >>", "/OCProperties << /OCGs [5 0 R] /D << /Name (B) >> /Configs [<< >>] >>", null)]
    [InlineData("/OCProperties << /OCGs [5 0 R] /D << /Name (A) /Order [5 0 R] >> >>", "/OCProperties << /OCGs [5 0 R] /D << /Name (B) /Order [5 0 R] >> >>", null)]
    [InlineData("/OCProperties << /OCGs [5 0 R] /D << /Name (A) /Order [5 0 R] >> >>", "/OCProperties << /OCGs [5 0 R] /D << /Name (B) /Order [] >> >>", "the merged layers' order leaves out those of a part that orders none")]
    [InlineData("/OCProperties << /OCGs [5 0 R] /D << /Name (A) /Order [5 0 R] >> >>", "/OCProperties << /OCGs [5 0 R] >>", "the merged layers' order leaves out those of a part that orders none")]
    [InlineData("/OCProperties << /OCGs [5 0 R] /D << /Name (A) /Order [5 0 R] >> >>", "/OCProperties << /OCGs [] /D << /Name (B) >> >>", null)]
    [InlineData("/OCProperties << /OCGs [5 0 R] /D << /Name (A) >> /Configs [<< /Name (X) /Order [5 0 R] >>] >>", "/OCProperties << /OCGs [5 0 R] /D << /Name (B) >> >>", "a part's layer configuration orders its own layers alone")]
    [InlineData("/OCProperties << /OCGs [5 0 R] /D << /Name (A) >> /Configs [<< /Name (X) /Order [5 0 R] >>] >>", "/OCProperties << /OCGs [] /D << /Name (B) >> >>", null)]
    [InlineData("/OCProperties << /OCGs [] /D << /Name (A) >> >>", "/OCProperties << /OCGs [5 0 R] /D << /Name (B) >> /Configs [<< /Name (X) /Order [5 0 R] >>] >>", null)]
    [InlineData("/OCProperties << /OCGs [] /D << /Name (A) >> /Configs [<< /Name (X) /Order [5 0 R] >>] >>", "/OCProperties << /OCGs [5 0 R] /D << /Name (B) >> >>", "a part's layer configuration orders its own layers alone")]
    [InlineData("/OCProperties << /OCGs [5 0 R] /D << /Name (A) >> >>", "/OCProperties << /OCGs [5 0 R] /D << /Name (B) >> /Configs [<< /Name (X) /Order [5 0 R] >>] >> ", "a part's layer configuration orders its own layers alone")]
    public void Layers_merged_must_keep_PDF_A_s_rules_on_optional_content_that_every_part_kept(string first, string second, string? reason)
    {
        // A part's own configurations that break a rule broke it before the merge: the base's two named alike, a second part's
        // with no name.
        using var one = Claiming(first, builder => builder.WithObject(5, "<< /Type /OCG /Name (One) >>"));
        using var two = Claiming(second, builder => builder.WithObject(5, "<< /Type /OCG /Name (Two) >>").WithObject(6, "<< /Name (X) >>"));

        var (result, _) = Merge(one, two);

        Removed(result).Should().Equal(reason is null ? [] : [($"The PDF/A-2b claim was removed: {reason}.", (int?)null)]);
    }

    [Fact]
    public void A_part_s_own_configuration_ordering_its_layers_alone_breaks_nothing_where_it_is_the_only_one_with_layers()
    {
        using var document = Claiming("/OCProperties << /OCGs [5 0 R] /D << /Name (A) >> /Configs [<< /Name (X) /Order [5 0 R] >>] >>", builder => builder.WithObject(5, "<< /Type /OCG /Name (One) >>"));

        var (result, _) = Merge(document);

        Removed(result).Should().BeEmpty();
    }

    [Fact]
    public void A_PDF_UA_claim_goes_with_a_default_layer_configuration_the_merge_leaves_unnamed()
    {
        const string Claims = "pdfaid:part=\"1\" pdfaid:conformance=\"B\" pdfuaid:part=\"1\"";
        using var first = Claiming(Tagged, claims: Claims);
        using var second = Claiming(Tagged + " /OCProperties << /OCGs [5 0 R] /D << /Name (B) >> >>", builder => builder.WithObject(5, "<< /Type /OCG /Name (Two) >>"), Claims);

        var (result, _) = Merge(Structured, first, second);

        Removed(result).Should().Equal(("The PDF/UA-1 claim was removed: the merged layers' default configuration has no name, the base having no layers.", (int?)null));
    }

    [Theory]
    [InlineData(true, "the output carries no logical structure")]
    [InlineData(false, "the document is not tagged")]
    public void Level_a_and_PDF_UA_need_the_document_and_the_output_tagged(bool tagged, string reason)
    {
        using var document = Document(Packet("pdfaid:part=\"2\" pdfaid:conformance=\"A\" pdfuaid:part=\"1\"", "Base"), tagged ? Tagged : string.Empty);

        // A tagged document's structure is left out only when the policy asks.
        var (result, merged) = Merge(new AssemblySettings { Structure = tagged ? PdfStructurePolicy.Drop : PdfStructurePolicy.Nest }, document);

        using (merged)
        {
            PacketOf(merged).Should().NotContain("pdfaid:").And.NotContain("pdfuaid:").And.Contain("Base");
        }

        Removed(result).Should().Equal(
            ($"The PDF/A-2a claim was removed: {reason}.", (int?)null),
            ($"The PDF/UA-1 claim was removed: {reason}.", null));
    }

    [Fact]
    public void An_untagged_part_breaks_level_a_and_PDF_UA_but_not_level_b()
    {
        using var first = Document(Packet("pdfaid:part=\"2\" pdfaid:conformance=\"A\" pdfuaid:part=\"1\"", "Base"), Tagged);
        using var second = Document(Packet("pdfaid:part=\"2\" pdfaid:conformance=\"A\" pdfuaid:part=\"1\"", "Other"));

        var (result, _) = Merge(first, second);

        Removed(result).Should().Equal(
            ("The PDF/A-2a claim was removed: part 1 is not tagged.", (int?)1),
            ("The PDF/UA-1 claim was removed: part 1 is not tagged.", 1));
    }

    [Fact]
    public void Under_drop_the_tagged_parts_of_an_assembly_break_level_a_and_PDF_UA_through_the_output()
    {
        using var first = Document(Packet("pdfaid:part=\"2\" pdfaid:conformance=\"A\" pdfuaid:part=\"1\"", "Base"), Tagged);
        using var second = Document(Packet("pdfaid:part=\"2\" pdfaid:conformance=\"A\" pdfuaid:part=\"1\"", "Other"), Tagged);

        var (result, merged) = Merge(new AssemblySettings { Structure = PdfStructurePolicy.Drop }, first, second);
        merged.Dispose();

        Removed(result).Should().Equal(
            ("The PDF/A-2a claim was removed: the output carries no logical structure.", (int?)null),
            ("The PDF/UA-1 claim was removed: the output carries no logical structure.", null));
    }

    [Fact]
    public void A_part_whose_structure_tree_is_not_marked_breaks_level_a_and_PDF_UA()
    {
        using var first = Document(Packet("pdfaid:part=\"2\" pdfaid:conformance=\"A\" pdfuaid:part=\"1\"", "Base"), Tagged);
        using var second = Document(
            Packet("pdfaid:part=\"2\" pdfaid:conformance=\"A\" pdfuaid:part=\"1\"", "Other"),
            "/StructTreeRoot << /Type /StructTreeRoot >> /MarkInfo << /Marked false >>");

        var (result, merged) = Merge(Structured, first, second);
        merged.Dispose();

        Removed(result).Should().Equal(
            ("The PDF/A-2a claim was removed: part 1 is not tagged.", (int?)1),
            ("The PDF/UA-1 claim was removed: part 1 is not tagged.", 1));
    }

    [Fact]
    public void A_PDF_UA_claim_another_part_does_not_make_goes_while_the_PDF_A_claim_stays()
    {
        using var first = Document(Packet("pdfaid:part=\"2\" pdfaid:conformance=\"B\" pdfuaid:part=\"1\"", "Base"), Tagged);
        using var second = Document(Packet("pdfaid:part=\"2\" pdfaid:conformance=\"B\"", "Other"), Tagged);

        var (result, merged) = Merge(first, second);

        using (merged)
        {
            PacketOf(merged).Should().Contain("pdfaid:part=\"2\"").And.NotContain("pdfuaid:part");
        }

        Removed(result).Should().Equal(("The PDF/UA-1 claim was removed: part 1 claims none.", (int?)1));
    }

    [Fact]
    public void Level_a_and_PDF_UA_are_kept_where_every_part_and_the_output_are_tagged()
    {
        using var first = Document(Packet("pdfaid:part=\"2\" pdfaid:conformance=\"A\" pdfuaid:part=\"1\"", "Base"), Tagged);
        using var second = Document(Packet("pdfaid:part=\"2\" pdfaid:conformance=\"A\" pdfuaid:part=\"1\"", "Other"), Tagged);

        var (result, merged) = Merge(Structured, first, second);

        using (merged)
        {
            PacketOf(merged).Should().Contain("pdfaid:conformance=\"A\"").And.Contain("pdfuaid:part=\"1\"");
        }

        Removed(result).Should().BeEmpty();
    }

    [Theory]
    [InlineData("pdfaid:part=\"2\" pdfaid:conformance=\"B\"", "The PDF/A-2b claim was removed: the output is written in PDF 2.0, which this part of PDF/A does not admit.")]
    [InlineData("pdfaid:part=\"4\"", null)]
    public void A_claim_on_PDF_1_n_is_removed_from_an_output_written_in_2_0(string claim, string? message)
    {
        using var document = Document(Packet(claim, "Base"));
        var output = new MemoryStream();

        var result = PageAssemblyWriter.Write([new(document, [0])], output, new PdfSaveOptions { Version = PdfOutputVersion.Pdf20 }, default);

        result.Report.Entries.Select(entry => entry.Message).Should().Equal(message is null ? [] : [message]);
    }

    [Theory]
    [InlineData(1, "The PDF/UA-1 claim was removed: the output is written in PDF 2.0, which PDF/UA-1 does not admit.")]
    [InlineData(2, null)]
    public void A_PDF_UA_1_claim_is_removed_from_an_output_written_in_2_0(int part, string? message)
    {
        using var document = Document(Packet($"pdfuaid:part=\"{part}\"", "Base"), Tagged);
        var output = new MemoryStream();

        var result = PageAssemblyWriter.Write([new(document, [0])], output, new PdfSaveOptions { Version = PdfOutputVersion.Pdf20 }, default, null, Structured);

        Removed(result).Select(entry => entry.Message).Should().Equal(message is null ? [] : [message]);
    }

    [Fact]
    public void Metadata_that_claims_nothing_is_carried_as_it_is()
    {
        var packet = Encoding.UTF8.GetBytes(Packet(string.Empty, "Base"));
        using var first = Document(Compressed(packet), "/Filter /FlateDecode");
        using var second = Document(Packet("pdfaid:part=\"2\" pdfaid:conformance=\"B\"", "Other"));

        var (result, merged) = Merge(first, second);

        using (merged)
        {
            merged.Catalog!.GetStream(PdfName.Metadata)!.Dictionary.GetName(PdfName.Filter).Should().Be(PdfName.Get("FlateDecode"), "a packet that claims nothing is carried as it is");
            PacketOf(merged).Should().Contain("Base").And.NotContain("Other");
        }

        result.Report.Entries.Should().BeEmpty("only the base's claims can be removed");
    }

    [Theory]
    [InlineData("pdfaid:part=\"1\"", "The base's metadata claims PDF/A-1 in a packet that does not parse: what it claims can be neither checked nor taken out, and the metadata was left out.")]
    [InlineData("pdfuaid:part=\"1\"", "The base's metadata claims PDF/UA-1 in a packet that does not parse: what it claims can be neither checked nor taken out, and the metadata was left out.")]
    [InlineData("pdfaid:part=\"2\" pdfuaid:part=\"1\"", "The base's metadata claims PDF/A-2 and PDF/UA-1 in a packet that does not parse: what it claims can be neither checked nor taken out, and the metadata was left out.")]
    public void A_base_packet_that_does_not_parse_and_claims_is_left_out(string claim, string message)
    {
        using var document = Document(Packet(claim, "Base").Replace("</rdf:RDF>", string.Empty, StringComparison.Ordinal));

        var (result, merged) = Merge(document);

        using (merged)
        {
            merged.Catalog!.ContainsKey(PdfName.Metadata).Should().BeFalse();
        }

        var entry = result.Report.Entries.Should().ContainSingle().Subject;
        entry.Code.Should().Be(PdfOperationCode.ConformanceClaimRemoved);
        entry.Message.Should().Be(message);
        entry.Part.Should().BeNull();
    }

    [Fact]
    public void A_base_packet_that_does_not_parse_and_claims_nothing_is_carried()
    {
        using var document = Document(Packet(string.Empty, "Base").Replace("</rdf:RDF>", string.Empty, StringComparison.Ordinal));

        var (result, merged) = Merge(document);

        using (merged)
        {
            PacketOf(merged).Should().Contain("Base");
        }

        result.Report.Entries.Should().BeEmpty();
    }

    [Fact]
    public void A_part_whose_packet_does_not_parse_breaks_the_claim()
    {
        using var first = Document(Packet("pdfaid:part=\"2\" pdfaid:conformance=\"B\"", "Base"));
        using var second = Document(Packet("pdfaid:part=\"2\" pdfaid:conformance=\"B\"", "Other").Replace("</rdf:RDF>", string.Empty, StringComparison.Ordinal));

        var (result, _) = Merge(first, second);

        result.Report.Entries.Should().ContainSingle().Which.Message.Should().Be("The PDF/A-2b claim was removed: the metadata of part 1 does not parse.");
    }

    [Theory]
    [InlineData("unknown filter")]
    [InlineData("guard thrown")]
    [InlineData("guard cut")]
    [InlineData("filter chain")]
    [InlineData("checksum")]
    [InlineData("checksum past capacity")]
    public void A_part_whose_packet_does_not_decode_whole_breaks_the_claim(string fault)
    {
        using var first = Document(Packet("pdfaid:part=\"2\" pdfaid:conformance=\"B\"", "Base"));
        var packet = Encoding.UTF8.GetBytes(Packet("pdfaid:part=\"2\" pdfaid:conformance=\"B\"", "Other"));
        var compressed = Compressed(packet);
        var half = new PdfReaderLimits { MaxDecodedStreamLength = packet.Length / 2 };
        using var second = fault switch
        {
            "unknown filter" => Document(packet, "/Filter /Unknown"),
            "guard thrown" => Document(compressed, "/Filter /FlateDecode", options: new PdfReaderOptions { Limits = half, ThrowOnLimit = true }),
            "guard cut" => Document(compressed, "/Filter /FlateDecode", options: new PdfReaderOptions { Limits = half }),
            "filter chain" => Document(Compressed(compressed), "/Filter [/FlateDecode /FlateDecode]", options: new PdfReaderOptions { Limits = new PdfReaderLimits { MaxFilterChainLength = 1 } }),
            "checksum past capacity" => Document(Layered(packet), $"/Filter [{string.Join(' ', Enumerable.Repeat("/Fl", Layers))}]", options: new PdfReaderOptions { Limits = new PdfReaderLimits { MaxFilterChainLength = Layers } }),
            _ => Document([.. compressed[..^1], (byte)(compressed[^1] ^ 0xFF)], "/Filter /FlateDecode"),
        };

        var (result, _) = Merge(first, second);

        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved)
            .Which.Message.Should().Be("The PDF/A-2b claim was removed: the metadata of part 1 does not parse.");
    }

    [Theory]
    [InlineData(false, "The PDF/A-2b claim was removed: the metadata of part 1 does not parse.")]
    [InlineData(true, "The base's metadata claims PDF/A-2 in a packet that does not parse: what it claims can be neither checked nor taken out, and the metadata was left out.")]
    public void A_packet_a_guard_cut_when_it_was_read_does_not_parse_though_its_decoding_says_nothing(bool inBase, string message)
    {
        // The packet's padding is past the bound on a stream's data: what is left is well-formed, and the cut was reported
        // when the stream was read, not as it was decoded.
        var packet = Encoding.UTF8.GetBytes(Packet("pdfaid:part=\"2\" pdfaid:conformance=\"B\"", "Cut").Replace("<?xpacket end", new string(' ', 2048) + "<?xpacket end", StringComparison.Ordinal));
        var options = new PdfReaderOptions { Limits = new PdfReaderLimits { MaxStreamLength = packet.Length - 1024 } };
        using var cut = Document(packet, string.Empty, options: options);
        using var other = Document(Packet("pdfaid:part=\"2\" pdfaid:conformance=\"B\"", "Other"));

        var (result, _) = inBase ? Merge(cut, other) : Merge(other, cut);

        result.Report.Entries.Where(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved).Select(entry => entry.Message).Should().Equal(message);
    }

    [Theory]
    [InlineData(false, "The PDF/A-2b claim was removed: the metadata of part 1 does not parse.")]
    [InlineData(true, "The base's metadata claims PDF/A-2 in a packet that does not parse: what it claims can be neither checked nor taken out, and the metadata was left out.")]
    public void A_packet_whose_filter_parameters_a_guard_cut_is_left_encoded_though_its_decoding_says_nothing(bool inBase, string message)
    {
        // The parameters' object is past the bound on an object: the chain ends at it in silence, the data left as written —
        // here the packet itself, which a filter it never ran would have decoded.
        var builder = new TestPdfBuilder();
        builder.WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Metadata 4 0 R >>");
        builder.WithObject(2, Tree);
        builder.WithObject(3, Page);
        builder.Stream(4, "/Type /Metadata /Subtype /XML /Filter /FlateDecode /DecodeParms 5 0 R", Encoding.UTF8.GetBytes(Packet("pdfaid:part=\"2\" pdfaid:conformance=\"B\"", "Cut")));
        builder.WithObject(5, $"<< /Predictor 1 /Pad ({new string('x', 512)}) >>");
        using var cut = new PdfReader(new PdfReaderOptions { Limits = new PdfReaderLimits { MaxObjectLength = 256 } }).Open(builder.BuildClassic(rootNumber: 1));
        using var other = Document(Packet("pdfaid:part=\"2\" pdfaid:conformance=\"B\"", "Other"));

        var (result, _) = inBase ? Merge(cut, other) : Merge(other, cut);

        result.Report.Entries.Where(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved).Select(entry => entry.Message).Should().Equal(message);
    }

    [Theory]
    [InlineData(false, "The PDF/A-2b claim was removed: the metadata of part 1 does not parse.")]
    [InlineData(true, "The base's metadata claims PDF/A-2 in a packet that does not parse: what it claims can be neither checked nor taken out, and the metadata was left out.")]
    public void A_packet_whose_end_a_guard_hides_and_whose_data_runs_out_does_not_parse(bool inBase, string message)
    {
        // The packet's /Length is an object past the bound on an object, so the data runs to an endstream nothing confirms;
        // its Flate data lacks its last bytes, which only that length could say are missing. What decoded is well-formed —
        // the padding lost —, and the guard reported where it hid the end, not as the data was decoded.
        var packet = Encoding.UTF8.GetBytes(Packet("pdfaid:part=\"2\" pdfaid:conformance=\"B\"", "Cut").Replace("<?xpacket end=\"w\"?>", new string(' ', 4096), StringComparison.Ordinal));
        var data = Encoding.Latin1.GetString(Compressed(packet)[..^6]);
        var file = new HandWrittenFile();
        var rows = new Dictionary<int, long>
        {
            [1] = file.Object(1, "<< /Type /Catalog /Pages 2 0 R /Metadata 4 0 R >>"),
            [2] = file.Object(2, Tree),
            [3] = file.Object(3, Page),
            [4] = file.Object(4, $"<< /Type /Metadata /Subtype /XML /Length 5 0 R /Filter /FlateDecode >>\nstream\n{data}\nendstream"),
            [5] = file.Object(5, new string(' ', 2000) + data.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)),
        };
        file.Table(6, rows, "/Size 6 /Root 1 0 R");
        using var cut = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectLength = 1024 } }).Open(file.Bytes);
        using var other = Document(Packet("pdfaid:part=\"2\" pdfaid:conformance=\"B\"", "Other"));

        var (result, _) = inBase ? Merge(cut, other) : Merge(other, cut);

        result.Report.Entries.Where(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved).Select(entry => entry.Message).Should().Equal(message);
    }

    [Fact]
    public void A_base_s_metadata_the_file_lacks_is_not_written()
    {
        var builder = new TestPdfBuilder();
        builder.WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Metadata 9 0 R >>");
        builder.WithObject(2, Tree);
        builder.WithObject(3, Page);
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));

        var (result, merged) = Merge(document);

        using (merged)
        {
            merged.Catalog!.ContainsKey(PdfName.Metadata).Should().BeFalse();
        }

        result.Report.Entries.Should().BeEmpty();
    }

    [Fact]
    public void A_claim_property_holding_markup_reads_as_no_value()
    {
        var text = """
            <rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#"><rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/"><pdfaid:part><rdf:Seq><rdf:li>1</rdf:li></rdf:Seq></pdfaid:part><pdfaid:conformance> b </pdfaid:conformance></rdf:Description></rdf:RDF>
            """;

        var packet = XmpPacketReader.Read(Encoding.UTF8.GetBytes(text), out _)!;

        packet.Claims.Select(claim => (claim.Name, claim.Value)).Should().Equal(("part", null), ("conformance", " b "));
        ConformanceClaims.Of(packet).Should().Be(new ConformanceClaims(0, "B", 0));
        ConformanceClaims.Of(packet).PdfA.Should().BeNull("a claim names a part");
    }

    [Theory]
    [InlineData(" 2 ", 2)]
    [InlineData("+2", 0)]
    [InlineData("0", 0)]
    [InlineData("two", 0)]
    public void A_part_is_a_positive_number(string value, int part)
    {
        var text = $"""<rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#"><rdf:Description rdf:about="" xmlns:pdfuaid="http://www.aiim.org/pdfua/ns/id/" pdfuaid:part="{value}"/></rdf:RDF>""";

        var packet = XmpPacketReader.Read(Encoding.UTF8.GetBytes(text), out _)!;

        ConformanceClaims.Of(packet).PdfUAPart.Should().Be(part);
    }

    [Fact]
    public void The_first_value_of_a_property_is_the_claim()
    {
        var text = """<rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#"><rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/" pdfaid:part="1" pdfaid:conformance="A"/><rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/" xmlns:pdfuaid="http://www.aiim.org/pdfua/ns/id/" pdfaid:part="3" pdfaid:conformance="B" pdfuaid:part="1" pdfuaid:part2="2"/></rdf:RDF>""";

        var packet = XmpPacketReader.Read(Encoding.UTF8.GetBytes(text), out _)!;

        ConformanceClaims.Of(packet).Should().Be(new ConformanceClaims(1, "A", 1));
        packet.Claims.Should().HaveCount(6);
    }

    /// <summary>A packet whose description holds the attributes <paramref name="attributes"/>, the title <paramref name="title"/>, and <paramref name="elements"/>.</summary>
    private static string Packet(string attributes, string title, string elements = "") => $"""
        <?xpacket begin="" id="W5M0MpCehiHzreSzNTczkc9d"?>
        <x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
        <rdf:Description rdf:about="" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/" xmlns:pdfuaid="http://www.aiim.org/pdfua/ns/id/" xmlns:pdf="http://ns.adobe.com/pdf/1.3/" {attributes} pdf:Keywords="{title}">{elements}</rdf:Description>
        </rdf:RDF></x:xmpmeta>
        <?xpacket end="w"?>
        """;

    private static byte[] Compressed(byte[] bytes)
    {
        using var output = new MemoryStream();

        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(bytes);
        }

        return output.ToArray();
    }

    /// <summary>
    /// The packet under <see cref="Layers"/> Flate layers, the innermost one's checksum wrong: its warning comes after a repair
    /// for each layer's abbreviated name, past the capacity of the diagnostics it is decoded into.
    /// </summary>
    private static byte[] Layered(byte[] packet)
    {
        var data = Compressed(packet);
        data[^1] ^= 0xFF;

        for (var i = 1; i < Layers; i++)
        {
            data = Compressed(data);
        }

        return data;
    }

    /// <summary>
    /// A one-page document whose packet makes <paramref name="claims"/>, PDF/A-2b by default, with <paramref name="entries"/>
    /// in its catalog and the objects <paramref name="objects"/> adds, from 5.
    /// </summary>
    private static PdfDocument Claiming(string entries, Action<TestPdfBuilder>? objects = null, string claims = "pdfaid:part=\"2\" pdfaid:conformance=\"B\"")
    {
        var builder = new TestPdfBuilder();
        builder.WithObject(1, $"<< /Type /Catalog /Pages 2 0 R /Metadata 4 0 R {entries} >>");
        builder.WithObject(2, Tree);
        builder.WithObject(3, Page);
        builder.Stream(4, "/Type /Metadata /Subtype /XML", Encoding.UTF8.GetBytes(Packet(claims, "Claiming")));
        objects?.Invoke(builder);
        return new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
    }

    /// <summary>The document <see cref="Claiming"/> makes, signed by a field of its form.</summary>
    private static PdfDocument SignedClaiming(string claims) => Claiming(
        "/AcroForm << /SigFlags 3 /Fields [5 0 R] >>",
        builder => builder
            .WithObject(5, "<< /FT /Sig /T (Signature1) /V 6 0 R >>")
            .WithObject(6, "<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /adbe.pkcs7.detached /ByteRange [0 10 20 30] /Contents <00> >>"),
        claims);

    private static PdfDocument Document(string? packet, string entries = "") =>
        packet is null ? Build(entries, null, string.Empty) : Document(Encoding.UTF8.GetBytes(packet), string.Empty, entries);

    private static PdfDocument Document(byte[] packet, string filter, string entries = "", PdfReaderOptions? options = null) =>
        Build(entries, packet, filter, options);

    private static PdfDocument Build(string entries, byte[]? packet, string filter, PdfReaderOptions? options = null)
    {
        var builder = new TestPdfBuilder();
        builder.WithObject(1, $"<< /Type /Catalog /Pages 2 0 R {(packet is null ? string.Empty : "/Metadata 4 0 R")} {entries} >>");
        builder.WithObject(2, Tree);
        builder.WithObject(3, Page);

        if (packet is not null)
        {
            builder.Stream(4, $"/Type /Metadata /Subtype /XML {filter}", packet);
        }

        return new PdfReader(options ?? new PdfReaderOptions()).Open(builder.BuildClassic(rootNumber: 1));
    }

    private static string PacketOf(PdfDocument document) =>
        Encoding.UTF8.GetString(Pdf.IO.Filters.PdfFilterPipeline.Decode(document.Catalog!.GetStream(PdfName.Metadata)!, null).Span);

    /// <summary>The table's merges, with one that gives the output a structure, as the structure's merge does for tagged parts.</summary>
    private static CatalogMerge[] Structured
    {
        get
        {
            var layers = new OptionalContentMerge();
            var intents = new OutputIntentsMerge();
            return [layers, intents, new StructureStandIn(), new MetadataMerge(intents, layers, new AttachmentsMerge(documentFiles: true), new DestinationsMerge(), PdfStructurePolicy.Nest)];
        }
    }

    private static List<(string Message, int? Part)> Removed(PdfSaveResult result) =>
        [.. result.Report.Entries.Where(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved).Select(entry => (entry.Message, entry.Part))];

    private static (PdfSaveResult Result, PdfDocument Merged) Merge(params PdfDocument[] documents) => Merge(null, null, documents);

    private static (PdfSaveResult Result, PdfDocument Merged) Merge(CatalogMerge[]? merges, params PdfDocument[] documents) =>
        Merge(null, merges, documents);

    private static (PdfSaveResult Result, PdfDocument Merged) Merge(AssemblySettings settings, params PdfDocument[] documents) =>
        Merge(settings, null, documents);

    private static (PdfSaveResult Result, PdfDocument Merged) Merge(AssemblySettings? settings, CatalogMerge[]? merges, PdfDocument[] documents)
    {
        var parts = new PageAssemblyWriter.Part[documents.Length];

        for (var i = 0; i < documents.Length; i++)
        {
            parts[i] = new(documents[i], [0]);
        }

        var output = new MemoryStream();
        var result = PageAssemblyWriter.Write(parts, output, null, default, settings, merges);
        return (result, new PdfReader().Open(output.ToArray()));
    }

    /// <summary>Gives the output a structure tree and marks it tagged, as the structure's merge does.</summary>
    private sealed class StructureStandIn : CatalogMerge
    {
        public override bool Owns(PdfName key) => key == PdfName.StructTreeRoot || key == PdfName.MarkInfo;

        public override void Write(CatalogOutput output)
        {
            var mark = new PdfDictionary(1);
            mark.Set(PdfName.Get("Marked"), PdfBoolean.True);
            var root = new PdfDictionary(1);
            root.Set(PdfName.Type, PdfName.StructTreeRoot);
            output.Catalog.Set(PdfName.StructTreeRoot, root);
            output.Catalog.Set(PdfName.MarkInfo, mark);
        }
    }
}
