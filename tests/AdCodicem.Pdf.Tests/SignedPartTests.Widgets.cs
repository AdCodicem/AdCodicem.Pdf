using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The signature widgets a part's pages hold that the form's field tree does not reach: left out, reported and refused as a
/// field's signature is.
/// </summary>
public partial class SignedPartTests
{
    private const string Orphan = "<< /Type /Annot /Subtype /Widget /FT /Sig /T (Orphan) /V 5 0 R /Rect [0 0 1 1] >>";

    [Theory]
    [InlineData("<< /Type /Catalog /Pages 2 0 R >>")]
    [InlineData("<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [] >> >>")]
    [InlineData("<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [6 0 R] >> >>")]
    public void A_signature_widget_the_form_does_not_reach_is_copied_without_its_value_and_reported(string catalog)
    {
        using var document = Open(catalog, Pages, Page, Orphan, Signature, "<< /FT /Sig /T (Other) >>");

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        Annotation(extracted, 0, 0).ContainsKey(V).Should().BeFalse("the value covered the bytes of another file, though no field names it");
        Annotation(extracted, 0, 0).GetName(PdfName.Get("FT")).Should().Be(PdfName.Get("Sig"));
        SignatureDictionaries(extracted).Should().Be(0);
        var entry = result.Report.Entries.Single(entry => entry.Code == PdfOperationCode.SignatureNotCarried);
        entry.Message.Should().Be("The signature widget 4 0 R (Orphan) held an approval signature, which the copy leaves out.");
        entry.ObjectId.Should().Be(new PdfObjectId(4));
    }

    [Theory]
    [InlineData(
        "[4 0 R]",
        "<< /Type /Annot /Subtype /Widget /FT /Sig /T (W) /V << /Type /Sig /ByteRange [0 10 20 30] /Contents <00> >> /Rect [0 0 1 1] >>",
        true,
        "The signature widget 4 0 R (W) held an approval signature, which the copy leaves out.")]
    [InlineData(
        "[<< /Type /Annot /Subtype /Widget /FT /Sig /T (W) /V 5 0 R /Rect [0 0 1 1] >>]",
        "",
        true,
        "A signature widget written direct (W) held an approval signature, which the copy leaves out.")]
    [InlineData(
        "[<< /Type /Annot /Subtype /Widget /FT /Sig /T (W) /V << /Type /Sig /ByteRange [0 10 20 30] /Contents <00> >> /Rect [0 0 1 1] >>]",
        "",
        true,
        "A signature widget written direct (W) held an approval signature, which the copy leaves out.")]
    [InlineData(
        "[4 0 R]",
        "<< /Type /Annot /Subtype /Widget /FT 6 0 R /T (W) /V 5 0 R /Rect [0 0 1 1] >>",
        true,
        "The signature widget 4 0 R (W) held an approval signature, which the copy leaves out.")]
    [InlineData(
        "[4 0 R]",
        "<< /Type /Annot /Subtype /Widget /FT 6 0 R /T (W) /V << /Type /Sig /ByteRange [0 10 20 30] /Contents <00> >> /Rect [0 0 1 1] >>",
        true,
        "The signature widget 4 0 R (W) held an approval signature, which the copy leaves out.")]
    [InlineData(
        "[<< /Type /Annot /Subtype /Widget /FT 6 0 R /T (W) /V << /Type /Sig /ByteRange [0 10 20 30] /Contents <00> >> /Rect [0 0 1 1] >>]",
        "",
        false,
        "A signature widget written direct (W) held an approval signature, written direct in a widget itself written direct, which ISO 32000 forbids: the copy could not leave it out, and it covers none of the bytes written.")]
    public void A_signature_widget_s_value_is_left_out_however_each_is_written(string annotations, string widget, bool removed, string message)
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            Pages,
            $"<< /Type /Page /Parent 2 0 R /Annots {annotations} >>",
            widget,
            Signature,
            "/Sig");

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        Annotation(extracted, 0, 0).ContainsKey(V).Should().Be(!removed);
        SignatureDictionaries(extracted).Should().Be(0);
        result.Report.Entries.Single(entry => entry.Code == PdfOperationCode.SignatureNotCarried).Message.Should().Be(message);
    }

    [Theory]
    [InlineData("<< /Type /Annot /Subtype /Widget /FT /Tx /T (W) /V 5 0 R /Rect [0 0 1 1] >>", true)]
    [InlineData("<< /Type /Annot /Subtype /Widget /FT (Sig) /T (W) /V 5 0 R /Rect [0 0 1 1] >>", true)]
    [InlineData("<< /Type /Annot /Subtype /Widget /FT /Sig /T (W) /Rect [0 0 1 1] >>", false)]
    [InlineData("<< /Type /Annot /Subtype /Widget /FT /Sig /T (W) /V (text) /Rect [0 0 1 1] >>", false)]
    public void A_widget_that_holds_no_signature_is_not_reported(string widget, bool kept)
    {
        using var document = Open("<< /Type /Catalog /Pages 2 0 R >>", Pages, Page, widget, "<< /Kind /Other >>");

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        Annotation(extracted, 0, 0).ContainsKey(V).Should().Be(kept, "a signature field's value, a dictionary or not, is never carried");
        result.Report.Count(PdfOperationCode.SignatureNotCarried).Should().Be(0);
    }

    [Theory]
    [InlineData("<< /FT /Sig /T (Parent) /Kids [4 0 R] >>", "", " (Parent)")]
    [InlineData("<< /Parent 7 0 R >>", "<< /FT /Sig >>", "")]
    [InlineData("<< /Parent 8 0 R >>", "<< /FT /Sig >>", "")]
    [InlineData("<< /Parent << /FT /Sig >> >>", "", "")]
    [InlineData("<< /Parent 4 0 R >>", "", null)]
    [InlineData("<< /FT /Tx >>", "", null)]
    public void A_widget_the_form_does_not_reach_that_inherits_the_signature_type_is_reported(string parent, string above, string? name)
    {
        var signature = name is not null;
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            Pages,
            Page,
            "<< /Type /Annot /Subtype /Widget /Parent 6 0 R /V 5 0 R /Rect [0 0 1 1] >>",
            Signature,
            parent,
            above,
            "7 0 R");

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        (Annotation(extracted, 0, 0).Get(V) is null).Should().Be(signature);
        SignatureDictionaries(extracted).Should().Be(signature ? 0 : 1);
        result.Report.Entries.Where(entry => entry.Code == PdfOperationCode.SignatureNotCarried).Select(entry => entry.Message).Should().Equal(
            signature ? [$"The signature widget 4 0 R{name} held an approval signature, which the copy leaves out."] : []);
    }

    [Theory]
    [InlineData("<< /FT /Sig /T (S) /V 6 0 R /Kids [4 0 R] >>", "The signature widget 4 0 R (S) held an approval signature, which the copy leaves out.")]
    [InlineData("<< /T (S) /V 6 0 R /Parent 7 0 R >>", "The signature widget 4 0 R (S) held an approval signature, which the copy leaves out.")]
    public void A_kid_widget_of_a_signature_field_the_form_does_not_reach_takes_its_value_and_makes_its_part_signed(string field, string message)
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            Pages,
            "<< /Type /Page /Parent 2 0 R /Annots [4 0 R 8 0 R] >>",
            "<< /Type /Annot /Subtype /Widget /Parent 5 0 R /Rect [0 0 1 1] >>",
            field,
            Signature,
            "<< /FT /Sig >>",
            "<< /Type /Annot /Subtype /Widget /Parent 5 0 R /Rect [0 0 1 1] >>");

        var refusal = FluentActions.Invoking(() => PageAssemblyWriter.Write([new(document, [0])], new MemoryStream(), null, default, Settings(PdfSignedPartPolicy.Refuse)))
            .Should().Throw<PdfSignatureInvalidationException>().Which;
        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        refusal.FieldName.Should().Be("S");
        result.Report.Entries.Where(entry => entry.Code == PdfOperationCode.SignatureNotCarried).Select(entry => entry.Message).Should().Equal(
            [message], "the two kids hold one value");
        SignatureDictionaries(extracted).Should().Be(0);
    }

    [Theory]
    [InlineData("<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [5 0 R] >> >>", "The signature field 4 0 R (S)")]
    [InlineData("<< /Type /Catalog /Pages 2 0 R >>", "The signature widget 4 0 R (S) held")]
    public void A_kid_widget_whose_field_the_form_reaches_is_reported_as_the_field_only(string catalog, string start)
    {
        using var document = Open(
            catalog,
            Pages,
            Page,
            "<< /Type /Annot /Subtype /Widget /FT /Sig /Parent 5 0 R /Rect [0 0 1 1] >>",
            "<< /T (S) /V 6 0 R /Kids [4 0 R] >>",
            Signature);

        var result = document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]);

        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.SignatureNotCarried).Which.Message.Should().StartWith(start);
    }

    [Fact]
    public void A_direct_widget_under_a_direct_field_takes_the_value_the_field_holds_as_an_object_of_its_own()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            Pages,
            "<< /Type /Page /Parent 2 0 R /Annots [<< /Type /Annot /Subtype /Widget /Parent << /FT /Sig /T (D) /V 5 0 R >> /Rect [0 0 1 1] >>] >>",
            "",
            Signature);

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        result.Report.Entries.Single(entry => entry.Code == PdfOperationCode.SignatureNotCarried).Message.Should().Be(
            "A signature widget written direct (D) held an approval signature, which the copy leaves out.");
        SignatureDictionaries(extracted).Should().Be(0);
    }

    [Theory]
    [InlineData("<< /FT /Sig /T (S) /V << /Type /Sig /ByteRange [0 10 20 30] /Contents <00> >> /Kids [4 0 R] >>")]
    [InlineData("<< /FT /Sig /T (S) /V << /Type /Sig /ByteRange [0 10 20 30] /Contents <00> >> /Parent 6 0 R >>")]
    public void A_field_above_a_widget_hands_down_no_value_written_direct_nor_one_it_hides(string field)
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            Pages,
            Page,
            "<< /Type /Annot /Subtype /Widget /Parent 5 0 R /Rect [0 0 1 1] >>",
            field,
            "<< /V 7 0 R >>",
            Signature);

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        result.Report.Count(PdfOperationCode.SignatureNotCarried).Should().Be(0, "a value written direct is taken where it is written, as the field walk takes it");
        SignatureDictionaries(extracted).Should().Be(0, "the widget's field is not copied with it");
    }

    [Theory]
    [InlineData("null")]
    [InlineData("8 0 R")]
    public void A_widget_whose_own_value_is_null_takes_its_field_s_value(string value)
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            Pages,
            $"<< /Type /Page /Parent 2 0 R /Annots [<< /Type /Annot /Subtype /Widget /V {value} /FT 8 0 R /Parent 7 0 R /Rect [0 0 1 1] >>] >>",
            "",
            "",
            "<< /FT /Sig >>",
            "<< /Parent 6 0 R /V 9 0 R >>",
            "null",
            Signature);

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.SignatureNotCarried);
        SignatureDictionaries(extracted).Should().Be(0, "the field the widget names is copied with it, without the value");
    }

    [Fact]
    public void A_widget_a_caller_gave_a_null_value_takes_its_field_s_value()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            Pages,
            Page,
            "<< /Type /Annot /Subtype /Widget /Parent 6 0 R /Rect [0 0 1 1] >>",
            Signature,
            "<< /FT /Sig /T (S) /V 5 0 R >>");
        var widget = Annotation(document, 0, 0).Clone();
        widget.Set(V, PdfNull.Instance);
        document.SetObject(new PdfObjectId(4), widget);

        var result = document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]);

        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.SignatureNotCarried)
            .Which.ObjectId.Should().Be(new PdfObjectId(4), "a null value is none, as an absent one is");
    }

    [Fact]
    public void A_widget_is_reported_under_its_fully_qualified_name()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            Pages,
            Page,
            "<< /Type /Annot /Subtype /Widget /FT /Sig /T (SignatureField1[0]) /Parent 6 0 R /V 5 0 R /Rect [0 0 1 1] >>",
            Signature,
            "<< /T (form1[0]) /Kids [4 0 R] >>");

        var refusal = FluentActions.Invoking(() => PageAssemblyWriter.Write([new(document, [0])], new MemoryStream(), null, default, Settings(PdfSignedPartPolicy.Refuse)))
            .Should().Throw<PdfSignatureInvalidationException>().Which;

        refusal.FieldName.Should().Be("form1[0].SignatureField1[0]");
    }

    [Fact]
    public void A_widget_whose_parent_was_climbed_through_for_an_earlier_widget_takes_its_type_unread()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            Pages,
            "<< /Type /Page /Parent 2 0 R /Annots [4 0 R 8 0 R] >>",
            "<< /Type /Annot /Subtype /Widget /Parent 6 0 R /V 5 0 R /Rect [0 0 1 1] >>",
            Signature,
            "<< /Parent 7 0 R >>",
            "<< /FT /Sig >>",
            "<< /Type /Annot /Subtype /Widget /Parent 6 0 R /V 9 0 R /Rect [0 0 1 1] >>",
            Signature);

        var result = document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]);

        result.Report.Entries.Where(entry => entry.Code == PdfOperationCode.SignatureNotCarried).Select(entry => entry.ObjectId).Should().Equal(
            new PdfObjectId(4), new PdfObjectId(8));
    }

    [Theory]
    [InlineData("5 0 R")]
    [InlineData("7 0 R")]
    public void A_signature_value_two_widgets_hold_is_reported_once(string value)
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            Pages,
            "<< /Type /Page /Parent 2 0 R /Annots [4 0 R 6 0 R] >>",
            Orphan,
            Signature,
            $"<< /Type /Annot /Subtype /Widget /FT /Sig /T (Twin) /V {value} /Rect [0 0 1 1] >>",
            "5 0 R");

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.SignatureNotCarried).Which.ObjectId.Should().Be(new PdfObjectId(4));
        Annotation(extracted, 0, 1).ContainsKey(V).Should().BeFalse();
        SignatureDictionaries(extracted).Should().Be(0);
    }

    [Theory]
    [InlineData(PartSignatures.MaxQuotedNameBytes, false)]
    [InlineData(PartSignatures.MaxQuotedNameBytes + 1, true)]
    public void A_widget_s_name_is_quoted_whole_up_to_what_a_message_quotes(int length, bool cut)
    {
        var name = new string('n', length);
        using var document = Open("<< /Type /Catalog /Pages 2 0 R >>", Pages, Page, $"<< /Type /Annot /Subtype /Widget /FT /Sig /T ({name}) /V 5 0 R /Rect [0 0 1 1] >>", Signature);

        var result = document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]);

        result.Report.Entries.Single(entry => entry.Code == PdfOperationCode.SignatureNotCarried).Message.Should().Be(
            $"The signature widget 4 0 R ({(cut ? "…" + name[1..] : name)}) held an approval signature, which the copy leaves out.");
    }

    [Theory]
    [InlineData(2000 - PartSignatures.MaxQuotedNameBytes - 3, "\\376\\377", "")]
    [InlineData(2000 - PartSignatures.MaxQuotedNameBytes - 3, "\\357\\273\\277", "")]
    [InlineData(2000 - PartSignatures.MaxQuotedNameBytes, "\\376\\377", "\u00FF")]
    public void A_long_name_cut_where_its_bytes_look_like_a_byte_order_mark_is_quoted_as_it_reads(int at, string mark, string start)
    {
        // A name of 2,000 bytes with no byte order mark, bytes that look like one where the search keeps its end from, or
        // where the message's cut falls: its end is quoted as the name reads, not as UTF-16 or UTF-8.
        var length = 2000 - at - (mark.Length / 4);
        var name = new string('a', at) + mark + new string('a', length);
        using var document = Open("<< /Type /Catalog /Pages 2 0 R >>", Pages, Page, $"<< /Type /Annot /Subtype /Widget /FT /Sig /T ({name}) /V 5 0 R /Rect [0 0 1 1] >>", Signature);

        var result = document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]);

        var tail = start + new string('a', Math.Min(length, PartSignatures.MaxQuotedNameBytes - start.Length));
        result.Report.Entries.Single(entry => entry.Code == PdfOperationCode.SignatureNotCarried).Message.Should().Be(
            $"The signature widget 4 0 R (…{tail}) held an approval signature, which the copy leaves out.");
    }

    [Fact]
    public void A_long_name_is_quoted_cut_in_the_report_of_each_widget_and_field_that_holds_it()
    {
        var name = new string('n', 3000);
        var cut = "…" + new string('n', PartSignatures.MaxQuotedNameBytes);
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [9 0 R] >> >>",
            Pages,
            "<< /Type /Page /Parent 2 0 R /Annots [4 0 R 6 0 R 10 0 R] >>",
            "<< /Type /Annot /Subtype /Widget /FT /Sig /T 7 0 R /V 5 0 R /Rect [0 0 1 1] >>",
            Signature,
            "<< /Type /Annot /Subtype /Widget /FT /Sig /T 7 0 R /V 8 0 R /Rect [0 0 1 1] >>",
            $"({name})",
            Signature,
            "<< /T (P) /Kids [10 0 R] >>",
            "<< /Type /Annot /Subtype /Widget /Parent 9 0 R /FT /Sig /T 7 0 R /V 11 0 R /Rect [0 0 1 1] >>",
            Signature);

        var result = document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]);

        result.Report.Entries.Where(entry => entry.Code == PdfOperationCode.SignatureNotCarried).Select(entry => entry.Message).Should().BeEquivalentTo(
            $"The signature field 10 0 R ({cut}) held an approval signature, which the copy leaves out.",
            $"The signature widget 4 0 R ({cut}) held an approval signature, which the copy leaves out.",
            $"The signature widget 6 0 R ({cut}) held an approval signature, which the copy leaves out.");
    }

    [Fact]
    public void A_widget_that_holds_the_value_the_document_s_permissions_alone_name_makes_its_part_signed()
    {
        using var document = Open("<< /Type /Catalog /Pages 2 0 R /Perms << /UR3 5 0 R >> >>", Pages, Page, Orphan, Signature);

        var output = new MemoryStream();
        var refusal = FluentActions.Invoking(() => PageAssemblyWriter.Write([new(document, [0])], new MemoryStream(), null, default, Settings(PdfSignedPartPolicy.Refuse)))
            .Should().Throw<PdfSignatureInvalidationException>().Which;
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        refusal.FieldName.Should().Be("Orphan");
        Annotation(extracted, 0, 0).ContainsKey(V).Should().BeFalse();
        SignatureDictionaries(extracted).Should().Be(0);
        result.Report.Entries.Should().Contain(entry => entry.Code == PdfOperationCode.SignatureNotCarried && entry.ObjectId == new PdfObjectId(4));
    }

    [Theory]
    [InlineData("[4 0 R]", "[4 0 R]", "", Orphan)]
    [InlineData("8 0 R", "8 0 R", "[4 0 R]", Orphan)]
    [InlineData("[4 0 R]", "[8 0 R]", "4 0 R", Orphan)]
    [InlineData("[4 0 R]", "[4 0 R]", "", "<< /Type /Annot /Subtype /Widget /FT /Sig /T (Orphan) /V << /Type /Sig /ByteRange [0 10 20 30] /Contents <00> >> /Rect [0 0 1 1] >>")]
    public void A_signature_widget_two_pages_hold_is_reported_once(string first, string second, string eighth, string widget)
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 7 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            $"<< /Type /Page /Parent 2 0 R /Annots {first} >>",
            widget,
            Signature,
            "",
            $"<< /Type /Page /Parent 2 0 R /Annots {second} >>",
            eighth);

        var result = document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0, (PdfPageIndex)1]);

        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.SignatureNotCarried)
            .Which.ObjectId.Should().Be(new PdfObjectId(4));
    }

    [Theory]
    [InlineData("4 0 R", "5 0 R")]
    [InlineData("8 0 R", "5 0 R")]
    [InlineData("4 0 R", "9 0 R")]
    public void A_widget_the_form_reaches_is_reported_as_its_field_only(string listed, string value)
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>",
            Pages,
            $"<< /Type /Page /Parent 2 0 R /Annots [{listed} 7 0 R] >>",
            Widget,
            Signature,
            "<< /Length 0 >>\nstream\n\nendstream",
            $"<< /Type /Annot /Subtype /Widget /FT /Sig /T (Copy) /V {value} /Rect [0 0 1 1] >>",
            "4 0 R",
            "5 0 R");

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.SignatureNotCarried)
            .Which.Message.Should().StartWith("The signature field 4 0 R (Signature1)");
        Annotation(extracted, 0, 1).Get(V).Should().BeNull("a value the form's field holds is left out wherever it is named");
        SignatureDictionaries(extracted).Should().Be(0);
    }

    [Fact]
    public void A_signature_widget_the_form_does_not_reach_makes_its_part_signed()
    {
        using var document = Open("<< /Type /Catalog /Pages 2 0 R >>", Pages, Page, Orphan, Signature);

        var refusal = FluentActions.Invoking(() => PageAssemblyWriter.Write([new(document, [0])], new MemoryStream(), null, default, Settings(PdfSignedPartPolicy.Refuse)))
            .Should().Throw<PdfSignatureInvalidationException>().Which;
        var output = new MemoryStream();
        var result = PageAssemblyWriter.Write([new(document, [0])], output, null, default, Settings(PdfSignedPartPolicy.AttachOriginal));
        using var written = new PdfReader().Open(output.ToArray());

        refusal.Message.Should().StartWith("The pages of the document are signed — the signature widget 4 0 R holds a signature —");
        refusal.FieldName.Should().Be("Orphan");
        written.Pages[(PdfPageIndex)0].Dictionary.ContainsKey(AF).Should().BeTrue("the original the signature covers is attached");
        result.Report.Entries.Single(entry => entry.Code == PdfOperationCode.SignatureNotCarried).Message.Should().Be(
            "The signature widget 4 0 R (Orphan) held an approval signature, which the copy leaves out; the part's original file, which the signature covers, is attached to page 0 as an associated file.");
    }

    [Fact]
    public void A_placeholder_widget_the_form_does_not_reach_leaves_its_part_unsigned()
    {
        using var document = Open("<< /Type /Catalog /Pages 2 0 R >>", Pages, Page, Orphan, "<< /Type /Sig /Filter /Adobe.PPKLite /Contents <00> >>");

        var result = PageAssemblyWriter.Write([new(document, [0])], new MemoryStream(), null, default, Settings(PdfSignedPartPolicy.Refuse));

        result.Report.Entries.Single(entry => entry.Code == PdfOperationCode.SignatureNotCarried).Message.Should().Be(
            "The signature widget 4 0 R (Orphan) held an approval signature not signed yet, which the copy leaves out.");
    }

    [Fact]
    public void A_document_given_in_two_parts_has_a_widget_s_signature_found_on_the_part_whose_pages_hold_it()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [6 0 R 3 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            Page,
            Orphan,
            Signature,
            "<< /Type /Page /Parent 2 0 R >>");
        var first = PdfAssemblyPart.FromDocument(document, new PdfAssemblyPartOptions { Pages = [PdfPageRange.Of((PdfPageIndex)0)] });
        var second = PdfAssemblyPart.FromDocument(document, new PdfAssemblyPartOptions { Pages = [PdfPageRange.Of((PdfPageIndex)1)] });
        var refusing = new PdfAssembler(new PdfAssemblyOptions { SignedParts = PdfSignedPartPolicy.Refuse });

        var plan = new PdfAssembler().Analyze([first, second]);
        var report = new PdfAssembler().Write(plan, new MemoryStream());
        var written = FluentActions.Invoking(() => refusing.Write(plan, new MemoryStream())).Should().Throw<PdfSignatureInvalidationException>().Which;
        var analyzed = FluentActions.Invoking(() => refusing.Analyze([first, second])).Should().Throw<PdfSignatureInvalidationException>().Which;
        var checkedFirst = PageAssemblyWriter.Write([new(document, [0]), new(document, [1])], new MemoryStream(), null, default, Settings(PdfSignedPartPolicy.CarryUnsigned));

        report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.SignatureNotCarried).Which.Part.Should().Be(1);
        written.Message.Should().StartWith("The pages of part 1 are signed");
        analyzed.Message.Should().StartWith("The pages of part 1 are signed");
        checkedFirst.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.SignatureNotCarried).Which.Part.Should().Be(1);
        refusing.Write(refusing.Analyze([first]), new MemoryStream()).Count(PdfOperationCode.SignatureNotCarried).Should().Be(0, "the first page holds no widget");
    }

    [Fact]
    public void A_widget_the_first_part_of_a_document_holds_is_not_taken_by_the_parts_after_it()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 6 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            Page,
            Orphan,
            Signature,
            "<< /Type /Page /Parent 2 0 R >>");
        var first = PdfAssemblyPart.FromDocument(document, new PdfAssemblyPartOptions { Pages = [PdfPageRange.Of((PdfPageIndex)0)] });
        var second = PdfAssemblyPart.FromDocument(document, new PdfAssemblyPartOptions { Pages = [PdfPageRange.Of((PdfPageIndex)1)] });
        var refusing = new PdfAssembler(new PdfAssemblyOptions { SignedParts = PdfSignedPartPolicy.Refuse });

        var report = new PdfAssembler().Write(new PdfAssembler().Analyze([first, second, second]), new MemoryStream());
        var analyzed = FluentActions.Invoking(() => refusing.Analyze([first, second])).Should().Throw<PdfSignatureInvalidationException>().Which;

        report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.SignatureNotCarried).Which.Part.Should().Be(0);
        analyzed.Message.Should().StartWith("The pages of part 0 are signed");
        refusing.Write(refusing.Analyze([second, second]), new MemoryStream()).Count(PdfOperationCode.SignatureNotCarried).Should().Be(0, "the second page holds no widget");
    }

    [Fact]
    public void A_document_given_as_several_parts_climbs_the_fields_above_its_widgets_once_for_all_of_them()
    {
        // Four pages, each with a widget under one chain of 200 fields, more than the 64 objects the cache keeps: the parts of
        // one document share what the search of its pages read, so that each field is read once, not once a part.
        const int depth = 200;
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R 6 0 R] /Count 4 /MediaBox [0 0 10 10] >>");

        for (var page = 0; page < 4; page++)
        {
            builder.WithObject(3 + page, $"<< /Type /Page /Parent 2 0 R /Annots [{7 + page} 0 R] >>")
                .WithObject(7 + page, "<< /Type /Annot /Subtype /Widget /Parent 11 0 R /Rect [0 0 1 1] >>");
        }

        for (var field = 0; field < depth; field++)
        {
            builder.WithObject(11 + field, field == depth - 1 ? "<< /FT /Tx /T (top) >>" : $"<< /T (f{field}) /Parent {12 + field} 0 R >>");
        }

        using var source = new OffsetCountingSource(builder.BuildClassic(rootNumber: 1));
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(source, ownsSource: false);
        var parts = new PdfAssemblyPart[4];

        for (var page = 0; page < parts.Length; page++)
        {
            parts[page] = PdfAssemblyPart.FromDocument(document, new PdfAssemblyPartOptions { Pages = [PdfPageRange.Of((PdfPageIndex)page)] });
        }

        _ = new PdfAssembler().Analyze(parts);

        // A load of an object reads from the byte before the row that places it, as many times as one load does.
        var reads = new int[depth + 1];

        for (var at = 0; at <= depth; at++)
        {
            document.Reader.Index.TryGet(at == depth ? 7 : 11 + at, out var entry).Should().BeTrue();
            reads[at] = source.Reads.GetValueOrDefault(entry.Offset - 1);
        }

        reads[depth].Should().BePositive("the first part's widget is read once");
        reads.Should().AllBeEquivalentTo(reads[depth], "each field of the chain is climbed through once, as the widget is read once, whatever the parts");
    }

    [Theory]
    [InlineData("/Sig", "<< /Type /Sig /ByteRange {1} 0 R /Contents <00> >>", "[0 10 20 30]")]
    [InlineData("/Sig", "<< /Type /Sig /ByteRange [0 {1} 0 R 20 30] /Contents <00> >>", "10")]
    [InlineData("{1} 0 R", "<< /Type /Sig /ByteRange [0 10 20 30] /Contents <00> >>", "/Sig")]
    public void What_many_widgets_and_their_values_name_through_links_of_their_own_is_read_once(string type, string value, string shared)
    {
        // Each of 150 widgets holds a value of its own that names one shared range, or one shared integer of its range, or
        // names the shared field type, through a link of its own, under a cache of 64 objects: each is known by the object its
        // chain ends at, read once.
        const int Widgets = 150;
        const int First = 4;
        var sharedAt = First + (3 * Widgets);
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>")
            .WithObject(3, $"<< /Type /Page /Parent 2 0 R /Annots [{string.Join(' ', Enumerable.Range(0, Widgets).Select(w => $"{First + (3 * w)} 0 R"))}] >>")
            .WithObject(sharedAt, shared);

        for (var w = 0; w < Widgets; w++)
        {
            var at = First + (3 * w);
            builder.WithObject(at, $"<< /Type /Annot /Subtype /Widget /FT {string.Format(CultureInfo.InvariantCulture, type, at, at + 2)} /V {at + 1} 0 R /Rect [0 0 1 1] >>")
                .WithObject(at + 1, string.Format(CultureInfo.InvariantCulture, value, at, at + 2))
                .WithObject(at + 2, $"{sharedAt} 0 R");
        }

        using var source = new OffsetCountingSource(builder.BuildClassic(rootNumber: 1));
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(source, ownsSource: false);

        var result = document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]);

        // A load of an object reads from the byte before the row that places it, as many times as one load does.
        long ReadsOf(int number) => document.Reader.Index.TryGet(number, out var entry) ? source.Reads.GetValueOrDefault(entry.Offset - 1) : -1;
        result.Report.Count(PdfOperationCode.SignatureNotCarried).Should().Be(Widgets);
        ReadsOf(First + 2).Should().BePositive();
        ReadsOf(sharedAt).Should().Be(ReadsOf(First + 2), "the shared object is read once, as a link is");
    }

    [Fact]
    public void The_annotations_pages_share_are_read_once_for_the_widgets_the_form_does_not_reach()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R 7 0 R] /Count 2 /MediaBox [0 0 10 10] >>",
            "<< /Type /Page /Parent 2 0 R /Annots 8 0 R >>",
            "<< /Type /Annot /Subtype /Text /Rect [0 0 1 1] >>",
            "<< /Type /Annot /Subtype /Text /Rect [0 0 1 1] >>",
            "<< /Type /Annot /Subtype /Text /Rect [0 0 1 1] >>",
            "<< /Type /Page /Parent 2 0 R /Annots 9 0 R >>",
            "[4 0 R 5 0 R 6 0 R]",
            "8 0 R");
        var reads = new PartSignatures.Reads();
        var form = PartSignatures.Find(document, reads);
        _ = document.Pages[(PdfPageIndex)1];
        var before = document.Reader.Monitor.Checks;

        var found = form.OnPages(document, [0, 1], reads);

        (document.Reader.Monitor.Checks - before).Should().Be(5, "each page, and each annotation of the array both name once");
        found.Widgets.Should().BeEmpty();
        found.WithWidgetsOf(found).Should().BeSameAs(found);
    }

    [Theory]
    [InlineData(10, false)]
    [InlineData(10, true)]
    [InlineData(0, true)]
    public void Each_field_a_widget_climbs_through_checks_the_token(int depth, bool directTop)
    {
        // A field written direct above the chain, or as the widget's own parent, which ISO 32000 forbids, is read for its own
        // entries alone, after the check of the annotation or of the field that names it.
        var top = directTop ? "<< /FT /Tx >>" : null;
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>")
            .WithObject(4, $"<< /Type /Annot /Subtype /Widget /Parent {(depth == 0 ? top : "5 0 R")} /Rect [0 0 1 1] >>");

        for (var field = 0; field < depth; field++)
        {
            builder.WithObject(5 + field, field < depth - 1 ? $"<< /Parent {6 + field} 0 R >>" : top is null ? "<< /FT /Tx >>" : $"<< /Parent {top} >>");
        }

        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
        var reads = new PartSignatures.Reads();
        var form = PartSignatures.Find(document, reads);
        _ = document.Pages[(PdfPageIndex)0];
        var before = document.Reader.Monitor.Checks;

        _ = form.OnPages(document, [0], reads);

        (document.Reader.Monitor.Checks - before).Should().Be(2 + depth, "the page, its annotation and each field above it written as an object of its own");
    }

    [Fact]
    public void A_widget_whose_own_field_type_is_another_has_no_field_above_it_read()
    {
        using var source = new OffsetCountingSource(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>")
            .WithObject(4, "<< /Type /Annot /Subtype /Widget /FT /Tx /Parent 5 0 R /Rect [0 0 1 1] >>")
            .WithObject(5, "<< /FT /Sig /T (S) /V 6 0 R >>")
            .WithObject(6, Signature)
            .BuildClassic(rootNumber: 1));
        using var document = new PdfReader().Open(source, ownsSource: false);
        var reads = new PartSignatures.Reads();

        var found = PartSignatures.Find(document, reads).OnPages(document, [0], reads);

        found.Widgets.Should().BeEmpty();
        document.Reader.Index.TryGet(5, out var entry).Should().BeTrue();
        source.Reads.GetValueOrDefault(entry.Offset - 1).Should().Be(0, "a widget whose own type is another's holds no signature, whatever a field above it says");
    }

    [Fact]
    public void A_value_widgets_of_two_parts_of_one_document_hold_is_read_once()
    {
        // Each page lists 70 annotations, more than the 64 objects the cache keeps, then a widget that holds the value both
        // hold: the parts of one document share what the search of its pages read, so that the value is read once.
        const int Others = 70;
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>")
            .WithObject(9, "<< /Type /Sig /ByteRange 10 0 R /Contents <00> >>")
            .WithObject(10, "[0 10 20 30]");

        for (var page = 0; page < 2; page++)
        {
            var first = 11 + (page * Others);
            builder.WithObject(3 + page, $"<< /Type /Page /Parent 2 0 R /Annots [{string.Join(' ', Enumerable.Range(first, Others).Select(n => $"{n} 0 R"))} {5 + page} 0 R] >>")
                .WithObject(5 + page, $"<< /Type /Annot /Subtype /Widget /FT /Sig /T (W{page}) /V 9 0 R /Rect [0 0 1 1] >>");

            for (var n = first; n < first + Others; n++)
            {
                builder.WithObject(n, "<< /Type /Annot /Subtype /Text /Rect [0 0 1 1] >>");
            }
        }

        using var source = new OffsetCountingSource(builder.BuildClassic(rootNumber: 1));
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64 }).Open(source, ownsSource: false);
        var parts = new[]
        {
            PdfAssemblyPart.FromDocument(document, new PdfAssemblyPartOptions { Pages = [PdfPageRange.Of((PdfPageIndex)0)] }),
            PdfAssemblyPart.FromDocument(document, new PdfAssemblyPartOptions { Pages = [PdfPageRange.Of((PdfPageIndex)1)] }),
        };

        _ = new PdfAssembler().Analyze(parts);

        // A load of an object reads from the byte before the row that places it, as many times as one load does.
        long ReadsOf(int number) => document.Reader.Index.TryGet(number, out var entry) ? source.Reads.GetValueOrDefault(entry.Offset - 1) : -1;
        ReadsOf(10).Should().BePositive("the range is read once");
        ReadsOf(9).Should().Be(ReadsOf(10), "the value is read once, as its range is, whatever the parts");
    }

    [Fact]
    public void A_partial_name_the_search_keeps_is_cut_to_what_a_message_quotes()
    {
        var name = new string('n', 3000);
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R >>",
            Pages,
            "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>",
            "<< /Type /Annot /Subtype /Widget /T 5 0 R /Rect [0 0 1 1] >>",
            $"({name})");
        var reads = new PartSignatures.Reads();

        var direct = reads.Partial(new PdfString(System.Text.Encoding.ASCII.GetBytes(name)));
        var referred = reads.Partial(Annotation(document, 0, 0).GetRaw(PdfName.Get("T"))!);

        // Kept past what a message quotes, so that the quote is cut as the name is, and no further: not whole.
        direct!.Length.Should().BeInRange(PartSignatures.MaxQuotedNameBytes + 1, PartSignatures.MaxQuotedNameBytes + 3);
        referred!.Length.Should().BeInRange(PartSignatures.MaxQuotedNameBytes + 1, PartSignatures.MaxQuotedNameBytes + 3);
    }

    [Fact]
    public void The_copy_of_pages_whose_annotations_were_searched_for_signatures_does_not_spend_the_search_s_budget()
    {
        // Ten annotations, then a font, lie in turn in two object streams of 17 MB each, which the reader cannot keep
        // together: the search for signature widgets decodes each stream again for every other annotation, to the default
        // guard of four times what the first decodings weighed, and the copy decodes them again for the fonts. Each fits the
        // guard; both in one walk would not.
        const int Each = 5;
        var file = new HandWrittenFile(version: "1.5");
        var catalog = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        var tree = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>");
        var annotations = string.Join(' ', Enumerable.Range(100, 2 * Each).Select(number => $"{number} 0 R"));
        var page = file.Object(3, $"<< /Type /Page /Parent 2 0 R /Resources << /Font << /F1 150 0 R /F2 151 0 R >> >> /Contents 4 0 R /Annots [{annotations}] >>");
        var content = file.Object(4, "<< /Length 17 >>\nstream\n/F1 1 Tf /F2 1 Tf\nendstream");
        var even = file.PaddedObjectStream(21, Members(0), 17 * 1024 * 1024);
        var odd = file.PaddedObjectStream(22, Members(1), 17 * 1024 * 1024);
        file.CompressedCrossReferenceStream(
            23,
            152,
            number => number switch
            {
                1 => (1, catalog, 0),
                2 => (1, tree, 0),
                3 => (1, page, 0),
                4 => (1, content, 0),
                21 => (1, even, 0),
                22 => (1, odd, 0),
                >= 150 => (2, 21 + (number % 2), Each),
                >= 100 => (2, 21 + (number % 2), (number - 100) / 2),
                _ => (0, 0, 0),
            },
            "/Root 1 0 R");
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 0 }).Open(file.Bytes);
        var output = new MemoryStream();

        _ = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        extracted.Pages[(PdfPageIndex)0].Dictionary.GetArray(PdfName.Get("Annots"))!.Count.Should().Be(2 * Each);
        var fonts = (PdfDictionary)((PdfDictionary)extracted.Pages[(PdfPageIndex)0].Dictionary.Get(PdfName.Get("Resources"))!).Get(PdfName.Get("Font"))!;
        ((PdfDictionary)fonts.Get(PdfName.Get("F2"))!).GetName(PdfName.Get("BaseFont")).Should().Be(PdfName.Get("Courier"));

        static (int Number, string Body)[] Members(int parity) =>
        [
            .. Enumerable.Range(0, Each).Select(i => (100 + (2 * i) + parity, "<< /Type /Annot /Subtype /Widget /FT /Sig /Rect [0 0 1 1] >>")),
            (150 + parity, "<< /Type /Font /Subtype /Type1 /BaseFont /Courier >>"),
        ];
    }

    [Fact]
    public void Annotations_a_guard_cut_while_they_were_read_refuse_the_copy()
    {
        // Six annotations lie in turn in two object streams of 17 MB each, which the reader cannot keep together: the scan of
        // the page decodes each stream again for every other annotation, past a guard of one pass, which reads the last ones
        // as null. An annotation read as null could have been a signature widget whose value the copy would then carry.
        var file = new HandWrittenFile(version: "1.5");
        var catalog = file.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        var tree = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>");
        var page = file.Object(3, "<< /Type /Page /Parent 2 0 R /Annots [11 0 R 12 0 R 13 0 R 14 0 R 15 0 R 16 0 R] >>");
        var odd = file.PaddedObjectStream(21, [(11, "<< /Subtype /Widget /FT /Sig /T (a) >>"), (13, "<< /Subtype /Widget /FT /Sig /T (c) >>"), (15, "<< /Subtype /Widget /FT /Sig /T (e) >>")], 17 * 1024 * 1024);
        var even = file.PaddedObjectStream(22, [(12, "<< /Subtype /Widget /FT /Sig /T (b) >>"), (14, "<< /Subtype /Widget /FT /Sig /T (d) >>"), (16, "<< /Subtype /Widget /FT /Sig /T (f) >>")], 17 * 1024 * 1024);
        file.CompressedCrossReferenceStream(
            23,
            24,
            number => number switch
            {
                1 => (1, catalog, 0),
                2 => (1, tree, 0),
                3 => (1, page, 0),
                21 => (1, odd, 0),
                22 => (1, even, 0),
                11 or 13 or 15 => (2, 21, (number - 11) / 2),
                12 or 14 or 16 => (2, 22, (number - 12) / 2),
                _ => (0, 0, 0),
            },
            "/Root 1 0 R");
        using var document = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 0, Limits = PdfReaderLimits.Default with { MaxObjectStreamDecodePasses = 1 } })
            .Open(file.Bytes);
        var output = new MemoryStream();

        FluentActions.Invoking(() => document.Pages.Extract(output, [(PdfPageIndex)0])).Should().Throw<PdfLimitExceededException>();
        output.Length.Should().Be(0);
    }
}
