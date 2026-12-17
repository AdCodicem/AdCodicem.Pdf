using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06's sixth slice: a document made of parts carries each part's form fields whose widgets lie on the pages copied, under
/// names that collide with no other part's — renamed, nested, joined only when asked, or refused —, its default resources
/// unioned and the default appearances of a renamed font rewritten.
/// </summary>
/// <remarks>
/// Every document built here has two pages (objects 3 and 4), its form as object 5, a font named <c>/Helv</c> in the form's
/// default resources as object 6, and its fields from object 7 on, in the order given; a field whose body names no
/// <c>/Parent</c> is one the form's <c>/Fields</c> lists, and a field given a page is listed in that page's <c>/Annots</c>.
/// </remarks>
public partial class FormMergeTests
{
    private static readonly PdfName AcroForm = PdfName.Get("AcroForm");

    /// <summary>
    /// The longest a merge of a hostile form may take, in the processor time of the thread that runs it, which waiting for a
    /// core does not add to (#342, <see cref="ThreadCpuTime"/>).
    /// </summary>
    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(10);

    /// <summary>
    /// The length of the name fields share in the long-name budget tests: long enough that hashing it once for each field,
    /// rather than once, takes several budgets, where once takes about a tenth of one.
    /// </summary>
    private const int LongName = 4_000_000;

    [Fact]
    public void Two_parts_with_a_field_of_one_name_keep_both_values_the_later_renamed()
    {
        using var first = Form(Text("Nom", "Dupont"));
        using var second = Form(Text("Nom", "Martin"));

        var (merged, result) = Merge(first, second);

        using (merged)
        {
            Values(merged).Should().Equal(("Nom", "Dupont"), ("Nom_2", "Martin"));
            var entry = result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.FieldRenamed).Subject;
            entry.Part.Should().Be(1);
            entry.ObjectId.Should().Be(new PdfObjectId(7, 0));
            entry.Message.Should().Contain("“Nom”").And.Contain("“Nom_2”");
        }
    }

    [Fact]
    public void A_name_that_is_another_plus_a_tail_collides()
    {
        using var first = Form(Text("a", "1"));
        using var second = Form(
            ("<< /T (a) /Kids [8 0 R] >>", -1),
            ("<< /Type /Annot /Subtype /Widget /FT /Tx /T (b) /V (2) /Parent 7 0 R /Rect [0 0 1 1] >>", 0));

        var (merged, _) = Merge(first, second);

        using (merged)
        {
            Values(merged).Should().Equal(("a", "1"), ("a_2.b", "2"));
        }
    }

    [Fact]
    public void Names_that_share_only_a_start_do_not_collide()
    {
        using var first = Form(Text("a", "1"), Text("ab", "2"));
        using var second = Form(Text("a.b", "3"), Text("abc", "4"));

        var (merged, result) = Merge(first, second);

        using (merged)
        {
            Values(merged).Should().Equal(("a", "1"), ("ab", "2"), ("a_2.b", "3"), ("abc", "4"));
            result.Report.Count(PdfOperationCode.FieldRenamed).Should().Be(1, "a field named a.b in one piece collides with a");
        }
    }

    [Fact]
    public void The_suffix_given_collides_with_no_name_of_any_part_and_is_the_same_every_run()
    {
        using var first = Form(Text("Nom", "1"));
        using var second = Form(Text("Nom", "2"), Text("Nom_2", "3"));
        using var third = Form(Text("Nom_3", "4"));

        var (merged, result) = Merge(first, second, third);
        var again = new MemoryStream();
        _ = PageAssemblyWriter.Write([new(first, [0, 1]), new(second, [0, 1]), new(third, [0, 1])], again, null, default);

        using (merged)
        {
            Values(merged).Should().Equal(("Nom", "1"), ("Nom_4", "2"), ("Nom_2", "3"), ("Nom_3", "4"));
            result.Report.Count(PdfOperationCode.FieldRenamed).Should().Be(1);
        }

        Write(first, second, third).Should().Equal(again.ToArray());
    }

    [Fact]
    public void Fields_of_one_name_in_one_part_take_one_new_name()
    {
        using var first = Form(Text("Nom", "1"));
        using var second = Form(Text("Nom", "2"), Text("Nom", "3"));

        var (merged, result) = Merge(first, second);

        using (merged)
        {
            Values(merged).Should().Equal(("Nom", "1"), ("Nom_2", "2"), ("Nom_2", "3"));
            result.Report.Count(PdfOperationCode.FieldRenamed).Should().Be(2);
        }
    }

    [Fact]
    public void Nested_parts_put_their_fields_under_a_field_each()
    {
        using var first = Form(Text("Nom", "1"));
        using var second = Form(Text("Nom", "2"));

        var (merged, result) = Merge(new AssemblySettings { FieldCollision = PdfFieldCollisionPolicy.Nest }, first, second);

        using (merged)
        {
            Values(merged).Should().Equal(("part-1.Nom", "1"), ("part-2.Nom", "2"));
            result.Report.Count(PdfOperationCode.FieldRenamed).Should().Be(0);
            Form(merged).GetArray(PdfName.Get("Fields"))!.Count.Should().Be(2);
        }
    }

    [Fact]
    public void Nested_parts_take_the_names_given_two_equal_ones_told_apart()
    {
        using var first = Form(Text("Nom", "1"));
        using var second = Form(Text("Nom", "2"));
        using var third = Form(Text("Nom", "3"));
        var settings = new AssemblySettings { FieldCollision = PdfFieldCollisionPolicy.Nest, FieldGroupNames = ["Pièce", "Pièce", null] };

        var (merged, result) = Merge(settings, first, second, third);

        using (merged)
        {
            Values(merged).Should().Equal(("Pièce.Nom", "1"), ("Pièce_2.Nom", "2"), ("part-3.Nom", "3"));
            result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.FieldRenamed).Which.Part.Should().Be(1);
        }
    }

    [Fact]
    public void A_nested_part_whose_defaults_differ_gives_them_to_its_group()
    {
        using var first = Form(Text("Nom", "1"));
        using var second = Form("/Q 2", "Courier", Text("Nom", "2"));

        var (merged, _) = Merge(new AssemblySettings { FieldCollision = PdfFieldCollisionPolicy.Nest }, first, second);

        using (merged)
        {
            var group = (PdfDictionary)Form(merged).GetArray(PdfName.Get("Fields"))!.Resolved(1);
            group.GetInteger(PdfName.Get("Q")).Should().Be(2);
            group.GetText(PdfName.Get("DA")).Should().Be("/Helv_2 0 Tf 0 g", "its /Helv, Courier, is renamed");
        }
    }

    [Fact]
    public void A_later_part_with_no_alignment_gives_its_fields_the_default_one()
    {
        using var first = Form("/Q 1", "Helvetica", Text("Nom", "1"));
        using var second = Form(Text("Prenom", "2"), ("<< /Type /Annot /Subtype /Widget /FT /Tx /T (Ville) /Q 2 /Rect [0 0 1 1] /P 3 0 R >>", 0));

        var (merged, _) = Merge(first, second);

        using (merged)
        {
            var fields = Form(merged).GetArray(PdfName.Get("Fields"))!;
            Form(merged).GetInteger(PdfName.Get("Q")).Should().Be(1);
            ((PdfDictionary)fields.Resolved(0)).ContainsKey(PdfName.Get("Q")).Should().BeFalse("the first part's fields inherit the form's");
            ((PdfDictionary)fields.Resolved(1)).GetInteger(PdfName.Get("Q")).Should().Be(0, "no /Q is 0 where the form says 1");
            ((PdfDictionary)fields.Resolved(2)).GetInteger(PdfName.Get("Q")).Should().Be(2, "a field's own stays");
        }
    }

    [Fact]
    public void A_joined_field_parted_from_its_widget_takes_its_field_keys_and_triggers()
    {
        using var first = Form(("<< /Type /Annot /Subtype /Widget /FT /Tx /Ff 4096 /T (Nom) /V (Dupont) /DA (/Helv 9 Tf 0 g) /Rect [0 0 1 1] /P 3 0 R "
            + "/AA << /C << /S /JavaScript /JS (calc) >> /E << /S /JavaScript /JS (enter) >> >> >>", 0));
        using var second = Form(Text("Nom", "Martin"));

        var (merged, _) = Merge(new AssemblySettings { FieldCollision = PdfFieldCollisionPolicy.Join }, first, second);

        using (merged)
        {
            var field = (PdfDictionary)Form(merged).GetArray(PdfName.Get("Fields"))!.Resolved(0);
            field.GetName(PdfName.Get("FT")).Should().Be(PdfName.Get("Tx"));
            field.GetInteger(PdfName.Get("Ff")).Should().Be(4096);
            field.GetText(PdfName.Get("DA")).Should().Be("/Helv 9 Tf 0 g");
            var fieldActions = field.GetDictionary(PdfName.Get("AA"))!;
            fieldActions.Keys.Should().Equal(PdfName.Get("C"));

            var widget = (PdfDictionary)field.GetArray(PdfName.Kids)!.Resolved(0);
            widget.ContainsKey(PdfName.Get("FT")).Should().BeFalse();
            widget.GetDictionary(PdfName.Get("AA"))!.Keys.Should().Equal(PdfName.Get("E"));
        }
    }

    [Fact]
    public void A_later_part_s_field_parted_from_its_widget_takes_its_rewritten_and_pushed_defaults()
    {
        // The second part's /Helv is Courier, renamed, and its form aligns right where the first's does not: its field Nom,
        // parted from its widget when the third part joins it, carries both, as its widget would have.
        using var first = Form(Text("A", "1"));
        using var second = Form(
            "/Q 2",
            "Courier",
            ("<< /Type /Annot /Subtype /Widget /FT /Tx /T (Nom) /V (2) /DA (/Helv 9 Tf 0 g) /Rect [0 0 1 1] /P 3 0 R >>", 0));
        using var third = Form(Text("Nom", "3"));

        var (merged, _) = Merge(new AssemblySettings { FieldCollision = PdfFieldCollisionPolicy.Join }, first, second, third);

        using (merged)
        {
            var field = (PdfDictionary)Form(merged).GetArray(PdfName.Get("Fields"))!.Resolved(1);
            field.GetText(PdfName.Get("T")).Should().Be("Nom");
            field.GetText(PdfName.Get("DA")).Should().Be("/Helv_2 9 Tf 0 g");
            field.GetInteger(PdfName.Get("Q")).Should().Be(2);
            field.GetArray(PdfName.Kids)!.Count.Should().Be(2);
        }
    }

    [Fact]
    public void Joined_fields_share_the_earlier_value_and_hold_both_widgets()
    {
        using var first = Form(Text("Nom", "Dupont"));
        using var second = Form(Text("Nom", "Martin"));

        var (merged, result) = Merge(new AssemblySettings { FieldCollision = PdfFieldCollisionPolicy.Join }, first, second);

        using (merged)
        {
            var fields = Form(merged).GetArray(PdfName.Get("Fields"))!;
            fields.Count.Should().Be(1);
            var field = (PdfDictionary)fields.Resolved(0);
            field.GetText(PdfName.Get("V")).Should().Be("Dupont");
            var kids = field.GetArray(PdfName.Kids)!;
            kids.Count.Should().Be(2, "the field was parted from its widget, which it holds beside the other part's");

            for (var i = 0; i < kids.Count; i++)
            {
                var widget = (PdfDictionary)kids.Resolved(i);
                widget.ContainsKey(PdfName.Get("T")).Should().BeFalse();
                widget.ContainsKey(PdfName.Get("V")).Should().BeFalse();
                ((PdfReference)widget.GetRaw(PdfName.Parent)!).Id.Should().Be(((PdfReference)fields[0]).Id);
            }

            ((PdfReference)merged.Pages[(PdfPageIndex)0].Dictionary.GetArray(PdfName.Annots)![0]).Id.Should().Be(((PdfReference)kids[0]).Id);
            ((PdfReference)merged.Pages[(PdfPageIndex)2].Dictionary.GetArray(PdfName.Annots)![0]).Id.Should().Be(((PdfReference)kids[1]).Id);
            result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.FieldJoined).Which.Part.Should().Be(1);
        }
    }

    [Fact]
    public void Joined_groups_merge_their_kids_by_name()
    {
        using var first = Form(
            ("<< /T (a) /Kids [8 0 R] >>", -1),
            ("<< /FT /Tx /T (b) /V (1) /Parent 7 0 R /Kids [9 0 R] >>", -1),
            ("<< /Type /Annot /Subtype /Widget /Parent 8 0 R /Rect [0 0 1 1] >>", 0));
        using var second = Form(
            ("<< /T (a) /Kids [8 0 R 10 0 R] >>", -1),
            ("<< /FT /Tx /T (b) /V (2) /Parent 7 0 R /Kids [9 0 R] >>", -1),
            ("<< /Type /Annot /Subtype /Widget /Parent 8 0 R /Rect [0 0 1 1] >>", 0),
            ("<< /Type /Annot /Subtype /Widget /FT /Tx /T (c) /V (3) /Parent 7 0 R /Rect [0 0 1 1] >>", 1));

        var (merged, result) = Merge(new AssemblySettings { FieldCollision = PdfFieldCollisionPolicy.Join }, first, second);

        using (merged)
        {
            Values(merged).Should().BeEquivalentTo([("a.b", "1"), ("a.c", "3")]);
            var b = (PdfDictionary)((PdfDictionary)Form(merged).GetArray(PdfName.Get("Fields"))!.Resolved(0)).GetArray(PdfName.Kids)!.Resolved(0);
            b.GetArray(PdfName.Kids)!.Count.Should().Be(2);
            result.Report.Count(PdfOperationCode.FieldJoined).Should().Be(1);
        }
    }

    [Fact]
    public void Joining_two_fields_of_different_types_is_refused()
    {
        using var first = Form(Text("Nom", "1"));
        using var second = Form(("<< /Type /Annot /Subtype /Widget /FT /Btn /T (Nom) /V /Off /Rect [0 0 1 1] /P 3 0 R >>", 0));

        var act = () => Write(new AssemblySettings { FieldCollision = PdfFieldCollisionPolicy.Join }, first, second);

        act.Should().Throw<InvalidOperationException>().WithMessage("*“Nom”*another type*");
    }

    [Fact]
    public void Joining_a_check_box_to_a_radio_button_is_refused()
    {
        using var first = Form(("<< /Type /Annot /Subtype /Widget /FT /Btn /T (Oui) /V /Off /Rect [0 0 1 1] /P 3 0 R >>", 0));
        using var second = Form(("<< /Type /Annot /Subtype /Widget /FT /Btn /Ff 32768 /T (Oui) /V /Off /Rect [0 0 1 1] /P 3 0 R >>", 0));

        var act = () => Write(new AssemblySettings { FieldCollision = PdfFieldCollisionPolicy.Join }, first, second);

        act.Should().Throw<InvalidOperationException>().WithMessage("*another type*");
    }

    [Fact]
    public void Joining_a_group_to_a_field_is_refused()
    {
        using var first = Form(Text("a", "1"));
        using var second = Form(
            ("<< /T (a) /Kids [8 0 R] >>", -1),
            ("<< /Type /Annot /Subtype /Widget /FT /Tx /T (b) /V (2) /Parent 7 0 R /Rect [0 0 1 1] >>", 0));

        var act = () => Write(new AssemblySettings { FieldCollision = PdfFieldCollisionPolicy.Join }, first, second);

        act.Should().Throw<InvalidOperationException>().WithMessage("*group of fields*");
    }

    [Fact]
    public void Joining_names_that_collide_without_being_equal_is_refused()
    {
        using var first = Form(Text("a", "1"));
        using var second = Form(Text("a.b", "2"));

        var act = () => Write(new AssemblySettings { FieldCollision = PdfFieldCollisionPolicy.Join }, first, second);

        act.Should().Throw<InvalidOperationException>().WithMessage("*cannot join*");
    }

    [Fact]
    public void A_collision_under_the_refusing_policy_stops_the_write()
    {
        using var first = Form(Text("Nom", "1"));
        using var second = Form(Text("Nom", "2"));

        var act = () => Write(new AssemblySettings { FieldCollision = PdfFieldCollisionPolicy.Refuse }, first, second);

        act.Should().Throw<InvalidOperationException>().WithMessage("*“Nom” of part 1*refuse*");
    }

    [Fact]
    public void No_collision_under_the_refusing_policy_writes_both_forms()
    {
        using var first = Form(Text("Nom", "1"));
        using var second = Form(Text("Pr\\351nom", "2"));

        var (merged, _) = Merge(new AssemblySettings { FieldCollision = PdfFieldCollisionPolicy.Refuse }, first, second);

        using (merged)
        {
            Values(merged).Should().Equal(("Nom", "1"), ("Prénom", "2"));
        }
    }

    [Fact]
    public void Names_are_compared_as_text_whatever_their_encoding()
    {
        using var first = Form(("<< /Type /Annot /Subtype /Widget /FT /Tx /T <FEFF0050007200E9006E006F006D> /V (1) /Rect [0 0 1 1] /P 3 0 R >>", 0));
        using var second = Form(
            ("<< /Type /Annot /Subtype /Widget /FT /Tx /T <FEFF0050007200650301006E006F006D> /V (2) /Rect [0 0 1 1] /P 3 0 R >>", 0),
            Text("Pr\\351nom", "3"));

        var (merged, result) = Merge(first, second);

        using (merged)
        {
            Values(merged).Should().Equal(("Prénom", "1"), ("Pre\u0301nom", "2"), ("Prénom_2", "3"));
            result.Report.Count(PdfOperationCode.FieldRenamed).Should().Be(1, "PDFDocEncoding and UTF-16BE spell one name alike, a decomposed accent another");
        }
    }

    [Fact]
    public void A_widget_on_a_page_left_out_is_pruned_and_a_field_left_with_none_is_dropped()
    {
        using var document = Form(
            Text("Haut", "1"),
            Text("Bas", "2", page: 1),
            ("<< /FT /Tx /T (Deux) /V (3) /Kids [10 0 R 11 0 R] >>", -1),
            ("<< /Type /Annot /Subtype /Widget /Parent 9 0 R /Rect [0 0 1 1] >>", 0),
            ("<< /Type /Annot /Subtype /Widget /Parent 9 0 R /Rect [0 0 1 1] >>", 1));

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        Values(extracted).Should().Equal(("Haut", "1"), ("Deux", "3"));
        var deux = (PdfDictionary)Form(extracted).GetArray(PdfName.Get("Fields"))!.Resolved(1);
        deux.GetArray(PdfName.Kids)!.Count.Should().Be(1);
        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.FieldRemoved)
            .Which.ObjectId.Should().Be(new PdfObjectId(8, 0));
        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.WidgetRemoved)
            .Which.ObjectId.Should().Be(new PdfObjectId(11, 0));
        result.Report.Count(PdfOperationCode.CatalogEntryDropped).Should().Be(0, "the form is carried");
    }

    [Fact]
    public void A_widget_no_page_lists_follows_the_page_it_names()
    {
        using var document = Form(
            ("<< /Type /Annot /Subtype /Widget /FT /Tx /T (Haut) /V (1) /Rect [0 0 1 1] /P 3 0 R >>", -1),
            ("<< /Type /Annot /Subtype /Widget /FT /Tx /T (Bas) /V (2) /Rect [0 0 1 1] /P 4 0 R >>", -1),
            ("<< /Type /Annot /Subtype /Widget /FT /Tx /T (Nulle) /V (3) /Rect [0 0 1 1] >>", -1),
            ("<< /FT /Tx /T (Cachee) /V (4) >>", -1));

        using var extracted = Extract(document, 0);

        Names(extracted).Should().Equal("Haut", "Nulle");
        Tops(extracted).Should().Equal("Haut", "Nulle", "Cachee");
    }

    [Fact]
    public void A_widget_reaches_its_field_through_its_parent()
    {
        using var document = Form(
            ("<< /FT /Tx /T (Nom) /V (1) /Kids [8 0 R] >>", -1),
            ("<< /Type /Annot /Subtype /Widget /Parent 7 0 R /Rect [0 0 1 1] >>", 0));

        using var extracted = Extract(document, 0, 1);

        var widget = (PdfDictionary)extracted.Pages[(PdfPageIndex)0].Dictionary.GetArray(PdfName.Annots)!.Resolved(0);
        var field = (PdfDictionary)widget.Get(PdfName.Parent)!;
        field.GetText(PdfName.Get("T")).Should().Be("Nom");
        ((PdfReference)field.GetArray(PdfName.Kids)![0]).Id.Should().Be(((PdfReference)extracted.Pages[(PdfPageIndex)0].Dictionary.GetArray(PdfName.Annots)![0]).Id);
    }

    [Fact]
    public void A_field_tree_that_loops_is_walked_once()
    {
        using var document = Form(
            ("<< /T (a) /Kids [8 0 R] >>", -1),
            ("<< /T (b) /Parent 7 0 R /Kids [7 0 R 9 0 R 8 0 R] >>", -1),
            ("<< /Type /Annot /Subtype /Widget /FT /Tx /T (c) /V (1) /Parent 8 0 R /Rect [0 0 1 1] >>", 0));

        using var extracted = Extract(document, 0, 1);

        Values(extracted).Should().Equal(("a.b.c", "1"));
        var b = (PdfDictionary)((PdfDictionary)Form(extracted).GetArray(PdfName.Get("Fields"))!.Resolved(0)).GetArray(PdfName.Kids)!.Resolved(0);
        b.GetArray(PdfName.Kids)!.Count.Should().Be(1, "the kids already entered are no kids of it");
    }

    [Fact]
    public void A_widget_that_is_its_own_parent_is_written_under_the_field_that_lists_it_and_reported()
    {
        using var document = Built(
            "<< /Fields [7 0 R] >>",
            "8 0 R",
            (7, "<< /T (a) /FT /Tx /V (1) /Kids [8 0 R] >>"),
            (8, "<< /Type /Annot /Subtype /Widget /Parent 8 0 R /Rect [0 0 1 1] >>"));
        var output = new MemoryStream();

        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);

        using var extracted = new PdfReader().Open(output.ToArray());
        var widget = (PdfDictionary)extracted.Pages[(PdfPageIndex)0].Dictionary.GetArray(PdfName.Annots)!.Resolved(0);
        ((PdfDictionary)widget.Get(PdfName.Parent)!).GetText(PdfName.Get("T")).Should().Be("a", "a walk up from the widget ends at the field that lists it");
        Values(extracted).Should().Equal(("a", "1"));
        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.FieldTreeRepaired)
            .Which.Message.Should().Be("The form's field tree was repaired: 1 link of it names a field met already, or a parent other than the field that lists it. Each field is written once, under the field that lists it first.");
    }

    [Theory]
    [InlineData("7 0 R", "[8 0 R]", "<< /T (a) /FT /Tx /V (1) /Kids [8 0 R] >>", "<< /Type /Annot /Subtype /Widget /Parent 7 0 R /Rect [0 0 1 1] >>", "<< /T (b) >>", 0)]
    [InlineData("7 0 R", "[8 0 R]", "<< /T (a) /FT /Tx /V (1) /Parent null /Kids [8 0 R] >>", "<< /Type /Annot /Subtype /Widget /Parent 7 0 R /Rect [0 0 1 1] >>", "<< /T (b) >>", 0)]
    [InlineData("7 0 R", "[8 0 R]", "<< /T (a) /FT /Tx /V (1) /Kids [8 0 R] >>", "<< /Type /Annot /Subtype /Widget /Rect [0 0 1 1] >>", "<< /T (b) >>", 1)]
    [InlineData("7 0 R", "[8 0 R]", "<< /T (a) /FT /Tx /V (1) /Kids [8 0 R] >>", "<< /Type /Annot /Subtype /Widget /Parent 9 0 R /Rect [0 0 1 1] >>", "<< /T (b) >>", 1)]
    [InlineData("7 0 R", "[8 0 R]", "<< /T (a) /FT /Tx /V (1) /Kids [8 0 R] >>", "<< /Type /Annot /Subtype /Widget /Parent << /T (x) >> /Rect [0 0 1 1] >>", "<< /T (b) >>", 1)]
    [InlineData("7 0 R", "[8 0 R]", "<< /T (a) /FT /Tx /V (1) /Parent 9 0 R /Kids [8 0 R] >>", "<< /Type /Annot /Subtype /Widget /Parent 7 0 R /Rect [0 0 1 1] >>", "<< /T (b) >>", 1)]
    [InlineData("7 0 R 7 0 R", "[8 0 R]", "<< /T (a) /FT /Tx /V (1) /Kids [8 0 R] >>", "<< /Type /Annot /Subtype /Widget /Parent 7 0 R /Rect [0 0 1 1] >>", "<< /T (b) >>", 1)]
    [InlineData("7 0 R", "[8 0 R]", "<< /T (a) /FT /Tx /V (1) /Kids [8 0 R 8 0 R] >>", "<< /Type /Annot /Subtype /Widget /Parent 7 0 R /Rect [0 0 1 1] >>", "<< /T (b) >>", 1)]
    [InlineData("7 0 R", "[8 0 R]", "<< /T (a) /FT /Tx /V (1) /Kids [8 0 R 7 0 R] >>", "<< /Type /Annot /Subtype /Widget /Parent 7 0 R /Rect [0 0 1 1] >>", "<< /T (b) >>", 1)]
    [InlineData("7 0 R 9 0 R", "[8 0 R]", "<< /T (a) /FT /Tx /V (1) /Kids 6 0 R >>", "<< /Type /Annot /Subtype /Widget /Parent 7 0 R /Rect [0 0 1 1] >>", "<< /T (b) /FT /Tx /Kids 6 0 R >>", 1)]
    [InlineData("7 0 R 9 0 R", "[]", "<< /T (a) /FT /Tx /V (1) /Kids 6 0 R >>", "<< /Type /Annot /Subtype /Widget /FT /Tx /T (c) /Rect [0 0 1 1] >>", "<< /T (b) /FT /Tx /Kids 6 0 R >>", 0)]
    [InlineData("7 0 R 9 0 R", "[8 0 R]", "<< /T (a) /FT /Tx /V (1) /Kids [8 0 R] >>", "<< /Type /Annot /Subtype /Widget /Parent 7 0 R /Rect [0 0 1 1] >>", "<< /T (b) /FT /Tx /Kids [8 0 R] >>", 1)]
    public void Each_link_of_a_field_tree_the_walk_repairs_is_counted(string fields, string six, string seven, string eight, string nine, int repaired)
    {
        // Object 6 is an array of kids fields may share; object 8, the widget on the page copied.
        using var document = Built($"<< /Fields [{fields}] >>", "8 0 R", (6, six), (7, seven), (8, eight), (9, nine));

        var result = document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]);

        var entries = result.Report.Entries.Where(entry => entry.Code == PdfOperationCode.FieldTreeRepaired).ToList();

        if (repaired == 0)
        {
            entries.Should().BeEmpty("a tree whose links all agree is no repair");
        }
        else
        {
            entries.Should().ContainSingle().Which.Message.Should().Contain($": {repaired} link of it names");
        }
    }

    [Fact]
    public void A_topmost_field_whose_parent_the_caller_set_to_null_is_no_repair()
    {
        // A file never carries a key whose value is null, for the parser leaves it out; a caller's edit can.
        using var document = Built(
            "<< /Fields [7 0 R] >>",
            "8 0 R",
            (7, "<< /T (a) /FT /Tx /V (1) /Kids [8 0 R] >>"),
            (8, "<< /Type /Annot /Subtype /Widget /Parent 7 0 R /Rect [0 0 1 1] >>"));
        var field = ((PdfDictionary)document.GetObject(7)).Clone();
        field.Set(PdfName.Parent, PdfNull.Instance);
        document.SetObject(new PdfObjectId(7), field);

        var result = document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]);

        result.Report.Entries.Should().NotContain(entry => entry.Code == PdfOperationCode.FieldTreeRepaired);
    }

    [Fact]
    public void A_page_or_the_catalog_in_the_field_tree_is_no_field()
    {
        using var document = Form(("<< /T (a) /Kids [3 0 R 1 0 R 2 0 R 5 0 R 8 0 R] >>", -1), Text("b", "1") with { Body = "<< /Type /Annot /Subtype /Widget /FT /Tx /T (b) /V (1) /Parent 7 0 R /Rect [0 0 1 1] >>" });

        using var extracted = Extract(document, 0, 1);

        Values(extracted).Should().Equal(("a.b", "1"));
        extracted.Pages.Count.Should().Be(2);
    }

    [Fact]
    public void The_catalog_or_the_form_reached_through_a_chain_is_no_field()
    {
        // The trailer names the catalog, and the catalog the form, each through an object of its own that names it.
        var builder = new TestPdfBuilder()
            .WithObject(1, "2 0 R")
            .WithObject(2, "<< /Type /Catalog /Pages 3 0 R /AcroForm 5 0 R >>")
            .WithObject(3, "<< /Type /Pages /Kids [4 0 R] /Count 1 /MediaBox [0 0 10 10] >>")
            .WithObject(4, "<< /Type /Page /Parent 3 0 R /Annots [8 0 R] >>")
            .WithObject(5, "6 0 R")
            .WithObject(6, "<< /Fields [8 0 R 2 0 R 6 0 R] >>")
            .WithObject(8, "<< /Type /Annot /Subtype /Widget /FT /Tx /T (a) /V (1) /Rect [0 0 1 1] >>");
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));

        var tree = FormFieldTree.Of(document)!;

        tree.Nodes.Should().ContainSingle().Which.Id.Should().Be(new PdfObjectId(8));
    }

    [Fact]
    public void A_page_whose_annotations_name_another_page_leaves_that_page_to_be_read()
    {
        // Pages 4 and 10 are left out: 4's /Annots names page 10 itself, which holds no array; 10's own lists the widget b,
        // which names no page and goes with 10.
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /AcroForm 5 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R 10 0 R] /Count 3 /MediaBox [0 0 10 10] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Annots [8 0 R] >>")
            .WithObject(4, "<< /Type /Page /Parent 2 0 R /Annots 10 0 R >>")
            .WithObject(5, "<< /Fields [8 0 R 9 0 R] >>")
            .WithObject(8, "<< /Type /Annot /Subtype /Widget /FT /Tx /T (a) /V (1) /Rect [0 0 1 1] >>")
            .WithObject(9, "<< /Type /Annot /Subtype /Widget /FT /Tx /T (b) /V (2) /Rect [0 0 1 1] >>")
            .WithObject(10, "<< /Type /Page /Parent 2 0 R /Annots [9 0 R] >>");
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));

        using var extracted = Extract(document, 0);

        Values(extracted).Should().Equal(("a", "1"));
    }

    [Fact]
    public void A_field_left_out_is_not_copied_through_an_action_that_names_it()
    {
        // The button on the page copied resets the field b, whose widget is on the page left out: b goes, and the action
        // names nothing in its place.
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /AcroForm 5 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Annots [8 0 R] >>")
            .WithObject(4, "<< /Type /Page /Parent 2 0 R /Annots [9 0 R] >>")
            .WithObject(5, "<< /Fields [8 0 R 9 0 R] >>")
            .WithObject(8, "<< /Type /Annot /Subtype /Widget /FT /Btn /Ff 65536 /T (Reset) /Rect [0 0 1 1] /P 3 0 R /A << /S /ResetForm /Fields [9 0 R] >> >>")
            .WithObject(9, "<< /Type /Annot /Subtype /Widget /FT /Tx /T (b) /V (2) /Rect [0 0 1 1] /P 4 0 R >>");
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));

        using var extracted = Extract(document, 0);

        var reset = (PdfDictionary)Form(extracted).GetArray(PdfName.Get("Fields"))!.Resolved(0);
        reset.GetText(PdfName.Get("T")).Should().Be("Reset");
        reset.GetDictionary(PdfName.Get("A"))!.GetArray(PdfName.Get("Fields"))!.Should().AllSatisfy(entry => entry.Resolve().Should().BeOfType<PdfNull>());
    }

    [Theory]
    [InlineData("<< /T (x) >>", "1 entry of the form's field tree is a direct value")]
    [InlineData("<< /T (x) >> << /T (y) >>", "2 entries of the form's field tree are direct values")]
    public void Direct_values_in_the_field_tree_are_reported(string direct, string message)
    {
        using var document = Form(($"<< /T (a) /Kids [{direct} 8 0 R null] >>", -1), ("<< /Type /Annot /Subtype /Widget /FT /Tx /T (b) /Parent 7 0 R /Rect [0 0 1 1] >>", 0));

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);

        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.FieldRemoved)
            .Which.Message.Should().StartWith(message);
    }

    [Fact]
    public void A_part_whose_helv_is_another_font_has_it_renamed_and_its_appearances_rewritten()
    {
        using var first = Form(Text("Nom", "1"));
        using var second = Form(
            string.Empty,
            "Courier",
            ("<< /Type /Annot /Subtype /Widget /FT /Tx /T (Pr\\351nom) /V (2) /DA (/Helv 9 Tf 0 g) /Rect [0 0 1 1] /P 3 0 R >>", 0),
            Text("Ville", "3"));

        var (merged, _) = Merge(first, second);

        using (merged)
        {
            var form = Form(merged);
            var fonts = form.GetDictionary(PdfName.Get("DR"))!.GetDictionary(PdfName.Font)!;
            fonts.GetDictionary(PdfName.Get("Helv"))!.GetName(PdfName.Get("BaseFont"))!.Value.Should().Be("Helvetica");
            fonts.GetDictionary(PdfName.Get("Helv_2"))!.GetName(PdfName.Get("BaseFont"))!.Value.Should().Be("Courier");
            form.GetText(PdfName.Get("DA")).Should().Be("/Helv 0 Tf 0 g", "the form's default is the first part's");
            var fields = form.GetArray(PdfName.Get("Fields"))!;
            ((PdfDictionary)fields.Resolved(0)).ContainsKey(PdfName.Get("DA")).Should().BeFalse("the first part's fields inherit the form's");
            ((PdfDictionary)fields.Resolved(1)).GetText(PdfName.Get("DA")).Should().Be("/Helv_2 9 Tf 0 g");
            ((PdfDictionary)fields.Resolved(2)).GetText(PdfName.Get("DA")).Should().Be("/Helv_2 0 Tf 0 g", "the part's own default goes down to its field");
        }
    }

    [Fact]
    public void Equal_default_fonts_are_shared()
    {
        using var first = Form(Text("Nom", "1"));
        using var second = Form(Text("Pr\\351nom", "2"));

        var (merged, _) = Merge(first, second);

        using (merged)
        {
            var form = Form(merged);
            form.GetDictionary(PdfName.Get("DR"))!.GetDictionary(PdfName.Font)!.Count.Should().Be(1);
            ((PdfDictionary)form.GetArray(PdfName.Get("Fields"))!.Resolved(1)).ContainsKey(PdfName.Get("DA")).Should().BeFalse();
        }
    }

    [Fact]
    public void A_resource_of_the_form_as_deep_as_its_part_holds_it_is_written_each_category_an_object_of_its_own()
    {
        // The font's value nests 127 dictionaries inside the font category, as deep as the reader follows: written inside the
        // form's /DR inside the form, it would pass the bound.
        var deep = string.Concat(Enumerable.Repeat("<< /A ", 127)) + "1" + string.Concat(Enumerable.Repeat(" >>", 127));
        using var first = Built(
            "<< /Fields [7 0 R] /DR 8 0 R >>",
            "7 0 R",
            (7, "<< /Type /Annot /Subtype /Widget /FT /Tx /T (A) /Rect [0 0 1 1] >>"),
            (8, "<< /Font 9 0 R /ProcSet [/PDF] /Version 1 >>"),
            (9, $"<< /F1 {deep} >>"));
        using var second = Form(Text("Nom", "1"));

        using var extracted = Extract(first, 0);
        var (merged, _) = Merge(first, second);

        using (merged)
        {
            foreach (var document in (PdfDocument[])[extracted, merged])
            {
                var resources = Form(document).GetDictionary(PdfName.Get("DR"))!;
                resources.GetRaw(PdfName.Font).Should().BeOfType<PdfReference>();
                resources.GetRaw(PdfName.Get("ProcSet")).Should().BeOfType<PdfReference>();
                resources.GetRaw(PdfName.Get("Version")).Should().BeOfType<PdfInteger>();
                resources.GetDictionary(PdfName.Font)!.GetDictionary(PdfName.Get("F1")).Should().NotBeNull();
            }

            Form(merged).GetDictionary(PdfName.Get("DR"))!.GetDictionary(PdfName.Font)!.ContainsKey(PdfName.Get("Helv")).Should().BeTrue();
        }
    }

    [Fact]
    public void Need_appearances_set_by_one_part_is_reported_for_it()
    {
        using var first = Form(Text("Nom", "1"));
        using var second = Form("/NeedAppearances true", "Helvetica", Text("Pr\\351nom", "2"));

        var (merged, result) = Merge(first, second);

        using (merged)
        {
            Form(merged).GetRaw(PdfName.Get("NeedAppearances")).AsBoolean().Should().BeTrue();
            result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.NeedAppearancesSet).Which.Part.Should().Be(1);
        }
    }

    [Fact]
    public void Need_appearances_of_one_document_extracted_is_kept_unreported()
    {
        using var document = Form("/NeedAppearances true", "Helvetica", Text("Nom", "1"));

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        Form(extracted).GetRaw(PdfName.Get("NeedAppearances")).AsBoolean().Should().BeTrue();
        result.Report.Count(PdfOperationCode.NeedAppearancesSet).Should().Be(0);
    }

    [Fact]
    public void Signature_flags_say_only_that_signature_fields_exist()
    {
        using var document = Form("/SigFlags 3", "Helvetica", ("<< /Type /Annot /Subtype /Widget /FT /Sig /T (Signature1) /Rect [0 0 1 1] /P 3 0 R >>", 0));
        using var unsigned = Form("/SigFlags 3", "Helvetica", Text("Nom", "1"));

        using var extracted = Extract(document, 0);
        using var without = Extract(unsigned, 0);

        Form(extracted).GetInteger(PdfName.Get("SigFlags")).Should().Be(1, "AppendOnly would ask a reader to validate a signature that covers nothing");
        Form(without).ContainsKey(PdfName.Get("SigFlags")).Should().BeFalse();
    }

    [Fact]
    public void Calculation_orders_are_concatenated_without_the_fields_left_out()
    {
        using var first = Form("/CO [8 0 R 7 0 R (x) 99 0 R 3 0 R]", "Helvetica", Text("A", "1"), Text("B", "2"));
        using var second = Form("/CO [7 0 R 8 0 R]", "Helvetica", Text("C", "3"), Text("D", "4", page: 1));

        var output = new MemoryStream();
        _ = PageAssemblyWriter.Write([new(first, [0, 1]), new(second, [0])], output, null, default);
        using var merged = new PdfReader().Open(output.ToArray());

        var order = Form(merged).GetArray(PdfName.Get("CO"))!;
        order.Select(entry => ((PdfDictionary)entry.Resolve()).GetText(PdfName.Get("T"))).Should().Equal("B", "A", "C");
    }

    [Fact]
    public void An_xfa_form_is_removed_and_reported_its_fields_kept()
    {
        using var hybrid = Form("/XFA 9 0 R", "Helvetica", Text("Nom", "1"), Text("Dummy", "x", page: -1));

        var output = new MemoryStream();
        var result = hybrid.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        Form(extracted).ContainsKey(PdfName.Get("XFA")).Should().BeFalse();
        Names(extracted).Should().Contain("Nom");
        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.XfaRemoved).Which.Message.Should().Contain("fields are kept");
    }

    [Fact]
    public void A_dynamic_xfa_form_is_reported_as_its_placeholder_pages()
    {
        using var dynamic = Form("/XFA 9 0 R", "Helvetica", "/NeedsRendering true", Text("Nom", "1"));

        var output = new MemoryStream();
        var result = dynamic.Pages.Extract(output, [(PdfPageIndex)0]);

        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.XfaRemoved).Which.Message.Should().Contain("placeholder");
    }

    [Fact]
    public void The_first_part_gives_the_keys_the_merge_does_not_know_and_another_part_reports_its()
    {
        using var first = Form("/Custom (one)", "Helvetica", Text("Nom", "1"));
        using var second = Form("/Custom (two)", "Helvetica", Text("Pr\\351nom", "2"));

        var (merged, result) = Merge(first, second);

        using (merged)
        {
            Form(merged).GetText(PdfName.Get("Custom")).Should().Be("one");
            result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.CatalogEntryDropped && entry.Message.Contains("/Custom"))
                .Which.Part.Should().Be(1);
        }
    }

    [Fact]
    public void A_part_none_of_whose_fields_is_kept_gives_no_form()
    {
        using var document = Form(Text("Bas", "1", page: 1));

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);
        using var extracted = new PdfReader().Open(output.ToArray());

        extracted.Catalog!.ContainsKey(AcroForm).Should().BeFalse();
        result.Report.Count(PdfOperationCode.FieldRemoved).Should().Be(1);
    }

    [Fact]
    public void A_document_with_no_form_gives_none()
    {
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>");
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
        using var extracted = Extract(document, 0);

        extracted.Catalog!.ContainsKey(AcroForm).Should().BeFalse();
    }

    [Fact]
    public void A_field_tree_as_deep_as_the_objects_allow_ends_inside_its_budget()
    {
        const int Depth = 20_000;
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /AcroForm 5 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>")
            .WithObject(3, $"<< /Type /Page /Parent 2 0 R /Annots [{7 + Depth} 0 R] >>")
            .WithObject(5, "<< /Fields [7 0 R] >>");

        for (var i = 0; i < Depth; i++)
        {
            builder.WithObject(7 + i, $"<< /T (f{i}) /Kids [{8 + i} 0 R] >>");
        }

        builder.WithObject(7 + Depth, "<< /Type /Annot /Subtype /Widget /FT /Tx /T (leaf) /Rect [0 0 1 1] >>");
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));

        var started = ThreadCpuTime.Used;
        using var extracted = Extract(document, 0);

        (ThreadCpuTime.Used - started).Should().BeLessThan(Budget);
        FormFieldTree.Of(extracted)!.Nodes.Should().HaveCount(Depth + 1);
    }

    [Fact]
    public void A_name_quoted_from_a_deep_tree_starts_with_an_ellipsis()
    {
        const int Depth = FormFieldTree.QuotedLevels + 5;
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /AcroForm 5 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
            .WithObject(4, $"<< /Type /Page /Parent 2 0 R /Annots [{7 + Depth} 0 R] >>")
            .WithObject(5, "<< /Fields [7 0 R 6 0 R] >>")
            .WithObject(6, "<< /T (kept) >>");

        for (var i = 0; i < Depth; i++)
        {
            builder.WithObject(7 + i, $"<< /T (f{i}) /Kids [{8 + i} 0 R] >>");
        }

        builder.WithObject(7 + Depth, "<< /Type /Annot /Subtype /Widget /FT /Tx /T (leaf) /Rect [0 0 1 1] >>");
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));

        var result = document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]);

        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.FieldRemoved)
            .Which.Message.Should().Be("The field “f0” had no widget on a page copied: it was left out, with its value.");
        var tree = FormFieldTree.Of(document)!;
        tree.FullName(tree.Nodes.FindIndex(node => node.Name == "leaf")).Should().StartWith("….f6.");
    }

    [Fact]
    public void Names_of_one_first_piece_collide_when_one_holds_a_period()
    {
        using var first = Form(Text("a.b", "1"));
        using var second = Form(Text("a.c", "2"));

        var (merged, _) = Merge(first, second);

        using (merged)
        {
            Values(merged).Should().Equal(("a.b", "1"), ("a_2.c", "2"));
        }
    }

    [Fact]
    public void A_long_name_of_many_periods_is_compared_inside_its_budget()
    {
        var name = string.Join('.', Enumerable.Repeat("a", 100_000));
        using var first = Form(Text(name, "1"));
        using var second = Form(Text(name, "2"));

        var started = ThreadCpuTime.Used;
        var (merged, result) = Merge(first, second);

        using (merged)
        {
            (ThreadCpuTime.Used - started).Should().BeLessThan(Budget);
            Values(merged).Should().Equal((name, "1"), (string.Concat("a_2", name.AsSpan(1)), "2"));
            var message = result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.FieldRenamed).Subject.Message;
            message.Length.Should().BeLessThan(2 * (FormFieldTree.QuotedCharacters + 100), "a name quoted keeps its end alone");
            message.Should().Contain("“…");
        }
    }

    [Fact]
    public void A_long_name_a_removal_quotes_keeps_its_end()
    {
        var name = new string('x', 1_000) + "end";
        using var document = Form(
            ($"<< /T ({name}) /FT /Tx /Kids [8 0 R 9 0 R] >>", -1),
            ("<< /Type /Annot /Subtype /Widget /Parent 7 0 R /Rect [0 0 1 1] /P 3 0 R >>", 0),
            ("<< /Type /Annot /Subtype /Widget /Parent 7 0 R /Rect [0 0 1 1] /P 4 0 R >>", 1));

        var result = document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]);

        var message = result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.WidgetRemoved).Subject.Message;
        message.Should().Contain($"“…{name[^FormFieldTree.QuotedCharacters..]}”");
    }

    [Fact]
    public void A_kids_array_fields_share_is_entered_under_the_first_the_others_left_out()
    {
        using var document = Built(
            "<< /Fields [7 0 R 8 0 R] >>",
            "9 0 R",
            (6, "[9 0 R]"),
            (7, "<< /T (a) /FT /Tx /V (1) /Kids 6 0 R >>"),
            (8, "<< /T (b) /FT /Tx /V (2) /Kids 6 0 R >>"),
            (9, "<< /Type /Annot /Subtype /Widget /Parent 7 0 R /Rect [0 0 1 1] >>"));

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);

        using var extracted = new PdfReader().Open(output.ToArray());
        Values(extracted).Should().Equal(("a", "1"));
        Tops(extracted).Should().Equal("a");
        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.FieldRemoved).Which.Message.Should().Contain("“b”");
    }

    [Fact]
    public void A_field_whose_kids_array_is_empty_is_a_field_with_no_widget_and_is_kept()
    {
        using var document = Form(("<< /T (a) /FT /Tx /V (1) /Kids [] >>", -1), Text("b", "2"));

        using var extracted = Extract(document, 0);

        Tops(extracted).Should().Equal("a", "b");
    }

    [Fact]
    public void Fields_that_share_one_kids_array_naming_them_all_are_walked_inside_their_budget()
    {
        const int Count = 20_000;
        var kids = new StringBuilder("[");

        for (var i = 0; i < Count; i++)
        {
            kids.Append(7 + i).Append(" 0 R ");
        }

        var objects = new List<(int, string)> { (6, kids.Append(']').ToString()) };

        for (var i = 0; i < Count; i++)
        {
            objects.Add((7 + i, $"<< /T (f{i}) /Kids 6 0 R >>"));
        }

        using var document = Built("<< /Fields [7 0 R] >>", string.Empty, [.. objects]);

        var started = ThreadCpuTime.Used;
        var tree = FormFieldTree.Of(document)!;
        var result = document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]);

        (ThreadCpuTime.Used - started).Should().BeLessThan(Budget);
        tree.Nodes.Should().HaveCount(Count);
        tree.Nodes[0].Kids.Should().HaveCount(Count - 1);
        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.FieldRemoved);
    }

    [Theory]
    [InlineData("shared")]
    [InlineData("through a chain")]
    [InlineData("listed again")]
    [InlineData("held listed again")]
    public void Pages_that_lead_to_one_annotations_array_are_read_inside_their_budget(string how)
    {
        // The page copied lists the widget itself; every page left out leads to one array that lists it again and again: a
        // page each naming the array, a page each naming an object of its own that names it, or one page with the array in
        // it that the tree lists again and again, an object of its own or written in the one node the tree lists again —
        // the file holding objects enough for the list to keep each listing.
        const int Count = 30_000;
        const int Entries = 200_000;
        var annotations = new StringBuilder("[");
        var pages = new StringBuilder("[3 0 R ");
        var again = how is "listed again" or "held listed again";

        for (var i = 0; i < Entries; i++)
        {
            annotations.Append("8 0 R ");
        }

        var array = annotations.Append(']').ToString();

        for (var i = 0; i < Count; i++)
        {
            pages.Append(again ? 10 : 10 + i).Append(" 0 R ");
        }

        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /AcroForm 5 0 R >>")
            .WithObject(2, $"<< /Type /Pages /Kids {pages.Append(']')} /Count {Count + 1} /MediaBox [0 0 10 10] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Annots [8 0 R] >>")
            .WithObject(5, "<< /Fields [8 0 R] >>")
            .WithObject(6, array)
            .WithObject(8, "<< /Type /Annot /Subtype /Widget /FT /Tx /T (a) /V (1) /Rect [0 0 1 1] >>")
            .WithObject(10, how switch
            {
                "listed again" => $"<< /Type /Page /Parent 2 0 R /Annots {array} >>",
                "held listed again" => $"<< /Type /Pages /Parent 2 0 R /Kids [<< /Type /Page /Parent 10 0 R /Annots {array} >>] /Count 1 >>",
                "shared" => "<< /Type /Page /Parent 2 0 R /Annots 6 0 R >>",
                _ => "<< /Type /Page /Parent 2 0 R /Annots 100000 0 R >>",
            });

        for (var i = 0; i < Count; i++)
        {
            if (!again && i > 0)
            {
                builder.WithObject(10 + i, $"<< /Type /Page /Parent 2 0 R /Annots {(how == "shared" ? "6" : 100_000 + i)} 0 R >>");
            }

            builder.WithObject(100_000 + i, how == "through a chain" ? "6 0 R" : "1");
        }

        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));

        var started = ThreadCpuTime.Used;
        using var extracted = Extract(document, 0);

        (ThreadCpuTime.Used - started).Should().BeLessThan(Budget);
        Values(extracted).Should().Equal(("a", "1"));
        document.Pages.Count.Should().Be(Count + 1);
    }

    [Fact]
    public void Pages_written_in_their_node_s_array_are_each_read_for_their_widgets()
    {
        // Two pages with no object of their own: the second, left out, still takes its widget out.
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /AcroForm 5 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [<< /Type /Page /Parent 2 0 R /Annots [8 0 R] >> << /Type /Page /Parent 2 0 R /Annots [9 0 R] >>] /Count 2 /MediaBox [0 0 10 10] >>")
            .WithObject(5, "<< /Fields [8 0 R 9 0 R] >>")
            .WithObject(8, "<< /Type /Annot /Subtype /Widget /FT /Tx /T (a) /V (1) /Rect [0 0 1 1] >>")
            .WithObject(9, "<< /Type /Annot /Subtype /Widget /FT /Tx /T (b) /V (2) /Rect [0 0 1 1] >>");
        using var document = new PdfReader().Open(builder.BuildClassic(rootNumber: 1));

        using var first = Extract(document, 0);
        using var second = Extract(document, 1);

        Values(first).Should().Equal(("a", "1"));
        Values(second).Should().Equal(("b", "2"));
    }

    [Fact]
    public void Fields_whose_names_lead_through_chains_to_one_string_are_renamed_inside_their_budget()
    {
        // Every field names its /T through an object of its own that names the one object holding it: the long name is
        // decoded, compared and written once.
        const int Count = 10_000;
        var fields = new StringBuilder();
        var objects = new List<(int, string)> { (6, $"({new string('n', LongName)})") };

        for (var i = 0; i < Count; i++)
        {
            fields.Append(7 + i).Append(" 0 R ");
            objects.Add((7 + i, $"<< /Type /Annot /Subtype /Widget /FT /Tx /T {100_000 + i} 0 R /Rect [0 0 1 1] >>"));
            objects.Add((100_000 + i, "6 0 R"));
        }

        using var first = Built("<< /Fields [7 0 R] >>", "7 0 R", (6, $"({new string('n', LongName)})"), (7, "<< /Type /Annot /Subtype /Widget /FT /Tx /T 6 0 R /Rect [0 0 1 1] >>"));
        using var second = Built($"<< /Fields [{fields}] >>", fields.ToString(), [.. objects]);

        var started = ThreadCpuTime.Used;
        var output = new MemoryStream();
        var result = PageAssemblyWriter.Write(Parts([first, second]), output, null, default, AssemblySettings.Default);

        (ThreadCpuTime.Used - started).Should().BeLessThan(Budget);
        result.Report.Count(PdfOperationCode.FieldRenamed).Should().Be(Count);
        output.Length.Should().BeLessThan((2 * LongName) + 2_000_000, "the name renamed is written once, as an object every field names");
    }

    [Fact]
    public void Fields_whose_kids_lead_through_chains_to_one_array_naming_them_all_are_walked_inside_their_budget()
    {
        const int Count = 20_000;
        var kids = new StringBuilder("[");

        for (var i = 0; i < Count; i++)
        {
            kids.Append(7 + i).Append(" 0 R ");
        }

        var objects = new List<(int, string)> { (6, kids.Append(']').ToString()) };

        for (var i = 0; i < Count; i++)
        {
            objects.Add((7 + i, $"<< /T (f{i}) /Kids {100_000 + i} 0 R >>"));
            objects.Add((100_000 + i, "6 0 R"));
        }

        using var document = Built("<< /Fields [7 0 R] >>", string.Empty, [.. objects]);

        var started = ThreadCpuTime.Used;
        var tree = FormFieldTree.Of(document)!;

        (ThreadCpuTime.Used - started).Should().BeLessThan(Budget);
        tree.Nodes.Should().HaveCount(Count);
        tree.Nodes[0].Kids.Should().HaveCount(Count - 1);
    }

    [Fact]
    public void A_field_merged_with_its_widget_on_a_page_copied_is_kept_its_kids_on_pages_left_out_pruned()
    {
        using var document = Form(
            ("<< /Type /Annot /Subtype /Widget /FT /Tx /T (a) /V (1) /Rect [0 0 1 1] /Kids [8 0 R] >>", 0),
            ("<< /Type /Annot /Subtype /Widget /Parent 7 0 R /Rect [0 0 1 1] >>", 1));

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);

        using var extracted = new PdfReader().Open(output.ToArray());
        Tops(extracted).Should().Equal("a");
        extracted.Pages[(PdfPageIndex)0].Dictionary.GetArray(PdfName.Annots)!.Resolved(0).Should().BeOfType<PdfDictionary>();
        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.WidgetRemoved);
        result.Report.Entries.Should().NotContain(entry => entry.Code == PdfOperationCode.FieldRemoved);
    }

    [Fact]
    public void A_widget_on_pages_copied_and_left_out_that_share_its_annotations_is_kept_whichever_comes_first()
    {
        var bytes = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /AcroForm 5 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Annots 6 0 R >>")
            .WithObject(4, "<< /Type /Page /Parent 2 0 R /Annots 6 0 R >>")
            .WithObject(5, "<< /Fields [7 0 R] >>")
            .WithObject(6, "[7 0 R]")
            .WithObject(7, "<< /Type /Annot /Subtype /Widget /FT /Tx /T (a) /V (1) /Rect [0 0 1 1] >>")
            .BuildClassic(rootNumber: 1);
        using var document = new PdfReader().Open(bytes);

        using var first = Extract(document, 0);
        using var second = Extract(document, 1);

        Values(first).Should().Equal(("a", "1"));
        Values(second).Should().Equal(("a", "1"));
    }

    [Fact]
    public void Fields_that_share_one_name_renamed_name_one_object_written_once()
    {
        using var first = Form(Text("Nom", "1"));
        using var second = Built(
            "<< /Fields [7 0 R 8 0 R] >>",
            "7 0 R 8 0 R",
            (6, "(Nom)"),
            (7, "<< /Type /Annot /Subtype /Widget /FT /Tx /T 6 0 R /V (2) /Rect [0 0 1 1] >>"),
            (8, "<< /Type /Annot /Subtype /Widget /FT /Tx /T 6 0 R /V (3) /Rect [0 0 1 1] >>"));

        var (merged, result) = Merge(first, second);

        using (merged)
        {
            Values(merged).Should().Equal(("Nom", "1"), ("Nom_2", "2"), ("Nom_2", "3"));
            var fields = Form(merged).GetArray(PdfName.Get("Fields"))!;
            var names = Raw(fields, "T", 1, 2);
            names.Should().AllBeOfType<PdfReference>();
            ((PdfReference)names[0]!).Id.Should().Be(((PdfReference)names[1]!).Id);
            result.Report.Count(PdfOperationCode.FieldRenamed).Should().Be(2);
        }
    }

    [Fact]
    public void Fields_that_share_one_default_appearance_rewritten_name_one_object_written_once()
    {
        using var first = Form(Text("Nom", "1"));
        using var second = Built(
            "<< /Fields [7 0 R 8 0 R] /DR << /Font << /Helv 6 0 R >> >> /DA (/Helv 0 Tf 0 g) >>",
            "7 0 R 8 0 R",
            (6, "<< /Type /Font /Subtype /Type1 /BaseFont /Courier >>"),
            (7, "<< /Type /Annot /Subtype /Widget /FT /Tx /T (A) /DA 9 0 R /Rect [0 0 1 1] >>"),
            (8, "<< /Type /Annot /Subtype /Widget /FT /Tx /T (B) /DA 9 0 R /Rect [0 0 1 1] >>"),
            (9, "(/Helv 9 Tf 0 g)"));

        var (merged, _) = Merge(first, second);

        using (merged)
        {
            var fields = Form(merged).GetArray(PdfName.Get("Fields"))!;
            var appearances = Raw(fields, "DA", 1, 2);
            appearances.Should().AllBeOfType<PdfReference>();
            ((PdfReference)appearances[0]!).Id.Should().Be(((PdfReference)appearances[1]!).Id);
            ((PdfDictionary)fields.Resolved(1)).GetText(PdfName.Get("DA")).Should().Be("/Helv_2 9 Tf 0 g");
        }
    }

    [Fact]
    public void A_long_default_appearance_pushed_down_is_one_object_its_fields_name()
    {
        const string Appearance = "/Helv 0 Tf 0.25 0.5 0.75 rg 0.25 0.5 0.75 RG 1 w 0 Tc 0 Tw 100 Tz 0 TL 0 Ts 0 Tr";
        using var first = Form(Text("Nom", "1"));
        using var second = Built(
            $"<< /Fields [7 0 R 8 0 R] /DR << /Font << /Helv 6 0 R >> >> /DA ({Appearance}) >>",
            "7 0 R 8 0 R",
            (6, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"),
            (7, "<< /Type /Annot /Subtype /Widget /FT /Tx /T (A) /Rect [0 0 1 1] >>"),
            (8, "<< /Type /Annot /Subtype /Widget /FT /Tx /T (B) /Rect [0 0 1 1] >>"));

        var (merged, _) = Merge(first, second);

        using (merged)
        {
            var fields = Form(merged).GetArray(PdfName.Get("Fields"))!;
            var appearances = Raw(fields, "DA", 1, 2);
            appearances.Should().AllBeOfType<PdfReference>();
            ((PdfReference)appearances[0]!).Id.Should().Be(((PdfReference)appearances[1]!).Id);
            ((PdfDictionary)fields.Resolved(2)).GetText(PdfName.Get("DA")).Should().Be(Appearance);
        }
    }

    [Fact]
    public void Default_resources_of_no_standard_category_are_the_first_part_s()
    {
        using var first = Built(
            "<< /Fields [7 0 R] /DR << /Font << /Helv 6 0 R >> /Foo << /A 1 >> /ProcSet [/PDF] >> >>",
            "7 0 R",
            (6, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"),
            (7, "<< /Type /Annot /Subtype /Widget /FT /Tx /T (A) /Rect [0 0 1 1] >>"));
        using var second = Built(
            "<< /Fields [7 0 R] /DR << /Font << /Helv 6 0 R >> /Foo << /B 2 >> /ProcSet [/PDF /Text] >> >>",
            "7 0 R",
            (6, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"),
            (7, "<< /Type /Annot /Subtype /Widget /FT /Tx /T (B) /Rect [0 0 1 1] >>"));

        var (merged, _) = Merge(first, second);

        using (merged)
        {
            var resources = Form(merged).GetDictionary(PdfName.Get("DR"))!;
            var other = resources.GetDictionary(PdfName.Get("Foo"))!;
            other.Count.Should().Be(1);
            other.GetInteger(PdfName.Get("A")).Should().Be(1);
            resources.GetArray(PdfName.Get("ProcSet"))!.Count.Should().Be(1);
        }
    }

    [Fact]
    public void A_form_that_is_no_dictionary_is_reported_left_out()
    {
        using var document = Built("[1 2]", string.Empty);

        var output = new MemoryStream();
        var result = document.Pages.Extract(output, [(PdfPageIndex)0]);

        using var extracted = new PdfReader().Open(output.ToArray());
        extracted.Catalog!.ContainsKey(AcroForm).Should().BeFalse();
        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.CatalogEntryDropped)
            .Which.Message.Should().Contain("/AcroForm is no dictionary");
    }

    [Fact]
    public void Fields_that_share_one_long_name_are_renamed_inside_their_budget()
    {
        const int Count = 10_000;
        var fields = new StringBuilder();
        var objects = new List<(int, string)> { (6, $"({new string('n', LongName)})") };

        for (var i = 0; i < Count; i++)
        {
            fields.Append(7 + i).Append(" 0 R ");
            objects.Add((7 + i, "<< /Type /Annot /Subtype /Widget /FT /Tx /T 6 0 R /Rect [0 0 1 1] >>"));
        }

        using var first = Built("<< /Fields [7 0 R] >>", "7 0 R", (6, $"({new string('n', LongName)})"), (7, "<< /Type /Annot /Subtype /Widget /FT /Tx /T 6 0 R /Rect [0 0 1 1] >>"));
        using var second = Built($"<< /Fields [{fields}] >>", fields.ToString(), [.. objects]);

        var started = ThreadCpuTime.Used;
        var output = new MemoryStream();
        var result = PageAssemblyWriter.Write(Parts([first, second]), output, null, default, AssemblySettings.Default);

        (ThreadCpuTime.Used - started).Should().BeLessThan(Budget);
        result.Report.Count(PdfOperationCode.FieldRenamed).Should().Be(Count);
        output.Length.Should().BeLessThan((2 * LongName) + 2_000_000, "the name renamed is written once, as an object every field names");
    }

    [Theory]
    [InlineData(256, false)]
    [InlineData(257, true)]
    public void A_name_quoted_is_cut_past_its_characters_alone(int length, bool cut)
    {
        var name = new string('x', length - 3) + "end";
        using var first = Form(Text(name, "1"));
        using var second = Form(Text(name, "2"), ($"<< /T ({name}) /FT /Tx /Kids [10 0 R] >>", -1), ("<< /Type /Annot /Subtype /Widget /Parent 9 0 R /Rect [0 0 1 1] /P 4 0 R >>", 1));

        var output = new MemoryStream();
        var result = PageAssemblyWriter.Write([new(first, [0, 1]), new(second, [0])], output, null, default, AssemblySettings.Default);

        var quoted = cut ? $"“…{name[^FormFieldTree.QuotedCharacters..]}”" : $"“{name}”";
        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.FieldRenamed).Which.Message.Should().Contain(quoted);
        result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.FieldRemoved).Which.Message.Should().Contain(quoted);
    }

    [Theory]
    [InlineData(64, false)]
    [InlineData(65, true)]
    public void A_default_appearance_pushed_down_is_one_object_past_its_bytes_alone(int length, bool shared)
    {
        var appearance = "/Helv 0 Tf 0 g" + new string(' ', length - 14);
        using var first = Form(Text("Nom", "1"));
        using var second = Built(
            $"<< /Fields [7 0 R] /DR << /Font << /Helv 6 0 R >> >> /DA ({appearance}) >>",
            "7 0 R",
            (6, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"),
            (7, "<< /Type /Annot /Subtype /Widget /FT /Tx /T (A) /Rect [0 0 1 1] >>"));

        var (merged, _) = Merge(first, second);

        using (merged)
        {
            var fields = Form(merged).GetArray(PdfName.Get("Fields"))!;
            Raw(fields, "DA", 1)[0].Should().BeOfType(shared ? typeof(PdfReference) : typeof(PdfString));
            ((PdfDictionary)fields.Resolved(1)).GetText(PdfName.Get("DA")).Should().Be(appearance);
        }
    }

    [Theory]
    [InlineData("XObject")]
    [InlineData("ColorSpace")]
    [InlineData("Pattern")]
    [InlineData("Shading")]
    [InlineData("ExtGState")]
    [InlineData("Properties")]
    public void Default_resources_of_each_standard_category_are_unioned(string category)
    {
        using var first = Built(
            $"<< /Fields [7 0 R] /DR << /{category} << /A 8 0 R /S 8 0 R >> >> >>",
            "7 0 R",
            (7, "<< /Type /Annot /Subtype /Widget /FT /Tx /T (A) /Rect [0 0 1 1] >>"),
            (8, "<< /K 1 >>"));
        using var second = Built(
            $"<< /Fields [7 0 R] /DR << /{category} << /B 8 0 R /S 9 0 R >> >> >>",
            "7 0 R",
            (7, "<< /Type /Annot /Subtype /Widget /FT /Tx /T (B) /Rect [0 0 1 1] >>"),
            (8, "<< /K 2 >>"),
            (9, "<< /K 3 >>"));

        var (merged, _) = Merge(first, second);

        using (merged)
        {
            var entries = Form(merged).GetDictionary(PdfName.Get("DR"))!.GetDictionary(PdfName.Get(category))!;
            entries.Keys.Select(key => key.Value).Should().BeEquivalentTo("A", "S", "B", "S_2");
        }
    }

    [Fact]
    public void A_form_that_is_null_is_no_form_and_is_not_reported()
    {
        using var document = Built("null", string.Empty);

        var result = document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0]);

        result.Report.Entries.Should().NotContain(entry => entry.Code == PdfOperationCode.CatalogEntryDropped);
    }

    [Fact]
    public void A_merge_canceled_while_it_reads_a_page_s_annotations_stops_before_the_next_page()
    {
        // The two pages left out each hold their /Annots as an object of its own, far from every other the merge reads before
        // it and longer than the start of each object the reader reads when it settles its index: reading the first cancels
        // the token, reading the second would fail. The merge stops at the page after the first, for the token.
        var padding = $"({new string('x', 2_000_000)})";
        var blank = new string(' ', 200);
        var bytes = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /AcroForm 5 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [6 0 R 3 0 R 4 0 R] /Count 3 /MediaBox [0 0 10 10] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Annots 11 0 R >>")
            .WithObject(4, "<< /Type /Page /Parent 2 0 R /Annots 13 0 R >>")
            .WithObject(5, "<< /Fields [7 0 R 8 0 R 9 0 R] >>")
            .WithObject(6, "<< /Type /Page /Parent 2 0 R /Annots [7 0 R] >>")
            .WithObject(7, "<< /Type /Annot /Subtype /Widget /FT /Tx /T (c) /V (0) /Rect [0 0 1 1] >>")
            .WithObject(8, "<< /Type /Annot /Subtype /Widget /FT /Tx /T (a) /V (1) /Rect [0 0 1 1] >>")
            .WithObject(9, "<< /Type /Annot /Subtype /Widget /FT /Tx /T (b) /V (2) /Rect [0 0 1 1] >>")
            .WithObject(10, padding)
            .WithObject(11, $"[8 0 R{blank}]")
            .WithObject(12, padding)
            .WithObject(13, $"[9 0 R{blank}]")
            .WithObject(14, padding)
            .BuildClassic(rootNumber: 1);
        using var cancellation = new CancellationTokenSource();
        var source = new CancelingSource(bytes, cancellation, cancelAt: 0) { CancelAtByte = At(bytes, 11) + 150, ThrowAtByte = At(bytes, 13) + 150 };
        using var document = new PdfReader().Open(source, ownsSource: true);
        cancellation.IsCancellationRequested.Should().BeFalse();

        var merge = () => PageAssemblyWriter.Write([new PageAssemblyWriter.Part(document, [0])], new MemoryStream(), null, new OperationMonitor(null, cancellation.Token));

        merge.Should().Throw<OperationCanceledException>().Which.CancellationToken.Should().Be(cancellation.Token);

        static long At(byte[] file, int number) => file.AsSpan().IndexOf(Encoding.ASCII.GetBytes($"\n{number} 0 obj")) + 1;
    }

    [Fact]
    public void A_form_whose_field_walk_the_guard_cuts_is_refused_for_the_cut()
    {
        // Widgets 21 to 26, on the page left out, lie in turn in object streams 10 and 11 of 17 MB each, which the reader
        // cannot keep together: the walk of the fields decodes them again past a guard of one pass. What the walk did not read
        // is not what the file holds, and the copy, which keeps none of them, would read nothing that tells.
        const int Decoded = 17 * 1024 * 1024;
        var file = new HandWrittenFile(version: "1.5");
        var catalog = file.Object(1, "<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields [21 0 R 22 0 R 23 0 R 24 0 R 25 0 R 26 0 R] >> >>");
        var tree = file.Object(2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>");
        var copied = file.Object(3, "<< /Type /Page /Parent 2 0 R >>");
        var left = file.Object(4, "<< /Type /Page /Parent 2 0 R /Annots [21 0 R 22 0 R 23 0 R 24 0 R 25 0 R 26 0 R] >>");
        var odd = file.PaddedObjectStream(10, [(21, Widget("a")), (23, Widget("c")), (25, Widget("e"))], Decoded);
        var even = file.PaddedObjectStream(11, [(22, Widget("b")), (24, Widget("d")), (26, Widget("f"))], Decoded);
        file.CompressedCrossReferenceStream(
            12,
            27,
            number => number switch
            {
                1 => (1, catalog, 0),
                2 => (1, tree, 0),
                3 => (1, copied, 0),
                4 => (1, left, 0),
                10 => (1, odd, 0),
                11 => (1, even, 0),
                21 or 23 or 25 => (2, 10, (number - 21) / 2),
                22 or 24 or 26 => (2, 11, (number - 22) / 2),
                _ => (0, 0, 0),
            },
            "/Root 1 0 R");
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxObjectStreamDecodePasses = 1 } }).Open(file.Bytes);

        FluentActions.Invoking(() => document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0])).Should().Throw<PdfLimitExceededException>()
            .Which.Code.Should().Be(PdfDiagnosticCode.LimitObjectStreamDecodes);

        static string Widget(string name) => $"<< /Type /Annot /Subtype /Widget /FT /Tx /T ({name}) /Rect [0 0 1 1] >>";
    }

    [Fact]
    public void A_font_renamed_takes_a_name_neither_the_output_nor_its_own_part_has()
    {
        using var first = Form(Text("Nom", "1"));
        using var second = Built(
            "<< /Fields [7 0 R 8 0 R] /DR << /Font << /Helv 6 0 R /Helv_2 9 0 R >> >> >>",
            "7 0 R 8 0 R",
            (6, "<< /Type /Font /Subtype /Type1 /BaseFont /Courier >>"),
            (7, "<< /Type /Annot /Subtype /Widget /FT /Tx /T (A) /DA (/Helv 9 Tf 0 g) /Rect [0 0 1 1] >>"),
            (8, "<< /Type /Annot /Subtype /Widget /FT /Tx /T (B) /DA (/Helv_2 9 Tf 0 g) /Rect [0 0 1 1] >>"),
            (9, "<< /Type /Font /Subtype /Type1 /BaseFont /Symbol >>"));

        var (merged, _) = Merge(first, second);

        using (merged)
        {
            var form = Form(merged);
            var fonts = form.GetDictionary(PdfName.Get("DR"))!.GetDictionary(PdfName.Font)!;
            fonts.GetDictionary(PdfName.Get("Helv_3"))!.GetName(PdfName.Get("BaseFont"))!.Value.Should().Be("Courier");
            fonts.GetDictionary(PdfName.Get("Helv_2"))!.GetName(PdfName.Get("BaseFont"))!.Value.Should().Be("Symbol");
            var fields = form.GetArray(PdfName.Get("Fields"))!;
            ((PdfDictionary)fields.Resolved(1)).GetText(PdfName.Get("DA")).Should().Be("/Helv_3 9 Tf 0 g");
            ((PdfDictionary)fields.Resolved(2)).ContainsKey(PdfName.Get("DA")).Should().BeTrue();
            ((PdfDictionary)fields.Resolved(2)).GetText(PdfName.Get("DA")).Should().Be("/Helv_2 9 Tf 0 g");
        }
    }

    [Fact]
    public void A_font_renamed_takes_no_name_an_earlier_part_gave()
    {
        using var first = Built(
            "<< /Fields [7 0 R] /DR << /Font << /Helv 6 0 R /Helv_2 9 0 R >> >> >>",
            "7 0 R",
            (6, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"),
            (7, "<< /Type /Annot /Subtype /Widget /FT /Tx /T (A) /DA (/Helv_2 9 Tf 0 g) /Rect [0 0 1 1] >>"),
            (9, "<< /Type /Font /Subtype /Type1 /BaseFont /Times-Roman >>"));
        using var second = Built(
            "<< /Fields [7 0 R] /DR << /Font << /Helv 6 0 R >> >> >>",
            "7 0 R",
            (6, "<< /Type /Font /Subtype /Type1 /BaseFont /Courier >>"),
            (7, "<< /Type /Annot /Subtype /Widget /FT /Tx /T (B) /DA (/Helv 9 Tf 0 g) /Rect [0 0 1 1] >>"));

        var (merged, _) = Merge(first, second);

        using (merged)
        {
            var form = Form(merged);
            var fonts = form.GetDictionary(PdfName.Get("DR"))!.GetDictionary(PdfName.Font)!;
            fonts.GetDictionary(PdfName.Get("Helv_2"))!.GetName(PdfName.Get("BaseFont"))!.Value.Should().Be("Times-Roman");
            fonts.GetDictionary(PdfName.Get("Helv_3"))!.GetName(PdfName.Get("BaseFont"))!.Value.Should().Be("Courier");
            var fields = form.GetArray(PdfName.Get("Fields"))!;
            ((PdfDictionary)fields.Resolved(1)).GetText(PdfName.Get("DA")).Should().Be("/Helv_3 9 Tf 0 g");
        }
    }

    [Fact]
    public void A_calculation_order_names_a_joined_field_once()
    {
        // The second part's Nom joins the first's: its widget is no field of the output, which the first's order names already.
        using var first = Form("/CO [7 0 R]", "Helvetica", Text("Nom", "1"));
        using var second = Form("/CO [7 0 R]", "Helvetica", Text("Nom", "2"));

        var (merged, _) = Merge(new AssemblySettings { FieldCollision = PdfFieldCollisionPolicy.Join }, first, second);

        using (merged)
        {
            var form = Form(merged);
            var order = form.GetArray(PdfName.Get("CO"))!;
            order.Count.Should().Be(1);
            ((PdfReference)order[0]).Id.Should().Be(((PdfReference)form.GetArray(PdfName.Get("Fields"))![0]).Id);
        }
    }

    [Theory]
    [InlineData("<< /N 1 /B true /I 1 /R 0.5 /S (s) /A [/a 1 null] /D << /K /v >> >>", false)]
    [InlineData("<< /N 1 /B false /I 1 /R 0.5 /S (s) /A [/a 1 null] /D << /K /v >> >>", true)]
    [InlineData("<< /N 1 /B true /I 2 /R 0.5 /S (s) /A [/a 1 null] /D << /K /v >> >>", true)]
    [InlineData("<< /N 1 /B true /I 1 /R 0.25 /S (s) /A [/a 1 null] /D << /K /v >> >>", true)]
    [InlineData("<< /N 1 /B true /I 1 /R 0.5 /S (t) /A [/a 1 null] /D << /K /v >> >>", true)]
    [InlineData("<< /N 1 /B true /I 1 /R 0.5 /S (s) /A [/b 1 null] /D << /K /v >> >>", true)]
    [InlineData("<< /N 1 /B true /I 1 /R 0.5 /S (s) /A [/a 1] /D << /K /v >> >>", true)]
    [InlineData("<< /N 1 /B true /I 1 /R 0.5 /S (s) /A [/a 1 0] /D << /K /v >> >>", true)]
    [InlineData("<< /N 1 /B true /I 1 /R 0.5 /S (s) /A [/a 1 null] /D << /J /v >> >>", true)]
    [InlineData("<< /N 1 /B true /I 1 /R 0.5 /S (s) /A [/a 1 null] /D << /K /v /L 1 >> >>", true)]
    public void A_resource_two_parts_write_alike_is_kept_once_and_one_written_otherwise_is_renamed(string second, bool renamed)
    {
        using var earlier = Built(
            "<< /Fields [7 0 R] /DR << /ExtGState << /G << /N 1 /B true /I 1 /R 0.5 /S (s) /A [/a 1 null] /D << /K /v >> >> >> >> >>",
            "7 0 R",
            (7, "<< /Type /Annot /Subtype /Widget /FT /Tx /T (A) /Rect [0 0 1 1] >>"));
        using var later = Built(
            $"<< /Fields [7 0 R] /DR << /ExtGState << /G {second} >> >> >>",
            "7 0 R",
            (7, "<< /Type /Annot /Subtype /Widget /FT /Tx /T (B) /Rect [0 0 1 1] >>"));

        var (merged, _) = Merge(earlier, later);

        using (merged)
        {
            var entries = Form(merged).GetDictionary(PdfName.Get("DR"))!.GetDictionary(PdfName.Get("ExtGState"))!;
            entries.Keys.Select(key => key.Value).Should().BeEquivalentTo(renamed ? ["G", "G_2"] : ["G"]);
        }
    }

    [Fact]
    public void A_default_appearance_fields_share_that_names_no_font_renamed_is_written_as_it_is()
    {
        using var document = Built(
            "<< /Fields [7 0 R 8 0 R] /DR << /Font << /Helv 6 0 R >> >> >>",
            "7 0 R 8 0 R",
            (6, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"),
            (7, "<< /Type /Annot /Subtype /Widget /FT /Tx /T (A) /DA 9 0 R /Rect [0 0 1 1] >>"),
            (8, "<< /Type /Annot /Subtype /Widget /FT /Tx /T (B) /DA 9 0 R /Rect [0 0 1 1] >>"),
            (9, "(/Helv 9 Tf 0 g)"));

        using var extracted = Extract(document, 0);

        var fields = Form(extracted).GetArray(PdfName.Get("Fields"))!;
        fields.Should().HaveCount(2);

        for (var i = 0; i < fields.Count; i++)
        {
            ((PdfDictionary)fields.Resolved(i)).GetText(PdfName.Get("DA")).Should().Be("/Helv 9 Tf 0 g");
        }
    }

    [Fact]
    public void A_joined_field_parted_from_a_widget_whose_triggers_are_the_annotation_s_takes_none()
    {
        using var first = Form(("<< /Type /Annot /Subtype /Widget /FT /Tx /T (Nom) /V (Dupont) /Rect [0 0 1 1] /P 3 0 R "
            + "/AA << /E << /S /JavaScript /JS (enter) >> >> >>", 0));
        using var second = Form(Text("Nom", "Martin"));

        var (merged, _) = Merge(new AssemblySettings { FieldCollision = PdfFieldCollisionPolicy.Join }, first, second);

        using (merged)
        {
            var field = (PdfDictionary)Form(merged).GetArray(PdfName.Get("Fields"))!.Resolved(0);
            field.ContainsKey(PdfName.Get("AA")).Should().BeFalse();
            var widget = (PdfDictionary)field.GetArray(PdfName.Kids)!.Resolved(0);
            widget.GetDictionary(PdfName.Get("AA"))!.Keys.Should().Equal(PdfName.Get("E"));
        }
    }

    [Theory]
    [InlineData("<< /FT /Tx /T (Nom) /V (Dupont) >>", -1, 1)]
    [InlineData("<< /FT /Tx /T (Nom) /V (Dupont) /Rect [0 0 1 1] /P 3 0 R >>", 0, 2)]
    public void A_field_joined_by_a_later_annotation_holds_it_beside_its_own(string kept, int page, int widgets)
    {
        // A field with no widget takes the later annotation as its only kid; one that is an annotation, a widget or not, is
        // parted from it and holds both.
        using var first = Form((kept, page));
        using var second = Form(("<< /FT /Tx /T (Nom) /V (Martin) /Rect [0 0 1 1] /P 3 0 R >>", 0));

        var (merged, _) = Merge(new AssemblySettings { FieldCollision = PdfFieldCollisionPolicy.Join }, first, second);

        using (merged)
        {
            var fields = Form(merged).GetArray(PdfName.Get("Fields"))!;
            fields.Should().HaveCount(1);
            var field = (PdfDictionary)fields.Resolved(0);
            field.GetText(PdfName.Get("V")).Should().Be("Dupont");
            field.GetArray(PdfName.Kids)!.Should().HaveCount(widgets);
        }
    }

    [Fact]
    public void A_later_field_with_no_widget_joins_nothing_but_its_name()
    {
        using var first = Form(Text("Nom", "Dupont"));
        using var second = Form(("<< /FT /Tx /T (Nom) /V (Martin) >>", -1));

        var (merged, result) = Merge(new AssemblySettings { FieldCollision = PdfFieldCollisionPolicy.Join }, first, second);

        using (merged)
        {
            Values(merged).Should().Equal([("Nom", "Dupont")]);
            var field = (PdfDictionary)Form(merged).GetArray(PdfName.Get("Fields"))!.Resolved(0);
            field.GetArray(PdfName.Kids)!.Should().ContainSingle();
            result.Report.Count(PdfOperationCode.FieldJoined).Should().Be(1);
        }
    }

    [Fact]
    public void A_kid_parted_from_its_widget_by_a_join_stays_under_its_group()
    {
        using var first = Form(
            ("<< /T (a) /Kids [8 0 R] >>", -1),
            ("<< /Type /Annot /Subtype /Widget /FT /Tx /T (b) /V (1) /Parent 7 0 R /Rect [0 0 1 1] /P 3 0 R >>", 0));
        using var second = Form(
            ("<< /T (a) /Kids [8 0 R] >>", -1),
            ("<< /Type /Annot /Subtype /Widget /FT /Tx /T (b) /V (2) /Parent 7 0 R /Rect [0 0 1 1] /P 3 0 R >>", 0));

        var (merged, _) = Merge(new AssemblySettings { FieldCollision = PdfFieldCollisionPolicy.Join }, first, second);

        using (merged)
        {
            Values(merged).Should().Equal([("a.b", "1")]);
            var group = Form(merged).GetArray(PdfName.Get("Fields"))!;
            var b = (PdfDictionary)((PdfDictionary)group.Resolved(0)).GetArray(PdfName.Kids)!.Resolved(0);
            ((PdfReference)b.GetRaw(PdfName.Parent)!).Id.Should().Be(((PdfReference)group[0]).Id);
            b.GetArray(PdfName.Kids)!.Should().HaveCount(2);
        }
    }

    [Theory]
    [InlineData("<< /Type /Catalog /Pages 2 0 R >>")]
    [InlineData("<< /Type /Catalog /Pages 2 0 R /AcroForm 5 >>")]
    public void A_document_whose_catalog_names_no_form_has_no_field_tree(string catalog)
    {
        var bytes = new TestPdfBuilder()
            .WithObject(1, catalog)
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
            .BuildClassic(rootNumber: 1);
        using var document = new PdfReader().Open(bytes);

        FormFieldTree.Of(document).Should().BeNull();
    }

    [Fact]
    public void A_form_with_no_field_array_has_no_field()
    {
        using var document = Built("<< /DA (/Helv 0 Tf 0 g) >>", string.Empty);

        FormFieldTree.Of(document)!.Nodes.Should().BeEmpty();
    }

    [Fact]
    public void Fields_no_name_reaches_are_not_named()
    {
        using var document = Built(
            "<< /Fields [7 0 R] >>",
            "8 0 R",
            (7, "<< /Kids [8 0 R] >>"),
            (8, "<< /Type /Annot /Subtype /Widget /FT /Tx /Parent 7 0 R /Rect [0 0 1 1] >>"));

        var tree = FormFieldTree.Of(document)!;

        tree.Nodes.Should().HaveCount(2).And.AllSatisfy(node => node.Named.Should().BeFalse());
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("5")]
    public void A_field_whose_kids_written_apart_name_none_has_no_kids(string kids)
    {
        using var document = Built("<< /Fields [7 0 R] >>", string.Empty, (7, "<< /FT /Tx /T (a) /Kids 9 0 R >>"), (9, kids));

        var tree = FormFieldTree.Of(document)!;

        tree.Nodes.Should().ContainSingle().Which.HasKids.Should().BeFalse();
    }

    // ---- Builders ----

    [Fact]
    public void A_field_a_document_given_as_parts_keeps_in_one_of_them_is_not_reported_removed_by_the_others()
    {
        using var document = Form(Text("Haut", "1"), Text("Bas", "2", page: 1));

        var report = Assembled(document, [0], [1]);

        report.Count(PdfOperationCode.FieldRemoved).Should().Be(0, "each field is kept by the part that copies its page");
        report.Count(PdfOperationCode.WidgetRemoved).Should().Be(0);
    }

    [Fact]
    public void A_field_no_part_of_a_document_given_as_parts_keeps_is_reported_once()
    {
        using var document = Form(Text("Haut", "1"), Text("Bas", "2", page: 1));

        var report = Assembled(document, [0], [0]);

        report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.FieldRemoved)
            .Which.Should().Match<PdfOperationEntry>(entry => entry.Part == 0 && entry.ObjectId == new PdfObjectId(8, 0));
    }

    [Fact]
    public void A_form_that_is_no_dictionary_in_a_document_given_as_parts_is_reported_left_out_once()
    {
        using var document = new PdfReader().Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /AcroForm 7 >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 10 10] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
            .WithObject(4, "<< /Type /Page /Parent 2 0 R >>")
            .BuildClassic(rootNumber: 1));

        var report = Assembled(document, [0], [1]);

        report.Entries.Where(entry => entry.Code == PdfOperationCode.CatalogEntryDropped && entry.Message.Contains("/AcroForm", StringComparison.Ordinal))
            .Select(entry => entry.Part).Should().Equal([0], "the document's form is left out once, at its first part");
    }

    [Fact]
    public void The_open_action_of_a_document_given_as_parts_is_left_out_once_and_the_base_s_kept_in_silence()
    {
        using var opening = Form(string.Empty, "Helvetica", "/OpenAction [3 0 R /Fit]", Text("Haut", "1"));
        using var other = Form(string.Empty, "Helvetica", "/OpenAction [3 0 R /Fit]", Text("Bas", "2"));
        var parts = new[] { (opening, 0), (opening, 1), (other, 0), (other, 1) };
        var assembler = new PdfAssembler();

        var report = assembler.Write(
            assembler.Analyze([.. parts.Select(part => PdfAssemblyPart.FromDocument(part.Item1, new PdfAssemblyPartOptions { Pages = [PdfPageRange.Of((PdfPageIndex)part.Item2)] }))]),
            new MemoryStream());

        report.Entries.Where(entry => entry.Code == PdfOperationCode.CatalogEntryDropped && entry.Message.Contains("/OpenAction", StringComparison.Ordinal))
            .Select(entry => entry.Part).Should().Equal([2], "the other document's action is left out once, at its first part");
    }

    /// <summary>What assembling <paramref name="document"/> held, given as one part for each page list, reports.</summary>
    private static PdfOperationReport Assembled(PdfDocument document, params int[][] parts)
    {
        var assembler = new PdfAssembler();
        var plan = assembler.Analyze([.. parts.Select(pages => PdfAssemblyPart.FromDocument(document, new PdfAssemblyPartOptions { Pages = [.. pages.Select(page => PdfPageRange.Of((PdfPageIndex)page))] }))]);
        return assembler.Write(plan, new MemoryStream());
    }

    private static (string Body, int Page) Text(string name, string value, int page = 0) =>
        ($"<< /Type /Annot /Subtype /Widget /FT /Tx /T ({name}) /V ({value}) /Rect [0 0 100 20]{(page >= 0 ? $" /P {3 + page} 0 R" : string.Empty)} >>", page);

    private static PdfDocument Form(params (string Body, int Page)[] fields) => Form(string.Empty, "Helvetica", fields);

    private static PdfDocument Form(string formEntries, string font, params (string Body, int Page)[] fields) =>
        Form(formEntries, font, string.Empty, fields);

    private static PdfDocument Form(string formEntries, string font, string catalogEntries, params (string Body, int Page)[] fields)
    {
        var builder = new TestPdfBuilder()
            .WithObject(1, $"<< /Type /Catalog /Pages 2 0 R /AcroForm 5 0 R {catalogEntries} >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 200 200] >>")
            .WithObject(3, $"<< /Type /Page /Parent 2 0 R /Annots [{Listed(fields, page => page == 0)}] >>")
            .WithObject(4, $"<< /Type /Page /Parent 2 0 R /Annots [{Listed(fields, page => page == 1)}] >>")
            .WithObject(5, $"<< /Fields [{Listed(fields, null)}] /DR << /Font << /Helv 6 0 R >> >> /DA (/Helv 0 Tf 0 g) {formEntries} >>")
            .WithObject(6, $"<< /Type /Font /Subtype /Type1 /BaseFont /{font} >>");

        for (var i = 0; i < fields.Length; i++)
        {
            builder.WithObject(7 + i, fields[i].Body);
        }

        return new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
    }

    /// <summary>The fields on the pages <paramref name="on"/> selects, or, where it is null, those the form lists: no /Parent.</summary>
    private static string Listed((string Body, int Page)[] fields, Func<int, bool>? on)
    {
        var listed = new StringBuilder();

        for (var i = 0; i < fields.Length; i++)
        {
            if (on is null ? !fields[i].Body.Contains("/Parent", StringComparison.Ordinal) : on(fields[i].Page))
            {
                listed.Append(7 + i).Append(" 0 R ");
            }
        }

        return listed.ToString();
    }

    /// <summary>
    /// A document of two pages (objects 3 and 4), its form object 5, the first page's annotations those given, and the objects
    /// given.
    /// </summary>
    private static PdfDocument Built(string form, string annotations, params (int Number, string Body)[] objects)
    {
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /AcroForm 5 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 200 200] >>")
            .WithObject(3, $"<< /Type /Page /Parent 2 0 R /Annots [{annotations}] >>")
            .WithObject(4, "<< /Type /Page /Parent 2 0 R >>")
            .WithObject(5, form);

        foreach (var (number, body) in objects)
        {
            builder.WithObject(number, body);
        }

        return new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
    }

    private static PdfDocument Extract(PdfDocument document, params int[] pages)
    {
        var output = new MemoryStream();
        _ = document.Pages.Extract(output, [.. pages.Select(page => (PdfPageIndex)page)]);
        return new PdfReader().Open(output.ToArray());
    }

    private static (PdfDocument Merged, PdfSaveResult Result) Merge(params PdfDocument[] parts) => Merge(AssemblySettings.Default, parts);

    private static (PdfDocument Merged, PdfSaveResult Result) Merge(AssemblySettings settings, params PdfDocument[] parts)
    {
        var output = new MemoryStream();
        var result = PageAssemblyWriter.Write(Parts(parts), output, null, default, settings);
        return (new PdfReader().Open(output.ToArray()), result);
    }

    private static byte[] Write(params PdfDocument[] parts) => Write(AssemblySettings.Default, parts);

    private static byte[] Write(AssemblySettings settings, params PdfDocument[] parts)
    {
        var output = new MemoryStream();
        _ = PageAssemblyWriter.Write(Parts(parts), output, null, default, settings);
        return output.ToArray();
    }

    private static PageAssemblyWriter.Part[] Parts(PdfDocument[] documents) => [.. documents.Select(document => new PageAssemblyWriter.Part(document, [0, 1]))];

    private static PdfDictionary Form(PdfDocument document) => document.Catalog!.GetDictionary(AcroForm)!;

    /// <summary>The entry <paramref name="key"/> of the fields <paramref name="indexes"/> of <paramref name="fields"/>, as written.</summary>
    private static List<PdfObject?> Raw(PdfArray fields, string key, params int[] indexes) =>
        [.. indexes.Select(index => ((PdfDictionary)fields.Resolved(index)).GetRaw(PdfName.Get(key)))];

    private static List<string> Names(PdfDocument document) => FormFieldNames.Of(document);

    /// <summary>The partial names of the form's top fields, those with no widget included.</summary>
    private static List<string?> Tops(PdfDocument document)
    {
        var fields = Form(document).GetArray(PdfName.Get("Fields"))!;
        var tops = new List<string?>();

        for (var i = 0; i < fields.Count; i++)
        {
            tops.Add(((PdfDictionary)fields.Resolved(i)).GetText(PdfName.Get("T")));
        }

        return tops;
    }

    /// <summary>Each field that has a widget, by its fully qualified name, and its value, in the order the walk meets them.</summary>
    private static List<(string Name, string? Value)> Values(PdfDocument document)
    {
        var tree = FormFieldTree.Of(document)!;
        var values = new List<(string, string?)>();
        var listed = new HashSet<int>();

        for (var i = 0; i < tree.Nodes.Count; i++)
        {
            var node = tree.Nodes[i];

            if (node.Kids is not null || !node.IsAnnotation)
            {
                continue;
            }

            var field = node.Partial is not null || node.Parent < 0 ? i : node.Parent;

            if (listed.Add(field))
            {
                values.Add((tree.FullName(field, int.MaxValue, int.MaxValue), ((PdfDictionary)document.GetObject(tree.Nodes[field].Id)).GetText(PdfName.Get("V"))));
            }
        }

        return values;
    }
}
