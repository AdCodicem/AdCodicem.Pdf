using System.Globalization;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Puts every committed document whose PDF/A claim veraPDF upholds to veraPDF again once rewritten in full with the default
/// options, which keep a PDF/A-1 document on a classic table without object streams, and once updated incrementally with
/// an edit of <c>/Info</c>, which the update brings into the XMP packet: the claim, the same level, is upheld after as
/// before (M03, slices 4 and 6, #669).
/// </summary>
[Collection(VeraPdfCollection.Name)]
public class VeraPdfRoundTripTests(VeraPdfContainer referee, RefereeOutput output)
{
    private readonly VeraPdfReferee _veraPdf = new(referee);

    public static TheoryData<string> Upheld =>
        [.. Corpus.PathsWhere(document => document.Origin != "remote" && document.Expect.ConformanceValid == true && !document.Expect.Encrypted)];

    [Theory]
    [MemberData(nameof(Upheld))]
    public async Task Conformance_upheld_before_writing_is_upheld_after(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(Conformance_upheld_before_writing_is_upheld_after)), $"{entry.Name}: {entry.Expect.Unsupported}");
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var written = output.PathOf(string.Create(CultureInfo.InvariantCulture, $"verapdf-rewrite-{file.Replace('/', '_')}"));
        PdfSaveResult result;

        using (var document = new PdfReader(CorpusOptions.For(entry)).Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken))
        {
            result = document.Save(written, new PdfSaveOptions { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures }, cancellationToken: TestContext.Current.CancellationToken);
        }

        result.Diagnostics.Contains(Diagnostics.PdfDiagnosticCode.WriteConformanceLost).Should().BeFalse($"the default options keep the claim of {file}");
        (await _veraPdf.VerdictAsync(written)).Should().Be(new VeraPdfVerdict(entry.Expect.ClaimsConformance!, true), $"veraPDF upholds the claim of {file} rewritten");

        if (entry.Expect.ClaimsConformance!.StartsWith("PDF/A-1", StringComparison.Ordinal))
        {
            return;
        }

        // Parts 2 to 4 admit cross-reference streams and object streams: written with them, the claim holds as well.
        var streams = output.PathOf(string.Create(CultureInfo.InvariantCulture, $"verapdf-streams-{file.Replace('/', '_')}"));

        using (var document = new PdfReader(CorpusOptions.For(entry)).Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken))
        {
            result = document.Save(streams, new PdfSaveOptions { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures, CrossReference = PdfCrossReferenceFormat.Stream, ObjectStreams = PdfObjectStreamMode.Generate }, cancellationToken: TestContext.Current.CancellationToken);
        }

        result.Diagnostics.Contains(Diagnostics.PdfDiagnosticCode.WriteConformanceLost).Should().BeFalse();
        (await _veraPdf.VerdictAsync(streams)).Should().Be(new VeraPdfVerdict(entry.Expect.ClaimsConformance!, true), $"veraPDF upholds the claim of {file} rewritten with streams");
    }

    [Theory]
    [MemberData(nameof(Upheld))]
    public async Task Conformance_upheld_before_an_update_is_upheld_after(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(Conformance_upheld_before_an_update_is_upheld_after)), $"{entry.Name}: {entry.Expect.Unsupported}");
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var written = IncrementalOutput.Write(output, file, "verapdf-update", out var result);

        // In the version the document declares — 1.7 at most for parts 1 to 3, whose /Info and packet are kept in step;
        // 2.0 for part 4, whose /Info moves into the packet.
        if (entry.Expect.ClaimsConformance!.StartsWith("PDF/A-4", StringComparison.Ordinal))
        {
            result.Version.Should().Be(PdfVersion.Pdf20);
        }
        else
        {
            result.Version.Should().NotBe(PdfVersion.Pdf20, $"an update of {file} keeps the version it declares");
        }

        result.Diagnostics.Contains(Diagnostics.PdfDiagnosticCode.WriteConformanceLost).Should().BeFalse($"an update keeps the claim of {file}");
        result.Diagnostics.Contains(Diagnostics.PdfDiagnosticCode.WriteMetadataNotMoved).Should().BeFalse($"the edit of {file}'s /Info reaches its packet");
        (await _veraPdf.VerdictAsync(written)).Should().Be(new VeraPdfVerdict(entry.Expect.ClaimsConformance!, true), $"veraPDF upholds the claim of {file} updated");
    }
}
