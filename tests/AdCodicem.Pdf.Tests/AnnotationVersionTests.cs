using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation.Arlington;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The version of the file an annotation is put in, held to the Arlington model rather than to figures written by hand (#1497): each key of the annotation is one its version has.
/// </summary>
public sealed class AnnotationVersionTests
{
    private static readonly PdfAnnotator Annotator = new();
    private static readonly PdfRectangle Area = new(20, 20, 120, 80);
    private static readonly PdfQuad[] Line = [PdfQuad.Of(new(20, 112), new(120, 112), new(20, 100), new(120, 100))];
    private static readonly PdfPoint[] Points = [new(20, 20), new(80, 20), new(50, 70)];

    /// <summary>The keys the standard gives an earlier version than the model does, with where it says so.</summary>
    private static readonly Dictionary<(string Subtype, string Key), byte> OfTheStandard = new()
    {
        // ISO 32000-1, table 174: PDF 1.6 each, where the model says 1.7.
        [("FreeText", "BS")] = 16,
        [("FreeText", "LE")] = 16,
        [("FreeText", "RD")] = 16,

        // ISO 32000-1, table 170, which is that of every markup annotation: PDF 1.4, as the model says of a circle, where it says 2.0 of a square.
        [("Square", "CA")] = 14,
    };

    /// <summary>Every kind of annotation, plain, then with what it alone may have. What each may have besides is added to both.</summary>
    private static readonly PdfAnnotationSpec[] Kinds =
    [
        PdfHighlight.Over(Line),
        PdfUnderline.Over(Line),
        PdfStrikeOut.Over(Line),
        PdfSquiggly.Over(Line),
        PdfNote.At(50, 50),
        PdfCaret.At(50, 50),
        PdfCaret.At(50, 50, caret => caret.NewParagraph()),
        PdfSquare.In(Area),
        PdfSquare.In(Area, square => square.Outlined(200).Filled(new PdfGrayColor(0.5))),
        PdfCircle.In(Area),
        PdfCircle.In(Area, circle => circle.Outlined(200).Filled(new PdfGrayColor(0.5))),
        PdfInk.Along([Points]),
        PdfPolygon.Through(Points),
        PdfPolygon.Through(Points, polygon => polygon.Filled(new PdfGrayColor(0.5))),
        PdfPolyline.Through(Points),
        PdfPolyline.Through(Points, line => line.StartingIn(PdfLineEnding.Slash).Filled(new PdfGrayColor(0.5))),
        PdfLine.Between(new(20, 20), new(120, 20)),
        PdfLine.Between(new(20, 20), new(120, 20), line => line.EndingIn(PdfLineEnding.OpenArrow).Filled(new PdfGrayColor(0.5))),
        PdfLine.Between(new(20, 20), new(120, 20), line => line.WithLeaders(5)),
        PdfLine.Between(new(20, 20), new(120, 20), line => line.Captioned("100")),
        PdfLine.Between(new(20, 20), new(120, 20), line => line.Captioned("A caption longer than the line it is about")),
        PdfFreeText.In(Area, "To check"),
        PdfFreeText.In(Area, "To check", text => text.Typewritten()),
        PdfFreeText.In(Area, "To check", text => text.PointingAt(new(150, 150))),
        PdfLink.In(Area, new PdfUriTarget("https://example.org/")),
        PdfLink.In(Area, new PdfUriTarget("https://example.org/"), link => link.Framed(1, new PdfGrayColor(0.5))),
        PdfLink.Over(Line, new PdfUriTarget("https://example.org/")),
    ];

    [Fact]
    public void Every_kind_of_annotation_is_held()
    {
        var written = typeof(PdfAnnotationSpec).Assembly.GetExportedTypes().Where(static type => type.IsSealed && type.IsSubclassOf(typeof(PdfAnnotationSpec)));

        Kinds.Select(static kind => kind.GetType()).Distinct().Should().BeEquivalentTo(written);
    }

    [Fact]
    public void An_annotation_has_no_key_its_file_s_version_has_not()
    {
        var problems = new List<string>();
        var used = new HashSet<(string Subtype, string Key)>();

        foreach (var kind in Kinds)
        {
            Hold(problems, used, kind.ToString(), document => Annotator.Add(document, (PdfPageIndex)0, kind));

            foreach (var said in Said(kind))
            {
                Hold(problems, used, said.ToString(), document => Annotator.Add(document, (PdfPageIndex)0, said));
            }
        }

        var stamp = PdfStamp.CreateBuilder().Line("PAID").Build();
        Hold(problems, used, "stamp", document => Annotator.Stamp(document, stamp));
        Hold(problems, used, "stamp, faded", document => Annotator.Stamp(document, stamp with { Opacity = PdfOpacity.Create(0.5) }));
        Hold(problems, used, "stamp, about", document => Annotator.Stamp(document, stamp, options => options.About("Clause 4").Meaning(PdfStampName.Approved)));
        Hold(problems, used, "stamp, dated", document => Annotator.Stamp(document, stamp, options => options.At(DateTimeOffset.UnixEpoch)));
        Hold(problems, used, "answer", document => Annotator.Reply(document, Annotator.Add(document, (PdfPageIndex)0, PdfNote.At(50, 50)), PdfReply.CreateBuilder().Saying("Agreed").About("Clause 4").Build()));
        Hold(problems, used, "review", document => Annotator.Review(document, Annotator.Add(document, (PdfPageIndex)0, PdfNote.At(50, 50)), PdfReviewState.Accepted));
        Hold(problems, used, "pin", document => document.Attachments.Add((PdfPageIndex)0, Area, new PdfAttachmentSpec("a.txt", static () => new MemoryStream("a"u8.ToArray()))));

        problems.Should().BeEmpty();
        used.Should().BeEquivalentTo(OfTheStandard.Keys, "an exception is one a file needs");
    }

    /// <summary>Gives <paramref name="kind"/> once with each of what every annotation may say, or every markup.</summary>
    private static IEnumerable<PdfAnnotationSpec> Said(PdfAnnotationSpec kind)
    {
        yield return kind with { Contents = "To check" };
        yield return kind with { Date = DateTimeOffset.UnixEpoch };
        yield return kind with { Layer = (Layers.PdfLayerName)"Review" };

        if (kind is PdfMarkupAnnotationSpec markup)
        {
            yield return markup with { Author = "Me Martin" };
            yield return markup with { Subject = "Clause 4" };
            yield return markup with { Opacity = PdfOpacity.Create(0.5) };
        }
    }

    /// <summary>Puts what <paramref name="put"/> does in a document of PDF 1.3, saves it, and adds each key of its annotations that came after the version it is saved in.</summary>
    private static void Hold(List<string> problems, HashSet<(string Subtype, string Key)> used, string what, Action<PdfDocument> put)
    {
        using var document = (PdfDocument)new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Count 1 /Kids [3 0 R] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 300] >>")
            .BuildClassic(1, version: "1.3"));
        put(document);

        using var output = new MemoryStream();
        document.Save(output);
        using var saved = (PdfDocument)new PdfReader().Open(output.ToArray());
        ArlingtonVersion.TryParse(saved.Version!.Value.Value, out var version).Should().BeTrue();
        var annotations = saved.Pages[(PdfPageIndex)0].Dictionary.GetArray(PdfName.Get("Annots"))!;
        annotations.Count.Should().BePositive();

        for (var i = 0; i < annotations.Count; i++)
        {
            var annotation = (PdfDictionary)annotations[i].Resolve();
            var subtype = annotation.GetName(PdfName.Subtype)!.Value;
            ArlingtonModel.TryFindObject("Annot" + subtype, out var model).Should().BeTrue();

            foreach (var (key, _) in annotation)
            {
                model.TryFindRow(key.Value, out var row).Should().BeTrue($"{subtype} has a key {key.Value}");

                if (row.Since <= version)
                {
                    continue;
                }

                if (OfTheStandard.TryGetValue((subtype, key.Value), out var since) && since <= version)
                {
                    _ = used.Add((subtype, key.Value));
                }
                else
                {
                    problems.Add($"{what}: /{key.Value} of {subtype} came with {ArlingtonVersion.Format(row.Since)}, and the file is of {ArlingtonVersion.Format(version)}");
                }
            }
        }
    }
}
