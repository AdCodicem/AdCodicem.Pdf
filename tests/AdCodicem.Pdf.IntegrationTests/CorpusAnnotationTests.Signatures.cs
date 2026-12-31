using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <content>What pyHanko says of the signatures of a document whose annotations change after them.</content>
public partial class CorpusAnnotationTests
{
    private const string Certified = "vendor/us-federal/itext-govinfo-us-code-certified.pdf";

    private static readonly string[] Approved =
    [
        "vendor/pyhanko/acrobat-reader-signed-twice.pdf",
        "vendor/fr-licence-ouverte/fop-dictao-dila-signed-joafe-notice.pdf",
    ];

    /// <summary>Under a certification that allows no change, each is refused, or written with the certification it voids reported; after an approval signature, each is an update.</summary>
    [Fact]
    public async Task Removing_from_a_signed_document_stays_within_its_permissions()
    {
        var annotator = new PdfAnnotator();
        var cancellation = TestContext.Current.CancellationToken;
        var paths = new List<string>();

        using (var document = new PdfReader().Open(Corpus.PathOf(Certified), cancellationToken: cancellation))
        {
            _ = annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(new PdfRectangle(72, 700, 200, 712)));
            FluentActions.Invoking(() => document.Save(Stream.Null, new PdfSaveOptions { Mode = PdfSaveMode.Incremental })).Should().Throw<PdfSignatureInvalidationException>();
            document.Save(Stream.Null, new PdfSaveOptions { Mode = PdfSaveMode.Incremental, Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures }, cancellationToken: cancellation)
                .Diagnostics.Select(static report => report.Code).Should().Contain(PdfDiagnosticCode.WriteSignatureInvalidated);
        }

        foreach (var file in Approved)
        {
            var added = output.PathOf($"signed-{paths.Count}.pdf");

            using (var document = new PdfReader().Open(Corpus.PathOf(file), cancellationToken: cancellation))
            {
                _ = annotator.Add(document, (PdfPageIndex)0, PdfHighlight.Over(new PdfRectangle(72, 700, 200, 712)));
                document.Save(added, new PdfSaveOptions { Mode = PdfSaveMode.Incremental }, cancellationToken: cancellation);
            }

            paths.Add(added);

            foreach (var edit in new Func<IPdfDocument, int>[] { document => annotator.Remove(document, PdfAnnotationFilter.Default), document => annotator.Flatten(document) })
            {
                using var document = new PdfReader().Open(added, cancellationToken: cancellation);
                edit(document).Should().Be(1);
                paths.Add(output.PathOf($"signed-{paths.Count}.pdf"));
                document.Save(paths[^1], new PdfSaveOptions { Mode = PdfSaveMode.Incremental }, cancellationToken: cancellation)
                    .Report.Entries.Select(static entry => entry.Code).Should().Contain(PdfOperationCode.ChangedAfterSignature, file);
            }
        }

        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var hanko = new PyHankoReferee(referee);

        // Its policy on what may follow a signature takes no annotation but a field's for one, and tells nothing here.
        foreach (var path in paths)
        {
            (await hanko.IntegrityAsync(path)).Should().NotBeEmpty().And.OnlyContain(static signature => signature.Intact && signature.Valid, path);
            (await hanko.CoverageAsync(path)).Should().OnlyContain(static signature => signature.Coverage != PyHankoCoverage.EntireFile && signature.Coverage != PyHankoCoverage.Unclear, path);
        }
    }
}
