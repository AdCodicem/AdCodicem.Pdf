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
        var inserted = (PdfDictionary)kids[1].Resolve()!;
        ((PdfReference)inserted.GetRaw(PdfName.Parent)!).Id.Should().Be(((PdfReference)fields[0]).Id, "the widget inserted goes under the document's field");
        inserted.ContainsKey(T).Should().BeFalse();
        inserted.ContainsKey(V).Should().BeFalse("it shares the document's value");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_field_of_the_documents_a_join_rewrites_keeps_its_parent_as_it_holds_it(bool direct)
    {
        // Direct, the field's parent is no group: the walk finds the group, which the field written does not take, and the
        // dictionary keeps the signature value it holds; so does one written where no field is.
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [5 0 R] >>",
            "<< /T (person) /Kids [6 0 R] >>",
            "<< /Type /Annot /Subtype /Widget /Parent 6 0 R /Rect [0 0 10 10] /P 3 0 R >>",
            $"<< /FT /Tx /T (name) /Parent {(direct ? "<< /FT /Sig /V 7 0 R >>" : "4 0 R")} /Odd << /FT /Sig /V 7 0 R >> /Kids [5 0 R] >>",
            "<< /Type /Sig /Filter /Adobe.PPKLite /Contents <00> >>");
        using var source = Open(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [5 0 R] >>",
            "<< /T (person) /Kids [6 0 R] >>",
            "<< /Type /Annot /Subtype /Widget /Parent 6 0 R /Rect [0 0 10 10] /P 3 0 R >>",
            "<< /FT /Tx /T (name) /Parent 4 0 R /Kids [5 0 R] >>");

        document.Pages.Insert((PdfPageIndex)1, source, options: new PdfPageInsertOptions { FieldCollisions = PdfFieldCollisionPolicy.Join });

        var field = (PdfDictionary)document.GetObject(6);
        field.GetArray(PdfName.Kids)!.Should().HaveCount(2);
        ((PdfReference)field.GetDictionary(PdfName.Get("Odd"))!.GetRaw(V)!).Id.Number.Should().Be(7);

        if (direct)
        {
            ((PdfReference)field.GetRaw(PdfName.Parent).Should().BeOfType<PdfDictionary>().Which.GetRaw(V)!).Id.Number.Should().Be(7);
        }
        else
        {
            field.GetRaw(PdfName.Parent).Should().BeOfType<PdfReference>().Which.Id.Number.Should().Be(4);
        }

        document.Changes!.TryGet(4, out _).Should().BeFalse();
    }

    [Theory]
    [InlineData(PdfFieldCollisionPolicy.Rename, "city")]
    [InlineData(PdfFieldCollisionPolicy.Refuse, "f100")]
    public void A_document_whose_field_walk_the_guard_cuts_refuses_the_insertion(PdfFieldCollisionPolicy policy, string name)
    {
        using var document = Streamed(alternated: true);
        using var source = Form(name);

        // Refused for the cut, not for what the tree the cut left says: "f100", read first, collides.
        var insert = () => document.Pages.Insert((PdfPageIndex)1, source, options: new PdfPageInsertOptions { FieldCollisions = policy });

        insert.Should().Throw<PdfLimitExceededException>().Which.Code.Should().Be(PdfDiagnosticCode.LimitObjectStreamDecodes);
        document.Pages.Count.Should().Be(1);
    }

    [Fact]
    public void The_documents_fields_no_join_changes_are_read_once()
    {
        using var document = Streamed(alternated: false);
        using var source = Form("city");

        document.Pages.Insert((PdfPageIndex)1, source);

        document.Pages.Count.Should().Be(2);
        FormOf(document).GetArray(Fields)!.Should().HaveCount(401);
    }

    [Fact]
    public void A_field_a_join_changes_whose_read_again_the_guard_cuts_refuses_the_insertion()
    {
        using var document = Streamed(alternated: false);
        using var source = Form("f100");

        var insert = () => document.Pages.Insert((PdfPageIndex)1, source, options: new PdfPageInsertOptions { FieldCollisions = PdfFieldCollisionPolicy.Join });

        insert.Should().Throw<PdfLimitExceededException>().Which.Code.Should().Be(PdfDiagnosticCode.LimitObjectStreamDecodes);
        document.Pages.Count.Should().Be(1);
    }

    [Fact]
    public void A_direct_signature_field_of_the_documents_keeps_its_value()
    {
        using var document = Form("name", form: "<< /Fields [4 0 R << /FT /Sig /T (sig) /V 6 0 R >>] >>");
        using var source = Form("city");

        document.Pages.Insert((PdfPageIndex)1, source);

        var signature = (PdfDictionary)FormOf(document).GetArray(Fields)![1];
        ((PdfReference)signature.GetRaw(V)!).Id.Number.Should().Be(6, "the document's own signature stays");
    }

    [Fact]
    public void A_field_of_the_documents_with_no_widget_takes_the_widget_a_join_gives()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /FT /Tx /T (name) /V (Ann) >>");
        using var source = Form("name", value: "Bob");

        document.Pages.Insert((PdfPageIndex)1, source, options: new PdfPageInsertOptions { FieldCollisions = PdfFieldCollisionPolicy.Join });

        using var saved = Reopen(document, PdfSaveMode.Incremental);
        var field = (PdfDictionary)saved.GetObject(4);
        field.GetText(V).Should().Be("Ann");
        var widget = (PdfDictionary)field.GetArray(PdfName.Kids).Should().ContainSingle().Which.Resolve()!;
        ((PdfReference)widget.GetRaw(PdfName.Parent)!).Id.Number.Should().Be(4);
        ((PdfReference)saved.Pages[(PdfPageIndex)1].Dictionary.GetArray(PdfName.Annots)![0]).Id.Should().Be(((PdfReference)field.GetArray(PdfName.Kids)![0]).Id);
    }

    [Fact]
    public void A_join_with_a_field_of_no_widget_parts_the_documents_field_and_names_it()
    {
        using var document = Form("name", value: "Ann");
        using var source = Open(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            "<< /FT /Tx /T (name) /V (Bob) >>");

        document.Pages.Insert((PdfPageIndex)1, source, options: new PdfPageInsertOptions { FieldCollisions = PdfFieldCollisionPolicy.Join });

        using var saved = Reopen(document, PdfSaveMode.Incremental);
        var entry = (PdfReference)FormOf(saved).GetArray(Fields).Should().ContainSingle().Subject;
        var field = (PdfDictionary)saved.GetObject(entry.Id);
        field.GetText(T).Should().Be("name");
        field.GetText(V).Should().Be("Ann");
        ((PdfReference)field.GetArray(PdfName.Kids).Should().ContainSingle().Subject).Id.Number.Should().Be(4);
        ((PdfReference)((PdfDictionary)saved.GetObject(4)).GetRaw(PdfName.Parent)!).Id.Should().Be(entry.Id);
    }

    [Fact]
    public void A_field_of_the_documents_a_join_rewrites_keeps_its_kids_as_it_holds_them()
    {
        // The widget, listed by /Fields before its field, is no kid the walk enters under it; a direct kid is none either.
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [5 0 R 4 0 R 6 0 R] >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [5 0 R] >>",
            "<< /FT /Tx /T (person) /Kids [5 0 R << /Type /Annot /Subtype /Widget /Rect [0 0 1 1] >>] >>",
            "<< /Type /Annot /Subtype /Widget /Parent 4 0 R /Rect [0 0 10 10] /P 3 0 R >>",
            "<< /FT /Tx /T (other) >>");
        using var source = Form("person");

        document.Pages.Insert((PdfPageIndex)1, source, options: new PdfPageInsertOptions { FieldCollisions = PdfFieldCollisionPolicy.Join });

        var kids = ((PdfDictionary)document.GetObject(4)).GetArray(PdfName.Kids)!;
        kids.Should().HaveCount(3);
        ((PdfReference)kids[0]).Id.Number.Should().Be(5);
        kids[1].Should().BeOfType<PdfDictionary>();
        ((PdfReference)((PdfDictionary)kids[2].Resolve()!).GetRaw(PdfName.Parent)!).Id.Number.Should().Be(4);
        document.Changes!.TryGet(5, out _).Should().BeFalse();
        document.Changes.TryGet(6, out _).Should().BeFalse("no join reaches the field");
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

        var version = document.ChangeVersion;

        var insert = () => document.Pages.Insert((PdfPageIndex)1, source, options: new PdfPageInsertOptions { FieldCollisions = PdfFieldCollisionPolicy.Refuse });

        insert.Should().Throw<InvalidOperationException>().WithMessage("The field “name” of the pages inserted collides with the document's field*refuse*");
        document.ChangeVersion.Should().Be(version);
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
        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.FieldRenamed)
            .Which.Message.Should().Be("The name “part-2” of the group of the fields of the pages inserted is a field's of the document: the group was named “part-2_2”.");
    }

    [Fact]
    public void A_document_without_a_form_takes_the_form_of_the_pages_inserted()
    {
        using var document = Document("A");
        using var source = Form("city");

        document.Pages.Insert((PdfPageIndex)1, source);

        using var saved = Saved(document, PdfSaveMode.Incremental, out var report);
        Names(saved).Should().Equal("city");
        report.Entries.Should().NotContain(entry => entry.Code == PdfOperationCode.CatalogEntryDropped, "the document had no form to replace");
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
            result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.CatalogEntryDropped)
                .Which.Message.Should().Contain("/AcroForm");
            Names(document).Should().Equal("city");
        }
        else
        {
            result.Report.Entries.Should().NotContain(entry => entry.Code == PdfOperationCode.CatalogEntryDropped);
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
        // Even a page or a direct value the document's /Fields names, which no field can be, stays where it is, unreported: a
        // null names nothing.
        using var document = Form("name", form: "<< /Fields [4 0 R 3 0 R null << /T (direct) >>] /CO [4 0 R] >>");
        using var source = Form("city", form: "<< /Fields [4 0 R] /CO [4 0 R] >>");

        document.Pages.Insert((PdfPageIndex)1, source);

        using var saved = Saved(document, PdfSaveMode.Incremental, out var report);
        Names(saved).Should().Equal("name", string.Empty, "direct", "city");
        report.Entries.Should().NotContain(entry => entry.Code == PdfOperationCode.FieldRemoved || entry.Code == PdfOperationCode.FieldTreeRepaired);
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

    [Fact]
    public void A_signature_field_of_the_documents_sets_the_flag_its_form_lacks()
    {
        using var document = Open(
            "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [4 0 R] >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R /Annots [4 0 R] >>",
            "<< /Type /Annot /Subtype /Widget /FT /Sig /T (sig) /Rect [0 0 10 10] /P 3 0 R >>");
        using var source = Form("city");

        document.Pages.Insert((PdfPageIndex)1, source);

        FormOf(document).GetRaw(SigFlags).Should().BeOfType<PdfInteger>().Which.Value.Should().Be(1);
    }

    [Fact]
    public void Pages_inserted_with_no_field_kept_leave_the_documents_form_unread()
    {
        ChecksOfAnInsertion(fields: 64, sourceFields: false).Should().Be(ChecksOfAnInsertion(fields: 1, sourceFields: false));
        ChecksOfAnInsertion(fields: 64, sourceFields: true).Should().BeGreaterThan(ChecksOfAnInsertion(fields: 1, sourceFields: true));
    }

    [Theory]
    [InlineData("catalog")]
    [InlineData("pages")]
    [InlineData("page")]
    [InlineData("stream")]
    public void A_form_whose_number_another_object_holds_is_written_under_one_of_its_own(string holder)
    {
        var builder = new TestPdfBuilder()
            .WithObject(1, $"<< /Type /Catalog /Pages 2 0 R /AcroForm {(holder == "catalog" ? "1 0 R /Fields [4 0 R]" : holder == "pages" ? "2 0 R" : holder == "page" ? "3 0 R" : "5 0 R")} >>")
            .WithObject(2, $"<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] {(holder == "pages" ? "/Fields [4 0 R]" : string.Empty)} >>")
            .WithObject(3, $"<< /Type /Page /Parent 2 0 R /Annots [4 0 R] /Contents 5 0 R {(holder == "page" ? "/Fields [4 0 R]" : string.Empty)} >>")
            .WithObject(4, "<< /Type /Annot /Subtype /Widget /FT /Tx /T (name) /Rect [0 0 10 10] /P 3 0 R >>")
            .Stream(5, holder == "stream" ? "/Fields [4 0 R]" : string.Empty, "0 0 m 10 10 l S");
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1), cancellationToken: TestContext.Current.CancellationToken);
        using var source = Form("city");

        document.Pages.Insert((PdfPageIndex)1, source);

        var form = ((PdfReference)document.Catalog!.GetRaw(AcroForm)!).Id.Number;
        form.Should().NotBe(holder switch { "catalog" => 1, "pages" => 2, "page" => 3, _ => 5 });
        using var saved = Reopen(document, PdfSaveMode.FullRewrite);
        saved.Pages.Count.Should().Be(2);
        saved.Catalog!.GetName(PdfName.Type).Should().Be(PdfName.Get("Catalog"));
        saved.Pages[(PdfPageIndex)0].Dictionary.GetRaw(PdfName.Contents)!.Resolve().Should().BeOfType<PdfStream>();
        Names(saved).Should().Equal("name", "city");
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

    /// <summary>
    /// Gives the checks of the reader's monitor that an insertion makes into a document of <paramref name="fields"/> fields,
    /// the second into it: the first scans its numbers. Each field a walk of the document's form enters is one.
    /// </summary>
    private static long ChecksOfAnInsertion(int fields, bool sourceFields)
    {
        string[] bodies =
        [
            $"<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [{string.Join(' ', Enumerable.Range(4, fields).Select(number => $"{number} 0 R"))}] >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>",
            "<< /Type /Page /Parent 2 0 R >>",
            .. Enumerable.Range(0, fields).Select(field => $"<< /FT /Tx /T (f{field}) >>"),
        ];
        using var document = Open(bodies);
        using var first = Document("x");
        using var source = sourceFields ? Form("city") : Document("y");
        document.Pages.Insert((PdfPageIndex)1, first);

        document.Pages.Insert((PdfPageIndex)2, source);

        return document.Reader.LastOperationChecks;
    }

    /// <summary>
    /// A document of one page whose form lists fields <c>f100</c> to <c>f499</c>, objects 100 to 499 in object streams 10
    /// and 11 of 17 MB decoded each, which the reader cannot keep together, read with a cache of 64 objects and a guard of
    /// one decoding pass. Not <paramref name="alternated"/>, the objects lie by hundreds in turn in 10 and 11 and the form
    /// lists them in order: the scan of the numbers and the walk of the form each decode a stream twice, which spends the
    /// walk's budget, and a field read again after it is cut. <paramref name="alternated"/>, objects 100 to 299 lie in 10,
    /// 300 to 499 in 11, and the form lists them in turn from each: the scan decodes each stream once, the walk of the form
    /// is cut at its fifth field.
    /// </summary>
    private static PdfDocument Streamed(bool alternated)
    {
        const int Decoded = 17 * 1024 * 1024;
        var numbers = Enumerable.Range(100, 400).ToArray();
        var listed = alternated ? Enumerable.Range(100, 200).SelectMany(number => new[] { number, number + 200 }) : numbers;
        var file = new HandWrittenFile(version: "1.5");
        var catalog = file.Object(1, $"<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [{string.Join(' ', listed.Select(number => $"{number} 0 R"))}] >> >>");
        var tree = file.Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>");
        var page = file.Object(3, "<< /Type /Page /Parent 2 0 R >>");
        var first = numbers.Where(number => Stream(number) == 10).ToArray();
        var second = numbers.Where(number => Stream(number) == 11).ToArray();
        var odd = file.PaddedObjectStream(10, [.. first.Select(number => (number, Field(number)))], Decoded);
        var even = file.PaddedObjectStream(11, [.. second.Select(number => (number, Field(number)))], Decoded);
        file.CompressedCrossReferenceStream(
            12,
            500,
            number => number switch
            {
                1 => (1, catalog, 0),
                2 => (1, tree, 0),
                3 => (1, page, 0),
                10 => (1, odd, 0),
                11 => (1, even, 0),
                >= 100 and < 500 => (2, Stream(number), Array.IndexOf(Stream(number) == 10 ? first : second, number)),
                _ => (0, 0, 0),
            },
            "/Root 1 0 R");
        var reader = new PdfReader(new PdfReaderOptions { ObjectCacheCapacity = 64, Limits = PdfReaderLimits.Default with { MaxObjectStreamDecodePasses = 1 } });
        return reader.Open(file.Bytes, cancellationToken: TestContext.Current.CancellationToken);

        int Stream(int number) => (alternated ? number < 300 : (number / 100) % 2 == 1) ? 10 : 11;

        static string Field(int number) => $"<< /FT /Tx /T (f{number}) >>";
    }

    /// <summary>Saves <paramref name="document"/> in <paramref name="mode"/>, its report given, and opens what it wrote.</summary>
    private static PdfDocument Saved(PdfDocument document, PdfSaveMode mode, out PdfOperationReport report)
    {
        using var output = new MemoryStream();
        report = document.Save(output, new PdfSaveOptions { Mode = mode }, cancellationToken: TestContext.Current.CancellationToken).Report;
        return new PdfReader().Open(output.ToArray(), cancellationToken: TestContext.Current.CancellationToken);
    }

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
