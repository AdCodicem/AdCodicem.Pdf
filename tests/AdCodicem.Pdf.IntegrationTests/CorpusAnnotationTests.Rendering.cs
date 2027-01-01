using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>The annotations we create, as pdf.js and MuPDF draw them (docs/milestones/M11.md).</summary>
public partial class CorpusAnnotationTests
{
    [Fact]
    public async Task Every_annotation_we_create_displays_alike_in_pdfjs_and_mupdf()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        Assert.SkipWhen(viewer.Unavailable is not null, viewer.Unavailable ?? string.Empty);
        var pages = new List<AnnotatedPage>();
        var names = new List<string[]>();

        foreach (var file in Answerable)
        {
            var path = output.PathOf($"drawn-{Path.GetFileName(file)}");
            PdfAnnotation[] annotations;

            using (var document = new PdfReader().Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken))
            {
                PutEach(document);
                _ = document.Save(path, new PdfSaveOptions { Mode = PdfSaveMode.Incremental }, cancellationToken: TestContext.Current.CancellationToken);
            }

            using (var document = new PdfReader().Open(path, cancellationToken: TestContext.Current.CancellationToken))
            {
                var isTurned = document.Pages[(PdfPageIndex)0].Rotate != PdfPageRotation.None;
                annotations = [.. document.Annotations.Where(annotation => annotation.Page == (PdfPageIndex)0 && annotation is PdfMarkupAnnotation { Parent: null }
                    && !(isTurned && annotation.Flags.HasFlag(PdfAnnotationFlags.NoRotate)))];
            }

            pages.Add(new AnnotatedPage(path, (PdfPageIndex)0, [.. annotations.Select(annotation => annotation.Area!.Value)]));
            names.Add([.. annotations.Select((annotation, at) => $"{file}: {at} {annotation.Subtype?.Value}")]);
        }

        var drawn = await AnnotationRendering.CompareAsync(referee, viewer, output, "drawn", pages);

        names.Should().OnlyContain(static ofPage => ofPage.Length > 0);
        names.SelectMany((ofPage, page) => ofPage.Zip(drawn[page])).Where(static annotation => !annotation.Second.IsAlike).Should().BeEmpty("the two draw every annotation alike");
    }

    /// <summary>Puts each annotation we create on the first page, apart from one another.</summary>
    internal static void PutEach(IPdfDocument document)
    {
        var annotator = new PdfAnnotator();
        var page = (PdfPageIndex)0;
        var box = document.Pages[page].CropBox;
        var (left, top) = (box.Left + 40, box.Top - 40);

        foreach (var (at, icon) in PdfNoteIcon.KnownValues.Index())
        {
            _ = annotator.Add(document, page, PdfNote.At(left + (40 * at), top, note => note.Showing(icon).Saying("À vérifier").Faded(at % 2 == 0 ? 1 : 0.5)));
        }

        _ = annotator.Add(document, page, PdfCaret.At(left, top - 60, static caret => caret.OfHeight(20)));
        _ = annotator.Add(document, page, PdfCaret.At(left + 60, top - 60, static caret => caret.OfHeight(20).NewParagraph()));

        foreach (var (at, icon) in PdfAttachmentIcon.KnownValues.Index())
        {
            var area = new PdfRectangle(left + (40 * at), top - 140, left + (40 * at) + 30, top - 110);
            _ = document.Attachments.Add(page, area, new PdfAttachmentSpec($"annexe-{at}.txt", static () => new MemoryStream([1])), icon);
        }

        foreach (var (at, kind) in Kinds.Index())
        {
            _ = annotator.Add(document, page, kind([new PdfQuad(new PdfRectangle(left + (60 * at), top - 180, left + (60 * at) + 50, top - 168))]));
        }
    }
}
