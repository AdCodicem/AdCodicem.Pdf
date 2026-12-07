using System.Globalization;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// Puts every committed document whose PDF/A claim veraPDF upholds to veraPDF again once rewritten in full with the default
/// options, which keep a PDF/A-1 document on a classic table without object streams: the claim, the same level, is upheld
/// after as before (M03, slice 4; the update's half is slice 6's).
/// </summary>
[Collection(VeraPdfCollection.Name)]
public class VeraPdfRoundTripTests(VeraPdfContainer referee, RefereeOutput output)
{
    private readonly VeraPdfReferee _veraPdf = new(referee);

    public static TheoryData<string> Upheld =>
        [.. Corpus.PathsWhere(document => document.Origin != "remote" && document.Expect.ConformanceValid == true && document.Expect.Unsupported is null && !document.Expect.Encrypted)];

    [Theory]
    [MemberData(nameof(Upheld))]
    public async Task Conformance_upheld_before_writing_is_upheld_after(string file)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        var entry = Corpus.Get(file);
        var written = output.PathOf(string.Create(CultureInfo.InvariantCulture, $"verapdf-rewrite-{file.Replace('/', '_')}"));
        PdfSaveResult result;

        using (var document = PdfDocument.Open(Corpus.PathOf(file), CorpusOptions.For(entry), cancellationToken: TestContext.Current.CancellationToken))
        {
            result = document.Save(written, new PdfSaveOptions { AllowInvalidatingSignatures = true }, cancellationToken: TestContext.Current.CancellationToken);
        }

        result.Diagnostics.Contains(Diagnostics.PdfDiagnosticCodes.WriteConformanceLost).Should().BeFalse($"the default options keep the claim of {file}");
        (await _veraPdf.VerdictAsync(written)).Should().Be(new VeraPdfVerdict(entry.Expect.ClaimsConformance!, true), $"veraPDF upholds the claim of {file} rewritten");

        if (entry.Expect.ClaimsConformance!.StartsWith("PDF/A-1", StringComparison.Ordinal))
        {
            return;
        }

        // Parts 2 to 4 admit cross-reference streams and object streams: written with them, the claim holds as well.
        var streams = output.PathOf(string.Create(CultureInfo.InvariantCulture, $"verapdf-streams-{file.Replace('/', '_')}"));

        using (var document = PdfDocument.Open(Corpus.PathOf(file), CorpusOptions.For(entry), cancellationToken: TestContext.Current.CancellationToken))
        {
            result = document.Save(streams, new PdfSaveOptions { AllowInvalidatingSignatures = true, CrossReference = PdfCrossReferenceFormat.Stream, ObjectStreams = PdfObjectStreamMode.Generate }, cancellationToken: TestContext.Current.CancellationToken);
        }

        result.Diagnostics.Contains(Diagnostics.PdfDiagnosticCodes.WriteConformanceLost).Should().BeFalse();
        (await _veraPdf.VerdictAsync(streams)).Should().Be(new VeraPdfVerdict(entry.Expect.ClaimsConformance!, true), $"veraPDF upholds the claim of {file} rewritten with streams");
    }
}
