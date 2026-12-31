using AdCodicem.Pdf.Annotations;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>M11's removal on every committed document: all that may be taken out goes, and what is written has the form fields' faces alone left.</summary>
public class CorpusAnnotationRemovalTests
{
    /// <summary>The committed documents with annotations that a save can write; the encrypted ones wait for M16.</summary>
    public static TheoryData<string> Committed => [.. Corpus.PathsWhere(static document => document.Origin != "remote" && document.Expect.Annotations is not null && !document.Expect.Encrypted)];

    private static readonly PdfAnnotationFilter Everything = PdfAnnotationFilter.CreateBuilder()
        .OfSubtype([.. PdfAnnotationSubtype.KnownValues.ToArray().Where(static subtype => subtype != PdfAnnotationSubtype.Widget)]).Build();

    [Theory]
    [MemberData(nameof(Committed))]
    public void Every_annotation_but_a_field_s_face_is_taken_out(string file)
    {
        var entry = Corpus.Get(file);
        Assert.SkipWhen(entry.Expect.IsUnsupportedIn(nameof(Every_annotation_but_a_field_s_face_is_taken_out)), $"{entry.Name}: {entry.Expect.Unsupported}");
        using var document = Open(entry, Corpus.Read(file));
        var faces = document.Annotations.Count(static annotation => annotation is PdfWidgetAnnotation);
        var others = document.Annotations.Count() - faces;
        var keys = document.Annotations.Where(static annotation => annotation is not PdfWidgetAnnotation && annotation.Id is not null)
            .Select(annotation => (document.GetObject(annotation.Id!.Value) as PdfDictionary).GetInteger(PdfName.Get("StructParent"))).OfType<long>().ToHashSet();

        if (others == 0)
        {
            new PdfAnnotator().Remove(document, Everything).Should().Be(0);
            document.ChangeState.Should().Be(default, $"{entry.Name}: nothing is changed");
            return;
        }

        new PdfAnnotator().Remove(document, Everything).Should().Be(others, entry.Name);

        foreach (var mode in (PdfSaveMode[])[PdfSaveMode.Incremental, PdfSaveMode.FullRewrite])
        {
            using var output = new MemoryStream();
            _ = document.Save(output, new PdfSaveOptions { Mode = mode, Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures }, cancellationToken: TestContext.Current.CancellationToken);
            using var saved = Open(entry, output.ToArray());
            saved.Annotations.Should().HaveCount(faces, $"{entry.Name}: saved by {mode}").And.AllBeOfType<PdfWidgetAnnotation>();
            KeysOf(saved.Catalog.GetDictionary(PdfName.StructTreeRoot).GetDictionary(PdfName.Get("ParentTree")), 0).Should().NotIntersectWith(keys, $"{entry.Name}: the parent tree, saved by {mode}");
        }
    }

    private static IEnumerable<long> KeysOf(PdfDictionary? node, int depth)
    {
        depth.Should().BeLessThan(32, "no committed document's tree is so deep");
        var pairs = node.GetArray(PdfName.Get("Nums")) ?? new PdfArray(0);
        return Enumerable.Range(0, pairs.Count / 2).Select(at => pairs[2 * at].AsInteger()).OfType<long>()
            .Concat((node.GetArray(PdfName.Kids) ?? new PdfArray(0)).SelectMany(kid => KeysOf(kid.AsDictionary(), depth + 1)));
    }

    private static PdfDocument Open(CorpusDocument entry, byte[] file) =>
        (PdfDocument)new PdfReader(CorpusReadingTests.OptionsFor(entry)).Open(file, cancellationToken: TestContext.Current.CancellationToken);
}
