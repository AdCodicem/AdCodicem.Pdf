using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

public partial class SignedPartTests
{
    /// <summary>
    /// The shapes in which a signature field's value was carried by a copy (#925, #1014): its field, or the widget under it,
    /// written direct, or reached by an action alone, its type inherited.
    /// </summary>
    [Theory]
    [InlineData("a kid written direct in a field written direct", "/AcroForm << /Fields [<< /FT /Sig /T (Loose) /Kids [<< /T (Kid) /V {0} >>] >>] >>", "", "null", "null", "null", 1)]
    [InlineData("a kid written direct in a field", "/AcroForm << /Fields [4 0 R] >>", "", "<< /FT /Sig /T (P) /Kids [<< /T (Kid) /V {0} >>] >>", "null", "null", 1)]
    [InlineData("a kid written direct in a field an action names", "", "/Annots [5 0 R]", "<< /FT /Sig /T (P) /Kids [<< /T (Kid) /V {0} >>] >>", "<< /Subtype /Widget /FT /Btn /Rect [0 0 1 1] /A << /S /ResetForm /Fields [4 0 R] >> >>", "null", 1)]
    [InlineData("a widget written direct whose type is inherited", "", "/Annots [<< /Subtype /Widget /Rect [0 0 1 1] /Parent 4 0 R /V {0} >>]", "<< /FT /Sig /T (P) >>", "null", "null", 1)]
    [InlineData("a widget of the form written direct whose type is inherited", "/AcroForm << /Fields [4 0 R] >>", "/Annots [<< /Subtype /Widget /Rect [0 0 1 1] /Parent 4 0 R /V {0} >>]", "<< /FT /Sig /T (P) /Kids [<< /Subtype /Widget /Rect [0 0 1 1] /Parent 4 0 R /V {0} >>] >>", "null", "null", 2)]
    [InlineData("a widget written direct in a field an action names", "", "/Annots [5 0 R]", "<< /FT /Sig /Kids [<< /Subtype /Widget /V {0} /Rect [0 0 1 1] /FT /Sig >>] >>", "<< /Subtype /Widget /FT /Btn /Rect [0 0 1 1] /A << /S /ResetForm /Fields [4 0 R] >> >>", "null", 1)]
    [InlineData("a field an action names", "", "/Annots [4 0 R]", "<< /Subtype /Widget /FT /Btn /Rect [0 0 1 1] /A << /S /ResetForm /Fields [5 0 R] >> >>", "<< /Parent 6 0 R /V {0} >>", "<< /FT /Sig >>", 1)]
    [InlineData("a field above a widget written direct", "", "/Annots [<< /Subtype /Widget /V {0} /Parent 5 0 R /Rect [0 0 1 1] >>]", "null", "<< /Parent 6 0 R /V {0} >>", "<< /FT /Sig >>", 1)]
    [InlineData("a kid of the field above a widget written direct", "", "/Annots [<< /Subtype /Widget /Parent 5 0 R /Rect [0 0 1 1] >>]", "<< /Parent 5 0 R /V {0} >>", "<< /Parent 6 0 R /Kids [4 0 R] >>", "<< /FT /Sig >>", 0)]
    [InlineData("a kid that names no parent", "", "/Annots [5 0 R]", "<< /T (Kid) /V {0} >>", "<< /Subtype /Widget /FT /Btn /Rect [0 0 1 1] /A << /S /ResetForm /Fields [6 0 R] >> >>", "<< /FT /Sig /Kids [4 0 R] >>", 1)]
    public void A_copy_carries_no_signature_value(string shape, string catalog, string page, string fourth, string fifth, string sixth, int reported)
    {
        using var document = Open(
            $"<< /Type /Catalog /Pages 2 0 R {catalog.Replace("{0}", Signature, StringComparison.Ordinal)} >>",
            Pages,
            $"<< /Type /Page /Parent 2 0 R {page.Replace("{0}", Signature, StringComparison.Ordinal)} >>",
            fourth.Replace("{0}", Signature, StringComparison.Ordinal),
            fifth.Replace("{0}", Signature, StringComparison.Ordinal),
            sixth.Replace("{0}", Signature, StringComparison.Ordinal));
        var output = new MemoryStream();

        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);

        var written = Encoding.Latin1.GetString(output.ToArray());
        written.Should().NotContain("/ByteRange", shape);
        result.Report.Count(PdfOperationCode.SignatureNotCarried).Should().Be(reported, "each value left out is said once, and one the copy does not reach is no loss of it");
    }

    [Fact]
    public void A_value_that_reads_as_a_signature_is_left_out_of_a_field_whose_parents_loop_with_no_type()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            Pages,
            Page,
            "<< /Subtype /Widget /Rect [0 0 1 1] /Parent 6 0 R /V 5 0 R >>",
            Signature,
            "<< /Parent 7 0 R >>",
            "<< /Parent 6 0 R >>");
        var output = new MemoryStream();

        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);

        using var extracted = new PdfReader().Open(output.ToArray());
        SignatureDictionaries(extracted).Should().Be(0);
        result.Report.Entries.Single(entry => entry.Code == PdfOperationCode.SignatureNotCarried).Message.Should().Be(
            "The signature field 4 0 R, which is not of the form, held a signature, which the copy leaves out.");
    }

    [Theory]
    [InlineData("<< /Kind /Other >>")]
    [InlineData("(text)")]
    public void A_value_that_reads_as_no_signature_stays_where_no_field_gives_a_type(string value)
    {
        using var document = Open("<< /Type /Catalog /Pages 2 0 R >>", Pages, Page, "<< /Subtype /Widget /Rect [0 0 1 1] /V 5 0 R >>", value);
        var output = new MemoryStream();

        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);

        using var extracted = new PdfReader().Open(output.ToArray());
        Annotation(extracted, 0, 0).ContainsKey(V).Should().BeTrue();
        result.Report.Count(PdfOperationCode.SignatureNotCarried).Should().Be(0);
    }

    /// <summary>
    /// Direct dictionaries that each name, by turns, one of more large objects than the reader's cache holds: each object is
    /// read for a dictionary's type once, however many name it.
    /// </summary>
    [Theory]
    [InlineData("<< /Parent 3 0 R /Subtype {0} >>")]
    [InlineData("<< /Subtype /Widget /Parent {0} >>")]
    [InlineData("<< /V << /Type {0} >> >>")]
    [InlineData("<< /V {0} >>")]
    [InlineData("<< /FT {0} /V (text) >>")]
    public void What_direct_dictionaries_name_is_read_once(string shape)
    {
        const int Named = 72;
        const int Length = 20_000;
        var least = Read(Named);

        Read(20 * Named).Should().BeLessThan(least + (Named * Length), "a second reading of each would add as much");

        long Read(int dictionaries)
        {
            var held = string.Join(' ', Enumerable.Range(0, dictionaries).Select(i => shape.Replace("{0}", $"{10 + (i % Named)} 0 R", StringComparison.Ordinal)));
            var builder = new TestPdfBuilder()
                .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>").WithObject(2, Pages)
                .WithObject(3, $"<< /Type /Page /Parent 2 0 R /PieceInfo [{held}] >>");

            for (var i = 0; i < Named; i++)
            {
                builder.WithObject(10 + i, $"<< /Data ({new string('x', Length)}) >>");
            }

            using var source = new OffsetCountingSource(builder.BuildClassic(rootNumber: 1));
            using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(source, ownsSource: false);
            _ = document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]);
            return source.BytesRead - held.Length;
        }
    }

    [Fact]
    public void A_direct_value_the_search_took_for_a_signature_hides_no_other()
    {
        // The widget's value gives neither its type nor what it covers: it is reported for its field, and so is the other.
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            Pages,
            "<< /Type /Page /Parent 2 0 R /Annots [<< /Subtype /Widget /Rect [0 0 1 1] /FT /Sig /V << /Contents <00> /Filter /Adobe.PPKLite >> >> 4 0 R] >>",
            "<< /Subtype /Widget /FT /Btn /Rect [0 0 1 1] /A << /S /ResetForm /Fields [5 0 R] >> >>",
            $"<< /FT /Sig /Kids [<< /T (Kid) /V {Signature} >>] >>");

        document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]).Report.Count(PdfOperationCode.SignatureNotCarried).Should().Be(2);
    }

    [Fact]
    public void A_signature_written_direct_in_a_field_a_join_parts_from_its_widget_is_reported_once()
    {
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>").WithObject(2, Pages)
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>")
            .WithObject(4, $"<< /Subtype /Widget /Rect [0 0 1 1] /FT /Sig /T (S) /V {Signature} >>").BuildClassic(rootNumber: 1);
        var assembler = new PdfAssembler(new PdfAssemblyOptions { FieldCollisions = PdfFieldCollisionPolicy.Join });
        var output = new MemoryStream();

        var report = assembler.Write(assembler.Analyze([PdfAssemblyPart.FromStream(() => new MemoryStream(file)), PdfAssemblyPart.FromStream(() => new MemoryStream(file))]), output);

        Encoding.Latin1.GetString(output.ToArray()).Should().NotContain("/ByteRange");
        report.Count(PdfOperationCode.SignatureNotCarried).Should().Be(2, "one for each part");
    }

    [Theory]
    [InlineData(PdfSaveMode.Incremental, false)]
    [InlineData(PdfSaveMode.Incremental, true)]
    [InlineData(PdfSaveMode.FullRewrite, false)]
    [InlineData(PdfSaveMode.FullRewrite, true)]
    public void A_signature_of_the_document_pages_are_inserted_into_stays_in_the_field_a_join_parts_from_its_widget(PdfSaveMode mode, bool indirect)
    {
        using var document = Host();
        using var source = Host();

        document.Pages.Insert((PdfPageIndex)1, source, options: new PdfPageInsertOptions { FieldCollisions = PdfFieldCollisionPolicy.Join });

        var output = new MemoryStream();
        var result = document.Save(output, new PdfSaveOptions { Mode = mode, Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures });
        using var saved = new PdfReader().Open(output.ToArray());
        var field = (PdfDictionary)saved.Catalog!.GetDictionary(PdfName.Get("AcroForm"))!.GetArray(PdfName.Get("Fields"))![0].Resolve()!;
        field.GetArray(PdfName.Kids)!.Count.Should().Be(2, "the document's widget and the one inserted");
        field.GetDictionary(V)!.ContainsKey(PdfName.Get("ByteRange")).Should().BeTrue();
        result.Report.Entries.Where(entry => entry.Code == PdfOperationCode.SignatureNotCarried).Should().ContainSingle().Which.Part.Should().Be(1, "the one inserted is left out");

        PdfDocument Host() => Open(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>",
            Pages,
            "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>",
            $"<< /Subtype /Widget /Rect [0 0 1 1] /FT /Sig /T (S) /V {(indirect ? "5 0 R" : Signature)} >>",
            Signature);
    }

    /// <summary>A direct signature the copy meets before, or beside, the one the search found is said for itself, and the one found once.</summary>
    [Theory]
    [InlineData("a value whose field has no type", "<< /V {0} >>", "<< /Contents <00> >>", 2)]
    [InlineData("a value that is no dictionary", "<< /FT /Sig /V (text) >>", "{0}", 1)]
    [InlineData("a value whose field has the type", "<< /FT /Sig /V {0} >>", "{0}", 2)]
    public void A_direct_value_met_before_the_one_the_search_found_changes_no_count(string shape, string before, string found, int reported)
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            Pages,
            $"<< /Type /Page /Parent 2 0 R /PieceInfo [{before}] /Annots [<< /Subtype /Widget /Rect [0 0 1 1] /FT /Sig /V {found} >>] >>".Replace("{0}", Signature, StringComparison.Ordinal));

        document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]).Report.Count(PdfOperationCode.SignatureNotCarried).Should().Be(reported, shape);
    }

    [Fact]
    public void An_object_that_holds_a_direct_value_is_not_taken_for_the_widget_the_search_found()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 6 0 R] /Count 2 /MediaBox [0 0 9 9] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>",
            "<< /Subtype /Widget /FT /Btn /Rect [0 0 1 1] /A << /S /ResetForm /Fields [5 0 R] >> >>",
            $"<< /FT /Sig /V {Signature} >>",
            "<< /Type /Page /Parent 2 0 R /Annots [<< /Subtype /Widget /Rect [0 0 1 1] /FT /Sig /V << /Contents <00> >> >>] >>");

        document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0, (PdfPageIndex)1]).Report.Count(PdfOperationCode.SignatureNotCarried).Should().Be(2);
    }

    [Fact]
    public void A_widget_that_is_an_object_hides_no_value_written_direct()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            Pages,
            $"<< /Type /Page /Parent 2 0 R /PieceInfo [<< /FT /Sig /V {Signature} >>] /Annots [4 0 R] >>",
            $"<< /Subtype /Widget /Rect [0 0 1 1] /FT /Sig /V {Signature} >>");

        document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]).Report.Count(PdfOperationCode.SignatureNotCarried).Should().Be(2);
    }

    [Fact]
    public void A_value_two_fields_name_is_said_once_and_written_for_nothing_else()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            Pages,
            "<< /Type /Page /Parent 2 0 R /PieceInfo [<< /FT /Sig /V 4 0 R >> << /FT /Sig /V 4 0 R >> 4 0 R] >>",
            Signature);
        var output = new MemoryStream();

        document.Pages.Extract(output, [(PdfPageIndex)0]).Report.Count(PdfOperationCode.SignatureNotCarried).Should().Be(1);

        Encoding.Latin1.GetString(output.ToArray()).Should().NotContain("/ByteRange");
    }

    [Theory]
    [InlineData("<< /ByteRange [0 1 2 3] >>")]
    [InlineData("<< /Type /Sig >>")]
    [InlineData("<< /Type /DocTimeStamp >>")]
    public void A_value_reads_as_a_signature_by_its_type_or_by_the_bytes_it_covers(string value)
    {
        using var document = Open("<< /Type /Catalog /Pages 2 0 R >>", Pages, Page, "<< /Subtype /Widget /Rect [0 0 1 1] /V 5 0 R >>", value);
        var output = new MemoryStream();

        document.Pages.Extract(output, [(PdfPageIndex)0]).Report.Count(PdfOperationCode.SignatureNotCarried).Should().Be(1);

        using var extracted = new PdfReader().Open(output.ToArray());
        Annotation(extracted, 0, 0).ContainsKey(V).Should().BeFalse();
    }

    [Fact]
    public void A_value_that_reads_as_no_signature_stays_in_a_field_whose_parents_loop_with_no_type()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            Pages,
            "<< /Type /Page /Parent 2 0 R /PieceInfo [<< /Parent 4 0 R /V (kept) >>] >>",
            "<< /Parent 5 0 R >>",
            "<< /Parent 4 0 R >>");
        var output = new MemoryStream();

        _ = document.Pages.Extract(output, [(PdfPageIndex)0]);

        Encoding.Latin1.GetString(output.ToArray()).Should().Contain("(kept)");
    }

    [Fact]
    public void The_type_a_field_inherits_is_that_of_every_field_under_the_same_parent()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            Pages,
            "<< /Type /Page /Parent 2 0 R /PieceInfo [<< /Parent 4 0 R /V << /Contents (first) >> >> << /Parent 4 0 R /V << /Contents (second) >> >>] >>",
            "<< /Parent 5 0 R >>",
            "<< /FT /Sig >>");
        var output = new MemoryStream();

        _ = document.Pages.Extract(output, [(PdfPageIndex)0]);

        Encoding.Latin1.GetString(output.ToArray()).Should().NotContain("(first)").And.NotContain("(second)");
    }

    [Fact]
    public void A_direct_dictionary_keeps_its_parent_unless_it_is_a_widget_whose_field_is_not_of_the_form()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>",
            Pages,
            "<< /Type /Page /Parent 2 0 R /PieceInfo [<< /Parent 6 0 R >>] /Annots [<< /Subtype /Widget /Rect [0 0 1 1] /Parent 4 0 R >> << /Subtype /Widget /Rect [0 0 1 1] /Parent 6 0 R >> 5 0 R] >>",
            "<< /FT /Tx /T (F) /V (text) /Kids [5 0 R] >>",
            "<< /Subtype /Widget /Rect [0 0 1 1] /Parent 4 0 R >>",
            "<< /FT /Tx /T (Loose) >>");
        var output = new MemoryStream();

        _ = document.Pages.Extract(output, [(PdfPageIndex)0]);

        using var extracted = new PdfReader().Open(output.ToArray());
        ((PdfDictionary)extracted.Pages[(PdfPageIndex)0].Dictionary.GetArray(PdfName.Get("PieceInfo"))![0]).ContainsKey(PdfName.Parent).Should().BeTrue("it is no widget");
        Annotation(extracted, 0, 0).ContainsKey(PdfName.Parent).Should().BeTrue("its field is the form's");
        Annotation(extracted, 0, 1).ContainsKey(PdfName.Parent).Should().BeFalse("its field is not");
    }

    [Fact]
    public void A_text_fields_value_stays_where_a_join_parts_the_field_from_its_widget()
    {
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>").WithObject(2, Pages)
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>")
            .WithObject(4, "<< /Subtype /Widget /Rect [0 0 1 1] /FT /Tx /T (S) /V (text) >>").BuildClassic(rootNumber: 1);
        var assembler = new PdfAssembler(new PdfAssemblyOptions { FieldCollisions = PdfFieldCollisionPolicy.Join });
        var output = new MemoryStream();

        _ = assembler.Write(assembler.Analyze([PdfAssemblyPart.FromStream(() => new MemoryStream(file)), PdfAssemblyPart.FromStream(() => new MemoryStream(file))]), output);

        using var written = new PdfReader().Open(output.ToArray());
        var field = (PdfDictionary)written.Catalog!.GetDictionary(PdfName.Get("AcroForm"))!.GetArray(PdfName.Get("Fields"))![0].Resolve()!;
        field.GetText(V).Should().Be("text");
    }

    [Fact]
    public void A_dictionary_of_the_document_pages_are_inserted_into_keeps_its_parent_though_it_is_a_widget_of_no_form()
    {
        using var document = Host();
        using var source = Host();

        document.Pages.Insert((PdfPageIndex)1, source, options: new PdfPageInsertOptions { FieldCollisions = PdfFieldCollisionPolicy.Join });

        var output = new MemoryStream();
        _ = document.Save(output);
        using var saved = new PdfReader().Open(output.ToArray());
        Annotation(saved, 0, 0).GetDictionary(PdfName.Get("PieceInfo"))!.ContainsKey(PdfName.Parent).Should().BeTrue("the document is kept in place");
        Annotation(saved, 1, 0).GetDictionary(PdfName.Get("PieceInfo"))!.ContainsKey(PdfName.Parent).Should().BeFalse("the page inserted is a copy");

        PdfDocument Host() => Open(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>",
            Pages,
            "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>",
            "<< /Subtype /Widget /Rect [0 0 1 1] /FT /Tx /T (S) /V (text) /PieceInfo << /Subtype /Widget /Parent 5 0 R >> >>",
            "<< /T (Loose) >>");
    }
}
