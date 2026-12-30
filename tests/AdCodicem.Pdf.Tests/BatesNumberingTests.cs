using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>Bates numbers put on an existing document (M09, slice 8): what each page says, across documents, and in the page labels.</summary>
public sealed class BatesNumberingTests
{
    private static readonly PdfStamper Stamper = new();

    [Theory]
    [InlineData(1, 1, "ABC", 6, "", "ABC000001")]
    [InlineData(9, 2, "ABC", 6, "", "ABC000009", "ABC000010")]
    [InlineData(99, 2, "", 3, "-X", "099-X", "100-X")]
    [InlineData(9, 2, "", 1, "", "9", "10")]
    [InlineData(999_999, 2, "ABC", 6, "", "ABC999999", "ABC1000000")]
    [InlineData(7, 1, "é ", 19, "", "é 0000000000000000007")]
    [InlineData(long.MaxValue - 2, 2, "", 19, "", "9223372036854775805", "9223372036854775806")]
    public void Numbers_are_padded_and_widen_past_their_digits(long first, int pages, string prefix, int digits, string suffix, params string[] expected)
    {
        using var document = Open(File(pages));
        var range = Stamper.Number(document, PdfBatesNumbering.CreateBuilder().Prefixed(prefix).PaddedTo(digits).Suffixed(suffix).Build(), PdfBatesNumber.Create(first));
        using var saved = Saved(document).Saved;

        Texts(saved).Should().Equal(expected);
        range.Should().Be(new PdfBatesRange(PdfBatesNumber.Create(first), pages, prefix, digits, suffix));
        range.TextOf(range.First).Should().Be(expected[0]);
        range.TextOf(range.Last!.Value).Should().Be(expected[^1]);
        range.Next.Value.Should().Be(first + pages);
    }

    [Fact]
    public void A_set_is_numbered_on_from_one_document_to_the_next()
    {
        var next = PdfBatesNumber.First;
        var said = new List<string?>();

        foreach (var pages in new[] { 2, 1, 3 })
        {
            using var document = Open(File(pages));
            next = Stamper.Number(document, PdfBatesNumbering.CreateBuilder().Prefixed("A").PaddedTo(2).Build(), next).Next;
            using var saved = Saved(document).Saved;
            said.AddRange(Texts(saved));
        }

        said.Should().Equal("A01", "A02", "A03", "A04", "A05", "A06");
        next.Value.Should().Be(7);
    }

    /// <summary>The number of the first page past the digits of the numbering, and the first page's where all are past them.</summary>
    [Theory]
    [InlineData(998, 4, 3, 2, "1000")]
    [InlineData(1000, 2, 3, 0, "1000")]
    [InlineData(5000, 2, 3, 0, "5000")]
    [InlineData(9, 2, 1, 1, "10")]
    public void A_number_wider_than_its_digits_is_reported_once(long first, int pages, int digits, int page, string text)
    {
        using var document = Open(File(pages));
        _ = Stamper.Number(document, PdfBatesNumbering.CreateBuilder().PaddedTo(digits).Build(), PdfBatesNumber.Create(first));
        var (saved, result) = Saved(document);
        saved.Dispose();

        var entry = result.Report.Entries.Should().ContainSingle().Subject;
        entry.Code.Should().Be(PdfOperationCode.BatesWidened);
        entry.PageIndex.Should().Be((PdfPageIndex)page);
        entry.Message.Should().Be($"From the page at index {page} on, the Bates numbers have more than {(digits == 1 ? "1 digit" : $"{digits} digits")}: {text} is the first.");
    }

    [Fact]
    public void A_number_as_wide_as_its_digits_is_not_reported()
    {
        using var document = Open(File(2));
        _ = Stamper.Number(document, PdfBatesNumbering.CreateBuilder().PaddedTo(3).RefuseOverflow().Build(), PdfBatesNumber.Create(998));
        var (saved, result) = Saved(document);
        using (saved)
        {
            Texts(saved).Should().Equal("998", "999");
            result.Report.IsEmpty.Should().BeTrue();
        }
    }

    [Fact]
    public void A_numbering_that_refuses_to_widen_changes_nothing()
    {
        using var document = Open(File(2, catalog: "/PageLabels << /Nums [0 << /S /r >>] >>"));
        var numbering = PdfBatesNumbering.CreateBuilder().PaddedTo(3).RefuseOverflow().MirrorInPageLabels().Build();
        FluentActions.Invoking(() => Stamper.Number(document, numbering, PdfBatesNumber.Create(999))).Should().Throw<OverflowException>().WithMessage("*1000*3 digits*PaddedTo*WidenOnOverflow*");
        document.Changes.Should().BeNull();
    }

    [Fact]
    public void Numbers_that_leave_none_after_them_are_refused()
    {
        using var document = Open(File(2));
        var numbering = new PdfBatesNumbering { Digits = 19 };
        FluentActions.Invoking(() => Stamper.Number(document, numbering, PdfBatesNumber.Create(long.MaxValue - 1))).Should().Throw<OverflowException>().WithMessage("*9223372036854775807*");
        document.Changes.Should().BeNull();
        Stamper.Number(document, numbering, PdfBatesNumber.Create(long.MaxValue - 2)).Next.Value.Should().Be(long.MaxValue);
    }

    [Fact]
    public void Pages_are_numbered_in_the_documents_order_each_once()
    {
        using var document = Open(File(5));
        var range = Stamper.Number(document, PdfBatesNumbering.CreateBuilder().PaddedTo(1).OnPages(4, 1, 1, 2).Build(), PdfBatesNumber.First);
        using var saved = Saved(document).Saved;
        range.Count.Should().Be(3);
        Enumerable.Range(0, 5).Select(page => TextOf(saved, page)).Should().Equal(null, "1", "2", null, "3");
    }

    [Fact]
    public void No_page_named_leaves_the_document_as_it_is()
    {
        using var document = Open(File(1));
        var range = Stamper.Number(document, PdfBatesNumbering.CreateBuilder().OnPages(PdfPageSelection.Parse("1-z:even")).MirrorInPageLabels().Build(), PdfBatesNumber.Create(12));
        range.Count.Should().Be(0);
        range.Last.Should().BeNull();
        range.Next.Value.Should().Be(12);
        range.ToString().Should().Be("none, next 000012");
        document.Changes.Should().BeNull();
    }

    [Fact]
    public void A_page_the_tree_lists_twice_has_one_number()
    {
        using var document = Open(File([10, 11, 10]));
        var range = Stamper.Number(document, PdfBatesNumbering.CreateBuilder().PaddedTo(1).MirrorInPageLabels().Build(), PdfBatesNumber.First);
        range.Count.Should().Be(2);
        Labels(document).Should().Equal("1", "2", "1");
    }

    [Fact]
    public void A_number_follows_its_page()
    {
        using var document = Open(File(4));
        _ = Stamper.Number(document, PdfBatesNumbering.CreateBuilder().Prefixed("N").PaddedTo(2).MirrorInPageLabels().Build(), PdfBatesNumber.First);
        document.Pages.Move((PdfPageIndex)3, (PdfPageIndex)0);
        document.Pages.RemoveAt((PdfPageIndex)1);
        Labels(document).Should().Equal("N04", "N02", "N03");
        using var saved = Saved(document).Saved;
        Texts(saved).Should().Equal("N04", "N02", "N03");
        Labels(saved).Should().Equal("N04", "N02", "N03");
    }

    /// <summary>What ranges say the labels: another where the number gains a digit that takes the place of a zero, which the prefix holds.</summary>
    [Theory]
    [InlineData(9, 2, 6, "0 D 00000|9", "1 D 0000|10")]
    [InlineData(99, 2, 3, "0 D 0|99", "1 D |100")]
    [InlineData(999_999, 2, 6, "0 D |999999")]
    [InlineData(int.MaxValue, 3, 1, "0 D |2147483647", "1 None 2147483648|1", "2 None 2147483649|1")]
    public void Mirrored_labels_are_ranges_that_read_as_the_numbers(long first, int pages, int digits, params string[] ranges)
    {
        using var document = Open(File(pages));
        var range = Stamper.Number(document, PdfBatesNumbering.CreateBuilder().Prefixed("AB-").PaddedTo(digits).MirrorInPageLabels().Build(), PdfBatesNumber.Create(first));
        var (saved, result) = Saved(document);

        using (saved)
        {
            saved.Pages.Labels.Ranges.Select(label => $"{label.StartIndex.Value} {(label.Style == PdfPageLabelStyle.Decimal ? "D" : label.Style)} {label.Prefix.Replace("AB-", "", StringComparison.Ordinal)}|{label.FirstNumber}").Should().Equal(ranges);
            Labels(saved).Should().Equal(Texts(saved)).And.Equal(Enumerable.Range(0, pages).Select(page => range.TextOf(PdfBatesNumber.Create(first + page))));
            result.Report.Entries.Should().NotContain(entry => entry.Code == PdfOperationCode.PageLabelsReplaced);
        }
    }

    [Fact]
    public void A_suffix_takes_a_label_range_a_page()
    {
        using var document = Open(File(3));
        _ = Stamper.Number(document, PdfBatesNumbering.CreateBuilder().Prefixed("A").PaddedTo(2).Suffixed("-EN").MirrorInPageLabels().Build(), PdfBatesNumber.First);
        using var saved = Saved(document).Saved;
        Labels(saved).Should().Equal("A01-EN", "A02-EN", "A03-EN");
        saved.Pages.Labels.Ranges.Should().HaveCount(3);
    }

    [Theory]
    [InlineData("", false, "1", "B1", "B2", "4")]
    [InlineData("/PageLabels << /Nums [0 << /S /r >> 3 << /P (Annex) >>] >>", true, "i", "B1", "B2", "Annex")]
    public void Pages_without_a_number_keep_the_label_they_show(string catalog, bool isReported, params string[] expected)
    {
        using var document = Open(File(4, catalog: catalog));
        _ = Stamper.Number(document, PdfBatesNumbering.CreateBuilder().Prefixed("B").PaddedTo(1).OnPages(1, 2).MirrorInPageLabels().Build(), PdfBatesNumber.First);
        var (saved, result) = Saved(document);

        using (saved)
        {
            Labels(saved).Should().Equal(expected);
            result.Report.Entries.Select(entry => entry.Code).Should().Equal(isReported ? [PdfOperationCode.PageLabelsReplaced] : []);
        }
    }

    [Fact]
    public void Labels_an_earlier_numbering_gave_are_reported_as_replaced()
    {
        using var document = Open(File(4));
        var numbering = PdfBatesNumbering.CreateBuilder().PaddedTo(1).MirrorInPageLabels();
        _ = Stamper.Number(document, numbering.Prefixed("A").OnPages(0, 1).Build(), PdfBatesNumber.First);
        _ = Stamper.Number(document, numbering.Prefixed("B").OnPages(2, 3).Build(), PdfBatesNumber.First);
        var (saved, result) = Saved(document);

        using (saved)
        {
            Labels(saved).Should().Equal("A1", "A2", "B1", "B2");
            result.Report.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.PageLabelsReplaced);
        }
    }

    [Fact]
    public void Labels_inserted_pages_brought_are_reported_as_replaced()
    {
        using var source = Open(File(2, catalog: "/PageLabels << /Nums [0 << /S /r >>] >>"));
        using var document = Open(File(2));
        document.Pages.Insert((PdfPageIndex)2, source);
        Labels(document).Should().Equal("1", "2", "i", "ii");
        _ = Stamper.Number(document, PdfBatesNumbering.CreateBuilder().PaddedTo(1).MirrorInPageLabels().Build(), PdfBatesNumber.First);
        var (saved, result) = Saved(document);

        using (saved)
        {
            result.Report.Entries.Should().Contain(entry => entry.Code == PdfOperationCode.PageLabelsReplaced);
        }
    }

    [Theory]
    [InlineData(true, "1.3")]
    [InlineData(false, "1.2")]
    public void Mirrored_labels_raise_the_version_of_an_older_document(bool mirrored, string version)
    {
        var file = File(1);
        "%PDF-1.2"u8.CopyTo(file);
        using var document = Open(file);
        _ = Stamper.Number(document, new PdfBatesNumbering { PageLabels = mirrored ? PdfBatesPageLabels.Mirror : PdfBatesPageLabels.Keep }, PdfBatesNumber.First);
        var (saved, result) = Saved(document);

        using (saved)
        {
            result.Version.ToString().Should().Be(version);
        }
    }

    [Fact]
    public void A_name_taken_is_refused_before_a_label_changes()
    {
        using var document = Open(File(2, catalog: "/PageLabels << /Nums [0 << /S /r >>] >>"));
        _ = Stamper.Number(document, new PdfBatesNumbering(), PdfBatesNumber.First);
        FluentActions.Invoking(() => Stamper.Number(document, PdfBatesNumbering.CreateBuilder().MirrorInPageLabels().Build(), PdfBatesNumber.First)).Should().Throw<InvalidOperationException>();
        Labels(document).Should().Equal("i", "ii");
    }

    /// <summary>A long prefix two ranges share is an object of its own, which the document has no number for.</summary>
    [Fact]
    public void Labels_that_need_an_object_no_number_is_left_for_are_refused_before_a_page_is_marked()
    {
        using var document = Open(File(3));
        document.SetObject(new PdfObjectId(int.MaxValue), PdfNull.Instance);
        var numbering = PdfBatesNumbering.CreateBuilder().Prefixed(new string('A', 70)).OnPages(0, 2).MirrorInPageLabels().Build();
        FluentActions.Invoking(() => Stamper.Number(document, numbering, PdfBatesNumber.First)).Should().Throw<InvalidOperationException>().WithMessage("*No object number is left*");
        (document.Changes?.PageEdits.Count ?? 0).Should().Be(0);
        Labels(document).Should().Equal("1", "2", "3");
    }

    [Fact]
    public void Labels_are_kept_unless_asked()
    {
        using var document = Open(File(2, catalog: "/PageLabels << /Nums [0 << /S /r >>] >>"));
        _ = Stamper.Number(document, new PdfBatesNumbering(), PdfBatesNumber.First);
        var (saved, result) = Saved(document);

        using (saved)
        {
            Labels(saved).Should().Equal("i", "ii");
            result.Report.IsEmpty.Should().BeTrue();
        }
    }

    [Fact]
    public void Labels_with_no_catalog_to_hold_them_are_refused_before_a_page_is_marked()
    {
        var file = new TestPdfBuilder()
            .WithObject(2, "<< /Type /Pages /Kids [10 0 R] /Count 1 /MediaBox [0 0 400 300] >>")
            .WithObject(10, "<< /Type /Page /Parent 2 0 R >>")
            .BuildClassic(rootNumber: 1, trailerEntries: "/Root << /Type /Catalog /Pages 2 0 R >>");
        using var document = Open(file);
        FluentActions.Invoking(() => Stamper.Number(document, PdfBatesNumbering.CreateBuilder().MirrorInPageLabels().Build(), PdfBatesNumber.First))
            .Should().Throw<InvalidOperationException>().WithMessage("*/Root*");
        (document.Changes?.PageEdits.Count ?? 0).Should().Be(0);
        _ = Stamper.Number(document, new PdfBatesNumbering(), PdfBatesNumber.First);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(180)]
    [InlineData(270)]
    public void A_number_stands_at_the_bottom_right_as_the_reader_sees_the_page(int rotation)
    {
        using var document = Open(File(1, page: $"/MediaBox [-50 30 550 830] /CropBox [10 100 410 700] /Rotate {rotation} /UserUnit 2"));
        _ = Stamper.Number(document, new PdfBatesNumbering(), PdfBatesNumber.First);
        using var saved = Saved(document).Saved;
        var (line, start, end, width) = Seen(saved);
        end.X.Should().BeApproximately(width - 24, 0.01);
        end.Y.Should().BeApproximately(start.Y, 0.01);
        start.Y.Should().BeInRange(24, 24 + 7.2);
        (line.Scale * 2).Should().BeApproximately(1, 1e-6);
    }

    [Fact]
    public void A_number_is_placed_and_scaled_to_the_page_as_any_placed_mark()
    {
        using var document = Open(File(1, page: "/MediaBox [0 0 100 300]"));
        _ = Stamper.Number(document, PdfBatesNumbering.CreateBuilder().Prefixed("A-VERY-LONG-PREFIX-").AtTopLeft(10, 10).Build(), PdfBatesNumber.First);
        using var saved = Saved(document).Saved;
        var (line, start, end, _) = Seen(saved);
        start.X.Should().BeApproximately(10, 0.01);
        end.X.Should().BeApproximately(100, 0.01);
        line.Scale.Should().BeLessThan(1);
        start.Y.Should().BeInRange(280, 290);
    }

    [Fact]
    public void A_number_is_an_artifact_styled_and_faded_as_any_mark()
    {
        using var document = Open(File(2, page: "/Contents 90 0 R"));
        _ = Stamper.Number(document, PdfBatesNumbering.CreateBuilder().StyledAs(style => style.OfSize(9).Colored(new PdfRgbColor(1, 0, 0))).Faded(0.25).Under().Build(), PdfBatesNumber.First);
        var (saved, result) = Saved(document);

        using (saved)
        {
            var page = StampedPage.Of(saved);
            page.Suffix.Should().Be("\nQ\n");
            page.Prefix.Should().Contain("/Type /Pagination").And.Contain("1 0 0 rg").And.Contain(" 9 Tf").And.Contain(" gs");
            result.Report.IsEmpty.Should().BeTrue();
        }
    }

    [Fact]
    public void Two_numberings_need_two_names_and_each_has_its_numbers()
    {
        using var document = Open(File(2));
        var numbering = PdfBatesNumbering.CreateBuilder().PaddedTo(2);
        _ = Stamper.Number(document, numbering.Build(), PdfBatesNumber.First);
        FluentActions.Invoking(() => Stamper.Number(document, numbering.Build(), PdfBatesNumber.First)).Should().Throw<InvalidOperationException>().WithMessage("*\"bates\"*KnownAs*");
        _ = Stamper.Number(document, numbering.KnownAs("second").AtTopLeft().Build(), PdfBatesNumber.Create(50));
        using var saved = Saved(document).Saved;
        Enumerable.Range(0, 2).SelectMany(page => Lines(saved, page)).Should().Equal("01", "50", "02", "51");
    }

    /// <summary>Two calls with one numbering, each on pages of its own: a page has the number its call gave it.</summary>
    [Fact]
    public void One_numbering_given_twice_keeps_the_numbers_of_each_call()
    {
        using var document = Open(File(2));
        var numbering = PdfBatesNumbering.CreateBuilder().PaddedTo(1).OnPages(0).Build();
        _ = Stamper.Number(document, numbering, PdfBatesNumber.First);
        document.Pages.Move((PdfPageIndex)1, (PdfPageIndex)0);
        _ = Stamper.Number(document, numbering, PdfBatesNumber.Create(8));
        using var saved = Saved(document).Saved;
        Texts(saved).Should().Equal("8", "1");
    }

    /// <summary>What a stamp says of the label is the one mirrored, whatever the order of the calls: the save fills it.</summary>
    [Fact]
    public void A_stamp_shows_the_mirrored_label()
    {
        using var document = Open(File(1));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("see {label}").Build());
        _ = Stamper.Number(document, PdfBatesNumbering.CreateBuilder().Prefixed("Z").PaddedTo(3).MirrorInPageLabels().Build(), PdfBatesNumber.First);
        using var saved = Saved(document).Saved;
        Lines(saved, 0).Should().Equal("see Z001", "Z001");
    }

    /// <summary>A viewer stops at the damage: the number goes under the page, and is there.</summary>
    [Fact]
    public void A_number_over_damaged_content_is_drawn_under_it()
    {
        var file = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [10 0 R] /Count 1 /MediaBox [0 0 400 300] >>")
            .WithObject(10, "<< /Type /Page /Parent 2 0 R /Contents 90 0 R >>")
            .Stream(90, "/Filter /FlateDecode", "no such data")
            .BuildClassic(1);
        using var document = Open(file);
        _ = Stamper.Number(document, new PdfBatesNumbering(), PdfBatesNumber.First);
        var (saved, result) = Saved(document);

        using (saved)
        {
            var page = StampedPage.Of(saved);
            ShownText.Of(page.Prefix, page.Resources).Should().ContainSingle().Which.Text.Should().Be("000001");
            page.Suffix.Should().NotContain("/Artifact");
            result.Report.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.MarkPlacedUnder);
        }
    }

    [Fact]
    public void Nothing_is_numbered_where_an_argument_is_missing()
    {
        using var document = Open(File(1));
        FluentActions.Invoking(() => Stamper.Number(document, null!, PdfBatesNumber.First)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Stamper.Number(null!, new PdfBatesNumbering(), PdfBatesNumber.First)).Should().Throw<ArgumentNullException>();
#pragma warning disable VO0010 // The default no code should make, which a caller can.
        FluentActions.Invoking(() => Stamper.Number(document, new PdfBatesNumbering(), default)).Should().Throw<ArgumentException>();
#pragma warning restore VO0010
        document.Changes.Should().BeNull();
    }

    /// <summary>A set numbered again: each page has its new number in the place of the old, in its label as well where it is mirrored.</summary>
    [Theory]
    [InlineData(PdfSaveMode.FullRewrite, true)]
    [InlineData(PdfSaveMode.FullRewrite, false)]
    [InlineData(PdfSaveMode.Incremental, true)]
    [InlineData(PdfSaveMode.Incremental, false)]
    public void A_document_numbered_again_has_the_new_numbers_alone(PdfSaveMode mode, bool mirrors)
    {
        var mirrored = PdfBatesNumbering.CreateBuilder().Prefixed("A").PaddedTo(3).MirrorInPageLabels().Build();
        using var document = Open(File(3));
        _ = Stamper.Number(document, mirrored, PdfBatesNumber.First);
        using var numbered = Reopened(document, mode);
        Stamper.Find(numbered).Should().ContainSingle().Which.Should().Match<PdfPlacedMark>(mark => mark.Id == PdfMarkId.Bates && mark.Pages.Count == 3);

        _ = Stamper.Number(numbered, mirrors ? mirrored : mirrored with { PageLabels = PdfBatesPageLabels.Keep }, PdfBatesNumber.Create(41));
        using var again = Reopened(numbered, mode);

        Enumerable.Range(0, 3).Select(page => string.Join('|', Lines(again, page))).Should().Equal("A041", "A042", "A043");
        Labels(again).Should().Equal(mirrors ? ["A041", "A042", "A043"] : ["A001", "A002", "A003"]);

        // Some pages alone: the others keep the number they have.
        _ = Stamper.Number(again, mirrored with { Pages = PdfPageSelection.Create(1) }, PdfBatesNumber.Create(7));
        using var some = Reopened(again, mode);
        Enumerable.Range(0, 3).Select(page => string.Join('|', Lines(some, page))).Should().Equal("A041", "A007", "A043");
    }

    /// <summary>A number kept from the file is written as it was drawn: no call of this process gave it.</summary>
    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void A_number_stays_its_pages_beside_another_mark_put_and_removed(PdfSaveMode mode)
    {
        using var document = Open(File(3));
        _ = Stamper.Number(document, PdfBatesNumbering.CreateBuilder().Prefixed("A").PaddedTo(3).Build(), PdfBatesNumber.Create(9));
        using var numbered = Reopened(document, mode);

        Stamper.Stamp(numbered, PdfStamp.CreateBuilder().Line("COPY").Build());
        using var stamped = Reopened(numbered, mode);
        Enumerable.Range(0, 3).Select(page => string.Join('|', Lines(stamped, page))).Should().Equal("A009|COPY", "A010|COPY", "A011|COPY");

        Stamper.Remove(stamped, PdfStamp.CreateBuilder().Line("COPY").Build().Id).Should().Be(3);
        using var kept = Reopened(stamped, mode);
        Texts(kept).Should().Equal("A009", "A010", "A011");
    }

    /// <summary>Nothing says where the labels came from, nor what they replaced.</summary>
    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void Numbers_removed_leave_the_labels_they_were_mirrored_in(PdfSaveMode mode)
    {
        using var document = Open(File(2));
        _ = Stamper.Number(document, PdfBatesNumbering.CreateBuilder().Prefixed("A").PaddedTo(3).MirrorInPageLabels().Build(), PdfBatesNumber.First);

        // Before the first save as after it.
        using var numbered = Reopened(document, mode);
        Stamper.Remove(document, PdfMarkId.Bates).Should().Be(2);
        Stamper.Remove(numbered, PdfMarkId.Bates).Should().Be(2);

        foreach (var removed in new[] { document, numbered })
        {
            using var saved = Reopened(removed, mode);
            Stamper.Find(saved).Should().BeEmpty();
            saved.Pages.Select(page => page.Dictionary.GetRaw(PdfName.Contents)).Should().NotContain(contents => contents is PdfArray);
            Labels(saved).Should().Equal("A001", "A002");
        }
    }

    [Fact]
    public void A_number_does_not_take_the_place_of_another_where_the_options_say_so()
    {
        var numbering = PdfBatesNumbering.CreateBuilder().MirrorInPageLabels().Build();
        using var document = Open(File([10, 11, 11]));
        _ = Stamper.Number(document, numbering with { Pages = PdfPageSelection.Create(1) }, PdfBatesNumber.First);
        using var numbered = Reopened(document, PdfSaveMode.FullRewrite);
        var strict = new PdfStamper(options => options.RefuseReplacement());

        FluentActions.Invoking(() => strict.Number(numbered, numbering, PdfBatesNumber.Create(5))).Should().Throw<InvalidOperationException>().WithMessage("The page at index 1 has a mark known as \"bates\" already*");
        numbered.Changes.Should().BeNull("nothing was changed");
        Labels(numbered).Should().Equal("1", "000001", "000001");
        strict.Number(numbered, numbering with { Pages = PdfPageSelection.Create(0) }, PdfBatesNumber.Create(5)).Count.Should().Be(1);
        strict.Number(numbered, numbering with { Id = PdfMarkId.Create("theirs") }, PdfBatesNumber.Create(9)).Count.Should().Be(2);
    }

    private static PdfDocument Reopened(PdfDocument document, PdfSaveMode mode)
    {
        using var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { Mode = mode });
        return Open(output.ToArray());
    }

    private static (ShownText Line, (double X, double Y) Start, (double X, double Y) End, double Width) Seen(PdfDocument saved)
    {
        var page = saved.Pages[(PdfPageIndex)0];
        var seen = ContentMatrix.OfPage(page);
        var marked = StampedPage.Of(saved);
        var line = ShownText.Of(marked.Suffix, marked.Resources).Should().ContainSingle().Subject;
        return (line, seen.Apply(line.X, line.Y), seen.Apply(line.End, line.EndY), seen.Apply(page.CropBox).Width);
    }

    private static IEnumerable<string?> Texts(PdfDocument saved) => Enumerable.Range(0, saved.Pages.Count).Select(page => TextOf(saved, page));

    private static string? TextOf(PdfDocument saved, int index) =>
        saved.Pages[(PdfPageIndex)index].Dictionary.ContainsKey(PdfName.Contents) ? Lines(saved, index).Should().ContainSingle().Subject : null;

    private static IEnumerable<string> Lines(PdfDocument saved, int index)
    {
        var page = StampedPage.Of(saved, index);
        return ShownText.Of(page.Suffix, page.Resources).Select(line => line.Text);
    }

    private static IEnumerable<string> Labels(PdfDocument document) =>
        Enumerable.Range(0, document.Pages.Count).Select(page => document.Pages.Labels.GetLabel((PdfPageIndex)page));

    private static PdfDocument Open(byte[] file) => new PdfReader().Open(file);

    private static (PdfDocument Saved, PdfSaveResult Result) Saved(PdfDocument document)
    {
        var output = new MemoryStream();
        var result = document.Save(output);
        return (Open(output.ToArray()), result);
    }

    private static byte[] File(int pages, string page = "", string catalog = "") => File([.. Enumerable.Range(10, pages)], page, catalog);

    private static byte[] File(int[] kids, string page = "", string catalog = "")
    {
        var builder = new TestPdfBuilder()
            .WithObject(1, $"<< /Type /Catalog /Pages 2 0 R {catalog} >>")
            .WithObject(2, $"<< /Type /Pages /Kids [{string.Join(' ', kids.Select(number => $"{number} 0 R"))}] /Count {kids.Length} /MediaBox [0 0 400 300] >>");

        foreach (var number in kids.Distinct())
        {
            _ = builder.WithObject(number, $"<< /Type /Page /Parent 2 0 R {page} >>");
        }

        return builder.Stream(90, "", "0 0 10 10 re f").BuildClassic(1);
    }
}
