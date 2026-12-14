using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// What a merge of the catalog decides for an object the copy writes under a number it reserved: the entries it replaces, the
/// last replacement of one kept, and the object's own <c>/Parent</c> left out unless the merge gives it (#885).
/// </summary>
public class PdfObjectCopierTests
{
    [Fact]
    public void An_entry_replaced_twice_is_written_as_the_last_replacement_gives_it_and_the_parent_read_is_left_out()
    {
        var written = Written(
            "<< /T (a) /V (1) /Parent 5 0 R >>",
            (copier, field) =>
            {
                copier.Replace(field, PdfName.Get("V"), new PdfString("2"u8.ToArray()));
                copier.Replace(field, PdfName.Get("V"), PdfInteger.Create(3));
            });

        written.Should().Contain("/T (a)").And.Contain("/V 3").And.NotContain("/V (").And.NotContain("/Parent");
    }

    [Fact]
    public void A_parent_the_caller_gives_is_written()
    {
        var written = Written(
            "<< /T (a) /Parent 5 0 R >>",
            (copier, field) => copier.Replace(field, PdfName.Parent, PdfObjectCopier.Own(new PdfObjectId(9))));

        written.Should().Contain("/Parent 9 0 R");
    }

    /// <summary>The text of object 4, <paramref name="body"/>, as the copy writes it once <paramref name="replace"/> ran.</summary>
    private static string Written(string body, Action<PdfObjectCopier, PdfObjectId> replace)
    {
        var bytes = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
            .WithObject(4, body)
            .WithObject(5, "<< /Kids [4 0 R] >>")
            .BuildClassic(rootNumber: 1);
        using var document = new PdfReader().Open(bytes);
        var output = new MemoryStream();
        PdfObjectId target;

        using (var writer = new PdfWriter(output, "1.7"))
        {
            using var copier = new PdfObjectCopier(document, document.Reader, writer, objectStreams: false, [], [], [], []);
            var field = new PdfObjectId(4);
            target = writer.Reserve();
            copier.Reserve(field, target);
            replace(copier, field);
            copier.WriteReserved(field, new byte[4096]);
            var trailer = new PdfDictionary(1);
            trailer.Set(PdfName.Root, PdfObjectCopier.Own(target));
            writer.Finish(trailer);
        }

        var text = Encoding.Latin1.GetString(output.ToArray());
        var start = text.IndexOf($"\n{target.Number} 0 obj", StringComparison.Ordinal);
        start.Should().BeGreaterThanOrEqualTo(0);
        return text[start..text.IndexOf("endobj", start, StringComparison.Ordinal)];
    }
}
