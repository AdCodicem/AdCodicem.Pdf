using System.Globalization;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>Headers and footers put on an existing document (M09, slice 5): what each slot says on each page, and where it stands.</summary>
public sealed class HeaderFooterTests
{
    private static readonly PdfStamper Stamper = new();

    public static MatrixTheoryData<int, double> Pages => new([0, 90, 180, 270], [1, 2.5]);

    [Theory]
    [MemberData(nameof(Pages))]
    public void Each_slot_stands_at_its_margin_level_as_the_reader_sees_the_page(int rotation, double unit)
    {
        // The crop box starts away from the origin, within the media.
        var entries = string.Create(CultureInfo.InvariantCulture, $"/MediaBox [-50 30 550 830] /CropBox [10 100 410 700] /Rotate {rotation} /UserUnit {unit}");
        using var saved = Marked(entries, PdfHeaderFooter.CreateBuilder()
            .Header(header => header.Left("Left {page}").Center("Center").Right("Right"))
            .Footer(footer => footer.Left("Low left").Center("Low center").Right("{pages} low"))
            .KeepMargins(30, 40).Build());
        var lines = Seen(saved, out var width, out var height);

        lines.Select(line => line.Text).Should().Equal("Left 1", "Center", "Right", "Low left", "Low center", "1 low");

        for (var i = 0; i < 6; i++)
        {
            var (text, start, end, scale) = lines[i];
            end.Y.Should().BeApproximately(start.Y, 0.01, $"{text} is level");
            scale.Should().BeApproximately(1, 1e-6);
            (i % 3 == 0 ? start.X : i % 3 == 2 ? end.X : (start.X + end.X) / 2).Should().BeApproximately(i % 3 == 0 ? 30 : i % 3 == 2 ? width - 30 : width / 2, 0.01, text);

            // The baseline of a line of 12 points, in the 14.4 it takes.
            (i < 3 ? height - start.Y : start.Y).Should().BeInRange(i < 3 ? 40 + 7.2 : 40, i < 3 ? 40 + 14.4 : 40 + 7.2, text);
        }
    }

    /// <summary>What fits is as asked; what does not is as wide as the margins let it be, its texts as large as one another.</summary>
    [Theory]
    [InlineData(200, "Aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", null, null)]
    [InlineData(200, null, "Aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", null)]
    [InlineData(200, null, null, "Aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    [InlineData(200, "A long text on the left", null, "and another on the right")]
    [InlineData(200, "A long text on the left", "one in the center", "right")]
    [InlineData(200, "left", "one in the center", "and a long one on the right")]
    [InlineData(200, null, "one in the center", "and a long one on the right")]
    [InlineData(200, "A long text on the left", "one in the center", null)]
    public void Texts_that_do_not_fit_side_by_side_are_scaled_down_together(double page, string? left, string? center, string? right)
    {
        using var saved = Marked($"/MediaBox [0 0 {page} 300]", new PdfHeaderFooter(PdfHeaderFooterSlots.Empty, new PdfHeaderFooterSlots
        {
            Left = left is null ? null : PdfStampText.Create(left),
            Center = center is null ? null : PdfStampText.Create(center),
            Right = right is null ? null : PdfStampText.Create(right),
        }));
        var lines = Seen(saved, out _, out _);
        var scale = lines[0].Scale;

        scale.Should().BeLessThan(1);
        lines.Should().OnlyContain(line => Math.Abs(line.Scale - scale) < 1e-6);
        lines.Should().OnlyContain(line => line.Start.X >= 24 - 0.01 && line.End.X <= page - 24 + 0.01);
        lines.Min(line => line.Start.Y).Should().BeGreaterThan(24, "the footer is on its margin still");

        if (lines.Count == 1)
        {
            (lines[0].End.X - lines[0].Start.X).Should().BeApproximately(page - 48, 0.01);
        }
        else
        {
            // The nearest two are a letter's size apart, no more: as large as they can be.
            lines.Zip(lines.Skip(1), (before, after) => after.Start.X - before.End.X).Min().Should().BeApproximately(12 * scale, 0.01);
        }
    }

    [Fact]
    public void Texts_that_fit_are_not_scaled()
    {
        using var saved = Marked("/MediaBox [0 0 400 300]", PdfHeaderFooter.CreateBuilder().Footer(footer => footer.Left("left").Center("center").Right("right")).Build());
        Seen(saved, out _, out _).Should().OnlyContain(line => line.Scale == 1);
    }

    [Fact]
    public void Margins_that_leave_no_room_are_not_kept()
    {
        using var saved = Marked("/MediaBox [0 0 100 60]", PdfHeaderFooter.CreateBuilder().Header(header => header.Left("left").Right("r")).KeepMargins(50, 60).Build());
        var lines = Seen(saved, out _, out _);
        lines[0].Start.X.Should().BeApproximately(0, 0.01);
        lines[1].End.X.Should().BeApproximately(100, 0.01);
        lines[0].Start.Y.Should().BeInRange(30, 30 + 7.2, "the header is in the upper half, as far from the edge as that lets it");
    }

    [Fact]
    public void A_page_too_low_for_two_lines_is_given_smaller_ones()
    {
        using var saved = Marked("/MediaBox [0 0 400 14.4]", PdfHeaderFooter.CreateBuilder().Header(header => header.Center("up")).Footer(footer => footer.Center("low")).Build());
        Seen(saved, out _, out _).Should().OnlyContain(line => Math.Abs(line.Scale - 0.5) < 1e-6, "each has half of the page, 7.2 points for 14.4");
    }

    [Theory]
    [InlineData(10)]
    [InlineData(29)]
    [InlineData(40)]
    [InlineData(50)]
    [InlineData(76)]
    [InlineData(100)]
    public void The_header_is_above_the_footer_however_low_the_page(int height)
    {
        using var saved = Marked($"/MediaBox [0 0 400 {height}]", PdfHeaderFooter.CreateBuilder().Header(header => header.Center("up")).Footer(footer => footer.Center("low")).Build());
        var lines = Seen(saved, out _, out _);
        lines[0].Start.Y.Should().BeInRange(height / 2.0, height);
        lines[1].Start.Y.Should().BeInRange(0, height / 2.0);
    }

    /// <summary>A mark that combines has no width: what a file's labels may say.</summary>
    [Theory]
    [InlineData("\u0301")]
    [InlineData("{label}")]
    public void A_text_of_no_width_is_drawn_as_it_is(string text)
    {
        foreach (var mark in new[] { PdfHeaderFooter.CreateBuilder().Footer(footer => footer.Center(text)), PdfHeaderFooter.CreateBuilder().Footer(footer => footer.Left(text)) })
        {
            using var document = new PdfReader().Open(File(1, catalog: "/PageLabels << /Nums [0 << /P <FEFF0301> >>] >>"));
            Stamper.Stamp(document, mark.Build());
            using var saved = Saved(document).Saved;
            Seen(saved, out _, out _).Should().ContainSingle().Which.Scale.Should().Be(1);
        }
    }

    /// <summary>Numbers no page has, which a file may hold all the same.</summary>
    [Theory]
    [InlineData("/MediaBox [0 0 200 200] /UserUnit UNIT")]
    [InlineData("/MediaBox [0 0 200 200] /UserUnit 0.TINY1")]
    [InlineData("/MediaBox [0 0 0.TINY1 200]")]
    [InlineData("/MediaBox [0 0 UNIT UNIT] /UserUnit UNIT")]
    [InlineData("/MediaBox [-UNIT -UNIT UNIT UNIT] /Rotate 90")]
    public void A_page_of_no_size_a_page_has_is_marked_all_the_same(string entries)
    {
        entries = entries.Replace("UNIT", $"1{new string('0', 300)}.0", StringComparison.Ordinal).Replace("TINY", new string('0', 300), StringComparison.Ordinal);
        using var saved = Marked(entries, PdfHeaderFooter.CreateBuilder().Header(header => header.Left("{page}").Right("right")).Build());
        StampedPage.OperatorsOf(StampedPage.Of(saved).Suffix).Should().Contain("cm");
    }

    [Fact]
    public void A_text_of_no_width_on_a_page_of_none_keeps_its_size()
    {
        var tiny = $"0.{new string('0', 200)}1";
        using var saved = Marked($"/MediaBox [0 0 {tiny} 200] /UserUnit {tiny}", PdfHeaderFooter.CreateBuilder().Header(header => header.Left("\u0301")).Build());
        StampedPage.Of(saved).Suffix.Should().NotContain("0 0 0 0 ");
    }

    [Fact]
    public void The_fields_are_filled_on_each_page_and_the_first_page_is_left_without()
    {
        using var document = new PdfReader().Open(File(4, catalog: "/PageLabels << /Nums [0 << /S /r >> 2 << /S /D >>] >>"));
        Stamper.Stamp(document, PdfHeaderFooter.CreateBuilder().Footer(footer => footer.Center("{label}: {page}/{pages}")).SkipFirstPage().Build());
        using var saved = Saved(document).Saved;

        saved.Pages[(PdfPageIndex)0].Dictionary.ContainsKey(PdfName.Contents).Should().BeFalse();
        Enumerable.Range(1, 3).SelectMany(page => Texts(saved, page)).Should().Equal("ii: 2/4", "1: 3/4", "2: 4/4");
    }

    [Fact]
    public void The_first_page_left_without_is_the_documents_whatever_the_pages_named()
    {
        using var document = new PdfReader().Open(File(4));
        var mark = PdfHeaderFooter.CreateBuilder().Header(header => header.Left("{page}")).SkipFirstPage();
        Stamper.Stamp(document, mark.OnPages(0, 2).Build());
        Stamper.Stamp(document, mark.OnPages(1).KnownAs("second").Build());
        using var saved = Saved(document).Saved;
        Marked(saved).Should().Equal(false, true, true, false);
    }

    [Fact]
    public void A_document_of_one_page_left_without_is_not_changed()
    {
        using var document = new PdfReader().Open(File(1));
        Stamper.Stamp(document, PdfHeaderFooter.CreateBuilder().Header(header => header.Left("{page}")).SkipFirstPage().Build());
        document.Changes?.PageEdits.Should().BeEmpty();
    }

    [Fact]
    public void Odd_and_even_pages_are_given_their_own()
    {
        using var document = new PdfReader().Open(File(4));
        Stamper.Stamp(document, PdfHeaderFooter.CreateBuilder().Footer(footer => footer.Right("odd {page}")).OnPages(PdfPageSelection.Parse("1-z:odd")).KnownAs("odd").Build());
        Stamper.Stamp(document, PdfHeaderFooter.CreateBuilder().Footer(footer => footer.Left("even {page}")).OnPages(PdfPageSelection.Parse("1-z:even")).KnownAs("even").Build());
        using var saved = Saved(document).Saved;
        Enumerable.Range(0, 4).SelectMany(page => Texts(saved, page)).Should().Equal("odd 1", "even 2", "odd 3", "even 4");
    }

    [Fact]
    public void A_header_and_a_stamp_are_two_marks_and_two_headers_need_two_names()
    {
        using var document = new PdfReader().Open(File(1));
        var header = PdfHeaderFooter.CreateBuilder().Header(header => header.Left("Header")).Build();
        Stamper.Stamp(document, header);
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("{page}").Build());
        FluentActions.Invoking(() => Stamper.Stamp(document, header)).Should().Throw<InvalidOperationException>().WithMessage("*\"header-footer\"*KnownAs*");
        using var saved = Saved(document).Saved;
        Texts(saved).Should().Equal("Header", "1");
    }

    [Fact]
    public void A_slot_with_nothing_to_say_draws_nothing()
    {
        using var document = new PdfReader().Open(File(1));
        Stamper.Stamp(document, PdfHeaderFooter.CreateBuilder().Header(header => header.Center("{title}")).Footer(footer => footer.Left("{title}").Right("{page}")).Build());
        var (saved, result) = Saved(document);

        using (saved)
        {
            Texts(saved).Should().Equal("1");
            StampedPage.OperatorsOf(StampedPage.Of(saved).Suffix).Split(' ').Count(name => name == "BDC").Should().Be(1);
            result.Report.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.StampFieldEmpty);
        }
    }

    [Fact]
    public void The_header_and_the_footer_are_an_artifact_each()
    {
        using var saved = Marked("/MediaBox [0 0 400 300]", PdfHeaderFooter.CreateBuilder().Header(header => header.Left("a").Right("b")).Footer(footer => footer.Left("{{c}}")).Build());
        var page = StampedPage.Of(saved);
        StampedPage.OperatorsOf(page.Suffix).Should().Be("BDC q q cm q Tf BT Td TJ ET Q Q q cm q Tf BT Td TJ ET Q Q Q EMC BDC q q cm q Tf BT Td TJ ET Q Q Q EMC");
        page.Suffix.Split("/Type /Pagination").Length.Should().Be(3);
        Texts(saved).Should().Equal("a", "b", "{c}");
    }

    [Fact]
    public void They_are_styled_faded_and_drawn_under_as_any_mark()
    {
        using var document = new PdfReader().Open(File(2, page: "/Contents 90 0 R"));
        Stamper.Stamp(document, PdfHeaderFooter.CreateBuilder()
            .Header(header => header.Left("{page}")).Footer(footer => footer.Left("low")).StyledAs(style => style.OfSize(9).Colored(new PdfRgbColor(1, 0, 0))).Faded(0.25).Under().Build());
        var (saved, result) = Saved(document);

        using (saved)
        {
            var page = StampedPage.Of(saved);
            page.Suffix.Should().Be("\nQ\n");
            page.Prefix.Should().Contain("1 0 0 rg").And.Contain(" 9 Tf");
            page.Prefix.Split(" gs").Length.Should().Be(3);
            var states = Enumerable.Range(0, 2).Select(index => StampedPage.Of(saved, index).Resources.GetDictionary(PdfName.Get("ExtGState"))!.Single().Value).Cast<PdfReference>().ToArray();
            states.Select(state => state.Id).Distinct().Should().ContainSingle("one state serves every page");
            states[0].AsDictionary()!.GetNumber(PdfName.Get("ca")).Should().Be(0.25);
            result.Report.IsEmpty.Should().BeTrue();
        }
    }

    [Fact]
    public void Nothing_is_put_where_an_argument_is_missing()
    {
        using var document = new PdfReader().Open(File(1));
        FluentActions.Invoking(() => Stamper.Stamp(document, (PdfHeaderFooter)null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Stamper.Stamp(null!, PdfHeaderFooter.CreateBuilder().Header(header => header.Left("a")).Build())).Should().Throw<ArgumentNullException>();
        document.Changes.Should().BeNull();
    }

    /// <summary>Gives each line of the first page as its reader sees it: from where to where, in points from the lower left corner, and how much of its size it has.</summary>
    private static List<(string Text, (double X, double Y) Start, (double X, double Y) End, double Scale)> Seen(PdfDocument saved, out double width, out double height)
    {
        var page = saved.Pages[(PdfPageIndex)0];
        var seen = ContentMatrix.OfPage(page);
        var area = seen.Apply(page.CropBox);
        (width, height) = (area.Width, area.Height);
        var marked = StampedPage.Of(saved);
        return [.. ShownText.Of(marked.Suffix, marked.Resources).Select(line =>
            (line.Text, seen.Apply(line.X, line.Y), seen.Apply(line.End, line.EndY), line.Scale * page.UserUnit))];
    }

    private static IEnumerable<string> Texts(PdfDocument saved, int index = 0)
    {
        var page = StampedPage.Of(saved, index);
        return ShownText.Of(page.Suffix, page.Resources).Select(line => line.Text);
    }

    private static IEnumerable<bool> Marked(PdfDocument saved) => saved.Pages.Select(page => page.Dictionary.ContainsKey(PdfName.Contents));

    private static PdfDocument Marked(string entries, PdfHeaderFooter mark)
    {
        using var document = new PdfReader().Open(File(1, page: entries));
        Stamper.Stamp(document, mark);
        return Saved(document).Saved;
    }

    private static (PdfDocument Saved, PdfSaveResult Result) Saved(PdfDocument document)
    {
        var output = new MemoryStream();
        var result = document.Save(output);
        return (new PdfReader().Open(output.ToArray()), result);
    }

    private static byte[] File(int pages, string page = "", string catalog = "")
    {
        var builder = new TestPdfBuilder()
            .WithObject(1, $"<< /Type /Catalog /Pages 2 0 R {catalog} >>")
            .WithObject(2, $"<< /Type /Pages /Kids [{string.Join(' ', Enumerable.Range(10, pages).Select(number => $"{number} 0 R"))}] /Count {pages} /MediaBox [0 0 400 300] >>");

        for (var i = 0; i < pages; i++)
        {
            _ = builder.WithObject(10 + i, $"<< /Type /Page /Parent 2 0 R {page} >>");
        }

        return builder.Stream(90, "", "0 0 10 10 re f").BuildClassic(1);
    }
}
