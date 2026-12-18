using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using static AdCodicem.Pdf.Tests.PageInsertTests;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// #1038: <see cref="PdfPageCollection.Insert"/> merges the form fields of the pages inserted into the document's form in
/// place, the document's own fields keeping their numbers and their names.
/// </summary>
public class PageInsertFormTests
{
    private static readonly PdfName AcroForm = PdfName.Get("AcroForm");
    private static readonly PdfName Fields = PdfName.Get("Fields");
    private static readonly PdfName T = PdfName.Get("T");
    private static readonly PdfName V = PdfName.Get("V");
    private static readonly PdfName DA = PdfName.Get("DA");
    private static readonly PdfName DR = PdfName.Get("DR");
    private static readonly PdfName CO = PdfName.Get("CO");
    private static readonly PdfName SigFlags = PdfName.Get("SigFlags");

    [Theory]
    [MemberData(nameof(Modes), MemberType = typeof(PageInsertTests))]
    public void The_fields_of_the_pages_inserted_join_the_documents_form(PdfSaveMode mode)
    {
        using var document = Form("name");
        using var source = Form("city", value: "Lyon");

        document.Pages.Insert((PdfPageIndex)1, source);

        document.Catalog!.GetRaw(AcroForm).Should().BeOfType<PdfReference>().Which.Id.Number.Should().Be(5, "the form is written again under its number");
        document.Changes!.TryGet(4, out _).Should().BeFalse("no join changes the document's field");
        using var saved = Reopen(document, mode);
        Names(saved).Should().Equal("name", "city");
        var widget = (PdfDictionary)saved.Pages[(PdfPageIndex)1].Dictionary.GetArray(PdfName.Annots)![0].Resolve()!;
        widget.GetText(T).Should().Be("city");
        widget.GetText(V).Should().Be("Lyon");
        ((PdfReference)widget.GetRaw(PdfName.Get("P"))!).Id.Should().Be(saved.Pages[(PdfPageIndex)1].Id!.Value);
    }

    [Fact]
    public void A_field_of_the_pages_inserted_that_collides_is_renamed()
    {
        using var document = Form("name");
        using var source = Form("name");

        document.Pages.Insert((PdfPageIndex)1, source);

        var result = document.Save(new MemoryStream(), cancellationToken: TestContext.Current.CancellationToken);
        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.FieldRenamed)
            .Which.Message.Should().Contain("name_2");
        Names(document).Should().Equal("name", "name_2");
    }

    [Fact]
    public void Insertions_of_fields_of_one_name_take_the_next_free_suffix()
    {
        using var document = Form("name");
        using var first = Form("name");
        using var second = Form("name");

        document.Pages.Insert((PdfPageIndex)1, first);
        document.Pages.Insert((PdfPageIndex)2, second);

        using var saved = Reopen(document, PdfSaveMode.Incremental);
        Names(saved).Should().Equal("name", "name_2", "name_3");
    }

    [Fact]
    public void A_field_joined_to_the_documents_parts_it_from_its_widget_and_keeps_its_number()
    {
        using var document = Form("name", value: "Ann");
        using var source = Form("name", value: "Bob");

        document.Pages.Insert((PdfPageIndex)1, source, options: new PdfPageInsertOptions { FieldCollisions = PdfFieldCollisionPolicy.Join });

        using var saved = Reopen(document, PdfSaveMode.Incremental);
        var fields = FormOf(saved).GetArray(Fields)!;
        fields.Should().ContainSingle();
        var field = (PdfDictionary)fields[0].Resolve()!;
        field.GetText(T).Should().Be("name");
        field.GetText(V).Should().Be("Ann", "the document's field keeps its value");
        var kids = field.GetArray(PdfName.Kids)!;
        kids.Should().HaveCount(2);
        ((PdfReference)kids[0]).Id.Number.Should().Be(4, "the document's widget keeps its number, which its page names");
        var widget = (PdfDictionary)saved.GetObject(4);
        widget.ContainsKey(T).Should().BeFalse();
        ((PdfReference)widget.GetRaw(PdfName.Parent)!).Id.Should().Be(((PdfReference)fields[0]).Id);
    }

    [Fact]
    public void A_kid_joined_under_a_group_of_the_documents_rewrites_the_group()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [5 0 R] >>",
            "<< /T (person) /Kids [5 0 R] >>",
            "<< /Type /Annot /Subtype /Widget /FT /Tx /T (name) /Parent 4 0 R /Rect [0 0 10 10] /P 3 0 R >>");
        using var source = Open(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [5 0 R] >>",
            "<< /T (person) /Kids [5 0 R] >>",
            "<< /Type /Annot /Subtype /Widget /FT /Tx /T (name) /Parent 4 0 R /Rect [0 0 10 10] /P 3 0 R >>");

        document.Pages.Insert((PdfPageIndex)1, source, options: new PdfPageInsertOptions { FieldCollisions = PdfFieldCollisionPolicy.Join });

        using var saved = Reopen(document, PdfSaveMode.Incremental);
        Names(saved).Should().Equal("person");
        var group = (PdfDictionary)saved.GetObject(4);
        var name = (PdfDictionary)group.GetArray(PdfName.Kids)!.Should().ContainSingle().Which.Resolve()!;
        name.GetText(T).Should().Be("name");
        name.GetArray(PdfName.Kids)!.Should().HaveCount(2);
        ((PdfReference)name.GetArray(PdfName.Kids)![0]).Id.Number.Should().Be(5);
    }

    [Fact]
    public void A_group_of_the_documents_no_join_reaches_is_not_written_again()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [5 0 R] >>",
            "<< /T (person) /Kids [5 0 R] >>",
            "<< /Type /Annot /Subtype /Widget /FT /Tx /T (name) /Parent 4 0 R /Rect [0 0 10 10] /P 3 0 R >>");
        using var source = Form("person");

        document.Pages.Insert((PdfPageIndex)1, source);

        Names(document).Should().Equal("person", "person_2");
        document.Changes!.TryGet(4, out _).Should().BeFalse();
        document.Changes.TryGet(5, out _).Should().BeFalse();
    }

    [Fact]
    public void A_signature_value_of_a_field_of_the_documents_a_join_rewrites_stays()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] /SigFlags 3 >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [5 0 R] >>",
            "<< /FT /Sig /T (sig) /V 6 0 R /Kids [5 0 R] >>",
            "<< /Type /Annot /Subtype /Widget /Parent 4 0 R /Rect [0 0 10 10] /P 3 0 R >>",
            "<< /Type /Sig /Filter /Adobe.PPKLite /Contents <00> >>");
        using var source = Open(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] /SigFlags 1 >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>",
            "<< /Type /Annot /Subtype /Widget /FT /Sig /T (sig) /Rect [0 0 10 10] /P 3 0 R >>");

        document.Pages.Insert((PdfPageIndex)1, source, options: new PdfPageInsertOptions { FieldCollisions = PdfFieldCollisionPolicy.Join });

        var field = (PdfDictionary)document.GetObject(4);
        field.GetArray(PdfName.Kids)!.Should().HaveCount(2);
        ((PdfReference)field.GetRaw(V)!).Id.Number.Should().Be(6, "the document's own signature stays");
        FormOf(document).GetRaw(SigFlags).Should().BeOfType<PdfInteger>().Which.Value.Should().Be(3, "the document's flags keep their own bits");
    }

    [Fact]
    public void A_collision_the_policy_refuses_leaves_the_document_as_it_was()
    {
        using var document = Form("name");
        using var source = Form("name");

        var insert = () => document.Pages.Insert((PdfPageIndex)1, source, options: new PdfPageInsertOptions { FieldCollisions = PdfFieldCollisionPolicy.Refuse });

        insert.Should().Throw<InvalidOperationException>().WithMessage("*name*refuse*");
        document.Pages.Count.Should().Be(1);
        Names(document).Should().Equal("name");
    }

    [Theory]
    [InlineData(null, "part-2")]
    [InlineData("extra", "extra")]
    public void Nested_only_the_fields_of_the_pages_inserted_go_under_a_group(string? asked, string group)
    {
        using var document = Form("name");
        using var source = Form("name");

        document.Pages.Insert(
            (PdfPageIndex)1,
            source,
            new PdfAssemblyPartOptions { FieldGroupName = asked },
            new PdfPageInsertOptions { FieldCollisions = PdfFieldCollisionPolicy.Nest });

        using var saved = Reopen(document, PdfSaveMode.Incremental);
        Names(saved).Should().Equal("name", group);
        var nested = (PdfDictionary)FormOf(saved).GetArray(Fields)![1].Resolve()!;
        ((PdfDictionary)nested.GetArray(PdfName.Kids)!.Should().ContainSingle().Which.Resolve()!).GetText(T).Should().Be("name");
    }

    [Fact]
    public void A_group_is_named_apart_from_the_documents_fields()
    {
        using var document = Form("part-2");
        using var source = Form("name");

        document.Pages.Insert((PdfPageIndex)1, source, options: new PdfPageInsertOptions { FieldCollisions = PdfFieldCollisionPolicy.Nest });

        var result = document.Save(new MemoryStream(), cancellationToken: TestContext.Current.CancellationToken);
        Names(document).Should().Equal("part-2", "part-2_2");
        result.Report.Entries.Should().Contain(entry => entry.Code == PdfOperationCode.FieldRenamed);
    }

    [Fact]
    public void A_document_without_a_form_takes_the_form_of_the_pages_inserted()
    {
        using var document = Document("A");
        using var source = Form("city");

        document.Pages.Insert((PdfPageIndex)1, source);

        using var saved = Reopen(document, PdfSaveMode.Incremental);
        Names(saved).Should().Equal("city");
    }

    [Fact]
    public void The_documents_form_stays_as_it_is_where_no_field_of_the_pages_inserted_is_kept()
    {
        using var document = Form("name", form: "<< /Fields [4 0 R] /XFA (packet) >>");
        using var source = Open(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [5 0 R] >> >>",
            "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /Type /Page /Parent 2 0 R /Annots [5 0 R] >>",
            "<< /Type /Annot /Subtype /Widget /FT /Tx /T (city) /Rect [0 0 10 10] /P 4 0 R >>");

        document.Pages.Insert((PdfPageIndex)1, source, new PdfAssemblyPartOptions { Pages = [PdfPageRange.Of((PdfPageIndex)0)] });

        var result = document.Save(new MemoryStream(), cancellationToken: TestContext.Current.CancellationToken);
        result.Report.Entries.Should().Contain(entry => entry.Code == PdfOperationCode.FieldRemoved);
        result.Report.Entries.Should().NotContain(entry => entry.Code == PdfOperationCode.XfaRemoved);
        document.Changes!.TryGet(5, out _).Should().BeFalse();
        FormOf(document).GetText(PdfName.Get("XFA")).Should().Be("packet");
    }

    [Fact]
    public void A_form_rebuilt_drops_the_documents_xfa_and_says_so()
    {
        using var document = Form("name", form: "<< /Fields [4 0 R] /XFA (packet) >>");
        using var source = Form("city");

        document.Pages.Insert((PdfPageIndex)1, source);

        var result = document.Save(new MemoryStream(), cancellationToken: TestContext.Current.CancellationToken);
        result.Report.Entries.Should().Contain(entry => entry.Code == PdfOperationCode.XfaRemoved);
        FormOf(document).ContainsKey(PdfName.Get("XFA")).Should().BeFalse();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_catalog_form_that_is_no_dictionary_stays_unless_fields_replace_it(bool fields)
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm 7 >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R >>");
        using var source = fields ? Form("city") : Document("x");

        document.Pages.Insert((PdfPageIndex)1, source);

        var result = document.Save(new MemoryStream(), cancellationToken: TestContext.Current.CancellationToken);

        if (fields)
        {
            result.Report.Entries.Should().Contain(entry => entry.Code == PdfOperationCode.CatalogEntryDropped && entry.Message.Contains("/AcroForm", StringComparison.Ordinal));
            Names(document).Should().Equal("city");
        }
        else
        {
            document.Catalog!.GetRaw(AcroForm).Should().BeOfType<PdfInteger>().Which.Value.Should().Be(7);
        }
    }

    [Fact]
    public void A_font_of_the_pages_inserted_that_collides_is_renamed_in_their_appearance_strings()
    {
        using var document = Form("name", form: "<< /Fields [4 0 R] /DR << /Font << /Helv << /Type /Font /Subtype /Type1 /BaseFont /Helvetica >> >> >> /DA (/Helv 0 Tf 0 g) >>");
        using var source = Form(
            "city",
            form: "<< /Fields [4 0 R] /DR << /Font << /Helv << /Type /Font /Subtype /Type1 /BaseFont /Courier >> >> >> /DA (/Helv 0 Tf 0 g) >>",
            field: "/DA (/Helv 12 Tf 0 g)");

        document.Pages.Insert((PdfPageIndex)1, source);

        using var saved = Reopen(document, PdfSaveMode.FullRewrite);
        var form = FormOf(saved);
        var fonts = form.GetDictionary(DR)!.GetDictionary(PdfName.Font)!;
        fonts.Select(pair => pair.Key.Value).Should().BeEquivalentTo("Helv", "Helv_2");
        form.GetText(DA).Should().Be("/Helv 0 Tf 0 g");
        var city = (PdfDictionary)form.GetArray(Fields)![1].Resolve()!;
        city.GetText(DA).Should().Be("/Helv_2 12 Tf 0 g");
    }

    [Fact]
    public void The_documents_fields_and_calculation_order_stay_as_it_holds_them()
    {
        // Even a page the document's /Fields names, which no field can be, stays where it is: a null names nothing.
        using var document = Form("name", form: "<< /Fields [4 0 R 3 0 R null] /CO [4 0 R] >>");
        using var source = Form("city", form: "<< /Fields [4 0 R] /CO [4 0 R] >>");

        document.Pages.Insert((PdfPageIndex)1, source);

        using var saved = Reopen(document, PdfSaveMode.Incremental);
        Names(saved).Should().Equal("name", string.Empty, "city");
        ((PdfReference)FormOf(saved).GetArray(Fields)![1]).Id.Number.Should().Be(3);
        var order = FormOf(saved).GetArray(CO)!;
        order.Should().HaveCount(2);
        ((PdfReference)order[0]).Id.Number.Should().Be(4);
        ((PdfDictionary)order[1].Resolve()!).GetText(T).Should().Be("city");
    }

    [Fact]
    public void A_calculation_order_names_the_field_a_join_parts()
    {
        using var document = Form("name", form: "<< /Fields [4 0 R] /CO [4 0 R] >>");
        using var source = Form("name");

        document.Pages.Insert((PdfPageIndex)1, source, options: new PdfPageInsertOptions { FieldCollisions = PdfFieldCollisionPolicy.Join });

        var form = FormOf(document);
        ((PdfReference)form.GetArray(CO)![0]).Id.Should().Be(((PdfReference)form.GetArray(Fields)![0]).Id);
        ((PdfReference)form.GetArray(CO)![0]).Id.Number.Should().NotBe(4);
    }

    [Fact]
    public void Appearances_the_pages_inserted_ask_for_are_asked_of_the_document_and_reported()
    {
        using var document = Form("name");
        using var source = Form("city", form: "<< /Fields [4 0 R] /NeedAppearances true >>");

        document.Pages.Insert((PdfPageIndex)1, source);

        var result = document.Save(new MemoryStream(), cancellationToken: TestContext.Current.CancellationToken);
        FormOf(document).GetRaw(PdfName.Get("NeedAppearances")).AsBoolean().Should().BeTrue();
        result.Report.Entries.Should().Contain(entry => entry.Code == PdfOperationCode.NeedAppearancesSet);
    }

    [Fact]
    public void A_document_form_with_no_field_keeps_its_defaults()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [] /DA (/Helv 0 Tf 0 g) /NeedAppearances true >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R >>");
        using var source = Form("city", form: "<< /Fields [4 0 R] /DA (/Cour 0 Tf 0 g) >>");

        document.Pages.Insert((PdfPageIndex)1, source);

        var result = document.Save(new MemoryStream(), cancellationToken: TestContext.Current.CancellationToken);
        var form = FormOf(document);
        form.GetText(DA).Should().Be("/Helv 0 Tf 0 g");
        form.ContainsKey(PdfName.Get("NeedAppearances")).Should().BeFalse("no field of the document asks for it");
        result.Report.Entries.Should().NotContain(entry => entry.Code == PdfOperationCode.NeedAppearancesSet);
        Names(document).Should().Equal("city");
    }

    [Theory]
    [InlineData(PdfSignedPartPolicy.CarryUnsigned)]
    [InlineData(PdfSignedPartPolicy.Refuse)]
    public void A_signed_field_of_the_pages_inserted_follows_the_policy(PdfSignedPartPolicy policy)
    {
        using var document = Form("name");
        using var source = Open(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] /SigFlags 3 >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>",
            "<< /Type /Annot /Subtype /Widget /FT /Sig /T (sig) /V 5 0 R /Rect [0 0 10 10] /P 3 0 R >>",
            "<< /Type /Sig /Filter /Adobe.PPKLite /Contents <00> /ByteRange [0 1 2 3] >>");

        var insert = () => document.Pages.Insert((PdfPageIndex)1, source, options: new PdfPageInsertOptions { SignedParts = policy });

        if (policy == PdfSignedPartPolicy.Refuse)
        {
            insert.Should().Throw<PdfSignatureInvalidationException>();
            document.Pages.Count.Should().Be(1);
            return;
        }

        insert();
        var form = FormOf(document);
        var signature = (PdfDictionary)document.GetObject(((PdfReference)form.GetArray(Fields)![1]).Id);
        signature.GetText(T).Should().Be("sig");
        signature.ContainsKey(V).Should().BeFalse("a copy carries no signature");
        form.GetRaw(SigFlags).Should().BeOfType<PdfInteger>().Which.Value.Should().Be(1, "the document's form had no flags; a signature field now exists");
    }

    /// <summary>
    /// A document of one page whose widget, object 4, is a field named <paramref name="name"/>, its form object 5:
    /// <paramref name="form"/>, or one that lists the field alone.
    /// </summary>
    private static PdfDocument Form(string name, string? value = null, string? form = null, string? field = null) => Open(
        "<< /Type /Catalog /Pages 2 0 R /AcroForm 5 0 R >>",
        "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
        "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>",
        $"<< /Type /Annot /Subtype /Widget /FT /Tx /T ({name}) {(value is null ? string.Empty : $"/V ({value})")} {field} /Rect [0 0 10 10] /P 3 0 R >>",
        form ?? "<< /Fields [4 0 R] >>");

    private static PdfDictionary FormOf(PdfDocument document) =>
        document.Catalog!.GetRaw(AcroForm) is PdfReference reference
            ? (PdfDictionary)document.GetObject(reference.Id)
            : document.Catalog!.GetDictionary(AcroForm)!;

    private static string[] Names(PdfDocument document) =>
    [
        .. FormOf(document).GetArray(Fields)!.Select(entry =>
            ((PdfDictionary)(entry is PdfReference reference ? document.GetObject(reference.Id) : entry)).GetText(T) ?? string.Empty),
    ];
}
