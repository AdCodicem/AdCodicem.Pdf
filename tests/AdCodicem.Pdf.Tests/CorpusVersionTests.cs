using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Metadata;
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
    [InlineData(null, null, 17)]
    [InlineData(null, "1.6", 16)]
    [InlineData(null, "1.x", 17)]
    [InlineData("1.4", "1.6", 16)]
    [InlineData("1.6", "1.4", 16)]
    [InlineData("1.8", null, 17)]
    [InlineData("2.0", "1.7", 20)]
    public void The_version_expected_is_the_later_of_the_header_and_the_catalog_and_the_catalogs_alone_without_a_header(string? header, string? catalog, int expected)
    {
        Declared(header, catalog).Should().Be(expected);

        // The rule the corpus tests expect, held to what a save writes for a document whose header names no version.
        if (header is null && catalog is not null)
        {
            var bytes = new TestPdfBuilder()
                .WithObject(1, $"<< /Type /Catalog /Pages 2 0 R /Version /{catalog} >>")
                .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
                .BuildClassic(1, version: string.Empty);
            using var document = new PdfReader().Open(bytes);
            document.Version.Should().BeNull();
            document.Save(Stream.Null).Version.Should().Be(PdfVersion.Create(Expected(document)));
        }
    }

    [Theory]
    [MemberData(nameof(RewritableDocuments))]
    public void No_document_is_written_below_the_version_it_needs(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(No_document_is_written_below_the_version_it_needs)), $"{entry.Name}: {entry.Expect.Unsupported}");
        using var original = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(Corpus.PathOf(file));
        var extensions = Describe(original);

        foreach (var choice in (PdfOutputVersion?[])[null, PdfOutputVersion.Pdf17, PdfOutputVersion.Pdf20])
        {
            var output = new MemoryStream();
            var result = original.Save(output, new PdfSaveOptions { Version = choice, Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures });

            // A cross-reference stream or object streams, which Auto writes after a stream, need 1.5 (slice 4).
            var needed = Math.Max(Needed(original), result.CrossReference.NeedsPdf15 ? 15 : 0);
            var asked = choice switch
            {
                PdfOutputVersion.Pdf17 => 17,
                PdfOutputVersion.Pdf20 => 20,
                _ => Declared(original),
            };
            PdfVersionRequirements.Format(Math.Max(asked, needed)).Should().Be(result.Version.Value, $"{entry.Name} is written in the later of {PdfVersionRequirements.Format(asked)} and the {PdfVersionRequirements.Format(needed)} it needs");
            result.Diagnostics.Contains(PdfDiagnosticCode.WriteVersionRaised).Should().Be(needed > asked, $"a raise of {entry.Name} is reported exactly when there is one");
            result.Diagnostics.Contains(PdfDiagnosticCode.WriteVersionUnknown).Should().Be(!Defined(original.Version?.Value), $"{entry.Name} declares {original.Version?.Value ?? "no version"}");

            using var rewritten = new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(output.ToArray());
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
        using var original = new PdfReader(CorpusReadingTests.OptionsFor(Corpus.Get(file))).Open(Corpus.PathOf(file));
        var output = new MemoryStream();

        var result = original.Save(output, new PdfSaveOptions { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures });

        result.Version.Should().Be(PdfVersion.Create(version));
        result.Diagnostics.Where(diagnostic => diagnostic.Code.Value.StartsWith("write.version-", StringComparison.Ordinal)).Select(diagnostic => diagnostic.Code.Value)
            .Should().Equal(reported is null ? [] : [reported]);
        using var rewritten = new PdfReader().Open(output.ToArray());
        Describe(rewritten).Should().Equal(extension is null ? [] : [extension]);
    }

    [Theory]
    [MemberData(nameof(RewritableDocuments))]
    public void Pdf20_output_carries_the_metadata_in_xmp(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(Pdf20_output_carries_the_metadata_in_xmp)), $"{entry.Name}: {entry.Expect.Unsupported}");
        var options = CorpusReadingTests.OptionsFor(entry);
        using var original = new PdfReader(options).Open(Corpus.PathOf(file));
        var output = new MemoryStream();

        var result = original.Save(output, new PdfSaveOptions { Version = PdfOutputVersion.Pdf20, Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures });

        result.Version.Should().Be(PdfVersion.Pdf20);
        using var rewritten = new PdfReader(options).Open(output.ToArray());
        rewritten.WasRepaired.Should().BeFalse($"{entry.Name} rewritten in 2.0 needs no repair");
        rewritten.Version.Should().Be(PdfVersion.Pdf20);

        CarriesMetadataInXmp(entry.Name, original, result, rewritten);

        var claim = PdfAClaim.Part(original.Catalog!);
        result.Diagnostics.Any(diagnostic => diagnostic.Code == PdfDiagnosticCode.WriteConformanceLost && diagnostic.Message.Contains("written in 2.0", StringComparison.Ordinal))
            .Should().Be(claim is >= 1 and <= 3, $"{entry.Name} claims PDF/A part {claim}");

        var again = new MemoryStream();
        _ = rewritten.Save(again, new PdfSaveOptions { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures });
        again.ToArray().Should().Equal(output.ToArray(), $"{entry.Name} written in 2.0 is a fixed point");
    }

    /// <summary>
    /// Asserts that <paramref name="written"/>, which <paramref name="result"/> wrote of <paramref name="original"/> in 2.0,
    /// carried each text entry of its /Info into XMP, out of /Info but for the dates — where no conflict or refusal names it.
    /// </summary>
    internal static void CarriesMetadataInXmp(string name, PdfDocument original, PdfSaveResult result, PdfDocument written)
    {
        var messages = result.Diagnostics.Select(diagnostic => diagnostic.Message).ToList();
        var notMoved = result.Diagnostics.Contains(PdfDiagnosticCode.WriteMetadataNotMoved);
        var packet = written.Catalog.GetStream(PdfName.Metadata) is { } stream ? XmpPacketReader.Read(stream.Decode().Span, out _) : null;

        foreach (var property in XmpPropertyInfo.All)
        {
            var key = $"/{property.Key.Value}";

            if (original.Info.Get(property.Key) is not PdfString { Bytes.Length: > 0 } value || messages.Any(message => message.Contains(key, StringComparison.Ordinal) && !message.StartsWith("PDF 2.0 deprecates", StringComparison.Ordinal) && !message.StartsWith("The metadata was", StringComparison.Ordinal)))
            {
                // An entry that holds no text, or that a conflict or a refusal names, is held by the unit tests.
                continue;
            }

            if (!property.StaysInInfo && !notMoved)
            {
                written.Info?.ContainsKey(property.Key).Should().NotBe(true, $"{name}'s {key} was carried out of /Info");
            }

            if (notMoved && packet is null)
            {
                continue;
            }

            packet.Should().NotBeNull($"{name} has metadata to carry");
            var isDate = MetadataDate.TryParsePdf(value.ToText(), out var date) && property.Form == XmpValueForm.Date;
            var expected = isDate ? date.ToXmp() : value.ToText();

            if (isDate && MetadataDate.TryParseXmp(packet!.ValueOf(property.Property) ?? string.Empty, out var writtenDate))
            {
                writtenDate.SameMoment(date).Should().BeTrue($"{name}'s {key} reads the same moment in XMP");
            }
            else
            {
                packet!.ValueOf(property.Property).Should().Be(expected, $"{name}'s {key} is in XMP");
            }
        }
    }

    /// <summary>The version a default save of <paramref name="document"/> writes: the later of the one it declares and the one its extensions need.</summary>
    internal static string Expected(PdfDocument document, bool streams = false) =>
        PdfVersionRequirements.Format(Math.Max(Math.Max(Declared(document), Needed(document)), streams ? 15 : 0));

    /// <summary>
    /// The version a document declares, read as ISO 32000 defines one — 1.8 as 1.7, none as 1.7 —: its header's, or its
    /// catalog's <c>/Version</c> when that is later, and the catalog's alone when the header names none (ADR 40).
    /// </summary>
    internal static int Declared(PdfDocument document) => Declared(document.Version?.Value, document.Catalog.GetName(PdfName.Version)?.Value);

    /// <summary>
    /// The version a header that says <paramref name="header"/> — null for none — and a catalog whose <c>/Version</c> says
    /// <paramref name="catalog"/> declare together, ten times its value.
    /// </summary>
    internal static int Declared(string? header, string? catalog)
    {
        var fromHeader = PdfVersionRequirements.TryParse(header, out var headerVersion) ? headerVersion : 0;
        var fromCatalog = catalog is [>= '0' and <= '9', '.', >= '0' and <= '9'] && PdfVersionRequirements.TryParse(catalog, out var catalogVersion) ? catalogVersion : 0;
        var declared = Math.Max(fromHeader, fromCatalog);
        return declared == 0 ? 17 : PdfVersionRequirements.Normalize(declared);
    }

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
