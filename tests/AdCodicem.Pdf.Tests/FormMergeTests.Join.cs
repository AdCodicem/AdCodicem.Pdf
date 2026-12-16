using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The join of fields of equal names (#929): a node put under an earlier part's field resolves as it did in its own part, a
/// third part joins what a second part gave, the work follows the kids joined, and a refusal or a join acts only on names the
/// milestone's rule says collide.
/// </summary>
public partial class FormMergeTests
{
    private static readonly AssemblySettings Joining = new() { FieldCollision = PdfFieldCollisionPolicy.Join };

    [Theory]
    [InlineData("", "/FT /Tx", "FT", "/Tx")]
    [InlineData("/FT /Tx", "/FT /Tx", "FT", null)]
    [InlineData("", "/Ff 4096", "Ff", "4096")]
    [InlineData("/Ff 4096", "", "Ff", "0")]
    [InlineData("/Ff 4096", "/Ff 4096", "Ff", null)]
    [InlineData("", "/V (v)", "V", "(v)")]
    [InlineData("/V (v)", "/V (v)", "V", null)]
    [InlineData("/V (v)", "", "V", null)]
    [InlineData("", "/DV (d)", "DV", "(d)")]
    [InlineData("/DV (d)", "/DV (e)", "DV", "(e)")]
    [InlineData("", "/MaxLen 5", "MaxLen", "5")]
    [InlineData("/MaxLen 5", "/MaxLen 5", "MaxLen", null)]
    [InlineData("", "/DA (/Helv 12 Tf 0 g)", "DA", "(/Helv 12 Tf 0 g)")]
    [InlineData("/DA (/Helv 0 Tf 0 g)", "", "DA", null)]
    [InlineData("/DA (/Helv 12 Tf 0 g)", "", "DA", "(/Helv 0 Tf 0 g)")]
    [InlineData("", "/Q 2", "Q", "2")]
    [InlineData("/Q 1", "", "Q", "0")]
    [InlineData("/Q 2", "/Q 2", "Q", null)]
    public void A_kid_a_join_puts_under_an_earlier_group_keeps_what_it_inherited_where_the_groups_differ(string first, string second, string key, string? written)
    {
        // The second part's group A is joined to the first's and dropped: its kid c goes under the first's A, and holds what it
        // inherited from its own A — or from its form, which writes /Helv 0 Tf 0 g as the first's does — where the first's A
        // gives another.
        using var one = Form(
            ($"<< /T (A) /Kids [8 0 R] {first} >>", -1),
            ("<< /Type /Annot /Subtype /Widget /FT /Tx /T (b) /V (1) /Parent 7 0 R /Rect [0 0 1 1] /P 3 0 R >>", 0));
        using var two = Form(
            ($"<< /T (A) /Kids [8 0 R] {second} >>", -1),
            ("<< /Type /Annot /Subtype /Widget /T (c) /Parent 7 0 R /Rect [0 0 1 1] /P 3 0 R >>", 0));

        var (merged, _) = Merge(Joining, one, two);

        using (merged)
        {
            var group = (PdfDictionary)Form(merged).GetArray(PdfName.Get("Fields"))!.Resolved(0);
            var c = Kid(group, "c");
            Written(c.GetRaw(PdfName.Get(key))).Should().Be(written);
        }
    }

    [Fact]
    public void A_kid_a_join_puts_under_an_earlier_group_keeps_what_a_group_above_its_own_gave()
    {
        // Under the second part's A, the group B gives c its type, its flags and its default appearance; B is joined to the
        // first's B and dropped, as A is.
        using var one = Form(
            ("<< /T (A) /Kids [8 0 R] >>", -1),
            ("<< /T (B) /Parent 7 0 R /Kids [9 0 R] >>", -1),
            ("<< /Type /Annot /Subtype /Widget /FT /Tx /T (b) /V (1) /Parent 8 0 R /Rect [0 0 1 1] /P 3 0 R >>", 0));
        using var two = Form(
            ("<< /T (A) /Kids [8 0 R] /FT /Ch >>", -1),
            ("<< /T (B) /Parent 7 0 R /Kids [9 0 R] /Ff 131072 /DA (/Helv 7 Tf 0 g) >>", -1),
            ("<< /Type /Annot /Subtype /Widget /T (c) /Parent 8 0 R /Rect [0 0 1 1] /P 3 0 R >>", 0));

        var (merged, _) = Merge(Joining, one, two);

        using (merged)
        {
            var b = Kid((PdfDictionary)Form(merged).GetArray(PdfName.Get("Fields"))!.Resolved(0), "B");
            var c = Kid(b, "c");
            c.GetName(PdfName.Get("FT")).Should().Be(PdfName.Get("Ch"));
            c.GetInteger(PdfName.Get("Ff")).Should().Be(131072);
            c.GetText(PdfName.Get("DA")).Should().Be("/Helv 7 Tf 0 g");
            ((PdfReference)c.GetRaw(PdfName.Parent)!).Id.Should().Be(((PdfReference)((PdfDictionary)Form(merged).GetArray(PdfName.Get("Fields"))!.Resolved(0)).GetArray(PdfName.Kids)![0]).Id);
        }
    }

    [Fact]
    public void A_long_default_appearance_kids_keep_is_one_object_they_all_name()
    {
        var appearance = "/Helv 12 Tf 0 g" + new string(' ', 100);
        using var one = Form(
            ("<< /T (A) /Kids [8 0 R] >>", -1),
            ("<< /Type /Annot /Subtype /Widget /FT /Tx /T (b) /V (1) /Parent 7 0 R /Rect [0 0 1 1] /P 3 0 R >>", 0));
        using var two = Form(
            ($"<< /T (A) /Kids [8 0 R 9 0 R] /DA ({appearance}) >>", -1),
            ("<< /Type /Annot /Subtype /Widget /FT /Tx /T (c) /Parent 7 0 R /Rect [0 0 1 1] /P 3 0 R >>", 0),
            ("<< /Type /Annot /Subtype /Widget /FT /Tx /T (d) /Parent 7 0 R /Rect [0 0 1 1] /P 3 0 R >>", 0));

        var (merged, _) = Merge(Joining, one, two);

        using (merged)
        {
            var group = (PdfDictionary)Form(merged).GetArray(PdfName.Get("Fields"))!.Resolved(0);
            var c = (PdfReference)Kid(group, "c").GetRaw(PdfName.Get("DA"))!;
            var d = (PdfReference)Kid(group, "d").GetRaw(PdfName.Get("DA"))!;
            c.Id.Should().Be(d.Id);
            ((PdfString)merged.GetObject(c.Id)!).ToText().Should().Be(appearance);
        }
    }

    [Theory]
    [InlineData("/DA (/Helv 9 Tf 1 0 0 rg) /Q 1", "", "/Helv 0 Tf 0 g", 0L)]
    [InlineData("/DA (/Helv 9 Tf 1 0 0 rg) /Q 1", "/DA (/Helv 9 Tf 1 0 0 rg) /Q 1", "/Helv 9 Tf 1 0 0 rg", 1L)]
    [InlineData("", "", null, null)]
    [InlineData("", "/DA (/Helv 5 Tf 0 g) /Q 2", "/Helv 5 Tf 0 g", 2L)]
    public void A_widget_joined_to_an_earlier_field_keeps_the_appearance_and_alignment_it_resolved(string first, string second, string? appearance, long? alignment)
    {
        // The first Nom writes red text aligned center; the second writes neither, and its form's defaults are the first's: its
        // widget, now the first's field's, keeps black text aligned left.
        using var one = Form(($"<< /Type /Annot /Subtype /Widget /FT /Tx /T (Nom) /V (Dupont) {first} /Rect [0 0 1 1] /P 3 0 R >>", 0));
        using var two = Form(($"<< /Type /Annot /Subtype /Widget /FT /Tx /T (Nom) /V (Martin) {second} /Rect [0 0 1 1] /P 3 0 R >>", 0));

        var (merged, _) = Merge(Joining, one, two);

        using (merged)
        {
            var field = (PdfDictionary)Form(merged).GetArray(PdfName.Get("Fields"))!.Resolved(0);
            var widget = (PdfDictionary)field.GetArray(PdfName.Kids)!.Resolved(1);
            widget.GetText(PdfName.Get("DA")).Should().Be(appearance);
            widget.GetInteger(PdfName.Get("Q")).Should().Be(alignment);
        }
    }

    [Fact]
    public void A_widget_joined_to_a_field_whose_widgets_it_joins_keeps_what_its_own_field_gave()
    {
        // The second part's Nom is a field of its own with one widget, which inherits the field's alignment: the field is
        // dropped, the widget goes under the first's Nom, and keeps its alignment.
        using var one = Form(Text("Nom", "Dupont"));
        using var two = Form(
            ("<< /FT /Tx /T (Nom) /V (Martin) /Q 2 /Kids [8 0 R] >>", -1),
            ("<< /Type /Annot /Subtype /Widget /Parent 7 0 R /Rect [0 0 1 1] /P 3 0 R >>", 0));

        var (merged, _) = Merge(Joining, one, two);

        using (merged)
        {
            var field = (PdfDictionary)Form(merged).GetArray(PdfName.Get("Fields"))!.Resolved(0);
            var widget = (PdfDictionary)field.GetArray(PdfName.Kids)!.Resolved(1);
            widget.GetInteger(PdfName.Get("Q")).Should().Be(2);
            widget.ContainsKey(PdfName.Get("FT")).Should().BeFalse("a widget joined to a terminal field takes that field's type");
        }
    }

    [Fact]
    public void A_widget_joined_loses_its_field_s_triggers_and_the_report_says_so()
    {
        using var one = Form(Text("Nom", "Dupont"));
        using var two = Form(("<< /Type /Annot /Subtype /Widget /FT /Tx /T (Nom) /V (Martin) /Rect [0 0 1 1] /P 3 0 R "
            + "/AA << /K << /S /JavaScript /JS (keystroke) >> /E << /S /JavaScript /JS (enter) >> >> >>", 0));

        var (merged, result) = Merge(Joining, one, two);

        using (merged)
        {
            var field = (PdfDictionary)Form(merged).GetArray(PdfName.Get("Fields"))!.Resolved(0);
            var widget = (PdfDictionary)field.GetArray(PdfName.Kids)!.Resolved(1);
            widget.GetDictionary(PdfName.Get("AA"))!.Keys.Should().Equal(PdfName.Get("E"));
            result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.FieldJoined)
                .Which.Message.Should().Contain("field actions (/K, /F, /V, /C) lost");
        }
    }

    [Theory]
    [InlineData("/AA << /E << /S /JavaScript /JS (enter) >> >>")]
    [InlineData("")]
    public void A_widget_joined_with_no_field_trigger_keeps_its_own_and_the_report_names_none(string actions)
    {
        using var one = Form(Text("Nom", "Dupont"));
        using var two = Form(($"<< /Type /Annot /Subtype /Widget /FT /Tx /T (Nom) /V (Martin) /Rect [0 0 1 1] /P 3 0 R {actions} >>", 0));

        var (merged, result) = Merge(Joining, one, two);

        using (merged)
        {
            result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.FieldJoined)
                .Which.Message.Should().NotContain("field actions");
        }
    }

    [Theory]
    [InlineData("/AA << /V << /S /JavaScript /JS (validate) >> >>", true)]
    [InlineData("/AA << /E << /S /JavaScript /JS (enter) >> >>", false)]
    [InlineData("/AA 5", false)]
    public void A_field_joined_and_dropped_loses_its_triggers_and_the_report_says_so(string actions, bool reported)
    {
        using var one = Form(Text("Nom", "Dupont"));
        using var two = Form(
            ($"<< /FT /Tx /T (Nom) /V (Martin) /Kids [8 0 R] {actions} >>", -1),
            ("<< /Type /Annot /Subtype /Widget /Parent 7 0 R /Rect [0 0 1 1] /P 3 0 R >>", 0));

        var (merged, result) = Merge(Joining, one, two);

        using (merged)
        {
            result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.FieldJoined)
                .Which.Message.Contains("field actions", StringComparison.Ordinal).Should().Be(reported);
        }
    }

    [Fact]
    public void A_third_part_joins_the_kid_a_second_part_gave_an_earlier_group()
    {
        using var one = Form(
            ("<< /T (A) /Kids [8 0 R] >>", -1),
            ("<< /Type /Annot /Subtype /Widget /FT /Tx /T (x) /V (1) /Parent 7 0 R /Rect [0 0 1 1] /P 3 0 R >>", 0));
        using var two = Form(
            ("<< /T (A) /Kids [8 0 R] >>", -1),
            ("<< /Type /Annot /Subtype /Widget /FT /Tx /T (C) /V (2) /Parent 7 0 R /Rect [0 0 1 1] /P 3 0 R >>", 0));
        using var three = Form(
            ("<< /T (A) /Kids [8 0 R] >>", -1),
            ("<< /Type /Annot /Subtype /Widget /FT /Tx /T (C) /V (3) /Parent 7 0 R /Rect [0 0 1 1] /P 3 0 R >>", 0));

        var (merged, result) = Merge(Joining, one, two, three);

        using (merged)
        {
            Values(merged).Should().Equal(("A.x", "1"), ("A.C", "2"));
            var group = (PdfDictionary)Form(merged).GetArray(PdfName.Get("Fields"))!.Resolved(0);
            group.GetArray(PdfName.Kids)!.Should().HaveCount(2);
            Kid(group, "C").GetArray(PdfName.Kids)!.Should().HaveCount(2, "the second part's C is parted from its widget, which it holds beside the third's");
            result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.FieldJoined).Which.Part.Should().Be(2);
        }
    }

    [Fact]
    public void A_third_part_joins_a_group_a_second_part_gave_an_earlier_group_kid_by_kid()
    {
        using var one = Form(
            ("<< /T (A) /Kids [8 0 R] >>", -1),
            ("<< /Type /Annot /Subtype /Widget /FT /Tx /T (x) /V (1) /Parent 7 0 R /Rect [0 0 1 1] /P 3 0 R >>", 0));
        using var two = Form(
            ("<< /T (A) /Kids [8 0 R] >>", -1),
            ("<< /T (C) /Parent 7 0 R /Kids [9 0 R] >>", -1),
            ("<< /Type /Annot /Subtype /Widget /FT /Tx /T (y) /V (2) /Parent 8 0 R /Rect [0 0 1 1] /P 3 0 R >>", 0));
        using var three = Form(
            ("<< /T (A) /Kids [8 0 R] >>", -1),
            ("<< /T (C) /Parent 7 0 R /Kids [9 0 R 10 0 R] >>", -1),
            ("<< /Type /Annot /Subtype /Widget /FT /Tx /T (z) /V (3) /Parent 8 0 R /Rect [0 0 1 1] /P 3 0 R >>", 0),
            ("<< /Type /Annot /Subtype /Widget /FT /Tx /T (y) /V (4) /Parent 8 0 R /Rect [0 0 1 1] /P 4 0 R >>", 1));

        var (merged, _) = Merge(Joining, one, two, three);

        using (merged)
        {
            Values(merged).Should().Equal(("A.x", "1"), ("A.C.y", "2"), ("A.C.z", "3"));
            var c = Kid((PdfDictionary)Form(merged).GetArray(PdfName.Get("Fields"))!.Resolved(0), "C");
            c.GetArray(PdfName.Kids)!.Should().HaveCount(2);
            Kid(c, "y").GetArray(PdfName.Kids)!.Should().HaveCount(2);
        }
    }

    [Fact]
    public void A_kid_a_second_part_gave_an_earlier_group_keeps_what_it_inherited_when_a_third_part_parts_it()
    {
        // The second part's C inherits its type and flags from its A, which is dropped: parted from its widget by the third
        // part's C, the field C writes them.
        using var one = Form(
            ("<< /T (A) /Kids [8 0 R] >>", -1),
            ("<< /Type /Annot /Subtype /Widget /FT /Ch /T (x) /V (1) /Parent 7 0 R /Rect [0 0 1 1] /P 3 0 R >>", 0));
        using var two = Form(
            ("<< /T (A) /Kids [8 0 R] /FT /Tx /Ff 4096 >>", -1),
            ("<< /Type /Annot /Subtype /Widget /T (C) /V (2) /Parent 7 0 R /Rect [0 0 1 1] /P 3 0 R >>", 0));
        using var three = Form(
            ("<< /T (A) /Kids [8 0 R] >>", -1),
            ("<< /Type /Annot /Subtype /Widget /FT /Tx /Ff 4096 /T (C) /V (3) /Parent 7 0 R /Rect [0 0 1 1] /P 3 0 R >>", 0));

        var (merged, _) = Merge(Joining, one, two, three);

        using (merged)
        {
            var c = Kid((PdfDictionary)Form(merged).GetArray(PdfName.Get("Fields"))!.Resolved(0), "C");
            c.GetArray(PdfName.Kids)!.Should().HaveCount(2);
            c.GetName(PdfName.Get("FT")).Should().Be(PdfName.Get("Tx"));
            c.GetInteger(PdfName.Get("Ff")).Should().Be(4096);
            c.GetText(PdfName.Get("V")).Should().Be("2");
        }
    }

    [Fact]
    public void A_third_part_s_field_of_another_type_than_the_one_a_second_part_gave_is_refused()
    {
        using var one = Form(
            ("<< /T (A) /Kids [8 0 R] >>", -1),
            ("<< /Type /Annot /Subtype /Widget /FT /Tx /T (x) /V (1) /Parent 7 0 R /Rect [0 0 1 1] /P 3 0 R >>", 0));
        using var two = Form(
            ("<< /T (A) /Kids [8 0 R] >>", -1),
            ("<< /Type /Annot /Subtype /Widget /FT /Tx /T (C) /V (2) /Parent 7 0 R /Rect [0 0 1 1] /P 3 0 R >>", 0));
        using var three = Form(
            ("<< /T (A) /Kids [8 0 R] >>", -1),
            ("<< /Type /Annot /Subtype /Widget /FT /Btn /T (C) /V /Off /Parent 7 0 R /Rect [0 0 1 1] /P 3 0 R >>", 0));

        var act = () => Write(Joining, one, two, three);

        act.Should().Throw<InvalidOperationException>().WithMessage("*“A.C” of part 2*another type*");
    }

    [Fact]
    public void Kids_of_one_name_in_one_part_both_go_under_the_earlier_group()
    {
        // A join shares names across parts: the second part's two kids c stay two, as its own file wrote them.
        using var one = Form(
            ("<< /T (A) /Kids [8 0 R] >>", -1),
            ("<< /Type /Annot /Subtype /Widget /FT /Tx /T (b) /V (1) /Parent 7 0 R /Rect [0 0 1 1] /P 3 0 R >>", 0));
        using var two = Form(
            ("<< /T (A) /Kids [8 0 R 9 0 R] >>", -1),
            ("<< /Type /Annot /Subtype /Widget /FT /Tx /T (c) /V (2) /Parent 7 0 R /Rect [0 0 1 1] /P 3 0 R >>", 0),
            ("<< /Type /Annot /Subtype /Widget /FT /Btn /T (c) /V /Off /Parent 7 0 R /Rect [0 0 1 1] /P 3 0 R >>", 0));

        var (merged, _) = Merge(Joining, one, two);

        using (merged)
        {
            ((PdfDictionary)Form(merged).GetArray(PdfName.Get("Fields"))!.Resolved(0)).GetArray(PdfName.Kids)!.Should().HaveCount(3);
        }
    }

    [Fact]
    public void Groups_whose_kids_share_one_long_name_join_inside_their_budget()
    {
        // The 2,000 kids of each part's group A share one name of 100,000 characters, the second's differing from the first's
        // in its last: looked up in a table, each kid of the second goes under the first's A at the cost of hashing its name
        // once, where comparing it with each kid of the first's would cost 4 × 10⁶ comparisons of the whole name, about twenty
        // seconds.
        const int Count = 2_000;
        var name = new string('x', 100_000);
        using var one = Group(name + "a");
        using var two = Group(name + "b");

        var started = ThreadCpuTime.Used;
        var (merged, _) = Merge(Joining, one, two);

        using (merged)
        {
            (ThreadCpuTime.Used - started).Should().BeLessThan(Budget);
            ((PdfDictionary)Form(merged).GetArray(PdfName.Get("Fields"))!.Resolved(0)).GetArray(PdfName.Kids)!.Should().HaveCount(2 * Count);
        }

        static PdfDocument Group(string name)
        {
            var kids = new StringBuilder();

            for (var i = 0; i < Count; i++)
            {
                kids.Append(9 + i).Append(" 0 R ");
            }

            var builder = new TestPdfBuilder()
                .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /AcroForm 5 0 R >>")
                .WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 200 200] >>")
                .WithObject(3, $"<< /Type /Page /Parent 2 0 R /Annots [{kids}] >>")
                .WithObject(4, "<< /Type /Page /Parent 2 0 R >>")
                .WithObject(5, "<< /Fields [7 0 R] >>")
                .WithObject(6, "<< >>")
                .WithObject(7, $"<< /T (A) /Kids [{kids}] >>")
                .WithObject(8, $"({name})");

            for (var i = 0; i < Count; i++)
            {
                builder.WithObject(9 + i, "<< /Type /Annot /Subtype /Widget /FT /Tx /T 8 0 R /Parent 7 0 R /Rect [0 0 1 1] >>");
            }

            return new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
        }
    }

    [Fact]
    public void A_join_whose_token_is_canceled_stops_before_its_first_pair()
    {
        // The token is canceled as the copy begins, before the join is made: its first pair checks it, where going on would
        // refuse the two fields' types.
        using var one = Form(Text("Nom", "1"));
        using var two = Form(("<< /Type /Annot /Subtype /Widget /FT /Btn /T (Nom) /V /Off /Rect [0 0 1 1] /P 3 0 R >>", 0));
        using var cancellation = new CancellationTokenSource();
        var progress = new CancelingProgress(cancellation, PdfProgressStage.Writing);

        var act = () => PageAssemblyWriter.Write(Parts([one, two]), new MemoryStream(), null, new OperationMonitor(progress, cancellation.Token), Joining);

        act.Should().Throw<OperationCanceledException>();
    }

    [Fact]
    public void A_parted_field_whose_name_other_fields_share_names_one_object_with_them()
    {
        // The first part's X and its G.X share one /T: X, parted from its widget when the second part joins it, names the
        // object G.X names.
        using var one = Built(
            "<< /Fields [7 0 R 9 0 R] >>",
            "7 0 R 10 0 R",
            (7, "<< /Type /Annot /Subtype /Widget /FT /Tx /T 20 0 R /V (1) /Rect [0 0 1 1] /P 3 0 R >>"),
            (9, "<< /T (G) /Kids [10 0 R] >>"),
            (10, "<< /Type /Annot /Subtype /Widget /FT /Tx /T 20 0 R /V (g) /Parent 9 0 R /Rect [0 0 1 1] /P 3 0 R >>"),
            (20, "(X)"));
        using var two = Form(Text("X", "2"));

        var (merged, _) = Merge(Joining, one, two);

        using (merged)
        {
            var fields = Form(merged).GetArray(PdfName.Get("Fields"))!;
            var x = (PdfDictionary)fields.Resolved(0);
            x.GetArray(PdfName.Kids)!.Should().HaveCount(2);
            var name = (PdfReference)x.GetRaw(PdfName.Get("T"))!;
            var kid = Kid((PdfDictionary)fields.Resolved(1), "X");
            ((PdfReference)kid.GetRaw(PdfName.Get("T"))!).Id.Should().Be(name.Id);
        }
    }

    [Theory]
    [InlineData(PdfFieldCollisionPolicy.Refuse)]
    [InlineData(PdfFieldCollisionPolicy.Join)]
    public void Names_of_one_first_piece_that_the_rule_does_not_collide_are_written_as_they_are(PdfFieldCollisionPolicy policy)
    {
        using var first = Form(Text("a.b", "1"));
        using var second = Form(Text("a.c", "2"));

        var (merged, result) = Merge(new AssemblySettings { FieldCollision = policy }, first, second);

        using (merged)
        {
            Values(merged).Should().Equal(("a.b", "1"), ("a.c", "2"));
            result.Report.Entries.Should().NotContain(entry => entry.Code == PdfOperationCode.FieldJoined || entry.Code == PdfOperationCode.FieldRenamed);
        }
    }

    [Theory]
    [InlineData("a.b", "a.b.c")]
    [InlineData("a.b.c", "a.b")]
    [InlineData("a", "a.b")]
    [InlineData("a.b", "a")]
    [InlineData("a.b|a.b.c-", "a.b.c.d")]
    public void Names_the_rule_collides_are_refused(string first, string second)
    {
        using var one = Form([.. first.Split('|').Select(name => Text(name, "1"))]);
        using var two = Form(Text(second, "2"));

        var act = () => Write(new AssemblySettings { FieldCollision = PdfFieldCollisionPolicy.Refuse }, one, two);

        act.Should().Throw<InvalidOperationException>().WithMessage("*refuse*");
    }

    [Theory]
    [InlineData("a.b-|a.c", "a.b.c")]
    [InlineData("a.b-", "a.b")]
    [InlineData("a.a|.b", "a.b")]
    public void Names_that_share_a_start_the_rule_does_not_collide_are_not_refused(string first, string second)
    {
        using var one = Form([.. first.Split('|').Select(name => Text(name, "1"))]);
        using var two = Form(Text(second, "2"));

        var (merged, _) = Merge(new AssemblySettings { FieldCollision = PdfFieldCollisionPolicy.Refuse }, one, two);

        using (merged)
        {
            Values(merged).Select(value => value.Name).Should().Contain(second);
        }
    }

    [Fact]
    public void Equal_names_holding_a_period_are_joined()
    {
        using var first = Form(Text("a.b", "1"));
        using var second = Form(Text("a.b", "2"));

        var (merged, result) = Merge(Joining, first, second);

        using (merged)
        {
            Values(merged).Should().Equal(("a.b", "1"));
            result.Report.Count(PdfOperationCode.FieldJoined).Should().Be(1);
        }
    }

    [Fact]
    public void A_name_sharing_ever_longer_starts_with_names_added_is_tested_by_the_rule()
    {
        // The first part writes a.b-, a.b.b-, a.b.b.b-… each sorting just below a longer prefix of the second's name, so that
        // its test meets each in turn, and finds no name that the second's starts with, a period next.
        const int Count = 500;
        var names = Enumerable.Range(1, Count).Select(length => string.Concat(string.Join('.', Enumerable.Repeat("b", length)).Insert(0, "a."), "-")).ToArray();
        using var one = Form([.. names.Select(name => Text(name, "1"))]);
        using var two = Form(Text("a." + string.Join('.', Enumerable.Repeat("b", Count + 1)), "2"));

        var (merged, _) = Merge(new AssemblySettings { FieldCollision = PdfFieldCollisionPolicy.Refuse }, one, two);

        using (merged)
        {
            Values(merged).Should().HaveCount(Count + 1);
        }
    }

    /// <summary>The kid of <paramref name="group"/> whose partial name is <paramref name="name"/>.</summary>
    private static PdfDictionary Kid(PdfDictionary group, string name)
    {
        var kids = group.GetArray(PdfName.Kids)!;

        for (var i = 0; i < kids.Count; i++)
        {
            if (kids.Resolved(i) is PdfDictionary kid && kid.GetText(PdfName.Get("T")) == name)
            {
                return kid;
            }
        }

        throw new InvalidOperationException($"No kid is named {name}.");
    }

    /// <summary>A value written as a test reads it: a name with its slash, a string in parentheses, a number; null for none.</summary>
    private static string? Written(PdfObject? value) => value switch
    {
        null => null,
        PdfName name => "/" + name.Value,
        PdfString text => $"({text.ToText()})",
        PdfInteger integer => integer.Value.ToString(CultureInfo.InvariantCulture),
        _ => value.ToString(),
    };

    /// <summary>Cancels a token when the operation starts a stage.</summary>
    private sealed class CancelingProgress(CancellationTokenSource cancellation, PdfProgressStage stage) : IProgress<PdfProgress>
    {
        public void Report(PdfProgress value)
        {
            if (value.Stage == stage)
            {
                cancellation.Cancel();
            }
        }
    }
}
