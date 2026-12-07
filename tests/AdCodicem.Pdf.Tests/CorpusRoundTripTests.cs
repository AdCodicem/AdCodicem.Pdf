using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// Every committed document neither encrypted nor unsupported, rewritten in full and read back: sound, the same pages, the
/// same object graph, and the same bytes from one save to the next (M03, slice 3).
/// </summary>
public sealed class CorpusRoundTripTests
{
    public static TheoryData<string> RewritableDocuments =>
        [.. Corpus.PathsWhere(document => !document.Expect.Encrypted && document.Expect.Unsupported is null && document.Expect.CatalogRecoverable)];

    [Theory]
    [MemberData(nameof(RewritableDocuments))]
    public void Every_document_survives_a_full_rewrite_with_its_object_graph_intact(string file)
    {
        var entry = Corpus.Get(file);
        using var original = PdfDocument.Open(Corpus.PathOf(file), CorpusReadingTests.OptionsFor(entry));
        var output = new MemoryStream();

        var signed = IsSigned(entry);
        if (signed)
        {
            FluentActions.Invoking(() => original.Save(new MemoryStream())).Should().Throw<PdfSignatureInvalidationException>($"{entry.Name} is signed and a full rewrite is refused by default");
        }

        var result = original.Save(output, signed ? Invalidating : new PdfSaveOptions());

        result.Mode.Should().Be(PdfSaveMode.FullRewrite);
        result.BytesWritten.Should().Be(output.Length);
        result.Version.Should().Be(CorpusVersionTests.Expected(original), $"{entry.Name} is written in the version it declares, raised to the minimum it needs");
        result.Diagnostics.Contains(PdfDiagnosticCodes.WriteSignatureInvalidated).Should().Be(signed, $"a signature of {entry.Name} is reported invalidated exactly when the manifest says it is signed");

        using var rewritten = PdfDocument.Open(output.ToArray(), CorpusReadingTests.OptionsFor(entry));
        rewritten.WasRepaired.Should().BeFalse($"{entry.Name} rewritten needs no repair");
        rewritten.Version.Should().Be(result.Version);

        PageTreeWalk.Run(rewritten).PageCount.Should().Be(PageTreeWalk.Run(original).PageCount, $"{entry.Name} keeps its pages");
        PdfGraphComparer.Compare(original, rewritten, result.Diagnostics.Contains(PdfDiagnosticCodes.WriteCatalogVersionDropped))
            .Should().BeNull($"{entry.Name} keeps its object graph");
        rewritten.Diagnostics.Where(diagnostic => diagnostic.Code.StartsWith("xref.", StringComparison.Ordinal) || diagnostic.Code.StartsWith("syntax.", StringComparison.Ordinal) || diagnostic.Code.StartsWith("header.", StringComparison.Ordinal) || diagnostic.Code.StartsWith("trailer.", StringComparison.Ordinal) || diagnostic.Code.StartsWith("stream.length-", StringComparison.Ordinal))
            .Should().BeEmpty($"{entry.Name} rewritten, every object read, reads with no cross-reference, syntax or stream length diagnostic");
    }

    [Theory]
    [MemberData(nameof(RewritableDocuments))]
    public void Rewriting_is_deterministic_and_a_fixed_point(string file)
    {
        var entry = Corpus.Get(file);
        var first = Rewrite(Corpus.Read(file), CorpusReadingTests.OptionsFor(entry));
        var second = Rewrite(Corpus.Read(file), CorpusReadingTests.OptionsFor(entry));
        var small = Rewrite(Corpus.Read(file), CorpusReadingTests.OptionsFor(entry) with { ObjectCacheCapacity = 64 });
        var again = Rewrite(first, CorpusReadingTests.OptionsFor(entry));

        second.Should().Equal(first, $"two saves of {entry.Name} write the same bytes");
        small.Should().Equal(first, $"a reader cache of 64 objects gives the bytes the default gives for {entry.Name}");
        again.Should().Equal(first, $"saving {entry.Name} rewritten writes the same bytes again");
    }

    private static PdfSaveOptions Invalidating { get; } = new() { AllowInvalidatingSignatures = true };

    /// <summary>The manifest features of a document holding a signature over a byte range; a placeholder is not one.</summary>
    private static readonly string[] SignedFeatures =
    [
        "signed-adbe-pkcs7-detached", "signed-adbe-pkcs7-sha1", "signed-adbe-x509-rsa-sha1", "signed-etsi-cades-detached", "signed-pades", "signed-pdf",
        "approval-signature", "cades-detached-signature", "certification-signature", "document-timestamp", "multiple-signatures",
        "pades-b-b", "pades-b-lt", "pades-b-lta", "pades-epes", "usage-rights-ur3", "usage-rights-ur3-signature", "ur3-usage-rights",
    ];

    private static bool IsSigned(CorpusDocument entry) =>
        entry.Features.Any(SignedFeatures.Contains) && !entry.Features.Contains("ur-signature-without-byterange");

    private static byte[] Rewrite(byte[] bytes, PdfReaderOptions options)
    {
        using var document = PdfDocument.Open(bytes, options);
        var output = new MemoryStream();
        _ = document.Save(output, Invalidating);
        return output.ToArray();
    }
}
