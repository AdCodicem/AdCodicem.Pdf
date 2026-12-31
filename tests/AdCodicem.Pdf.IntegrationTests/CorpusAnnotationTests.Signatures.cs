using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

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

    /// <summary>Under a certification that allows no change, an annotation is refused, or written with the certification it voids reported; after an approval signature, one put, taken out or flattened is an update.</summary>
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

    /// <summary>
    /// A review certified with what it says, under each permission that lets no comment change: none is taken out nor flattened, unless the certification may be voided,
    /// which is reported, the bytes it signed staying as they were.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Removing_and_flattening_are_refused_where_the_certification_forbids_them(int permission)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var hanko = new PyHankoReferee(referee);
        var annotator = new PdfAnnotator();
        var cancellation = TestContext.Current.CancellationToken;
        var certified = await hanko.CertifiedAsync(Thread, permission);

        foreach (var (name, edit) in new (string, Func<IPdfDocument, int>)[] { ("removed", document => annotator.Remove(document, PdfAnnotationFilter.Default)), ("flattened", document => annotator.Flatten(document)) })
        {
            var path = output.PathOf($"certified-{permission}-{name}.pdf");
            using var document = new PdfReader().Open(certified, cancellationToken: cancellation);
            edit(document).Should().BePositive(name);

            FluentActions.Invoking(() => document.Save(Stream.Null, new PdfSaveOptions { Mode = PdfSaveMode.Incremental }, cancellationToken: cancellation)).Should().Throw<PdfSignatureInvalidationException>(name);
            document.Save(path, new PdfSaveOptions { Mode = PdfSaveMode.Incremental, Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures }, cancellationToken: cancellation)
                .Diagnostics.Select(static report => report.Code).Should().Contain(PdfDiagnosticCode.WriteSignatureInvalidated, name);

            (await hanko.IntegrityAsync(path)).Should().Equal(("Certification", true, true));
        }
    }

    /// <summary>A certification that lets comments be added takes a note, and a stamp as an annotation, seen or printed alone too, in an update that asks for nothing else.</summary>
    [Fact]
    public async Task Annotations_are_allowed_where_the_certification_allows_them()
    {
        var annotator = new PdfAnnotator();
        var cancellation = TestContext.Current.CancellationToken;
        var annotated = output.PathOf("certified-annotated.pdf");

        using (var document = new PdfReader().Open(Corpus.PathOf("documents/signed/pyhanko-contract-certified-p3.pdf"), cancellationToken: cancellation))
        {
            var stamp = PdfStamp.CreateBuilder().Line("RECEIVED").AtTopRight().Build();
            _ = annotator.Add(document, (PdfPageIndex)0, PdfNote.At(20, 800) with { Contents = "To be checked" });
            annotator.Stamp(document, stamp).Should().HaveCount(document.Pages.Count);
            annotator.Stamp(document, stamp with { Visibility = PdfVisibility.OnlyWhenPrinted }).Should().HaveCount(document.Pages.Count);
            document.Save(annotated, new PdfSaveOptions { Mode = PdfSaveMode.Incremental }, cancellationToken: cancellation)
                .Diagnostics.Should().NotContain(static entry => entry.Code == PdfDiagnosticCode.WriteSignatureInvalidated);
        }

        using (var document = new PdfReader().Open(annotated, cancellationToken: cancellation))
        {
            document.ClassifyChanges(document.GetSignatures(cancellationToken: cancellation).Single(), cancellationToken: cancellation).Verdict.Should().Be(PdfChangeVerdict.AllowedChanges);
        }

        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var hanko = new PyHankoReferee(referee);

        // Its policy on what may follow a signature takes no annotation but a field's for one, and tells nothing here.
        (await hanko.IntegrityAsync(annotated)).Should().Equal(("Certification", true, true));
        (await hanko.CoverageAsync(annotated)).Should().ContainSingle().Which.Coverage.Should().Be(PyHankoCoverage.EntireRevision);
    }

    /// <summary>
    /// The one comment added to a certified contract, whose revision wrote the metadata again, is taken out and the certification
    /// kept (#1488): what pyHanko's policy, which has no rule for annotations, leaves unexplained is the comment and its page's list.
    /// </summary>
    [Fact]
    public async Task Removing_the_last_comment_keeps_the_certification()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        const string Commented = "documents/signed/pyhanko-contract-certified-p3-annotated.pdf";
        var hanko = new PyHankoReferee(referee);
        var cancellation = TestContext.Current.CancellationToken;
        var removed = output.PathOf("certified-last-comment-removed.pdf");
        HashSet<int> changed;

        using (var document = new PdfReader().Open(Corpus.PathOf(Commented), cancellationToken: cancellation))
        {
            var comment = document.Annotations.Single(static annotation => annotation is not PdfWidgetAnnotation);
            changed = [comment.Id!.Value.Number, ((PdfReference)document.Pages[comment.Page].Dictionary.GetRaw(PdfName.Get("Annots"))!).Id.Number];
            new PdfAnnotator().Remove(document, comment).Should().Be(1);
            document.Save(removed, new PdfSaveOptions { Mode = PdfSaveMode.Incremental }, cancellationToken: cancellation);
        }

        using (var document = new PdfReader().Open(removed, cancellationToken: cancellation))
        {
            document.Annotations.Should().AllBeOfType<PdfWidgetAnnotation>();
            document.ClassifyChanges(document.GetSignatures(cancellationToken: cancellation).Single(), cancellationToken: cancellation).Verdict.Should().Be(PdfChangeVerdict.AllowedChanges);
        }

        (await hanko.IntegrityAsync(removed)).Should().Equal(("Certification", true, true));
        (await hanko.CoverageAsync(removed)).Should().ContainSingle().Which.Coverage.Should().Be(PyHankoCoverage.EntireRevision);
        (await hanko.UnexplainedAsync(removed)).Should().BeSubsetOf(changed, "pyHanko explains the metadata the comment's revision wrote");
    }

    /// <summary>Of a tagged document certified for annotations alone, a pin taken out with its answer changes nothing else, and its file is out of reach.</summary>
    [Fact]
    public async Task Removing_a_tagged_pin_keeps_the_certification()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var hanko = new PyHankoReferee(referee);
        var annotator = new PdfAnnotator();
        var cancellation = TestContext.Current.CancellationToken;
        var pinned = output.PathOf("tagged-pin.pdf");
        var certified = output.PathOf("tagged-pin-certified.pdf");
        var removed = output.PathOf("tagged-pin-removed.pdf");

        using (var document = new PdfReader().Open(Corpus.PathOf("documents/contract/chromium-contract-fr.pdf"), cancellationToken: cancellation))
        {
            document.Attachments.Add((PdfPageIndex)0, new PdfRectangle(500, 700, 516, 716), new PdfAttachmentSpec("note.txt", static () => new MemoryStream([1])));
            _ = annotator.Reply(document, document.Annotations.OfType<PdfFileAttachmentAnnotation>().Single(), static reply => reply.Saying("Seen."));
            document.Save(pinned, cancellationToken: cancellation);
        }

        await File.WriteAllBytesAsync(certified, await hanko.CertifiedAsync(pinned), cancellation);
        HashSet<int> changed;

        using (var document = new PdfReader().Open(certified, cancellationToken: cancellation))
        {
            changed = [.. document.Annotations.Where(static annotation => annotation is not PdfWidgetAnnotation).Select(static annotation => annotation.Id!.Value.Number), document.Pages[(PdfPageIndex)0].Id!.Value.Number];

            if (document.Pages[(PdfPageIndex)0].Dictionary.GetRaw(PdfName.Get("Annots")) is PdfReference list)
            {
                _ = changed.Add(list.Id.Number);
            }

            annotator.Remove(document, PdfAnnotationFilter.Default).Should().BeGreaterThanOrEqualTo(2);
            var saved = document.Save(removed, new PdfSaveOptions { Mode = PdfSaveMode.Incremental }, cancellationToken: cancellation);
            saved.Report.Entries.Select(static entry => entry.Code).Should().Contain(PdfOperationCode.AnnotateTagKept);
            saved.Diagnostics.Should().NotContain(static entry => entry.Code == PdfDiagnosticCode.WriteSignatureInvalidated);
        }

        using (var document = new PdfReader().Open(removed, cancellationToken: cancellation))
        {
            document.Attachments.Should().BeEmpty();
            document.ClassifyChanges(document.GetSignatures(cancellationToken: cancellation).Single(), cancellationToken: cancellation).Verdict.Should().Be(PdfChangeVerdict.AllowedChanges);
        }

        (await hanko.IntegrityAsync(removed)).Should().Equal(("Certification", true, true));
        (await hanko.CoverageAsync(removed)).Should().ContainSingle().Which.Coverage.Should().Be(PyHankoCoverage.EntireRevision);
        (await hanko.UnexplainedAsync(removed)).Should().NotBeEmpty().And.BeSubsetOf(changed, "the structure is as it was signed");
    }
}
