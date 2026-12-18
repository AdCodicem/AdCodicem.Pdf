using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO.Filters;
using AdCodicem.Pdf.Metadata;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The caller's metadata in a document made of parts (#1037): <see cref="PdfAssemblyOptions.Information"/> replaces the base
/// part's <c>/Info</c>, <see cref="PdfAssemblyOptions.Metadata"/> its packet, and the two forms are kept in step as a save
/// keeps them.
/// </summary>
public class AssemblyMetadataTests
{
    private static readonly PdfName Title = PdfName.Get("Title");
    private static readonly PdfName Author = PdfName.Get("Author");
    private static readonly PdfName Creator = PdfName.Get("Creator");
    private static readonly PdfName Producer = PdfName.Get("Producer");
    private static readonly PdfName CreationDate = PdfName.Get("CreationDate");
    private static readonly PdfName ModDate = PdfName.Get("ModDate");

    /// <summary>A base whose two forms agree, with an entry and a property of its own, and the packet's document identifier.</summary>
    private const string BaseInfo = "<< /Title (Contrat) /Author (Jean) /Creator (Word) /Producer (Print To PDF) /Trapped /False /Company (ACME) /CreationDate (D:20240102030405Z) >>";

    private static readonly string BasePacket = Packet(
        TitleOf("Contrat") + "<dc:creator><rdf:Seq><rdf:li>Jean</rdf:li></rdf:Seq></dc:creator>"
        + "<xmp:CreatorTool>Word</xmp:CreatorTool><pdf:Producer>Print To PDF</pdf:Producer><pdf:Trapped>False</pdf:Trapped>"
        + "<xmp:CreateDate>2024-01-02T03:04:05Z</xmp:CreateDate><xmpMM:DocumentID>uuid:base</xmpMM:DocumentID>");

    private static readonly DateTimeOffset Moment = new(2026, 12, 18, 10, 30, 15, 123, TimeSpan.FromHours(1));

    /// <summary>Options that keep what the base gives but its metadata: no page mode nor viewer preferences of the assembly's own.</summary>
    private static readonly PdfAssemblyOptions Kept = new() { PageMode = null, ViewerPreferences = null };

    [Fact]
    public void The_information_given_replaces_the_base_s_and_leads_its_packet()
    {
        var information = new PdfDocumentInformation { Title = "Dossier", Author = "Cabinet", CreationDate = Moment, ModificationDate = Moment };

        var (report, merged) = Assemble(Kept with { Information = information }, Document(BaseInfo, BasePacket), Document(null, null));

        using (merged)
        {
            var info = merged.Info!;
            info.Keys.Select(key => key.Value).Should().BeEquivalentTo(["Title", "Author", "CreationDate", "ModDate"], "the record replaces the base's /Info whole");
            info.GetText(Title).Should().Be("Dossier");
            info.GetText(CreationDate).Should().Be("D:20261218103015+01'00");
            var packet = PacketOf(merged)!;
            packet.ValueOf(XmpProperty.Title).Should().Be("Dossier");
            packet.ValueOf(XmpProperty.Author).Should().Be("Cabinet");
            packet.ValueOf(XmpProperty.CreationDate).Should().Be("2026-12-18T10:30:15+01:00");
            packet.ValueOf(XmpProperty.ModDate).Should().Be("2026-12-18T10:30:15+01:00");
            packet.Has(XmpProperty.Creator).Should().BeFalse("an entry the base held that the record leaves out is taken out of the packet");
            packet.Has(XmpProperty.Producer).Should().BeFalse();
            packet.Has(XmpProperty.Trapped).Should().BeFalse();
            packet.Text.Should().Contain("uuid:base", "the base's other properties are kept");
            report.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Diagnostic.Code == PdfDiagnosticCode.WriteMetadataSynchronized)
                .Which.Part.Should().BeNull("the document written's metadata is no part's");
        }
    }

    [Fact]
    public void A_base_without_a_packet_is_given_one_that_holds_the_information()
    {
        var (_, merged) = Assemble(Kept with { Information = new PdfDocumentInformation { Title = "Dossier", Keywords = "a, b" } }, Document("<< /Title (Old) >>", null));

        using (merged)
        {
            merged.Info!.GetText(Title).Should().Be("Dossier");
            var stream = merged.Catalog!.GetStream(PdfName.Metadata)!;
            stream.Dictionary.GetName(PdfName.Subtype).Should().Be(PdfName.Get("XML"));
            stream.Dictionary.ContainsKey(PdfName.Filter).Should().BeFalse("a packet is written uncompressed, as PDF/A asks");
            var packet = PacketOf(merged)!;
            packet.ValueOf(XmpProperty.Title).Should().Be("Dossier");
            packet.ValueOf(XmpProperty.Keywords).Should().Be("a, b");
        }
    }

    [Fact]
    public void No_date_is_the_clock_s()
    {
        var options = Kept with { Information = new PdfDocumentInformation { Title = "Dossier" } };

        var (_, merged) = Assemble(options, out var first, Document(BaseInfo, BasePacket));
        _ = Assemble(options, out var second, Document(BaseInfo, BasePacket)).Merged;

        using (merged)
        {
            merged.Info!.ContainsKey(CreationDate).Should().BeFalse("no date given, none is written, the base's left out");
            merged.Info!.ContainsKey(ModDate).Should().BeFalse();
            var packet = PacketOf(merged)!;
            packet.Has(XmpProperty.CreationDate).Should().BeFalse();
            packet.Has(XmpProperty.ModDate).Should().BeFalse();
            second.Should().Equal(first, "the same parts and options write the same bytes");
        }
    }

    [Fact]
    public void An_information_that_gives_nothing_writes_no_dictionary()
    {
        var (_, merged) = Assemble(Kept with { Information = new PdfDocumentInformation() }, Document(BaseInfo, BasePacket));

        using (merged)
        {
            merged.Info.Should().BeNull();
            var packet = PacketOf(merged)!;
            XmpPropertyInfo.All.Where(property => packet.Has(property.Property)).Should().BeEmpty("each entry the base held is taken out of its packet");
        }
    }

    [Fact]
    public void The_packet_given_replaces_the_base_s_and_leads_its_information()
    {
        var given = Packet(TitleOf("Nouveau") + "<xmpMM:DocumentID>uuid:given</xmpMM:DocumentID>");

        var (report, merged) = Assemble(Kept with { Metadata = Encoding.UTF8.GetBytes(given) }, Document("<< /Title (Contrat) /Author (Jean) >>", BasePacket));

        using (merged)
        {
            merged.Info!.GetText(Title).Should().Be("Nouveau", "what the packet changes leads the dictionary");
            var packet = PacketOf(merged)!;
            packet.ValueOf(XmpProperty.Title).Should().Be("Nouveau");
            packet.ValueOf(XmpProperty.Author).Should().Be("Jean", "an entry the dictionary holds that the packet lacks is given to it");
            packet.Text.Should().Contain("uuid:given").And.NotContain("uuid:base", "the packet given stands in for the base's");
            report.Diagnostics.Should().Contain(diagnostic => diagnostic.Diagnostic.Code == PdfDiagnosticCode.WriteMetadataSynchronized);
        }
    }

    [Fact]
    public void A_packet_given_that_neither_form_changes_is_written_as_it_is()
    {
        var given = Encoding.UTF8.GetBytes(Packet(TitleOf("Contrat")));

        var (_, merged) = Assemble(Kept with { Metadata = given }, Document("<< /Title (Contrat) >>", null));

        using (merged)
        {
            var stream = merged.Catalog!.GetStream(PdfName.Metadata)!;
            stream.Data.GetBytes().ToArray().Should().Equal(given);
            stream.Dictionary.GetName(PdfName.Type).Should().Be(PdfName.Metadata);
        }
    }

    [Fact]
    public void Where_the_two_forms_given_disagree_the_packet_wins_reported()
    {
        var options = Kept with
        {
            Information = new PdfDocumentInformation { Title = "Information" },
            Metadata = Encoding.UTF8.GetBytes(Packet(TitleOf("Packet"))),
        };

        var (report, merged) = Assemble(options, Document("<< /Title (Contrat) >>", BasePacket));

        using (merged)
        {
            merged.Info!.GetText(Title).Should().Be("Packet", "XMP is authoritative");
            PacketOf(merged)!.ValueOf(XmpProperty.Title).Should().Be("Packet");
            report.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Diagnostic.Code == PdfDiagnosticCode.WriteMetadataConflict)
                .Which.Diagnostic.Message.Should().Contain("/Title differs from dc:title, both changed");
        }
    }

    [Fact]
    public void A_later_base_is_the_one_the_information_given_is_compared_to()
    {
        var options = Kept with { BasePart = 1, Information = new PdfDocumentInformation { Title = "Contrat", Author = "Jean" } };

        var (report, merged) = Assemble(options, Document("<< /Title (First) /Author (Other) >>", Packet(TitleOf("First"))), Document(BaseInfo, BasePacket));

        using (merged)
        {
            merged.Info!.GetText(Author).Should().Be("Jean");
            var packet = PacketOf(merged)!;
            packet.ValueOf(XmpProperty.Title).Should().Be("Contrat");
            packet.Has(XmpProperty.Creator).Should().BeFalse("the base's /Creator, left out of the record, is taken out of its packet");
            report.Diagnostics.Single(diagnostic => diagnostic.Diagnostic.Code == PdfDiagnosticCode.WriteMetadataSynchronized).Diagnostic.Message
                .Should().NotContain("/Title to dc:title", "the record gives the title the base already holds");
        }
    }

    [Fact]
    public void In_PDF_2_0_the_base_s_information_moves_to_its_packet_with_no_option_given()
    {
        var (report, merged) = Assemble(Kept with { SaveOptions = new PdfSaveOptions { Version = PdfOutputVersion.Pdf20 } }, Document("<< /Title (Contrat) /CreationDate (D:20240102030405Z) >>", null));

        using (merged)
        {
            merged.Version.Should().Be(PdfVersion.Pdf20);
            merged.Info!.Keys.Select(key => key.Value).Should().Equal(["CreationDate"], "PDF 2.0 deprecates every entry but the dates");
            var packet = PacketOf(merged)!;
            packet.ValueOf(XmpProperty.Title).Should().Be("Contrat");
            packet.ValueOf(XmpProperty.CreationDate).Should().Be("2024-01-02T03:04:05Z");
            report.Diagnostics.Should().Contain(diagnostic => diagnostic.Diagnostic.Code == PdfDiagnosticCode.WriteMetadataMovedToXmp);
        }
    }

    [Fact]
    public void In_PDF_1_7_with_no_option_given_the_base_s_two_forms_are_carried_as_they_are()
    {
        var (report, merged) = Assemble(Kept, Document("<< /Title (Contrat) >>", Packet(TitleOf("Other"))));

        using (merged)
        {
            merged.Info!.GetText(Title).Should().Be("Contrat", "a file whose two forms disagree keeps its disagreement, as a round trip does");
            PacketOf(merged)!.ValueOf(XmpProperty.Title).Should().Be("Other");
            report.Diagnostics.Should().NotContain(diagnostic => diagnostic.Diagnostic.Code.Value.StartsWith("write.metadata", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void A_base_packet_that_does_not_parse_leaves_the_two_forms_as_they_are_reported()
    {
        const string Broken = "<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"><rdf:RDF>";

        var (report, merged) = Assemble(Kept with { Information = new PdfDocumentInformation { Title = "Dossier" } }, Document("<< /Title (Contrat) >>", Broken));

        using (merged)
        {
            merged.Info!.GetText(Title).Should().Be("Dossier");
            Encoding.UTF8.GetString(merged.Catalog!.GetStream(PdfName.Metadata)!.Data.GetBytes().Span).Should().Be(Broken, "a packet that claims nothing is carried as it is");
            report.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Diagnostic.Code == PdfDiagnosticCode.WriteMetadataNotMoved)
                .Which.Diagnostic.Message.Should().Contain("not brought in step");
        }
    }

    [Fact]
    public void A_claim_of_the_packet_given_is_kept_where_every_part_makes_it_and_the_information_edits_it_once()
    {
        var options = Kept with
        {
            Information = new PdfDocumentInformation { Title = "Dossier" },
            Metadata = Encoding.UTF8.GetBytes(Packet(TitleOf("Dossier"), Claim)),
        };

        var (report, merged) = Assemble(options, Document(null, Packet(string.Empty, Claim)), Document(null, Packet(string.Empty, Claim)));

        using (merged)
        {
            var packet = PacketOf(merged)!;
            ConformanceClaims.Of(packet).PdfA.Should().Be("PDF/A-2b");
            packet.ValueOf(XmpProperty.Title).Should().Be("Dossier");
            report.Entries.Should().NotContain(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved);
        }
    }

    [Fact]
    public void A_claim_of_the_packet_given_that_a_part_breaks_is_removed_with_the_information_s_edits()
    {
        var options = Kept with
        {
            Information = new PdfDocumentInformation { Title = "Dossier" },
            Metadata = Encoding.UTF8.GetBytes(Packet(string.Empty, Claim)),
        };

        var (report, merged) = Assemble(options, Document(null, Packet(string.Empty, Claim)), Document(null, null));

        using (merged)
        {
            var packet = PacketOf(merged)!;
            ConformanceClaims.Of(packet).Should().Be(ConformanceClaims.None);
            packet.ValueOf(XmpProperty.Title).Should().Be("Dossier");
            report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved)
                .Which.Message.Should().Be("The PDF/A-2b claim was removed: part 1 claims none.");
        }
    }

    [Fact]
    public void A_claim_of_the_packet_given_that_the_base_does_not_make_is_removed()
    {
        var options = Kept with { Metadata = Encoding.UTF8.GetBytes(Packet(string.Empty, Claim)) };

        var (report, merged) = Assemble(options, Document(null, null), Document(null, Packet(string.Empty, Claim)));

        using (merged)
        {
            ConformanceClaims.Of(PacketOf(merged)!).Should().Be(ConformanceClaims.None);
            report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved)
                .Which.Should().Match<PdfOperationEntry>(entry => entry.Message == "The PDF/A-2b claim was removed: part 0 claims none." && entry.Part == 0);
        }
    }

    [Fact]
    public void A_claim_the_base_makes_that_the_packet_given_does_not_is_reported_not_carried()
    {
        var options = Kept with { Metadata = Encoding.UTF8.GetBytes(Packet(TitleOf("Dossier"))) };

        var (report, merged) = Assemble(options, Document(null, Packet(string.Empty, Claim + " xmlns:pdfuaid=\"http://www.aiim.org/pdfua/ns/id/\" pdfuaid:part=\"1\"")), Document(null, null));

        using (merged)
        {
            ConformanceClaims.Of(PacketOf(merged)!).Should().Be(ConformanceClaims.None);
            report.Entries.Where(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved).Select(entry => (entry.Message, entry.Part)).Should().Equal(
            [
                ("The base's PDF/A-2b claim was not carried: the metadata the options give stands in for the base's, and makes no PDF/A claim.", 0),
                ("The base's PDF/UA-1 claim was not carried: the metadata the options give stands in for the base's, and makes no PDF/UA claim.", 0),
            ]);
        }
    }

    [Fact]
    public void A_base_claim_that_holds_is_kept_where_the_information_given_edits_its_packet()
    {
        var (report, merged) = Assemble(Kept with { Information = new PdfDocumentInformation { Title = "Dossier" } }, Document(null, Packet(TitleOf("Contrat"), Claim)), Document(null, Packet(string.Empty, Claim)));

        using (merged)
        {
            var packet = PacketOf(merged)!;
            ConformanceClaims.Of(packet).PdfA.Should().Be("PDF/A-2b");
            packet.ValueOf(XmpProperty.Title).Should().Be("Dossier");
            report.Entries.Should().NotContain(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved);
        }
    }

    [Theory]
    [InlineData("", null, "PDF/A-4 admits no /Info without a /PieceInfo in the catalog: /CreationDate and /ModDate were left out of it, the packet holding the dates.")]
    [InlineData("/PieceInfo << /App << /LastModified (D:2020) /Private 1 >> >>", "D:20261218103015+01'00", "PDF/A-4 admits no entry of /Info but /ModDate: /CreationDate was left out of it, the packet holding the dates.")]
    public void Under_a_PDF_A_4_claim_the_information_given_keeps_no_more_than_PDF_A_4_admits(string catalog, string? modified, string message)
    {
        var claiming = Packet(string.Empty, "pdfaid:part=\"4\" pdfaid:rev=\"2020\"");
        var options = Kept with { Information = new PdfDocumentInformation { Title = "Dossier", CreationDate = Moment, ModificationDate = Moment } };

        var (report, merged) = Assemble(options, Document(null, claiming, "2.0", catalog), Document(null, claiming, "2.0"));

        using (merged)
        {
            merged.Info?.GetText(ModDate).Should().Be(modified);
            merged.Info?.Count.Should().Be(1, "/ModDate alone stands beside a /PieceInfo");
            var packet = PacketOf(merged)!;
            ConformanceClaims.Of(packet).PdfA.Should().Be("PDF/A-4");
            packet.ValueOf(XmpProperty.CreationDate).Should().Be("2026-12-18T10:30:15+01:00");
            packet.ValueOf(XmpProperty.ModDate).Should().Be("2026-12-18T10:30:15+01:00");
            packet.ValueOf(XmpProperty.Title).Should().Be("Dossier");
            report.Diagnostics.Select(diagnostic => diagnostic.Diagnostic.Message).Should().Contain(message);
        }
    }

    [Fact]
    public void A_packet_given_that_the_library_cannot_edit_is_refused_as_the_assembler_is_built()
    {
        var options = new PdfAssemblyOptions { Metadata = "<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"/>"u8.ToArray() };

        var building = () => new PdfAssembler(options);

        building.Should().Throw<ArgumentException>()
            .Which.Should().Match<ArgumentException>(exception => exception.ParamName == "options"
                && exception.Message.StartsWith("PdfAssemblyOptions.Metadata is no XMP packet the library can edit: it holds no rdf:RDF element", StringComparison.Ordinal));
    }

    [Fact]
    public void The_bytes_of_the_packet_given_are_copied_as_they_are_set()
    {
        var bytes = Encoding.UTF8.GetBytes(Packet(TitleOf("Dossier")));
        var options = new PdfAssemblyOptions { Metadata = bytes };

        bytes[0] = (byte)'!';

        options.Metadata.Span[0].Should().Be((byte)'<');
        new PdfAssemblyOptions().Metadata.IsEmpty.Should().BeTrue("none is given by default");
    }

    [Fact]
    public void A_text_with_a_lone_surrogate_is_refused()
    {
        // Built here: a theory's data would be serialized, a lone surrogate replaced on its way.
        foreach (var text in (string[])["\uD800", "a\uDC00b", "ab\uD83D"])
        {
            var setting = () => new PdfDocumentInformation { Producer = text };

            setting.Should().Throw<ArgumentException>().Which.ParamName.Should().Be("Producer");
        }
    }

    [Fact]
    public void A_text_of_a_pair_of_surrogates_is_taken()
    {
        var information = new PdfDocumentInformation { Title = "Dossier \uD83D\uDCC1", Author = "A", Subject = "S", Keywords = "K", Creator = "C", Producer = "P" };

        var info = MetadataPlanner.Info(information);

        info.GetText(Title).Should().Be("Dossier \uD83D\uDCC1");
        info.Keys.Select(key => key.Value).Should().Equal(["Title", "Author", "Subject", "Keywords", "Creator", "Producer"]);
    }

    [Theory]
    [InlineData(0, "D:20261218103015Z")]
    [InlineData(-330, "D:20261218103015-05'30")]
    public void A_date_is_written_to_the_second_with_its_offset(int offset, string expected)
    {
        var moment = new DateTimeOffset(2026, 12, 18, 10, 30, 15, 999, TimeSpan.FromMinutes(offset));

        MetadataDate.Of(moment).ToPdf().Should().Be(expected);
    }

    private const string Claim = "pdfaid:part=\"2\" pdfaid:conformance=\"B\"";

    /// <summary>A packet whose description holds <paramref name="properties"/> as elements and <paramref name="attributes"/>.</summary>
    private static string Packet(string properties, string attributes = "") => $"""
        <?xpacket begin="" id="W5M0MpCehiHzreSzNTczkc9d"?>
        <x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
        <rdf:Description rdf:about="" xmlns:dc="http://purl.org/dc/elements/1.1/" xmlns:xmp="http://ns.adobe.com/xap/1.0/" xmlns:pdf="http://ns.adobe.com/pdf/1.3/" xmlns:xmpMM="http://ns.adobe.com/xap/1.0/mm/" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/" {attributes}>{properties}</rdf:Description>
        </rdf:RDF></x:xmpmeta>
        <?xpacket end="w"?>
        """;

    private static string TitleOf(string text) => $"<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">{text}</rdf:li></rdf:Alt></dc:title>";

    /// <summary>A document of one page with the document information dictionary <paramref name="info"/> and the packet <paramref name="packet"/>, each where it is not null.</summary>
    private static PdfDocument Document(string? info, string? packet, string version = "1.7", string catalog = "")
    {
        var builder = new TestPdfBuilder()
            .WithObject(1, $"<< /Type /Catalog /Pages 2 0 R {(packet is null ? string.Empty : "/Metadata 5 0 R")} {catalog} >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 100 100] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>");

        if (info is not null)
        {
            builder.WithObject(4, info);
        }

        if (packet is not null)
        {
            builder.Stream(5, "/Type /Metadata /Subtype /XML", Encoding.UTF8.GetBytes(packet));
        }

        return new PdfReader().Open(builder.BuildClassic(rootNumber: 1, trailerEntries: info is null ? null : "/Info 4 0 R", version: version));
    }

    private static XmpPacket? PacketOf(PdfDocument document) =>
        document.Catalog!.GetStream(PdfName.Metadata) is { } stream ? XmpPacketReader.Read(PdfFilterPipeline.Decode(stream, null).Span, out _) : null;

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
