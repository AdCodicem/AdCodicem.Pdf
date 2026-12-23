using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The options #1037 gives an assembly, on real documents: the part whose catalog is the base, the sharing of what parts
/// hold alike turned off, and the document information the caller gives.
/// </summary>
public partial class CorpusAssemblyTests
{
    [Fact]
    public void A_base_named_after_the_first_part_keeps_its_intent_its_claim_and_its_document_information()
    {
        // veraPDF's two passing files: a PDF/A-1b and a PDF/A-2b, each with an intent naming a profile of its own.
        const string First = "vendor/verapdf/pdfa1b-annotations-pass.pdf";
        const string Second = "vendor/verapdf/pdfa2b-content-pass.pdf";
        using var first = new PdfReader().Open(Corpus.PathOf(First));
        using var second = new PdfReader().Open(Corpus.PathOf(Second));
        var intent = second.Catalog!.GetArray(PdfName.OutputIntents)!.Resolved(0).AsDictionary()!.GetText(PdfName.Get("OutputConditionIdentifier"));
        var claims = ClaimsOf(second);

        var (report, merged) = Assemble(new PdfAssemblyOptions { BasePart = 1 }, First, Second);

        using (merged)
        {
            var intents = merged.Catalog!.GetArray(PdfName.OutputIntents)!;
            intents.Should().ContainSingle("both parts give one PDF/A intent");
            intents.Resolved(0).AsDictionary()!.GetText(PdfName.Get("OutputConditionIdentifier")).Should().Be(intent, "the base's is kept");
            ClaimsOf(merged).PdfA.Should().BeNull("the first part claims another part of PDF/A");
            merged.Info?.GetText(PdfName.Get("Title")).Should().Be(second.Info?.GetText(PdfName.Get("Title")), "the document information is the base's");
            merged.Pages.Select(page => page.MediaBox).Should().Equal([.. first.Pages.Select(page => page.MediaBox), .. second.Pages.Select(page => page.MediaBox)], "the pages keep the parts' order");
        }

        report.Entries.Where(entry => entry.Code == PdfOperationCode.OutputIntentConflict).Select(entry => entry.Part).Should().Equal([0], "the first part's intent is the one left out");
        report.Entries.Where(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved).Select(entry => entry.Message)
            .Should().ContainSingle().Which.Should().StartWith($"The {claims.PdfA} claim was removed:");
    }

    [Theory]
    [InlineData("documents/contract/chromium-contract-fr.pdf")]
    [InlineData("vendor/opf-format-corpus/word9-distiller405-usgs-nwql-volatile-organics-methods.pdf")]
    public void A_document_given_twice_shares_its_resources_unless_the_caller_turns_the_sharing_off(string file)
    {
        var (sharedReport, shared) = Assemble(new PdfAssemblyOptions(), file, file);
        var (ownReport, own) = Assemble(new PdfAssemblyOptions { Deduplicate = false }, file, file);

        using (shared)
        using (own)
        {
            own.Pages.Count.Should().Be(shared.Pages.Count);
            Fonts(shared).Should().BePositive();
            Fonts(own).Should().Be(2 * Fonts(shared), "each part's fonts are copied as its own");
            own.ObjectCount.Should().BeGreaterThan(shared.ObjectCount);
            own.Diagnostics.Should().BeEmpty();
        }

        ownReport.Entries.Select(entry => entry.Code).Should().Equal(sharedReport.Entries.Select(entry => entry.Code), "the sharing changes no merge");

        // The distinct font dictionaries the pages reach.
        static int Fonts(PdfDocument document)
        {
            var seen = new HashSet<PdfObjectId>();

            foreach (var page in document.Pages)
            {
                if (page.Resources?.GetDictionary(PdfName.Font) is { } fonts)
                {
                    foreach (var (_, font) in fonts)
                    {
                        if (font is PdfReference reference)
                        {
                            seen.Add(reference.Id);
                        }
                    }
                }
            }

            return seen.Count;
        }
    }

    [Fact]
    public void A_claim_pikepdf_wrote_falls_with_a_part_that_makes_none()
    {
        const string Claiming = "documents/archival/pikepdf-metadata-report-pdfa2b.pdf";

        using (var original = new PdfReader().Open(Corpus.PathOf(Claiming)))
        {
            ClaimsOf(original).PdfA.Should().Be("PDF/A-2b");
        }

        var (report, merged) = Assemble(new PdfAssemblyOptions(), Claiming, "documents/contract/chromium-contract-fr.pdf");

        using (merged)
        {
            ClaimsOf(merged).Should().Be(ConformanceClaims.None);
            report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved);
        }
    }

    [Theory]
    [InlineData("documents/archival/pikepdf-metadata-report-pdfa2b.pdf", false)]
    [InlineData("vendor/verapdf/pdfa2b-content-pass.pdf", false)]
    [InlineData("vendor/verapdf/pdfa4-metadata-pass.pdf", true)]
    public void A_case_file_given_the_caller_s_information_keeps_its_claim_its_two_forms_agreeing(string file, bool pdf20)
    {
        var information = new PdfDocumentInformation
        {
            Title = "Dossier de plaidoirie",
            Author = "Cabinet Martin",
            CreationDate = new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.FromHours(1)),
            ModificationDate = new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.FromHours(1)),
        };
        ConformanceClaims claims;

        using (var original = new PdfReader().Open(Corpus.PathOf(file)))
        {
            claims = ClaimsOf(original);
        }

        var (report, merged) = Assemble(new PdfAssemblyOptions { Information = information }, file, file);

        using (merged)
        {
            (merged.Version == PdfVersion.Pdf20).Should().Be(pdf20, "a PDF/A-4 file is written in PDF 2.0, as it declares");
            ClaimsOf(merged).PdfA.Should().Be(claims.PdfA, "the parts agree, and the information given breaks nothing");
            var packet = Metadata.XmpPacketReader.Read(Pdf.IO.Filters.PdfFilterPipeline.Decode(merged.Catalog!.GetStream(PdfName.Metadata)!, null).Span, out _)!;
            packet.ValueOf(Metadata.XmpProperty.Title).Should().Be(information.Title);
            packet.ValueOf(Metadata.XmpProperty.Author).Should().Be(information.Author);
            packet.ValueOf(Metadata.XmpProperty.ModDate).Should().Be("2026-12-18T09:00:00+01:00");
            packet.ValueOf(Metadata.XmpProperty.CreationDate).Should().Be("2026-12-18T09:00:00+01:00");

            if (pdf20)
            {
                merged.Info.Should().BeNull("PDF/A-4 admits no /Info without a /PieceInfo in the catalog, the packet holding the dates");
            }
            else
            {
                var info = merged.Info!;
                info.Keys.Select(key => key.Value).Should().Equal(["Title", "Author", "CreationDate", "ModDate"], "the record replaces the base's information whole, what its packet alone held included");
                info.GetText(PdfName.Get("ModDate")).Should().Be("D:20261218090000+01'00");
                info.GetText(PdfName.Get("Title")).Should().Be(information.Title);
                info.GetText(PdfName.Get("Author")).Should().Be(information.Author);
            }

            packet.Has(Metadata.XmpProperty.Creator).Should().BeFalse("the base's packet held xmp:CreatorTool, which the record leaves out");
            packet.Has(Metadata.XmpProperty.Producer).Should().BeFalse();
        }

        report.Entries.Should().NotContain(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved);
    }

    [Theory]
    [InlineData(null, "The PDF/UA-1 claim was removed: the document information given takes out the title (dc:title), which PDF/UA asks for.")]
    [InlineData("Facture", null)]
    [InlineData("Invoice for John Q. Doe - Kraxi Systems, Inc.", null)]
    public void A_PDF_UA_claim_falls_with_the_title_the_information_takes_out(string? title, string? removal)
    {
        const string File = "vendor/pdf-association/pdflib-pps-kraxi-pdfa2a-pdfua1-invoice.pdf";

        var (report, merged) = Assemble(new PdfAssemblyOptions { Information = new PdfDocumentInformation { Title = title, Author = "Cabinet Martin" } }, File, File);

        using (merged)
        {
            var claims = ClaimsOf(merged);
            claims.PdfA.Should().Be("PDF/A-2a", "PDF/A asks for no title");
            claims.PdfUA.Should().Be(removal is null ? "PDF/UA-1" : null);
            report.Entries.Where(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved).Select(entry => entry.Message)
                .Should().Equal(removal is null ? [] : [removal]);
        }
    }

    [Fact]
    public void A_case_file_raised_to_PDF_2_0_carries_its_base_s_information_into_a_packet_with_no_option_given()
    {
        const string Base = "documents/contract/chromium-contract-fr.pdf";
        string? title;

        using (var original = new PdfReader().Open(Corpus.PathOf(Base)))
        {
            title = original.Info!.GetText(PdfName.Get("Title"));
        }

        var (_, merged) = Assemble(new PdfAssemblyOptions(), Base, "vendor/verapdf/pdfa4-metadata-pass.pdf");

        using (merged)
        {
            merged.Version.Should().Be(PdfVersion.Pdf20, "a part needs PDF 2.0, which the document is raised to");
            merged.Info!.Keys.Select(key => key.Value).Should().BeSubsetOf(["CreationDate", "ModDate"], "PDF 2.0 deprecates every entry but the dates");
            var packet = Metadata.XmpPacketReader.Read(Pdf.IO.Filters.PdfFilterPipeline.Decode(merged.Catalog!.GetStream(PdfName.Metadata)!, null).Span, out _)!;
            packet.ValueOf(Metadata.XmpProperty.Title).Should().Be(title, "the base's title is carried into the packet");
            packet.Has(Metadata.XmpProperty.Producer).Should().BeTrue();
        }
    }

    [Fact]
    public void A_case_file_given_the_caller_s_packet_keeps_the_claim_every_part_makes_and_its_information_follows()
    {
        const string File = "vendor/verapdf/pdfa2b-content-pass.pdf";
        var packet = """
            <?xpacket begin="" id="W5M0MpCehiHzreSzNTczkc9d"?>
            <x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
            <rdf:Description rdf:about="" xmlns:dc="http://purl.org/dc/elements/1.1/" xmlns:pdfaid="http://www.aiim.org/pdfa/ns/id/" pdfaid:part="2" pdfaid:conformance="B">
            <dc:title><rdf:Alt><rdf:li xml:lang="x-default">Dossier de plaidoirie</rdf:li></rdf:Alt></dc:title>
            </rdf:Description></rdf:RDF></x:xmpmeta>
            <?xpacket end="w"?>
            """;

        var (report, merged) = Assemble(new PdfAssemblyOptions { Metadata = System.Text.Encoding.UTF8.GetBytes(packet) }, File, File);

        using (merged)
        {
            ClaimsOf(merged).PdfA.Should().Be("PDF/A-2b", "every part claims PDF/A-2b, as the packet given does");
            merged.Info!.GetText(PdfName.Get("Title")).Should().Be("Dossier de plaidoirie", "the packet given leads the dictionary");
        }

        report.Entries.Should().NotContain(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved);
    }

    [Fact]
    public void A_PDF_A_4_case_file_whose_catalog_has_a_piece_dictionary_is_given_its_modification_date_alone()
    {
        const string File = "vendor/verapdf/pdf20-version-mismatch.pdf";
        var moment = new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.FromHours(1));

        var (report, merged) = Assemble(new PdfAssemblyOptions { Information = new PdfDocumentInformation { Title = "Dossier", CreationDate = moment, ModificationDate = moment } }, File, File);

        using (merged)
        {
            ClaimsOf(merged).PdfA.Should().Be("PDF/A-4");
            merged.Catalog!.ContainsKey(PdfName.Get("PieceInfo")).Should().BeTrue();
            merged.Info!.Keys.Select(key => key.Value).Should().Equal(["ModDate"], "PDF/A-4 admits /ModDate alone beside a /PieceInfo");
            merged.Info!.GetText(PdfName.Get("ModDate")).Should().Be("D:20261218090000+01'00");
        }

        report.Entries.Should().NotContain(entry => entry.Code == PdfOperationCode.ConformanceClaimRemoved);
    }

    /// <summary>Assembles <paramref name="files"/> under <paramref name="options"/>, through the service.</summary>
    private static (PdfOperationReport Report, PdfDocument Merged) Assemble(PdfAssemblyOptions options, params string[] files)
    {
        var token = TestContext.Current.CancellationToken;
        var assembler = new PdfAssembler(options);
        var output = new MemoryStream();
        var report = assembler.Write(assembler.Analyze([.. files.Select(file => PdfAssemblyPart.FromFile(Corpus.PathOf(file)))], cancellationToken: token), output, cancellationToken: token);
        return (report, new PdfReader().Open(output.ToArray()));
    }
}
