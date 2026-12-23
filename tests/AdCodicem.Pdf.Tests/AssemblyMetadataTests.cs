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

    [Theory]
    [InlineData("1.7")]
    [InlineData("2.0")]
    public void The_information_given_takes_out_of_the_packet_what_the_base_s_packet_alone_held(string version)
    {
        var packet = Packet(
            TitleOf("Contrat") + "<dc:creator><rdf:Seq><rdf:li>Jean</rdf:li></rdf:Seq></dc:creator><xmp:CreatorTool>Word</xmp:CreatorTool>"
            + "<pdf:Producer>Print To PDF</pdf:Producer><xmp:CreateDate>2024-01-02T03:04:05Z</xmp:CreateDate>"
            + "<xmp:ModifyDate>2024-01-03T03:04:05Z</xmp:ModifyDate><xmpMM:DocumentID>uuid:base</xmpMM:DocumentID>");

        var (_, merged) = Assemble(Kept with { Information = new PdfDocumentInformation { Title = "Dossier" } }, Document(null, packet, version));

        using (merged)
        {
            if (version == "2.0")
            {
                merged.Info.Should().BeNull("PDF 2.0 keeps the dates alone in the dictionary, and the record gives none");
            }
            else
            {
                merged.Info!.Keys.Select(key => key.Value).Should().Equal(["Title"], "the record replaces the base's information whole, its packet's included");
            }

            var written = PacketOf(merged)!;
            written.ValueOf(XmpProperty.Title).Should().Be("Dossier");

            foreach (var property in new[] { XmpProperty.Author, XmpProperty.Creator, XmpProperty.Producer, XmpProperty.CreationDate, XmpProperty.ModDate })
            {
                written.Has(property).Should().BeFalse($"the base's packet alone held {property}, which the record leaves out");
            }

            written.Text.Should().Contain("uuid:base", "the base's other properties are kept");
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
    public void A_packet_given_in_place_of_a_base_packet_that_does_not_parse_leads_the_information()
    {
        const string Broken = "<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"><rdf:RDF>";

        var (report, merged) = Assemble(Kept with { Metadata = Encoding.UTF8.GetBytes(Packet(TitleOf("Dossier"))) }, Document("<< /Title (Contrat) >>", Broken));

        using (merged)
        {
            merged.Info!.GetText(Title).Should().Be("Dossier", "the packet given stands in for the base's, which does not parse");
            PacketOf(merged)!.ValueOf(XmpProperty.Title).Should().Be("Dossier");
            report.Diagnostics.Should().NotContain(diagnostic => diagnostic.Diagnostic.Code == PdfDiagnosticCode.WriteMetadataNotMoved);
        }
    }

    [Fact]
    public void A_base_packet_the_information_given_edits_is_written_once_edited()
    {
        var (_, merged) = Assemble(Kept with { Information = new PdfDocumentInformation { Title = "Dossier" } }, out var bytes, Document(null, Packet(TitleOf("Contrat"))));

        using (merged)
        {
            PacketOf(merged)!.ValueOf(XmpProperty.Title).Should().Be("Dossier");
            Encoding.ASCII.GetString(bytes).Should().NotContain("Contrat", "the base's packet, which the settling edits, is not written as well, unedited and unnamed");
        }
    }

    [Fact]
    public void A_claim_of_the_packet_given_is_kept_where_every_part_makes_it_beside_the_information_given()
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
            if (modified is null)
            {
                merged.Info.Should().BeNull("PDF/A-4 admits no /Info without a /PieceInfo");
            }
            else
            {
                merged.Info!.Keys.Select(key => key.Value).Should().Equal(["ModDate"], "/ModDate alone stands beside a /PieceInfo");
                merged.Info!.GetText(ModDate).Should().Be(modified);
                merged.Catalog!.ContainsKey(PdfName.Get("PieceInfo")).Should().BeTrue("the base's /PieceInfo is carried, which /ModDate stands beside");
            }

            var packet = PacketOf(merged)!;
            ConformanceClaims.Of(packet).PdfA.Should().Be("PDF/A-4");
            packet.ValueOf(XmpProperty.CreationDate).Should().Be("2026-12-18T10:30:15+01:00");
            packet.ValueOf(XmpProperty.ModDate).Should().Be("2026-12-18T10:30:15+01:00");
            packet.ValueOf(XmpProperty.Title).Should().Be("Dossier");
            report.Diagnostics.Select(diagnostic => diagnostic.Diagnostic.Message).Should().Contain(message);
        }
    }

    [Theory]
    [InlineData(false, 0, false, true)]
    [InlineData(true, 1, true, true)]
    [InlineData(true, 0, true, false)]
    [InlineData(false, 1, false, false)]
    public async Task The_information_held_for_a_PDF_A_4_claim_reaches_the_trailer_however_the_document_is_written(bool objectStreams, int basePart, bool asynchronous, bool holds)
    {
        var claiming = Packet(string.Empty, "pdfaid:part=\"4\" pdfaid:rev=\"2020\"");
        PdfDocument Base() => Document("<< /CreationDate (D:20200101000000Z) /ModDate 6 0 R >>", claiming, "2.0", "/PieceInfo << /App << /LastModified (D:2020) /Private 1 >> >>", "(D:20210101000000Z)");
        var other = holds ? Base() : Document(null, null, "2.0");
        PdfDocument[] documents = basePart == 0 ? [Base(), other] : [other, Base()];
        var options = Kept with
        {
            BasePart = basePart,
            SaveOptions = objectStreams ? new PdfSaveOptions { ObjectStreams = PdfObjectStreamMode.Generate, CrossReference = PdfCrossReferenceFormat.Stream } : Kept.SaveOptions,
        };
        var assembler = new PdfAssembler(options);
        var plan = assembler.Analyze([.. documents.Select(document => PdfAssemblyPart.FromDocument(document))], cancellationToken: TestContext.Current.CancellationToken);
        using var output = new MemoryStream();
        _ = asynchronous
            ? await assembler.WriteAsync(plan, output, cancellationToken: TestContext.Current.CancellationToken)
            : assembler.Write(plan, output, cancellationToken: TestContext.Current.CancellationToken);

        foreach (var document in documents)
        {
            document.Dispose();
        }

        using var merged = new PdfReader().Open(output.ToArray(), cancellationToken: TestContext.Current.CancellationToken);
        ConformanceClaims.Of(PacketOf(merged)!).PdfA.Should().Be(holds ? "PDF/A-4" : null);
        merged.Info!.Keys.Select(key => key.Value).Should().Equal(holds ? ["ModDate"] : ["CreationDate", "ModDate"], "the claim, once settled, says what the dictionary keeps");
        merged.Info!.GetText(ModDate).Should().Be("D:20210101000000Z", "the value the base's entry named is carried");
    }

    [Fact]
    public void A_PDF_A_4_claim_on_a_document_written_before_PDF_2_0_leaves_the_information_whole()
    {
        // PDF/A-4 files are PDF 2.0: a claim on an earlier version is the input's error, which M06 does not repair.
        var claiming = Packet(string.Empty, "pdfaid:part=\"4\" pdfaid:rev=\"2020\"");
        var options = Kept with { Information = new PdfDocumentInformation { Title = "Dossier" } };

        var (report, merged) = Assemble(options, Document(null, claiming), Document(null, claiming));

        using (merged)
        {
            merged.Version.Should().Be(PdfVersion.Pdf17);
            merged.Info!.GetText(Title).Should().Be("Dossier");
            ConformanceClaims.Of(PacketOf(merged)!).PdfA.Should().Be("PDF/A-4");
            report.Diagnostics.Select(diagnostic => diagnostic.Diagnostic.Message).Should().NotContain(message => message.StartsWith("PDF/A-4 admits", StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData("<< /Foo (1) >>", "PDF/A-4 admits no /Info without a /PieceInfo in the catalog: one entry of its own was left out of it, the packet holding the dates.")]
    [InlineData("<< /Foo (1) /Bar (2) >>", "PDF/A-4 admits no /Info without a /PieceInfo in the catalog: 2 entries of its own were left out of it, the packet holding the dates.")]
    [InlineData("<< /CreationDate (D:20200101) /Foo (1) >>", "PDF/A-4 admits no /Info without a /PieceInfo in the catalog: /CreationDate and one entry of its own were left out of it, the packet holding the dates.")]
    public void Under_a_PDF_A_4_claim_the_base_s_own_entries_are_counted_out_of_the_information(string info, string message)
    {
        var claiming = Packet(string.Empty, "pdfaid:part=\"4\" pdfaid:rev=\"2020\"");

        var (report, merged) = Assemble(Kept, Document(info, claiming, "2.0"), Document(null, claiming, "2.0"));

        using (merged)
        {
            merged.Info.Should().BeNull("PDF/A-4 admits no /Info without a /PieceInfo");
            ConformanceClaims.Of(PacketOf(merged)!).PdfA.Should().Be("PDF/A-4");
            report.Diagnostics.Select(diagnostic => diagnostic.Diagnostic.Message).Should().Contain(message);
        }
    }

    [Fact]
    public void Under_a_PDF_A_4_claim_a_part_breaks_the_information_is_written_as_an_assembly_with_no_claim_writes_it()
    {
        // The claim falls before any page is copied: the dictionary is not held, and is written as any other assembly writes
        // it, entry for entry, whatever it holds.
        const string Info = "<< /Title (Rapport) /Department (Ventes) /Parent (Cabinet Martin) >>";
        var claiming = Packet(string.Empty, "pdfaid:part=\"4\" pdfaid:rev=\"2020\"");

        var (report, claimed) = Assemble(Kept, Document(Info, claiming, "2.0"), Document(null, null, "2.0"));
        var (_, unclaimed) = Assemble(Kept, Document(Info, Packet(string.Empty), "2.0"), Document(null, null, "2.0"));

        using (claimed)
        using (unclaimed)
        {
            report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved).Which.Message.Should().Be("The PDF/A-4 claim was removed: part 1 claims none.");
            claimed.Info!.Keys.Select(key => key.Value).Should().Equal(unclaimed.Info!.Keys.Select(key => key.Value));
            claimed.Info!.GetText(PdfName.Get("Department")).Should().Be("Ventes");
        }
    }

    [Fact]
    public void The_information_held_for_a_PDF_A_4_claim_is_carried_by_the_base_s_copy_alone()
    {
        // A later part's copy makes its links absolute against its own base URI: the dictionary, the base's, is out of its reach.
        var claiming = Packet(string.Empty, "pdfaid:part=\"4\" pdfaid:rev=\"2020\"");
        var later = Document(null, claiming, "2.0", "/OCProperties << /OCGs [6 0 R] /D << /ON [6 0 R] >> >> /URI << /Base (https://example.org/) >>", "<< /Type /OCG /Name (Calque) >>");

        var (report, merged) = Assemble(Kept, Document("<< /ModDate (D:20210101000000Z) /Link << /S /URI /URI (annexe.html) >> >>", claiming, "2.0"), later);

        using (merged)
        {
            report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved, "the claim falls once every part is written, the dictionary written whole");
            merged.Info!.GetDictionary(PdfName.Get("Link"))!.GetText(PdfName.Get("URI")).Should().Be("annexe.html");
        }
    }

    [Theory]
    [InlineData(false, "The PDF/A-4 claim was removed: part 1 claims none.")]
    [InlineData(true, "The PDF/A-4 claim was removed: the merged layers' default configuration has no name, the base having no layers.")]
    public void Under_a_PDF_A_4_claim_that_falls_the_information_given_is_written_as_PDF_2_0_keeps_it(bool layered, string removal)
    {
        var claiming = Packet(string.Empty, "pdfaid:part=\"4\" pdfaid:rev=\"2020\"");
        var options = Kept with { Information = new PdfDocumentInformation { Title = "Dossier", CreationDate = Moment, ModificationDate = Moment } };
        var second = layered
            ? Document(null, claiming, "2.0", "/OCProperties << /OCGs [6 0 R] /D << /ON [6 0 R] >> >>", "<< /Type /OCG /Name (Calque) >>")
            : Document(null, null, "2.0");

        var (report, merged) = Assemble(options, Document(null, claiming, "2.0"), second);

        using (merged)
        {
            merged.Info!.Keys.Select(key => key.Value).Should().Equal(["CreationDate", "ModDate"], "PDF 2.0 keeps the two dates in the dictionary, and no PDF/A-4 claim stands");
            ConformanceClaims.Of(PacketOf(merged)!).PdfA.Should().BeNull();
            report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved).Which.Message.Should().Be(removal);
            report.Diagnostics.Select(diagnostic => diagnostic.Diagnostic.Message).Should().NotContain(message => message.StartsWith("PDF/A-4 admits", StringComparison.Ordinal));
        }
    }

    [Theory]
    [InlineData("<dc:title xmlns:dc=\"http://purl.org/dc/elements/1.1/\"><rdf:Alt><rdf:li xml:lang=\"x-default\">Rapport</rdf:li></rdf:Alt></dc:title>", null, true)]
    [InlineData("<dc:title><rdf:Alt><rdf:li><rdf:value>Rapport</rdf:value></rdf:li></rdf:Alt></dc:title>", null, true)]
    [InlineData("<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\"></rdf:li><rdf:li xml:lang=\"fr\">Rapport</rdf:li></rdf:Alt></dc:title>", null, true)]
    [InlineData("<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\"></rdf:li><rdf:li xml:lang=\"fr\">R</rdf:li></rdf:Alt></dc:title>", null, true)]
    [InlineData("<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\"></rdf:li></rdf:Alt></dc:title><dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">Rapport</rdf:li></rdf:Alt></dc:title>", null, true)]
    [InlineData("<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\"></rdf:li></rdf:Alt></dc:title>", "<< /Title (Rapport) >>", true)]
    [InlineData("<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\"></rdf:li></rdf:Alt></dc:title>", null, false)]
    [InlineData("<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\"></rdf:li><rdf:li xml:lang=\"fr\"></rdf:li></rdf:Alt></dc:title>", null, false)]
    public void A_PDF_UA_claim_falls_with_a_title_the_information_takes_out_in_whatever_form_the_packet_held_it(string title, string? info, bool removed)
    {
        var claiming = Packet(title, "xmlns:pdfuaid=\"http://www.aiim.org/pdfua/ns/id/\" pdfuaid:part=\"1\"");
        const string Tagged = "/StructTreeRoot << /Type /StructTreeRoot >> /MarkInfo << /Marked true >>";
        var options = Kept with { Information = new PdfDocumentInformation { Author = "Cabinet" } };
        var removal = removed ? "The PDF/UA-1 claim was removed: the document information given takes out the title (dc:title), which PDF/UA asks for." : null;

        var (report, merged) = Assemble(options, Document(info, claiming, catalog: Tagged), Document(null, claiming, catalog: Tagged));

        using (merged)
        {
            var packet = PacketOf(merged)!;
            packet.Has(XmpProperty.Title).Should().Be(!removed, "a title held in any form or language is taken out, an empty one alone carrying none");
            ConformanceClaims.Of(packet).PdfUA.Should().Be(removal is null ? "PDF/UA-1" : null);
            report.Entries.Where(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved).Select(entry => entry.Message)
                .Should().Equal(removal is null ? [] : [removal]);
        }
    }

    [Fact]
    public void An_entry_the_base_s_packet_holds_in_a_form_the_library_does_not_read_is_taken_out_with_the_information_given()
    {
        var unread = Packet("<dc:creator><rdf:Seq><rdf:li><rdf:value>Bob</rdf:value></rdf:li></rdf:Seq></dc:creator>");

        var (_, merged) = Assemble(Kept with { Information = new PdfDocumentInformation { Title = "Dossier" } }, Document(null, unread), Document(null, null));

        using (merged)
        {
            var packet = PacketOf(merged)!;
            packet.Has(XmpProperty.Author).Should().BeFalse("the dictionary given replaces the base's whole, the author left out");
            packet.ValueOf(XmpProperty.Title).Should().Be("Dossier");
            merged.Info!.ContainsKey(Author).Should().BeFalse();
        }
    }

    [Theory]
    [InlineData(null, "Bob", "Alice", "/Author removed, dc:creator changed")]
    [InlineData(null, "Bob", "Bob", null)]
    [InlineData("<< /Author (Bob) >>", null, "Alice", "/Author removed, dc:creator changed")]
    [InlineData("<< /Author (Bob) >>", "", "Alice", "/Author removed, dc:creator changed")]
    public void A_property_of_the_packet_given_in_a_form_the_library_does_not_read_is_a_change_unless_written_as_the_base_s(string? info, string? basePacket, string author, string? conflict)
    {
        static string Creator(string name) => Packet($"<dc:creator><rdf:Seq><rdf:li><rdf:value>{name}</rdf:value></rdf:li></rdf:Seq></dc:creator>");
        var options = Kept with { Information = new PdfDocumentInformation { Title = "Dossier" }, Metadata = Encoding.UTF8.GetBytes(Creator(author)) };
        var held = basePacket switch
        {
            null => null,
            "" => Packet(TitleOf("Contrat")),
            _ => Creator(basePacket),
        };

        var (report, merged) = Assemble(options, Document(info, held), Document(null, null));

        using (merged)
        {
            var packet = PacketOf(merged)!;
            packet.Has(XmpProperty.Author).Should().Be(conflict is not null, "the packet's own change is kept, the base's author left out of the information taken out");
            packet.Text.Contains(author, StringComparison.Ordinal).Should().Be(conflict is not null);
            report.Diagnostics.Where(diagnostic => diagnostic.Diagnostic.Code == PdfDiagnosticCode.WriteMetadataConflict).Select(diagnostic => diagnostic.Diagnostic.Message)
                .Should().Equal(conflict is null ? [] : [$"{conflict}: the XMP metadata, which is authoritative, was kept, and /Info given its value where it could hold it."]);
        }
    }

    [Theory]
    [InlineData(null, "<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\"></rdf:li><rdf:li xml:lang=\"fr\">Rapport</rdf:li></rdf:Alt></dc:title>", "<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\"></rdf:li><rdf:li xml:lang=\"fr\">Nouveau rapport</rdf:li></rdf:Alt></dc:title>", null, "/Title removed, dc:title changed", null, "", "Nouveau rapport")]
    [InlineData(null, "<dc:title/><dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">Rapport</rdf:li></rdf:Alt></dc:title>", "<dc:title/><dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">Nouveau rapport</rdf:li></rdf:Alt></dc:title>", null, "/Title removed, dc:title changed", "Nouveau rapport", "Nouveau rapport", "Nouveau rapport")]
    [InlineData(null, "<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">Report</rdf:li></rdf:Alt></dc:title><dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">Report</rdf:li></rdf:Alt></dc:title>", "<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">Report</rdf:li></rdf:Alt></dc:title><dc:title/>", null, "/Title removed, dc:title changed", "Report", "Report", "Report")]
    [InlineData(null, "<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">Report</rdf:li></rdf:Alt></dc:title><dc:title/>", "<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">Report</rdf:li></rdf:Alt></dc:title><dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">Report</rdf:li></rdf:Alt></dc:title>", null, "/Title removed, dc:title changed", "Report", "Report", "Report")]
    [InlineData(null, "<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">Report</rdf:li><rdf:li xml:lang=\"fr\">Rapport</rdf:li></rdf:Alt></dc:title>", "<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">Report</rdf:li><rdf:li xml:lang=\"fr\">Nouveau rapport</rdf:li></rdf:Alt></dc:title>", null, "/Title removed, dc:title changed", "Report", "Report", "Nouveau rapport")]
    [InlineData("<< /Title (Rapport) >>", null, "<dc:title><rdf:Alt><rdf:li xml:lang=\"fr\">Nouveau rapport</rdf:li></rdf:Alt></dc:title>", null, "/Title removed, dc:title changed", "Nouveau rapport", "Nouveau rapport", "Nouveau rapport")]
    [InlineData(null, "<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\"></rdf:li><rdf:li xml:lang=\"fr\">Rapport</rdf:li></rdf:Alt></dc:title>", "<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\"></rdf:li><rdf:li xml:lang=\"fr\">Nouveau rapport</rdf:li></rdf:Alt></dc:title>", "Dossier", null, "Dossier", "Dossier", "Nouveau rapport")]
    [InlineData(null, "<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">Report</rdf:li></rdf:Alt></dc:title>", "<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">Report</rdf:li><rdf:li xml:lang=\"fr\">Nouveau rapport</rdf:li></rdf:Alt></dc:title>", null, "/Title removed, dc:title changed", "Report", "Report", "Nouveau rapport")]
    [InlineData(null, "<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">Report</rdf:li><rdf:li xml:lang=\"fr\">Rapport</rdf:li></rdf:Alt></dc:title>", "<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">Report</rdf:li></rdf:Alt></dc:title>", null, "/Title removed, dc:title changed", "Report", "Report", "Report")]
    [InlineData(null, "<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">Report</rdf:li><rdf:li xml:lang=\"fr\">Rapport</rdf:li></rdf:Alt></dc:title>", "<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">Report</rdf:li><rdf:li xml:lang=\"de\">Rapport</rdf:li></rdf:Alt></dc:title>", null, "/Title removed, dc:title changed", "Report", "Report", "xml:lang=\"de\"")]
    public void A_title_the_packet_given_changes_in_any_language_or_place_is_kept_beside_the_information_given(
        string? info, string? basePacket, string title, string? given, string? conflict, string? written, string value, string kept)
    {
        var options = Kept with { Information = new PdfDocumentInformation { Title = given, Author = "Cabinet" }, Metadata = Encoding.UTF8.GetBytes(Packet(title)) };

        var (report, merged) = Assemble(options, Document(info, basePacket is null ? null : Packet(basePacket)), Document(null, null));

        using (merged)
        {
            var packet = PacketOf(merged)!;
            packet.Text.Should().Contain(kept, "the packet's own change is kept");
            packet.ValueOf(XmpProperty.Title).Should().Be(value, "an empty default value takes the information's, and is kept where it gives none");
            merged.Info!.GetText(Title).Should().Be(written, "the dictionary takes the information's title, or else the packet's default value where it holds one");
            report.Diagnostics.Where(diagnostic => diagnostic.Diagnostic.Code == PdfDiagnosticCode.WriteMetadataConflict).Select(diagnostic => diagnostic.Diagnostic.Message)
                .Should().Equal(conflict is null ? [] : [$"{conflict}: the XMP metadata, which is authoritative, was kept, and /Info given its value where it could hold it."]);
        }
    }

    [Theory]
    [InlineData("1.7")]
    [InlineData("2.0")]
    public void An_empty_default_title_of_the_packet_given_takes_the_dictionary_s_its_other_languages_kept(string version)
    {
        const string Translated = "<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\"></rdf:li><rdf:li xml:lang=\"fr\">Document de test</rdf:li></rdf:Alt></dc:title>";
        var options = Kept with { Metadata = Encoding.UTF8.GetBytes(Packet(Translated)) };

        var (report, merged) = Assemble(options, Document("<< /Title (Contrat) >>", Packet(TitleOf("Contrat")), version), Document(null, null, version));

        using (merged)
        {
            var packet = PacketOf(merged)!;
            packet.ValueOf(XmpProperty.Title).Should().Be("Contrat", "the dictionary's value takes the empty one's place, as a save gives it");
            packet.OtherLanguagesOf(XmpProperty.Title).Should().Equal([new XmpLanguageItem("fr", "Document de test")]);
            (merged.Info?.GetText(Title)).Should().Be(version == "2.0" ? null : "Contrat");
            report.Diagnostics.Should().NotContain(diagnostic => diagnostic.Diagnostic.Code == PdfDiagnosticCode.WriteMetadataConflict);
        }
    }

    [Fact]
    public void A_title_the_packet_given_holds_as_the_base_s_did_in_another_language_but_for_the_case_of_its_tag_is_taken_out()
    {
        var options = Kept with
        {
            Information = new PdfDocumentInformation { Author = "Cabinet" },
            Metadata = Encoding.UTF8.GetBytes(Packet("<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">Report</rdf:li><rdf:li xml:lang=\"fr-fr\">Rapport</rdf:li></rdf:Alt></dc:title>")),
        };

        var (_, merged) = Assemble(options, Document(null, Packet("<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">Report</rdf:li><rdf:li xml:lang=\"fr-FR\">Rapport</rdf:li></rdf:Alt></dc:title>")), Document(null, null));

        using (merged)
        {
            PacketOf(merged)!.Has(XmpProperty.Title).Should().BeFalse("a language's tag tells it apart but for case: the packet changed nothing");
        }
    }

    [Fact]
    public void A_title_the_packet_given_holds_as_the_base_s_did_in_another_language_is_taken_out_with_the_information_given()
    {
        const string Title = "<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\"></rdf:li><rdf:li xml:lang=\"fr\">Rapport</rdf:li></rdf:Alt></dc:title>";
        var options = Kept with { Information = new PdfDocumentInformation { Author = "Cabinet" }, Metadata = Encoding.UTF8.GetBytes(Packet(Title)) };

        var (report, merged) = Assemble(options, Document(null, Packet(Title)), Document(null, null));

        using (merged)
        {
            PacketOf(merged)!.Has(XmpProperty.Title).Should().BeFalse("the base held the title, which the information leaves out and the packet does not change");
            report.Diagnostics.Should().NotContain(diagnostic => diagnostic.Diagnostic.Code == PdfDiagnosticCode.WriteMetadataConflict);
        }
    }

    [Theory]
    [InlineData("Contract", "Dossier", "fr")]
    [InlineData("Dossier", "Dossier", "fr")]
    [InlineData("Dossier", "Dossier", "x-default")]
    [InlineData("", "Dossier", "fr")]
    public void An_entry_the_information_gives_replaces_the_base_s_property_in_every_language(string held, string given, string other)
    {
        string Translated(string name, string value) => $"<dc:{name}><rdf:Alt><rdf:li xml:lang=\"x-default\">{value}</rdf:li><rdf:li xml:lang=\"{other}\">Contrat</rdf:li></rdf:Alt></dc:{name}>";
        var options = Kept with { Information = new PdfDocumentInformation { Title = given, Subject = given } };

        var (report, merged) = Assemble(options, Document(null, Packet(Translated("title", held) + Translated("description", held))), Document(null, null));

        using (merged)
        {
            var packet = PacketOf(merged)!;
            packet.Text.Should().NotContain("Contrat", "a reader that picks the title by locale would show the base's");
            packet.ValueOf(XmpProperty.Title).Should().Be(given);
            packet.ValueOf(XmpProperty.Subject).Should().Be(given);
            report.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Diagnostic.Code == PdfDiagnosticCode.WriteMetadataSynchronized)
                .Which.Diagnostic.Message.Should().Contain("/Title to dc:title");
        }
    }

    [Fact]
    public void An_entry_given_as_the_base_s_packet_held_it_at_two_places_is_written_once()
    {
        var options = Kept with { Information = new PdfDocumentInformation { Title = "Dossier" } };

        var (_, merged) = Assemble(options, Document(null, Packet(TitleOf("Dossier") + TitleOf("Contrat"))), Document(null, null));

        using (merged)
        {
            PacketOf(merged)!.SpansOf(XmpProperty.Title).Should().ContainSingle();
            PacketOf(merged)!.ValueOf(XmpProperty.Title).Should().Be("Dossier");
        }
    }

    [Fact]
    public void A_title_the_base_s_packet_holds_in_one_language_alone_is_given_as_the_default()
    {
        var packet = Packet("<dc:title><rdf:Alt><rdf:li xml:lang=\"fr\">Dossier</rdf:li></rdf:Alt></dc:title>");

        var (_, merged) = Assemble(Kept with { Information = new PdfDocumentInformation { Title = "Dossier" } }, Document(null, packet), Document(null, null));

        using (merged)
        {
            PacketOf(merged)!.ValueOf(XmpProperty.Title).Should().Be("Dossier");
            PacketOf(merged)!.OtherLanguagesOf(XmpProperty.Title).Should().BeEmpty();
        }
    }

    [Fact]
    public void Values_the_base_s_packet_holds_already_are_left_as_they_stand()
    {
        // Several authors are no translations, and empty titles hold nothing to clear.
        var packet = Packet(
            "<dc:creator><rdf:Seq><rdf:li>Jean</rdf:li><rdf:li>Bob</rdf:li></rdf:Seq></dc:creator>"
            + "<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\"></rdf:li><rdf:li xml:lang=\"fr\"></rdf:li></rdf:Alt></dc:title>");
        var options = Kept with { Information = new PdfDocumentInformation { Author = "Jean; Bob", Title = string.Empty } };

        var (report, merged) = Assemble(options, Document("<< /Title (Contrat) >>", packet), Document(null, null));

        using (merged)
        {
            report.Diagnostics.Should().NotContain(diagnostic => diagnostic.Diagnostic.Code == PdfDiagnosticCode.WriteMetadataSynchronized);
            PacketOf(merged)!.ItemCountOf(XmpProperty.Title).Should().Be(2);
        }
    }

    [Fact]
    public void A_save_leaves_the_languages_of_a_title_its_caller_sets_as_the_packet_holds_it()
    {
        var packet = Packet("<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\">Dossier</rdf:li><rdf:li xml:lang=\"fr\">Affaire</rdf:li></rdf:Alt></dc:title>");
        using var document = Document("<< /Title (Contrat) >>", packet);
        var info = document.Info!.Clone();
        info.Set(Title, PdfString.FromText("Dossier"));
        document.SetInfo(info);
        using var output = new MemoryStream();

        var result = document.Save(output, cancellationToken: TestContext.Current.CancellationToken);

        result.Diagnostics.Should().NotContain(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteMetadataSynchronized);
        using var saved = new PdfReader().Open(output.ToArray(), cancellationToken: TestContext.Current.CancellationToken);
        PacketOf(saved)!.OtherLanguagesOf(XmpProperty.Title).Should().Equal([new XmpLanguageItem("fr", "Affaire")]);
    }

    [Fact]
    public void Several_authors_of_the_base_s_packet_are_replaced_item_by_item()
    {
        var options = Kept with { Information = new PdfDocumentInformation { Author = "Cabinet; Martin" } };
        var packet = Packet("<dc:creator><rdf:Seq><rdf:li>Jean</rdf:li><rdf:li>Bob</rdf:li></rdf:Seq></dc:creator>");

        var (_, merged) = Assemble(options, Document(null, packet), Document(null, null));

        using (merged)
        {
            PacketOf(merged)!.ValueOf(XmpProperty.Author).Should().Be("Cabinet; Martin");
            PacketOf(merged)!.ItemCountOf(XmpProperty.Author).Should().Be(2);
        }
    }

    [Theory]
    [InlineData("1.7", "fr")]
    [InlineData("2.0", "fr")]
    [InlineData("1.7", null)]
    public void An_empty_title_given_clears_the_base_s_in_every_language(string version, string? language)
    {
        var translation = language is null ? string.Empty : $"<rdf:li xml:lang=\"{language}\">Rapport</rdf:li>";
        var packet = Packet($"<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\"></rdf:li>{translation}</rdf:Alt></dc:title>");

        var (report, merged) = Assemble(Kept with { Information = new PdfDocumentInformation { Title = string.Empty } }, Document(null, packet, version), Document(null, null, version));

        using (merged)
        {
            PacketOf(merged)!.Has(XmpProperty.Title).Should().Be(language is null, "an empty title with no other text is what the caller asks for already");
            report.Diagnostics.Select(diagnostic => diagnostic.Diagnostic.Message).Any(message => message.Contains("dc:title cleared as /Title is", StringComparison.Ordinal))
                .Should().Be(language is not null);
        }
    }

    [Fact]
    public void A_translation_the_packet_given_changes_is_kept_beside_an_empty_title_given_reported()
    {
        var options = Kept with
        {
            Information = new PdfDocumentInformation { Title = string.Empty },
            Metadata = Encoding.UTF8.GetBytes(Packet("<dc:title><rdf:Alt><rdf:li xml:lang=\"x-default\"></rdf:li><rdf:li xml:lang=\"fr\">Nouveau rapport</rdf:li></rdf:Alt></dc:title>")),
        };

        var (report, merged) = Assemble(options, Document(null, Packet(TitleOf("Contrat"))), Document(null, null));

        using (merged)
        {
            PacketOf(merged)!.OtherLanguagesOf(XmpProperty.Title).Should().Equal([new XmpLanguageItem("fr", "Nouveau rapport")]);
            report.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Diagnostic.Code == PdfDiagnosticCode.WriteMetadataConflict)
                .Which.Diagnostic.Message.Should().StartWith("/Title cleared, dc:title changed");
        }
    }

    [Fact]
    public void A_packet_given_as_another_library_writes_the_base_s_changes_nothing_the_information_leads()
    {
        // The base's title and author as pikepdf writes them, each declaring its namespace: the same values, no change of the caller's.
        const string Dc = "xmlns:dc=\"http://purl.org/dc/elements/1.1/\"";
        var given = Packet($"""
            <dc:title {Dc}>
              <rdf:Alt><rdf:li xml:lang="x-default">Contrat</rdf:li></rdf:Alt>
            </dc:title><dc:creator {Dc}><rdf:Seq><rdf:li>Jean</rdf:li></rdf:Seq></dc:creator>
            """);
        var options = Kept with { Information = new PdfDocumentInformation { Title = "Dossier" }, Metadata = Encoding.UTF8.GetBytes(given) };

        var (report, merged) = Assemble(options, Document(BaseInfo, BasePacket), Document(null, null));

        using (merged)
        {
            merged.Info!.GetText(Title).Should().Be("Dossier");
            PacketOf(merged)!.ValueOf(XmpProperty.Title).Should().Be("Dossier");
            PacketOf(merged)!.Has(XmpProperty.Author).Should().BeFalse("the information leaves the base's author out, which the packet does not change");
            report.Diagnostics.Should().NotContain(diagnostic => diagnostic.Diagnostic.Code == PdfDiagnosticCode.WriteMetadataConflict);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_claim_whose_properties_declare_their_namespace_is_checked_as_any_other(bool holds)
    {
        var claiming = Packet("<pdfaid:part xmlns:pdfaid=\"http://www.aiim.org/pdfa/ns/id/\">2</pdfaid:part><pdfaid:conformance xmlns:pdfaid=\"http://www.aiim.org/pdfa/ns/id/\">B</pdfaid:conformance>");

        var (report, merged) = Assemble(Kept, Document(null, claiming), Document(null, holds ? claiming : null));

        using (merged)
        {
            ConformanceClaims.Of(PacketOf(merged)!).PdfA.Should().Be(holds ? "PDF/A-2b" : null);
            PacketOf(merged)!.Text.Contains("pdfaid:", StringComparison.Ordinal).Should().Be(holds, "a claim that no longer holds is taken out whole");
            report.Entries.Where(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved).Select(entry => entry.Message)
                .Should().Equal(holds ? [] : ["The PDF/A-2b claim was removed: part 1 claims none."]);
        }
    }

    [Fact]
    public void An_entry_given_as_the_base_s_dictionary_held_it_leads_a_packet_that_disagreed()
    {
        var stale = Packet(TitleOf("Contrat") + "<pdf:Producer>Word</pdf:Producer>");
        var options = Kept with { Information = new PdfDocumentInformation { Title = "Dossier", Producer = "pdftk" } };

        var (report, merged) = Assemble(options, Document("<< /Title (Contrat) /Producer (pdftk) >>", stale), Document(null, null));

        using (merged)
        {
            merged.Info!.GetText(Producer).Should().Be("pdftk");
            PacketOf(merged)!.ValueOf(XmpProperty.Producer).Should().Be("pdftk", "each entry given is the caller's, whatever either form of the base held");
            report.Diagnostics.Should().NotContain(diagnostic => diagnostic.Diagnostic.Code == PdfDiagnosticCode.WriteMetadataConflict);
        }
    }

    [Fact]
    public void An_empty_packet_given_is_none()
    {
        var (report, merged) = Assemble(Kept with { Metadata = Array.Empty<byte>() }, Document(BaseInfo, BasePacket), Document(null, null));

        using (merged)
        {
            PacketOf(merged)!.ValueOf(XmpProperty.Title).Should().Be("Contrat", "the base's packet is carried");
            merged.Info!.GetText(Title).Should().Be("Contrat");
            report.Diagnostics.Should().BeEmpty("nothing is settled where no option is given");
        }
    }

    [Fact]
    public void A_base_s_claim_a_scan_finds_in_a_packet_that_does_not_parse_is_reported_not_carried()
    {
        var options = Kept with { Metadata = Encoding.UTF8.GetBytes(Packet(TitleOf("Dossier"))) };
        var broken = Packet(string.Empty, Claim).Replace("</rdf:RDF>", string.Empty, StringComparison.Ordinal);

        var (report, merged) = Assemble(options, Document(null, broken), Document(null, null));

        using (merged)
        {
            PacketOf(merged)!.ValueOf(XmpProperty.Title).Should().Be("Dossier");
            report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved)
                .Which.Should().Match<PdfOperationEntry>(entry => entry.Part == 0
                    && entry.Message == "The base's PDF/A-2 claim was not carried: the metadata the options give stands in for the base's, and makes no PDF/A claim.");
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
        foreach (var (text, at) in ((string, int)[])[("\uD800", 0), ("a\uDC00b", 1), ("ab\uD83D", 2), ("\uD83Dx", 0)])
        {
            var setting = () => new PdfDocumentInformation { Producer = text };

            setting.Should().Throw<ArgumentException>().Which.Should().Match<ArgumentException>(exception => exception.ParamName == "Producer"
                && exception.Message.StartsWith($"The text holds a lone surrogate, U+{(int)text[at]:X4} at character {at}, which no text string encodes.", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void A_text_XML_cannot_hold_is_refused_and_one_it_can_is_taken()
    {
        foreach (var (text, at) in ((string, int)[])[("Dossier\u000Bde plaidoirie", 7), ("\u0000", 0), ("a\u001F", 1), ("ab\uFFFE", 2), ("\uFFFF", 0)])
        {
            var setting = () => new PdfDocumentInformation { Title = text };

            setting.Should().Throw<ArgumentException>().Which.Should().Match<ArgumentException>(exception => exception.ParamName == "Title"
                && exception.Message.StartsWith($"The text holds U+{(int)text[at]:X4} at character {at}, which XML cannot hold", StringComparison.Ordinal));
        }

        var information = new PdfDocumentInformation { Title = "Ligne\tun\r\nLigne deux", Author = "A", Subject = " \uFFFD" } with { Author = null };
        information.Title.Should().Be("Ligne\tun\r\nLigne deux", "a tab, a line feed and a carriage return are text XML holds");
        information.Subject.Should().Be(" \uFFFD", "a space and U+FFFD are text XML holds");
        information.Author.Should().BeNull("a null clears an entry");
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

    /// <summary>
    /// A packet that holds its title many times over, which the information given takes out under a PDF/UA claim. A nested
    /// class, so that it runs alone in the <see cref="TimingCollection"/>.
    /// </summary>
    [Collection(TimingCollection.Name)]
    public sealed class Titles
    {
        [Fact]
        public void A_title_held_four_times_more_often_costs_about_four_times_more_to_take_out()
        {
            var shorter = Measure(Count / 4);
            var longer = Measure(Count);

            longer.Should().BeLessThan((8 * shorter) + TimeSpan.FromMilliseconds(250), "a search of every place for every place would make it sixteen times");
        }

        private const int Count = 300_000;

        private static TimeSpan Measure(int count)
        {
            const string Tagged = "/StructTreeRoot << /Type /StructTreeRoot >> /MarkInfo << /Marked true >>";
            const string Claims = "xmlns:pdfuaid=\"http://www.aiim.org/pdfua/ns/id/\" pdfuaid:part=\"1\"";
            var titles = new StringBuilder();

            for (var i = 0; i < count; i++)
            {
                _ = titles.Append("<dc:title>T</dc:title>");
            }

            var options = Kept with { Information = new PdfDocumentInformation { Author = "Cabinet" } };
            var first = Document(null, Packet(titles.ToString(), Claims), catalog: Tagged);
            var second = Document(null, Packet(string.Empty, Claims), catalog: Tagged);

            var started = ThreadCpuTime.Used;
            var (report, merged) = Assemble(options, first, second);
            var used = ThreadCpuTime.Used - started;

            using (merged)
            {
                report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved).Which.Message
                    .Should().EndWith("takes out the title (dc:title), which PDF/UA asks for.", "the title, not another rule, takes the claim out");
            }

            return used;
        }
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
    private static PdfDocument Document(string? info, string? packet, string version = "1.7", string catalog = "", string? extra = null)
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

        if (extra is not null)
        {
            builder.WithObject(6, extra);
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
