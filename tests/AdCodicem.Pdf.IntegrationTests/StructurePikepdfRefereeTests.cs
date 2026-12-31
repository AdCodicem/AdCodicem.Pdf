using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M06's ninth slice held to pikepdf: in the volume of <see cref="TaggedVolume"/>, every marked-content identifier its parts'
/// content streams hold is there, and each one a part's structure tree reached, from the element its parent tree names, is
/// reached once in the volume, from the element the volume's parent tree names.
/// </summary>
/// <remarks>
/// An identifier a part's tree did not reach stays unreached, its element kept: the German chapter's parent tree names, for
/// one, a figure no element of its tree holds, which the merge writes outside the tree as the chapter holds it.
/// </remarks>
[Collection(PythonRefereeCollection.Name)]
public class StructurePikepdfRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    private readonly PikepdfReferee _pikepdf = new(referee);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Every_marked_content_identifier_of_the_merged_volume_is_reached_once(bool paged)
    {
        // Given page by page, each page a part, a document's elements are written once for each part whose pages hold them,
        // from one reading of its structure: what a part reached is reached from one of them, once.
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var volume = output.PathOf(paged ? "tagged-volume-paged-walk.pdf" : "tagged-volume-walk.pdf");
        TaggedVolume.Write(volume, paged);
        var (marked, unnamed, unreached) = (0, 0, 0);

        foreach (var file in TaggedVolume.Files)
        {
            var part = await _pikepdf.MarkedContentAsync(file);
            (marked, unnamed, unreached) = (marked + part.Marked, unnamed + part.Unnamed.Count, unreached + part.Unreached.Count);
            part.Twice.Should().BeEmpty(file);
        }

        var merged = await _pikepdf.MarkedContentAsync(volume);

        merged.Warnings.Should().BeEmpty();
        merged.Marked.Should().Be(marked, "every page's content is copied");
        merged.Unnamed.Count.Should().Be(unnamed, $"what a part's parent tree named, the volume's names: {string.Join("; ", merged.Unnamed)}");
        merged.Unreached.Count.Should().Be(unreached, $"what a part's tree reached, the volume's reaches: {string.Join("; ", merged.Unreached)}");
        merged.Twice.Should().BeEmpty();
    }

    [Fact]
    public async Task The_structure_of_a_document_without_its_layers_names_no_content_that_went()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var removed = 0;

        // What the layers of the corpus hold of their structure is not known beforehand, as it is of this one: a paragraph within a layer, one part in it, and one that holds the layer's two.
        var tagged = output.PathOf("layers-tagged.pdf");
        await File.WriteAllBytesAsync(tagged, TaggedLayer(), TestContext.Current.CancellationToken);

        foreach (var file in (string[])
                 [
                     .. Corpus.PathsWhere(static document => document.Features.Contains("optional-content") && !document.Expect.Encrypted).Select(Corpus.PathOf).Where(File.Exists),
                     tagged,
                 ])
        {
            using var document = new PdfReader().Open(file, cancellationToken: TestContext.Current.CancellationToken);

            if (document.Catalog?.ContainsKey(PdfName.StructTreeRoot) != true)
            {
                continue;
            }

            // The document as the library rewrites it, so that what qpdf says of either is said of its content.
            var before = await _pikepdf.MarkedContentAsync(Written(document, $"layers-structure-before-{Path.GetFileName(file)}"));

            // One after the other, each on what the last left.
            while (document.Layers.FirstOrDefault() is { } layer)
            {
                document.Layers.Remove(layer);
            }

            var after = await _pikepdf.MarkedContentAsync(Written(document, $"layers-structure-{Path.GetFileName(file)}"));

            if (file == tagged)
            {
                removed = before.Marked - after.Marked;
            }

            after.Warnings.Count.Should().BeLessThanOrEqualTo(before.Warnings.Count, $"{file} is as sound as it was: {string.Join("; ", after.Warnings)}");
            after.Unnamed.Count.Should().BeLessThanOrEqualTo(before.Unnamed.Count, file);
            after.Unreached.Count.Should().BeLessThanOrEqualTo(before.Unreached.Count, file);
            after.Dangling.Count.Should().BeLessThanOrEqualTo(before.Dangling.Count, $"{file}: {string.Join("; ", after.Dangling)}");
            after.Twice.Should().BeEmpty(file);
        }

        removed.Should().Be(4, "that is what the document written here has in its layer");
    }

    private static byte[] TaggedLayer() => new TestPdfBuilder()
        .WithObject(1, """
            << /Type /Catalog /Pages 2 0 R /MarkInfo << /Marked true >> /StructTreeRoot 6 0 R
               /OCProperties << /OCGs [5 0 R] /D << /Order [5 0 R] >> >> >>
            """)
        .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
        .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /StructParents 0 /Contents 4 0 R /Resources << /Properties << /L 5 0 R >> >> >>")
        .Stream(4, string.Empty, """
            /P << /MCID 0 >> BDC 0 0 9 9 re f EMC
            /OC /L BDC /P << /MCID 1 >> BDC 9 0 9 9 re f EMC EMC
            /P << /MCID 2 >> BDC /OC /L BDC 18 0 9 9 re f EMC 27 0 9 9 re f EMC
            /OC /L BDC /P << /MCID 3 >> BDC 36 0 9 9 re f EMC /P << /MCID 4 >> BDC 45 0 9 9 re f EMC EMC
            /P << /MCID 5 >> BDC /OC /L BDC 54 0 9 9 re f EMC EMC
            """)
        .WithObject(5, "<< /Type /OCG /Name (Layer) >>")
        .WithObject(6, "<< /Type /StructTreeRoot /K 7 0 R /ParentTree << /Nums [0 [8 0 R 9 0 R 8 0 R 10 0 R 10 0 R 9 0 R]] >> >>")
        .WithObject(7, "<< /Type /StructElem /S /Document /P 6 0 R /K [8 0 R 9 0 R 10 0 R] >>")
        .WithObject(8, "<< /Type /StructElem /S /P /P 7 0 R /Pg 3 0 R /K [0 2] >>")
        .WithObject(9, "<< /Type /StructElem /S /P /P 7 0 R /Pg 3 0 R /K [1 << /Type /MCR /MCID 5 >>] >>")
        .WithObject(10, "<< /Type /StructElem /S /P /P 7 0 R /Pg 3 0 R /K [3 4] >>")
        .BuildClassic(1);

    private string Written(PdfDocument document, string name)
    {
        var path = output.PathOf(name);
        document.Save(path, new PdfSaveOptions { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures });
        return path;
    }
}
