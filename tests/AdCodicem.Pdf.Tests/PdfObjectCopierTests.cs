using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// What a merge of the catalog decides for an object the copy writes under a number it reserved: the entries it replaces, the
/// last replacement of one kept, and the object's own <c>/Parent</c> left out unless the merge gives it (#885); and what no
/// copy carries, a signature field's value (#928), and the keys into a parent tree it gives anew (#939).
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

    [Theory]
    [InlineData("<< /FT /Sig /T (a) /V << /Type /Sig >> >>", false)]
    [InlineData("<< /T (a) /Kids [<< /FT /Sig /T (b) /V (x) >>] >>", false)]
    [InlineData("<< /T (a) /Kids [<< /FT /Tx /T (b) /V (x) >>] >>", true)]
    [InlineData("<< /FT 5 0 R /T (a) /V (x) >>", true)]
    [InlineData("<< /FT (Sig) /T (a) /V (x) >>", true)]
    public void A_dictionary_whose_own_type_is_the_name_sig_is_written_without_its_value(string body, bool kept)
    {
        var written = Written(body, (_, _) => { });

        written.Contains("/V ", StringComparison.Ordinal).Should().Be(kept, "a signature covers the bytes of another file");
        written.Should().Contain("/T (a)");
    }

    [Fact]
    public void A_signature_field_whose_entries_the_caller_replaces_is_written_without_its_value_unless_the_caller_gives_one()
    {
        Written("<< /FT /Sig /T (a) /V (x) >>", (copier, field) => copier.Replace(field, PdfName.Get("T"), new PdfString("c"u8.ToArray())))
            .Should().Contain("/T (c)").And.NotContain("/V ");
        Written("<< /FT /Sig /T (a) /V (x) >>", (copier, field) => copier.Replace(field, PdfName.Get("V"), PdfInteger.Create(3)))
            .Should().Contain("/V 3");
    }

    [Fact]
    public void A_value_carried_is_written_without_a_signature_value_its_keys_into_the_parent_tree_mapped_or_left_out()
    {
        const string Body = "<< /FT /Sig /T (a) /V (x) /Kids [<< /FT /Sig /V (y) /StructParent 2 >> << /StructParents 5 >>] >>";

        var mapped = Carried(Body, new Keys());
        var unmapped = Carried(Body, null);

        mapped.ContainsKey(PdfName.Get("V")).Should().BeFalse();
        var kids = mapped.GetArray(PdfName.Kids)!;
        ((PdfDictionary)kids[0]).ContainsKey(PdfName.Get("V")).Should().BeFalse();
        ((PdfDictionary)kids[0]).GetInteger(PdfName.Get("StructParent")).Should().Be(7);
        ((PdfDictionary)kids[1]).ContainsKey(PdfName.Get("StructParents")).Should().BeFalse("the key maps to nothing");
        var copied = unmapped.GetArray(PdfName.Kids)!;
        ((PdfDictionary)copied[0]).GetInteger(PdfName.Get("StructParent")).Should().Be(2, "with no keys given, they are copied as they are");
        ((PdfDictionary)copied[1]).GetInteger(PdfName.Get("StructParents")).Should().Be(5);
    }

    [Fact]
    public void A_copy_that_ended_lets_go_of_what_the_search_for_its_resources_kept()
    {
        using var document = new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>")
            .BuildClassic(rootNumber: 1));
        var copier = new PdfObjectCopier(document, document.Reader, new ChangeSetOutput(document, 8), objectStreams: false, [], [], [], []);
        copier.Resources = new PdfResourceUsage(copier, PdfNull.Instance, document.Reader.Guard, []);

        copier.Dispose();

        copier.Resources.Should().BeNull("the parts after it are copied while it is still held");
    }

    [Fact]
    public void A_value_carried_and_written_with_the_copier_as_its_map_has_its_keys_into_the_parent_tree_mapped_once()
    {
        using var document = new PdfReader().Open(File("<< /T (a) /Kids [<< /StructParent 2 >>] >>"));
        var output = new MemoryStream();
        PdfObjectId target;

        using (var writer = new PdfWriter(output, "1.7"))
        {
            using var copier = new PdfObjectCopier(document, document.Reader, writer, objectStreams: false, [], [], [], []);
            copier.UseStructureKeys(new Keys());
            var carried = copier.Carry(document.GetObject(new PdfObjectId(4))!, new byte[4096]);
            target = writer.Reserve();
            writer.WriteObject(target, carried, copier);
            var trailer = new PdfDictionary(1);
            trailer.Set(PdfName.Root, PdfObjectCopier.Own(target));
            writer.Finish(trailer);
        }

        Encoding.Latin1.GetString(output.ToArray()).Should().Contain("/StructParent 7", "the key the copy gave is the output's, not one to map again");
    }

    /// <summary>Object 4, <paramref name="body"/>, as the copy carries it, under <paramref name="keys"/> when given.</summary>
    private static PdfDictionary Carried(string body, PdfObjectCopier.IStructureKeys? keys)
    {
        using var document = new PdfReader().Open(File(body));
        using var writer = new PdfWriter(new MemoryStream(), "1.7");
        using var copier = new PdfObjectCopier(document, document.Reader, writer, objectStreams: false, [], [], [], []);

        if (keys is not null)
        {
            copier.UseStructureKeys(keys);
        }

        return (PdfDictionary)copier.Carry(document.GetObject(new PdfObjectId(4))!, new byte[4096]);
    }

    private static byte[] File(string body) => new TestPdfBuilder()
        .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
        .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>")
        .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
        .WithObject(4, body)
        .WithObject(5, "<< /Kids [4 0 R] >>")
        .BuildClassic(rootNumber: 1);

    /// <summary>Keys into the parent tree that map 2 to 7, and nothing else.</summary>
    private sealed class Keys : PdfObjectCopier.IStructureKeys
    {
        public bool TryMapKey(PdfObject value, out int key)
        {
            key = value is PdfInteger { Value: 2 } ? 7 : 0;
            return key != 0;
        }

        public bool Writes(PdfObjectId source) => false;
    }

    /// <summary>The text of object 4, <paramref name="body"/>, as the copy writes it once <paramref name="replace"/> ran.</summary>
    private static string Written(string body, Action<PdfObjectCopier, PdfObjectId> replace)
    {
        using var document = new PdfReader().Open(File(body));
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
