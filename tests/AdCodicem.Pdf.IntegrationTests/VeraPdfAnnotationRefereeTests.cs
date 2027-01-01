using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>What veraPDF says of a document that claims PDF/A and takes annotations with the default options: it upholds the claim still.</summary>
[Collection(VeraPdfCollection.Name)]
public class VeraPdfAnnotationRefereeTests(VeraPdfContainer referee, RefereeOutput output)
{
    [Fact]
    public async Task The_annotations_we_create_keep_every_pdfa_claim()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        string[] files = [.. VeraPdfRoundTripTests.Upheld.Select(row => row.Data)];
        var (notes, pins) = (0, 0);

        var verdicts = await new VeraPdfReferee(referee).VerdictsAsync([.. files.Select(Annotate)]);

        verdicts.Should().Equal(files.Select(file => new VeraPdfVerdict(Corpus.Get(file).Expect.ClaimsConformance!, true)));
        notes.Should().BeGreaterThan(10);
        pins.Should().BeGreaterThan(5);

        string Annotate(string file)
        {
            using var document = new PdfReader(CorpusOptions.For(Corpus.Get(file))).Open(Corpus.PathOf(file), cancellationToken: TestContext.Current.CancellationToken);
            var (claims, components, _) = document.Claims.Read();
            var annotator = new PdfAnnotator();

            // PDF/A-1 colors an annotation in RGB alone (ISO 19005-1, 6.5.3): what has another output intent takes none. PDF/UA wants each in the structure.
            if (claims.PdfUAPart == 0 && components > 0 && (claims.PdfAPart != 1 || components == 3))
            {
                PdfColor ink = components switch
                {
                    4 => new PdfCmykColor(0, 0.2, 1, 0),
                    3 => new PdfRgbColor(1, 0.8, 0),
                    _ => PdfColor.Black,
                };
                var note = annotator.Add(document, (PdfPageIndex)0, PdfNote.At(60, 60, note => note.Saying("Vérifier").Colored(ink)));
                var reply = annotator.Reply(document, note, reply => reply.Saying("Vérifié").By("A"));
                _ = annotator.Review(document, reply, PdfReviewState.Accepted);

                PdfPoint[] stroke = [new(60, 140), new(80, 160), new(100, 140)];
                _ = annotator.Add(document, (PdfPageIndex)0, PdfFreeText.In(new PdfRectangle(60, 180, 180, 210), "À vérifier"));
                _ = annotator.Add(document, (PdfPageIndex)0, PdfSquare.In(new PdfRectangle(120, 140, 160, 170), square => square.Colored(ink)));
                _ = annotator.Add(document, (PdfPageIndex)0, PdfLine.Between(new PdfPoint(60, 120), new PdfPoint(160, 120), line => line.Colored(ink)));
                _ = annotator.Add(document, (PdfPageIndex)0, PdfInk.Along([stroke], line => line.Colored(ink)));
                annotator.Stamp(document, PdfStamp.CreateBuilder().Line("PAYÉ").OnPages(0).Build()).Should().ContainSingle(file);

                notes++;

                if (claims.PdfAPart != 1)
                {
                    _ = annotator.Add(document, (PdfPageIndex)0, PdfCaret.At(100, 60, caret => caret.NewParagraph().Colored(ink)));
                }
            }

            if ((claims.PdfAPart is 2 or 3 || claims is { PdfAPart: 4, PdfAConformance: "F" }) && claims.PdfUAPart == 0 && components > 0)
            {
                _ = document.Attachments.Add((PdfPageIndex)0, new PdfRectangle(140, 60, 160, 80), new PdfAttachmentSpec("annexe.pdf", () => File.OpenRead(Corpus.PathOf("vendor/verapdf/pdfa2b-content-pass.pdf")))
                {
                    MimeType = (PdfMediaType)"application/pdf",
                    Relationship = PdfAssociatedFileRelationship.Supplement,
                    IsPdfA = true,
                });
                pins++;
            }

            var path = output.PathOf($"annotated-{file.Replace('/', '_')}");
            _ = document.Save(path, new PdfSaveOptions { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures }, cancellationToken: TestContext.Current.CancellationToken);
            return path;
        }
    }
}
