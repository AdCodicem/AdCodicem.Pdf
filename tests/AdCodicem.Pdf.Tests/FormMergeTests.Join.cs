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
    [InlineData("/V /Yes", "/V /Yes", "V", null)]
    [InlineData("/DA (/Helv 12 Tf 0 g                                                                      )", "/DA (/Helv 12 Tf 0 g                                                                      )", "DA", "(/Helv 12 Tf 0 g                                                                      )")]
    [InlineData("/V (vvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvv)", "/V (vvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvv)", "V", "(vvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvvv)")]
    [InlineData("", "/V [(a) (b)]", "V", "[(a) (b)]")]
    [InlineData("/V [(a)]", "/V [(a)]", "V", "[(a)]")]
    [InlineData("", "/DV << /A 1 >>", "DV", "<< /A 1 >>")]
    [InlineData("/DA (/Helv 12 Tf 0 g                                                                        )", "/DA (/Helv 12 Tf 0 g)", "DA", "(/Helv 12 Tf 0 g)")]
    public void A_kid_a_join_puts_under_an_earlier_group_keeps_what_it_inherited_where_the_groups_differ(string first, string second, string key, string? written)
    {
        // The second part's group A is joined to the first's and dropped: its kid c goes under the first's A, and holds what it
        // inherited from its own A — or from its form, which writes /Helv 0 Tf 0 g as the first's does — where the first's A
        // gives another, or one alike only past 64 bytes, an array or a dictionary.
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
            Written(c.GetRaw(PdfName.Get(key)).Resolved()).Should().Be(written);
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_long_default_appearance_kids_keep_is_one_object_they_all_name(bool indirect)
    {
        var appearance = "/Helv 12 Tf 0 g" + new string(' ', 100);
        using var one = Form(
            ("<< /T (A) /Kids [8 0 R] >>", -1),
            ("<< /Type /Annot /Subtype /Widget /FT /Tx /T (b) /V (1) /Parent 7 0 R /Rect [0 0 1 1] /P 3 0 R >>", 0));
        using var two = Built(
            "<< /Fields [7 0 R] /DR << /Font << /Helv 6 0 R >> >> /DA (/Helv 0 Tf 0 g) >>",
            string.Empty,
            (6, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"),
            (7, $"<< /T (A) /Kids [8 0 R 9 0 R] /DA {(indirect ? "10 0 R" : $"({appearance})")} >>"),
            (8, "<< /Type /Annot /Subtype /Widget /FT /Tx /T (c) /Parent 7 0 R /Rect [0 0 1 1] /P 3 0 R >>"),
            (9, "<< /Type /Annot /Subtype /Widget /FT /Tx /T (d) /Parent 7 0 R /Rect [0 0 1 1] /P 3 0 R >>"),
            (10, $"({appearance})"));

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

    [Theory]
    [InlineData("/K << /S /JavaScript /JS (keystroke) >> /E << /S /JavaScript /JS (enter) >>", "E")]
    [InlineData("/K << /S /JavaScript /JS (keystroke) >>", null)]
    public void A_widget_joined_loses_its_field_s_triggers_and_the_report_says_so(string actions, string? kept)
    {
        using var one = Form(Text("Nom", "Dupont"));
        using var two = Form(($"<< /Type /Annot /Subtype /Widget /FT /Tx /T (Nom) /V (Martin) /Rect [0 0 1 1] /P 3 0 R /AA << {actions} >> >>", 0));

        var (merged, result) = Merge(Joining, one, two);

        using (merged)
        {
            var field = (PdfDictionary)Form(merged).GetArray(PdfName.Get("Fields"))!.Resolved(0);
            var widget = (PdfDictionary)field.GetArray(PdfName.Kids)!.Resolved(1);
            string[] expected = kept is null ? [] : [kept];
            (widget.GetDictionary(PdfName.Get("AA"))?.Keys.Select(key => key.Value) ?? []).Should().Equal(expected);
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
    public void Fields_joined_and_dropped_that_share_their_actions_lose_their_triggers_and_the_report_says_so()
    {
        using var one = Form(Text("Nom", "Dupont"), Text("Prenom", "Jean"));
        using var two = Built(
            "<< /Fields [7 0 R 9 0 R] /DR << /Font << /Helv 6 0 R >> >> /DA (/Helv 0 Tf 0 g) >>",
            string.Empty,
            (6, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"),
            (7, "<< /FT /Tx /T (Nom) /V (Martin) /AA 20 0 R /Kids [8 0 R] >>"),
            (8, "<< /Type /Annot /Subtype /Widget /Parent 7 0 R /Rect [0 0 1 1] /P 3 0 R >>"),
            (9, "<< /FT /Tx /T (Prenom) /V (Paul) /AA 20 0 R /Kids [10 0 R] >>"),
            (10, "<< /Type /Annot /Subtype /Widget /Parent 9 0 R /Rect [0 0 1 1] /P 3 0 R >>"),
            (20, "<< /V << /S /JavaScript /JS (validate) >> >>"));

        var (merged, result) = Merge(Joining, one, two);

        using (merged)
        {
            result.Report.Entries.Where(entry => entry.Code == PdfOperationCode.FieldJoined)
                .Should().HaveCount(2).And.OnlyContain(entry => entry.Message.Contains("field actions", StringComparison.Ordinal));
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
        // The 5,000 kids of each part's group A share one name of four million characters, the second's differing from the
        // first's in its last: the table hashes it once for each part, where hashing it for each kid would take about twenty
        // seconds, and comparing it with each kid of the first's for each of the second's, days.
        const int Count = 5_000;
        var name = new string('x', 4_000_000);
        using var one = SharingOneName(name + "a", Count);
        using var two = SharingOneName(name + "b", Count);

        var started = ThreadCpuTime.Used;
        var (merged, _) = Merge(Joining, one, two);

        using (merged)
        {
            (ThreadCpuTime.Used - started).Should().BeLessThan(Budget);
            ((PdfDictionary)Form(merged).GetArray(PdfName.Get("Fields"))!.Resolved(0)).GetArray(PdfName.Kids)!.Should().HaveCount(2 * Count);
        }
    }

    [Fact]
    public void Kids_that_share_one_long_name_join_the_earlier_group_s_kid_of_that_name_inside_their_budget()
    {
        // The second part's 5,000 kids of A share one name of four million characters, which the first part's one kid of A
        // has: each joins that kid, the table finding the name by its hash once for the second part, where hashing and
        // comparing it again for each kid would take about twenty seconds.
        const int Count = 5_000;
        var name = new string('x', 4_000_000);
        using var one = SharingOneName(name, 1);
        using var two = SharingOneName(name, Count);

        var started = ThreadCpuTime.Used;
        var (merged, _) = Merge(Joining, one, two);

        using (merged)
        {
            (ThreadCpuTime.Used - started).Should().BeLessThan(Budget);
            var group = (PdfDictionary)Form(merged).GetArray(PdfName.Get("Fields"))!.Resolved(0);
            ((PdfDictionary)group.GetArray(PdfName.Kids)!.Resolved(0)).GetArray(PdfName.Kids)!
                .Should().HaveCount(Count + 1, "the first part's widget, parted from its field, and the second part's");
        }
    }

    [Fact]
    public void Kids_joined_deep_down_resolve_the_groups_above_them_once_inside_their_budget()
    {
        // Each part nests 10,000 groups g; the second part's deepest holds 10,000 kids of names of their own, each put under
        // the first part's deepest: what they inherited is resolved through the groups above them once for all, where
        // resolving it for each kid would read each group again for each, past what the reader keeps.
        const int Depth = 10_000;
        const int Count = 10_000;
        using var one = Nested("a", 1);
        using var two = Nested("k", Count);

        var started = ThreadCpuTime.Used;
        var (merged, _) = Merge(Joining, one, two);

        using (merged)
        {
            (ThreadCpuTime.Used - started).Should().BeLessThan(Budget);
            var group = (PdfDictionary)Form(merged).GetArray(PdfName.Get("Fields"))!.Resolved(0);

            for (var i = 1; i < Depth; i++)
            {
                group = (PdfDictionary)group.GetArray(PdfName.Kids)!.Resolved(0);
            }

            group.GetArray(PdfName.Kids)!.Should().HaveCount(Count + 1);
        }

        static PdfDocument Nested(string kid, int count)
        {
            var objects = new List<(int Number, string Body)>(Depth + count);
            var kids = new StringBuilder();

            for (var i = 0; i < count; i++)
            {
                kids.Append(7 + Depth + i).Append(" 0 R ");
            }

            for (var i = 0; i < Depth; i++)
            {
                var parent = i > 0 ? string.Create(CultureInfo.InvariantCulture, $" /Parent {6 + i} 0 R") : string.Empty;
                var below = i + 1 < Depth ? string.Create(CultureInfo.InvariantCulture, $"{8 + i} 0 R") : kids.ToString();
                objects.Add((7 + i, $"<< /T (g){parent} /Kids [{below}] >>"));
            }

            for (var i = 0; i < count; i++)
            {
                objects.Add((7 + Depth + i, string.Create(
                    CultureInfo.InvariantCulture,
                    $"<< /Type /Annot /Subtype /Widget /FT /Tx /T ({kid}{i}) /Parent {6 + Depth} 0 R /Rect [0 0 1 1] >>")));
            }

            return Built("<< /Fields [7 0 R] >>", string.Empty, [.. objects]);
        }
    }

    [Fact]
    public void A_field_whose_named_kid_is_left_out_with_its_page_joins_as_a_field()
    {
        // The first part's F has a widget on the page copied and a kid x on the page left out: what is copied of it is a
        // field, which the second part's F joins.
        using var one = Built(
            "<< /Fields [7 0 R] >>",
            "8 0 R",
            (7, "<< /FT /Tx /T (F) /Kids [8 0 R 9 0 R] >>"),
            (8, "<< /Type /Annot /Subtype /Widget /Parent 7 0 R /Rect [0 0 1 1] /P 3 0 R >>"),
            (9, "<< /Type /Annot /Subtype /Widget /T (x) /Parent 7 0 R /Rect [0 0 1 1] /P 4 0 R >>"));
        using var two = Form(Text("F", "2"));
        var output = new MemoryStream();

        _ = PageAssemblyWriter.Write([new(one, [0]), new(two, [0])], output, null, default, Joining);

        using var merged = new PdfReader().Open(output.ToArray());
        var fields = Form(merged).GetArray(PdfName.Get("Fields"))!;
        fields.Should().HaveCount(1);
        ((PdfDictionary)fields.Resolved(0)).GetArray(PdfName.Kids)!.Should().HaveCount(2, "the first part's widget, and the second part's");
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
    public void A_refusal_whose_token_is_canceled_stops_before_its_first_name()
    {
        // The token is canceled as the copy begins, before the names are tested: the first name checks it, where going on would
        // refuse the second part's Nom.
        using var one = Form(Text("Nom", "1"));
        using var two = Form(Text("Nom", "2"));
        using var cancellation = new CancellationTokenSource();
        var progress = new CancelingProgress(cancellation, PdfProgressStage.Writing);
        var refusing = new AssemblySettings { FieldCollision = PdfFieldCollisionPolicy.Refuse };

        var act = () => PageAssemblyWriter.Write(Parts([one, two]), new MemoryStream(), null, new OperationMonitor(progress, cancellation.Token), refusing);

        act.Should().Throw<OperationCanceledException>();
    }

    [Fact]
    public void A_join_checks_its_token_for_each_pair_and_each_kid_it_moves()
    {
        // The second part's G joins the first's: G and each of its 100 fields pair with the first's, each field is a kid of G,
        // and each widget a kid moved, checks the same parts do not make where the second's group is H. Both end in the
        // refusal of a last field Z, of another type in each part.
        const int Fields = 100;

        (ChecksBefore("G") - ChecksBefore("H")).Should().BeGreaterThanOrEqualTo((3 * Fields) + 1);

        static long ChecksBefore(string group)
        {
            // The last check a canceling monitor reaches before the refusal, the first one past it refusing rather than canceling.
            var (low, high) = (1L, 1L << 20);

            while (low < high)
            {
                var middle = (low + high) / 2;
                using var one = Grouped("G", "/FT /Tx");
                using var two = Grouped(group, "/FT /Btn");

                var thrown = FluentActions
                    .Invoking(() => PageAssemblyWriter.Write(Parts([one, two]), new MemoryStream(), null, new OperationMonitor(null, default, middle), Joining))
                    .Should().Throw<Exception>().Which;

                if (thrown is OperationCanceledException)
                {
                    low = middle + 1;
                }
                else
                {
                    thrown.Should().BeOfType<InvalidOperationException>().Which.Message.Should().Contain("“Z” of part 1 is of another type");
                    high = middle;
                }
            }

            return low - 1;
        }

        static PdfDocument Grouped(string group, string last)
        {
            var objects = new List<(int Number, string Body)>
            {
                (7, string.Create(CultureInfo.InvariantCulture, $"<< /T ({group}) /Kids [{string.Join(' ', Enumerable.Range(0, Fields).Select(i => $"{10 + (2 * i)} 0 R"))}] >>")),
                (8, $"<< /Type /Annot /Subtype /Widget /T (Z) {last} /Rect [0 0 1 1] >>"),
            };

            for (var i = 0; i < Fields; i++)
            {
                objects.Add((10 + (2 * i), string.Create(CultureInfo.InvariantCulture, $"<< /T (f{i}) /FT /Tx /Parent 7 0 R /Kids [{11 + (2 * i)} 0 R] >>")));
                objects.Add((11 + (2 * i), string.Create(CultureInfo.InvariantCulture, $"<< /Type /Annot /Subtype /Widget /Parent {10 + (2 * i)} 0 R /Rect [0 0 1 1] >>")));
            }

            return Built("<< /Fields [7 0 R 8 0 R] >>", string.Empty, [.. objects]);
        }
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
    [InlineData("a.b/", "a.b")]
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

    [Fact]
    public void Many_names_sharing_ever_longer_starts_with_many_names_added_are_tested_inside_their_budget()
    {
        // The first part writes a.0, a.a.0, a.a.a.0… each sharing a longer start with the second's names, a.a.….a.b0,
        // a.a.….a.b1…: a test that met each start in turn would cost the names of the first part for each of the second's,
        // about half a minute. The second's last name is the first's last, which the merge refuses.
        const int Depth = 2_500;
        var stem = new StringBuilder("a");
        var first = new List<(string Body, int Page)>(Depth);

        for (var i = 1; i < Depth; i++)
        {
            first.Add(Text(stem + ".0", "1", -1));
            stem.Append(".a");
        }

        var last = stem + ".0";
        first.Add(Text(last, "1", -1));
        var second = new List<(string Body, int Page)>(Depth);

        for (var i = 0; i < Depth - 1; i++)
        {
            second.Add(Text(string.Create(CultureInfo.InvariantCulture, $"{stem}.b{i}"), "2", -1));
        }

        second.Add(Text(last, "2", -1));
        using var one = Form([.. first]);
        using var two = Form([.. second]);

        var started = ThreadCpuTime.Used;
        var act = () => Write(new AssemblySettings { FieldCollision = PdfFieldCollisionPolicy.Refuse }, one, two);

        act.Should().Throw<InvalidOperationException>().WithMessage("*of part 1 collides*");
        (ThreadCpuTime.Used - started).Should().BeLessThan(Budget);
    }

    [Fact]
    public void A_default_appearance_groups_share_and_a_rename_rewrites_is_written_once_for_the_kids_joins_move()
    {
        // The second part's groups share one /DA of 100 KB, rewritten for its /Helv, which the first part's is not: each group
        // is joined to the first's and dropped, its kid keeping the /DA it inherited, which is one object.
        const int Count = 200;
        var appearance = "/Helv 12 Tf 0 g" + new string(' ', 100_000);
        using var one = Groups(Count, "Helvetica", string.Empty, "b", null);
        using var two = Groups(Count, "Courier", $" /DA {7 + (2 * Count)} 0 R", "c", (7 + (2 * Count), $"({appearance})"));

        var bytes = Write(Joining, one, two);

        bytes.Length.Should().BeLessThan(4 * appearance.Length);
        using var merged = new PdfReader().Open(bytes);
        var fields = Form(merged).GetArray(PdfName.Get("Fields"))!;
        var appearances = Enumerable.Range(0, Count).Select(i => ((PdfReference)Kid((PdfDictionary)fields.Resolved(i), "c").GetRaw(PdfName.Get("DA"))!).Id).Distinct().ToList();
        appearances.Should().ContainSingle();
        ((PdfString)merged.GetObject(appearances[0])!).ToText().Should().StartWith("/Helv_2 12 Tf");
    }

    [Fact]
    public void A_value_a_group_gives_the_kids_a_join_moves_is_written_once()
    {
        const int Count = 400;
        var value = new string('v', 100_000);
        using var one = Form(
            ("<< /T (A) /Kids [8 0 R] >>", -1),
            ("<< /Type /Annot /Subtype /Widget /FT /Tx /T (b) /Parent 7 0 R /Rect [0 0 1 1] /P 3 0 R >>", 0));
        var kids = new List<(string Body, int Page)>
        {
            ($"<< /T (A) /V ({value}) /Kids [{string.Join(' ', Enumerable.Range(8, Count).Select(number => $"{number} 0 R"))}] >>", -1),
        };
        kids.AddRange(Enumerable.Range(0, Count).Select(i => ($"<< /Type /Annot /Subtype /Widget /FT /Tx /T (c{i}) /Parent 7 0 R /Rect [0 0 1 1] /P 3 0 R >>", 0)));
        using var two = Form([.. kids]);

        var bytes = Write(Joining, one, two);

        bytes.Length.Should().BeLessThan(4 * value.Length);
        using var merged = new PdfReader().Open(bytes);
        var group = (PdfDictionary)Form(merged).GetArray(PdfName.Get("Fields"))!.Resolved(0);
        Enumerable.Range(0, Count).Select(i => ((PdfReference)Kid(group, $"c{i}").GetRaw(PdfName.Get("V"))!).Id).Distinct().Should().ContainSingle();
        Kid(group, "c0").GetText(PdfName.Get("V")).Should().Be(value);
    }

    [Fact]
    public void Values_groups_inherit_in_both_parts_are_carried_and_written_once_inside_their_budget()
    {
        // Under each part's R, a thousand groups inherit its /V of 200,000 entries, equal in both: each of the second's goes
        // under the first's of its name with its kid, which names the second's value, written once — two values past 64
        // bytes are alike only as one object. Carried and compared for each group and kid, the values would take about ten
        // gigabytes.
        const int Count = 1_000;
        var value = "[" + string.Concat(Enumerable.Repeat("(a) ", 200_000)) + "]";
        using var one = Nested("b");
        using var two = Nested("c");

        var started = ThreadCpuTime.Used;
        var bytes = Write(Joining, one, two);

        (ThreadCpuTime.Used - started).Should().BeLessThan(Budget);
        bytes.Length.Should().BeLessThan(3 * value.Length);
        using var merged = new PdfReader().Open(bytes);
        var r = (PdfDictionary)Form(merged).GetArray(PdfName.Get("Fields"))!.Resolved(0);
        r.GetArray(PdfName.Kids)!.Should().HaveCount(Count);
        Enumerable.Range(0, Count).Select(i => ((PdfReference)Kid(Kid(r, $"S{i}"), "c").GetRaw(PdfName.Get("V"))!).Id).Distinct().Should().ContainSingle();

        PdfDocument Nested(string kid)
        {
            var objects = new List<(int Number, string Body)>
            {
                (6, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"),
                (7, $"<< /T (R) /FT /Ch /Ff 2097152 /V {value} /Kids [{string.Join(' ', Enumerable.Range(0, Count).Select(i => $"{8 + (2 * i)} 0 R"))}] >>"),
            };

            for (var i = 0; i < Count; i++)
            {
                objects.Add((8 + (2 * i), $"<< /T (S{i}) /Parent 7 0 R /Kids [{9 + (2 * i)} 0 R] >>"));
                objects.Add((9 + (2 * i), $"<< /Type /Annot /Subtype /Widget /T ({kid}) /Parent {8 + (2 * i)} 0 R /Rect [0 0 1 1] /P 3 0 R >>"));
            }

            return Built("<< /Fields [7 0 R] /DR << /Font << /Helv 6 0 R >> >> /DA (/Helv 0 Tf 0 g) >>", string.Empty, [.. objects]);
        }
    }

    [Theory]
    [InlineData("/E", false)]
    [InlineData("/K", true)]
    public void Actions_joined_widgets_share_are_written_once(string trigger, bool lost)
    {
        // Four hundred widgets of the second part share one /AA of 1 MB: each joins the first's field of its name. The
        // trigger, written once where the widgets keep it, is not written where they lose it.
        const int Count = 400;
        var script = new string('s', 1_000_000);
        using var one = Form([.. Enumerable.Range(0, Count).Select(i => Text(string.Create(CultureInfo.InvariantCulture, $"N{i}"), "1"))]);
        var widgets = Enumerable.Range(0, Count)
            .Select(i => (Number: 7 + i, Body: $"<< /Type /Annot /Subtype /Widget /FT /Tx /T (N{i}) /V (2) /AA {7 + Count} 0 R /Rect [0 0 1 1] /P 3 0 R >>"))
            .Append((7 + Count, $"<< {trigger} << /S /JavaScript /JS ({script}) >> /Fo << /S /JavaScript /JS (focus) >> >>"))
            .Prepend((6, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"));
        using var two = Built(
            $"<< /Fields [{string.Join(' ', Enumerable.Range(7, Count).Select(number => $"{number} 0 R"))}] /DR << /Font << /Helv 6 0 R >> >> /DA (/Helv 0 Tf 0 g) >>",
            string.Empty,
            [.. widgets]);

        var output = new MemoryStream();
        var result = PageAssemblyWriter.Write(Parts([one, two]), output, null, default, Joining);

        output.Length.Should().BeInRange(lost ? 0 : script.Length, lost ? script.Length : 2L * script.Length);
        using var merged = new PdfReader().Open(output.ToArray());
        var fields = Form(merged).GetArray(PdfName.Get("Fields"))!;
        var actions = Enumerable.Range(0, Count).Select(i => (PdfReference)((PdfDictionary)((PdfDictionary)fields.Resolved(i)).GetArray(PdfName.Kids)!.Resolved(1)).GetRaw(PdfName.Get("AA"))!).ToList();
        actions.Select(reference => reference.Id).Distinct().Should().ContainSingle();
        ((PdfDictionary)merged.GetObject(actions[0].Id)!).ContainsKey(PdfName.Get("K")).Should().BeFalse();
        result.Report.Entries.Count(entry => entry.Code == PdfOperationCode.FieldJoined && entry.Message.Contains("field actions", StringComparison.Ordinal)).Should().Be(lost ? Count : 0);
    }

    [Fact]
    public void Field_triggers_fields_parted_from_their_widgets_share_are_written_once()
    {
        // Fifty fields of the first part, each merged with its widget, share one /AA of 1 MB whose /K is a field's trigger:
        // each is parted from its widget as the second part's field of its name joins it, and names the one object its
        // field's half is written in.
        const int Count = 50;
        var script = new string('s', 1_000_000);
        var fields = Enumerable.Range(0, Count)
            .Select(i => (Number: 7 + i, Body: $"<< /Type /Annot /Subtype /Widget /FT /Tx /T (N{i}) /V (1) /AA {7 + Count} 0 R /Rect [0 0 1 1] /P 3 0 R >>"))
            .Append((7 + Count, $"<< /K << /S /JavaScript /JS ({script}) >> /Fo << /S /JavaScript /JS (focus) >> >>"))
            .Prepend((6, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"));
        using var one = Built(
            $"<< /Fields [{string.Join(' ', Enumerable.Range(7, Count).Select(number => $"{number} 0 R"))}] /DR << /Font << /Helv 6 0 R >> >> /DA (/Helv 0 Tf 0 g) >>",
            string.Empty,
            [.. fields]);
        using var two = Form([.. Enumerable.Range(0, Count).Select(i => Text(string.Create(CultureInfo.InvariantCulture, $"N{i}"), "2"))]);

        var output = new MemoryStream();
        _ = PageAssemblyWriter.Write(Parts([one, two]), output, null, default, Joining);

        output.Length.Should().BeInRange(script.Length, 2L * script.Length);
        using var merged = new PdfReader().Open(output.ToArray());
        var listed = Form(merged).GetArray(PdfName.Get("Fields"))!;
        var actions = Enumerable.Range(0, Count).Select(i => (PdfReference)((PdfDictionary)listed.Resolved(i)).GetRaw(PdfName.Get("AA"))!).ToList();
        actions.Select(reference => reference.Id).Distinct().Should().ContainSingle();
        ((PdfDictionary)merged.GetObject(actions[0].Id)!).ContainsKey(PdfName.Get("K")).Should().BeTrue();
    }

    /// <summary>
    /// The exact rule's test of a name against many names that hold a period, timed alone: names that differ in what they
    /// start with cost what names that differ elsewhere do.
    /// </summary>
    [Collection(TimingCollection.Name)]
    public sealed class NameStarts
    {
        [Fact]
        public void Names_that_differ_by_leading_nuls_cost_what_names_that_differ_otherwise_do()
        {
            // The first part writes ¤a.a, ¤a.a.a… and ¤¤a.a, the second a.a.….x many times: each start of the second's names
            // is tested once, whether ¤ is a NUL, which a hash that let it count for nothing would take for the start, or #.
            var nul = Measure('\0');
            var other = Measure('#');

            nul.Should().BeLessThan((3 * other) + TimeSpan.FromMilliseconds(250));
        }

        private static TimeSpan Measure(char mark)
        {
            const int Depth = 2_000;
            var stem = new StringBuilder("a");
            var first = new List<(string Body, int Page)> { Text("a.z", "1", -1), Text($"{mark}{mark}a.a", "1", -1) };

            for (var i = 1; i < Depth; i++)
            {
                stem.Append(".a");
                first.Add(Text(mark + stem.ToString(), "1", -1));
            }

            var second = new List<(string Body, int Page)>(Depth);

            for (var i = 0; i < Depth; i++)
            {
                second.Add(Text(stem + ".x", "2", -1));
            }

            second.Add(Text("a.z", "2", -1));
            using var one = Form([.. first]);
            using var two = Form([.. second]);

            var started = ThreadCpuTime.Used;
            var act = () => Write(new AssemblySettings { FieldCollision = PdfFieldCollisionPolicy.Refuse }, one, two);

            act.Should().Throw<InvalidOperationException>().WithMessage("*“a.z” of part 1 collides*");
            return ThreadCpuTime.Used - started;
        }
    }

    /// <summary>A field many kids of a later part join is tested once for being one, whatever the number of its widgets.</summary>
    [Collection(TimingCollection.Name)]
    public sealed class KidsJoinedToOneField
    {
        [Fact]
        public void A_field_many_kids_join_costs_what_a_field_of_one_widget_does()
        {
            // The first part's A holds f, which has 30,000 widgets, or one and a field beside A the others; the second part's A
            // holds 30,000 kids f, each joined to the first's: testing f again for each would read each of its widgets for each.
            var many = Measure(Count);
            var one = Measure(1);

            many.Should().BeLessThan((3 * one) + TimeSpan.FromMilliseconds(250));
        }

        private const int Count = 30_000;

        private static TimeSpan Measure(int widgets)
        {
            using var first = Document(widgets, first: true);
            using var second = Document(widgets, first: false);

            var started = ThreadCpuTime.Used;
            _ = Write(Joining, first, second);
            return ThreadCpuTime.Used - started;
        }

        /// <summary>
        /// The first part: A (7) holding f (8), f's widgets those of <paramref name="widgets"/> first, the others under O (9).
        /// The second: A holding <see cref="Count"/> widgets f.
        /// </summary>
        private static PdfDocument Document(int widgets, bool first)
        {
            var objects = new List<(int Number, string Body)>(Count + 3);
            var mine = new StringBuilder();
            var others = new StringBuilder();

            for (var i = 0; i < Count; i++)
            {
                (i < widgets ? mine : others).Append(10 + i).Append(" 0 R ");
            }

            if (first)
            {
                objects.Add((7, "<< /T (A) /Kids [8 0 R] >>"));
                objects.Add((8, $"<< /T (f) /FT /Tx /Parent 7 0 R /Kids [{mine}] >>"));
                objects.Add((9, $"<< /T (O) /FT /Tx /Kids [{others}] >>"));

                for (var i = 0; i < Count; i++)
                {
                    objects.Add((10 + i, string.Create(CultureInfo.InvariantCulture, $"<< /Type /Annot /Subtype /Widget /Parent {(i < widgets ? 8 : 9)} 0 R /Rect [0 0 1 1] >>")));
                }

                return Built("<< /Fields [7 0 R 9 0 R] >>", string.Empty, [.. objects]);
            }

            objects.Add((7, $"<< /T (A) /Kids [{mine}{others}] >>"));
            objects.Add((8, "(f)"));

            for (var i = 0; i < Count; i++)
            {
                objects.Add((10 + i, "<< /Type /Annot /Subtype /Widget /FT /Tx /T 8 0 R /Parent 7 0 R /Rect [0 0 1 1] >>"));
            }

            return Built("<< /Fields [7 0 R] >>", string.Empty, [.. objects]);
        }
    }

    /// <summary>
    /// A document whose form lists one group A of <paramref name="count"/> kids, widgets that share one <c>/T</c>,
    /// <paramref name="name"/>.
    /// </summary>
    private static PdfDocument SharingOneName(string name, int count)
    {
        var kids = new StringBuilder();

        for (var i = 0; i < count; i++)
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

        for (var i = 0; i < count; i++)
        {
            builder.WithObject(9 + i, "<< /Type /Annot /Subtype /Widget /FT /Tx /T 8 0 R /Parent 7 0 R /Rect [0 0 1 1] >>");
        }

        return new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
    }

    /// <summary>
    /// A document whose form lists <paramref name="count"/> groups A0, A1…, each with one kid named <paramref name="kid"/>,
    /// its <c>/Helv</c> the font <paramref name="font"/>, each group's entries <paramref name="entries"/>, and one more object.
    /// </summary>
    private static PdfDocument Groups(int count, string font, string entries, string kid, (int Number, string Body)? more)
    {
        var objects = new List<(int Number, string Body)> { (6, $"<< /Type /Font /Subtype /Type1 /BaseFont /{font} >>") };

        for (var i = 0; i < count; i++)
        {
            objects.Add((7 + (2 * i), $"<< /T (A{i}) /Kids [{8 + (2 * i)} 0 R]{entries} >>"));
            objects.Add((8 + (2 * i), $"<< /Type /Annot /Subtype /Widget /FT /Tx /T ({kid}) /Parent {7 + (2 * i)} 0 R /Rect [0 0 1 1] /P 3 0 R >>"));
        }

        if (more is { } extra)
        {
            objects.Add(extra);
        }

        return Built(
            $"<< /Fields [{string.Join(' ', Enumerable.Range(0, count).Select(i => $"{7 + (2 * i)} 0 R"))}] /DR << /Font << /Helv 6 0 R >> >> /DA (/Helv 0 Tf 0 g) >>",
            string.Empty,
            [.. objects]);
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
        PdfArray array => $"[{string.Join(' ', Enumerable.Range(0, array.Count).Select(i => Written(array[i])))}]",
        PdfDictionary dictionary => $"<< {string.Concat(dictionary.Select(entry => $"/{entry.Key.Value} {Written(entry.Value)} "))}>>",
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
