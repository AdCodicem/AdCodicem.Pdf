using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The options #1037 gives an assembly, on real documents: the part whose catalog is the base, and the sharing of what
/// parts hold alike turned off.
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
