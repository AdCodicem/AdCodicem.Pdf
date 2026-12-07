using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The corpus rewritten under each output version (M03, slice 7; ADR 40): no document written below the version it
/// declares or below what its developer extensions need, each raise reported with its cause, its <c>/Extensions</c> written
/// as read.
/// </summary>
public sealed class CorpusVersionTests
{
    private static readonly PdfName ExtensionsKey = PdfName.Get("Extensions");

    public static TheoryData<string> RewritableDocuments => CorpusRoundTripTests.RewritableDocuments;

    [Theory]
    [MemberData(nameof(RewritableDocuments))]
    public void No_document_is_written_below_the_version_it_needs(string file)
    {
        var entry = Corpus.Get(file);
        using var original = PdfDocument.Open(Corpus.PathOf(file), CorpusReadingTests.OptionsFor(entry));
        var extensions = Describe(original);

        foreach (var choice in (PdfOutputVersion?[])[null, PdfOutputVersion.Pdf17, PdfOutputVersion.Pdf20])
        {
            var output = new MemoryStream();
            var result = original.Save(output, new PdfSaveOptions { Version = choice, AllowInvalidatingSignatures = true });

            // A cross-reference stream or object streams, which Auto writes after a stream, need 1.5 (slice 4).
            var needed = Math.Max(Needed(original), result.CrossReference.NeedsPdf15 ? 15 : 0);
            var asked = choice switch
            {
                PdfOutputVersion.Pdf17 => 17,
                PdfOutputVersion.Pdf20 => 20,
                _ => Declared(original),
            };
            PdfVersionRequirements.Format(Math.Max(asked, needed)).Should().Be(result.Version, $"{entry.Name} is written in the later of {PdfVersionRequirements.Format(asked)} and the {PdfVersionRequirements.Format(needed)} it needs");
            result.Diagnostics.Contains(PdfDiagnosticCodes.WriteVersionRaised).Should().Be(needed > asked, $"a raise of {entry.Name} is reported exactly when there is one");
            result.Diagnostics.Contains(PdfDiagnosticCodes.WriteVersionUnknown).Should().Be(!Defined(original.Version), $"{entry.Name} declares {original.Version ?? "no version"}");

            using var rewritten = PdfDocument.Open(output.ToArray(), CorpusReadingTests.OptionsFor(entry));
            rewritten.Version.Should().Be(result.Version, $"{entry.Name} rewritten declares the version written");
            Describe(rewritten).Should().Equal(extensions, $"{entry.Name} keeps its developer extensions");
        }
    }

    [Theory]
    [InlineData("vendor/pdf-association/indesign13-pdfua1-german-book-chapter.pdf", "1.7", PdfDiagnosticCodes.WriteVersionRaised, "ADBE 1.7 3")]
    [InlineData("vendor/us-federal/livecycle-irs-1040-2022-xfa-ur3.pdf", "1.7", null, "ADBE 1.7 8")]
    [InlineData("vendor/opf-format-corpus/pdfmaker11-word-pdf17-header-says-18.pdf", "1.7", PdfDiagnosticCodes.WriteVersionUnknown, null)]
    [InlineData("vendor/verapdf/pdfa4-metadata-pass.pdf", "2.0", null, null)]
    [InlineData("vendor/verapdf/pdf20-version-mismatch.pdf", "2.0", null, null)]
    [InlineData("vendor/opf-format-corpus/ibooks-author11-quartz-lorem-ipsum-image.pdf", "1.4", null, null)]
    public void The_documents_that_declare_extensions_or_unusual_versions_keep_them(string file, string version, string? reported, string? extension)
    {
        using var original = PdfDocument.Open(Corpus.PathOf(file), CorpusReadingTests.OptionsFor(Corpus.Get(file)));
        var output = new MemoryStream();

        var result = original.Save(output, new PdfSaveOptions { AllowInvalidatingSignatures = true });

        result.Version.Should().Be(version);
        result.Diagnostics.Where(diagnostic => diagnostic.Code.StartsWith("write.version-", StringComparison.Ordinal)).Select(diagnostic => diagnostic.Code)
            .Should().Equal(reported is null ? [] : [reported]);
        using var rewritten = PdfDocument.Open(output.ToArray());
        Describe(rewritten).Should().Equal(extension is null ? [] : [extension]);
    }

    /// <summary>The version a default save of <paramref name="document"/> writes: the later of the one it declares and the one its extensions need.</summary>
    internal static string Expected(PdfDocument document, bool streams = false) =>
        PdfVersionRequirements.Format(Math.Max(Math.Max(Declared(document), Needed(document)), streams ? 15 : 0));

    /// <summary>The version a document declares, read as ISO 32000 defines one: 1.8 as 1.7, none as 1.7.</summary>
    private static int Declared(PdfDocument document) =>
        PdfVersionRequirements.TryParse(document.Version, out var version) ? PdfVersionRequirements.Normalize(version) : 17;

    /// <summary>The minimum a document needs: the version it declares, and the base version of each developer extension, 2.0 for ISO's.</summary>
    private static int Needed(PdfDocument document)
    {
        var needed = Declared(document);

        foreach (var extension in PdfDeveloperExtensions.Read(document.Catalog.GetDictionary(ExtensionsKey)).Extensions)
        {
            if (extension.IsIso)
            {
                needed = Math.Max(needed, 20);
            }
            else if (PdfVersionRequirements.TryParse(extension.BaseVersion, out var baseVersion) && baseVersion >= 10)
            {
                needed = Math.Max(needed, PdfVersionRequirements.Normalize(baseVersion));
            }
        }

        return needed;
    }

    private static bool Defined(string? version) =>
        PdfVersionRequirements.TryParse(version, out var read) && PdfVersionRequirements.Normalize(read) == read;

    private static List<string> Describe(PdfDocument document) =>
        [.. PdfDeveloperExtensions.Read(document.Catalog.GetDictionary(ExtensionsKey)).Extensions.Select(extension => $"{extension.Prefix.Value} {extension.BaseVersion} {extension.Level}")];
}
