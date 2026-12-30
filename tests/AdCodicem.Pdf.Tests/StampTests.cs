using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Objects;
using FsCheck;
using FsCheck.Fluent;
using NSubstitute;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// Marks put on the pages of an existing document: what a save puts before a page's content and after it, for everything the content
/// leaves open; the page's own resources, whatever it had; and what the document's other edits make of the marks.
/// </summary>
public sealed class StampTests
{
    /// <summary>What a stamp of one line whose field each page fills draws, in operators.</summary>
    private const string Mark = "BDC q cm q Tf BT Td TJ ET Q Q EMC";

    /// <summary>With a field, so that each page names the font it is drawn with.</summary>
    private static readonly PdfStamp Copy = PdfStamp.CreateBuilder().Line("COPY {page}").Build();
    private static readonly PdfStamp Under = PdfStamp.CreateBuilder().Line("COPY {page}").Under().KnownAs("under").Build();
    private static readonly PdfStamper Stamper = new();

    public static TheoryData<PdfSaveMode> Modes => [PdfSaveMode.FullRewrite, PdfSaveMode.Incremental];

    /// <summary>Content, the prefix and the operators of the suffix before the mark, and the codes reported.</summary>
    public static TheoryData<string, string, string, string> Wrappers => new()
    {
        { "0 0 10 10 re f", "q\n", "Q", "" },
        { "2 0 0 2 0 0 cm 0 0 10 10 re f", "q\n", "Q", "" },
        { "Q Q 0 0 10 10 re f", "q\nq\nq\n", "Q", "stamp.content-balanced" },
        { "q q 0 0 10 10 re f", "q\n", "Q Q Q", "stamp.content-balanced" },
        { "Q q q", "q\nq\n", "Q Q Q", "stamp.content-balanced" },
        { "BT", "q\n", "ET Q", "stamp.content-closed" },
        { "/P BMC BT", "q\n", "ET EMC Q", "stamp.content-closed" },
        { "BT /P BMC /Q BMC", "q\n", "EMC EMC ET Q", "stamp.content-closed" },
        { "/P BMC BT /Q BMC", "q\n", "EMC ET EMC Q", "stamp.content-closed" },
        { "/P BMC /Q BMC", "q\n", "EMC EMC Q", "stamp.content-closed" },
        { "Q Q q /P BMC BT /Q BMC", "q\nq\nq\n", "EMC ET EMC Q Q", "stamp.content-balanced stamp.content-closed" },
        { "EMC ET", "q\n", "Q", "" },
    };

    [Theory]
    [MemberData(nameof(Wrappers))]
    public void A_mark_is_drawn_in_the_state_the_page_starts_with_whatever_its_content_leaves_open(string content, string prefix, string closing, string codes)
    {
        foreach (var mode in new[] { PdfSaveMode.FullRewrite, PdfSaveMode.Incremental })
        {
            using var document = Open(Page("/Contents 4 0 R").Stream(4, "", content));
            Stamper.Stamp(document, Copy);
            var (saved, result) = Save(document, mode);

            using (saved)
            {
                var page = StampedPage.Of(saved);
                page.Prefix.Should().Be(prefix);
                StampedPage.OperatorsOf(page.Suffix).Should().Be($"{closing} {Mark}");
                string.Join(' ', result.Report.Entries.Select(entry => entry.Code.Value)).Should().Be(codes);
                result.Report.Entries.Should().OnlyContain(entry => entry.PageIndex == (PdfPageIndex)0);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_mark_under_the_page_is_drawn_before_its_content_and_leaves_no_state_behind(PdfSaveMode mode)
    {
        using var document = Open(Page("/Contents 4 0 R").Stream(4, "", "Q 0 0 10 10 re f"));
        Stamper.Stamp(document, Under);
        Stamper.Stamp(document, Copy);
        Stamper.Stamp(document, Under with { Elements = [new PdfStampLine((PdfStampText)"COPIE {page}")], Id = PdfMarkId.Create("other") });
        using var saved = Save(document, mode).Saved;

        var page = StampedPage.Of(saved);
        StampedPage.OperatorsOf(page.Prefix).Should().Be($"q {Mark} {Mark} q");
        StampedPage.OperatorsOf(page.Suffix).Should().Be($"Q {Mark}");
        page.Between.Should().ContainSingle();
    }

    [Fact]
    public void A_mark_is_an_artifact_in_the_middle_of_the_visible_page()
    {
        using var document = Open(Page("/Contents 4 0 R /MediaBox [0 0 400 400] /CropBox [100 200 300 260]").Stream(4, "", "0 0 10 10 re f"));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("COPY").Line("Second").Build());
        using var saved = Save(document).Saved;
        var suffix = StampedPage.Of(saved).Suffix;
        suffix.Should().Contain("/Artifact").And.Contain("/Type /Pagination");

        var shown = ShownText.Of(suffix, saved.Pages[(PdfPageIndex)0].Resources!);
        shown.Select(line => line.Text).Should().Equal("COPY", "Second");

        // Each line has its middle at that of the box across; the two stand one above the other, around its middle.
        shown.Should().OnlyContain(line => Math.Abs(((line.X + line.End) / 2) - 200) < 0.01);
        shown[0].Y.Should().BeGreaterThan(230);
        shown[1].Y.Should().BeLessThan(230);
        (shown[0].Y - shown[1].Y).Should().BeApproximately(12 * 1.2, 0.01);
    }

    [Fact]
    public void A_page_with_no_content_has_the_marks_alone()
    {
        string[] contents = ["", "/Contents null", "/Contents []", "/Contents 9 0 R", "/Contents 12"];

        foreach (var entry in contents)
        {
            using var document = Open(Page(entry));
            Stamper.Stamp(document, Under);
            Stamper.Stamp(document, Copy);
            var (saved, result) = Save(document);

            using (saved)
            {
                var page = StampedPage.Of(saved);
                page.Between.Should().BeEmpty();
                StampedPage.OperatorsOf(page.Suffix).Should().Be($"{Mark} {Mark}");
                result.Report.IsEmpty.Should().BeTrue();
            }
        }
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void The_streams_a_page_had_are_named_as_they_were(PdfSaveMode mode)
    {
        using var document = Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 5 0 R 6 0 R] /Count 3 /MediaBox [0 0 200 200] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>")
            .Stream(4, "", "0 0 10 10 re f")
            .WithObject(5, "<< /Type /Page /Parent 2 0 R /Contents [4 0 R 7 0 R 4 0 R] >>")
            .WithObject(6, "<< /Type /Page /Parent 2 0 R /Contents 8 0 R >>")
            .Stream(7, "", "1 0 0 rg")
            .WithObject(8, "[7 0 R 4 0 R]"));
        Stamper.Stamp(document, Copy);
        var (saved, result) = Save(document, mode);

        using (saved)
        {
            var first = StampedPage.Of(saved);
            var second = StampedPage.Of(saved, 1);
            var third = StampedPage.Of(saved, 2);

            second.Between.Select(IdOf).Should().Equal(IdOf(first.Between[0]), IdOf(third.Between[0]), IdOf(first.Between[0]));
            third.Between.Select(IdOf).Should().Equal(IdOf(second.Between[1]), IdOf(first.Between[0]));
            result.Report.IsEmpty.Should().BeTrue();

            if (mode == PdfSaveMode.Incremental)
            {
                IdOf(first.Between[0]).Number.Should().Be(4);
            }
        }
    }

    [Theory]
    [InlineData("/Filter /DCTDecode", "an image's data")]
    [InlineData("/Filter /Unknown", "data")]
    public void Content_that_cannot_be_decoded_is_wrapped_and_said_not_to_be_known(string entries, string data)
    {
        using var document = Open(Page("/Contents 4 0 R").Stream(4, entries, data));
        Stamper.Stamp(document, Copy);
        var (saved, result) = Save(document);

        using (saved)
        {
            var page = StampedPage.Of(saved);
            page.Prefix.Should().Be("q\n");
            StampedPage.OperatorsOf(page.Suffix).Should().Be($"Q {Mark}");
            var entry = result.Report.Entries.Should().ContainSingle().Which;
            entry.Code.Should().Be(PdfOperationCode.ContentUnverified);
            entry.Message.Should().StartWith("The content of the page at index 0 could not").And.EndWith(": a viewer may draw the marks over it otherwise, or stop before them.");
        }
    }

    /// <summary>A mark under it, or a change of its geometry, is before the content: no mark over it is spoken of.</summary>
    [Fact]
    public void Content_not_known_under_which_all_is_drawn_is_said_without_a_mark_over_it()
    {
        foreach (var change in (Action<PdfDocument>[])
        [
            document => Stamper.Stamp(document, Copy with { Depth = PdfMarkDepth.Under }),
            document => document.Pages.FitTo(PdfPageSize.A5),
        ])
        {
            using var document = Open(Page("/Contents 4 0 R").Stream(4, "/Filter /Unknown", "data"));
            change(document);
            var (saved, result) = Save(document);
            saved.Dispose();

            var entry = result.Report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.ContentUnverified).Which;
            entry.Message.Should().StartWith("The content of the page at index 0 could not").And
                .EndWith(": whether it leaves a graphics state or a text object open is not known, and nothing is drawn after it.");
        }
    }

    /// <summary>What is after the damage, a viewer shows none of: what is drawn before the content, it shows.</summary>
    [Theory]
    [MemberData(nameof(Modes))]
    public void Marks_asked_over_damaged_content_are_drawn_under_it(PdfSaveMode mode)
    {
        const string Drawn = "q 0 0 10 10 re f";
        var faulty = Page("/Contents [5 0 R 4 0 R]").Stream(4, "/Filter /ASCIIHexDecode", $"{Convert.ToHexString(Encoding.ASCII.GetBytes(Drawn))} !>").Stream(5, "", "q");
        var wrong = Deflated("0 0 10 10 re f");
        wrong[^1] ^= 1;
        var disagreeing = Page("/Contents 4 0 R").Stream(4, "/Filter /FlateDecode", wrong);
        var second = Page("/Contents [5 0 R 4 0 R 5 0 R]").Stream(4, "/Filter /FlateDecode", wrong).Stream(5, "/Filter /FlateDecode", Deflated("0 0 20 20 re f"));
        var lost = Page("/Contents 4 0 R").Stream(4, "/Filter /FlateDecode", "q q not Flate at all");

        foreach (var (file, open) in new[] { (faulty, 2), (disagreeing, 0), (second, 0), (lost, 0) })
        {
            using var document = Open(file);
            Stamper.Stamp(document, Copy);
            Stamper.Stamp(document, Under with { Style = PdfTextStyle.CreateBuilder().OfSize(20).Build() });
            Stamper.Stamp(document, Copy with { Id = PdfMarkId.Create("second") });
            var (saved, result) = Save(document, mode);

            using (saved)
            {
                var page = StampedPage.Of(saved);
                StampedPage.OperatorsOf(page.Prefix).Should().Be($"q {Mark} {Mark} {Mark}");
                Regex.Matches(page.Prefix, @"(\S+) Tf").Select(size => size.Groups[1].Value).Should().Equal(["20", "12", "12"], "the one asked under is under the others");
                StampedPage.OperatorsOf(page.Suffix).Should().Be(string.Join(' ', Enumerable.Repeat("Q", open + 1)));
                result.Report.Entries.Where(entry => entry.Code != PdfOperationCode.ContentBalanced).Should().ContainSingle()
                    .Which.Should().Match<PdfOperationEntry>(entry => entry.Code == PdfOperationCode.MarkPlacedUnder && entry.PageIndex == (PdfPageIndex)0);
            }
        }
    }

    [Fact]
    public void What_a_caller_draws_over_damaged_content_is_drawn_under_it_in_its_turn()
    {
        foreach (var stamped in new[] { false, true })
        {
            using var document = Open(Page("/Contents 4 0 R").Stream(4, "/Filter /FlateDecode", "not Flate at all"));

            if (stamped)
            {
                Stamper.Stamp(document, Copy);
            }

            Stamper.Draw(document, (PdfPageIndex)0, canvas => canvas.Content.Rectangle(0, 0, 1, 1).Fill());
            Stamper.Draw(document, (PdfPageIndex)0, canvas => canvas.Content.Rectangle(0, 0, 2, 2).Stroke(), PdfMarkDepth.Under);
            var (saved, result) = Save(document);

            using (saved)
            {
                var page = StampedPage.Of(saved);
                var drawn = StampedPage.OperatorsOf(page.Prefix).Split(' ').Where(name => name is "S" or "TJ" or "f");
                drawn.Should().Equal(stamped ? ["S", "TJ", "f"] : ["S", "f"], "what is asked under comes first, then the others as they were asked");
                StampedPage.OperatorsOf(page.Suffix).Should().Be("Q");
                var entry = result.Report.Entries.Should().ContainSingle().Which;
                entry.Code.Should().Be(PdfOperationCode.MarkPlacedUnder);
                entry.Message.Should().StartWith("The content of the page at index 0 is damaged");
            }
        }
    }

    [Fact]
    public void Marks_stay_where_they_are_asked_where_the_data_only_ends_early()
    {
        // Without its checksum, the data is whole; cut before, it lacks its end, up to which viewers draw it, and go on.
        foreach (var (contents, lost) in new[] { ("4 0 R", 4), ("[5 0 R 4 0 R]", 4), ("4 0 R", 7), ("[5 0 R 4 0 R]", 7), ("[4 0 R 5 0 R]", 7) })
        {
            using var document = Open(Page($"/Contents {contents}").Stream(4, "/Filter /FlateDecode", Deflated("0 0 10 10 re f")[..^lost]).Stream(5, "", "0 0 20 20 re f"));
            Stamper.Stamp(document, Copy);
            var (saved, result) = Save(document);

            using (saved)
            {
                var page = StampedPage.Of(saved);
                page.Prefix.Should().Be("q\n");
                StampedPage.OperatorsOf(page.Suffix).Should().Be($"Q {Mark}");
                result.Report.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.ContentUnverified);
            }
        }
    }

    /// <summary>The mark is where viewers show it already.</summary>
    [Fact]
    public void A_mark_under_damaged_content_is_said_to_be_under_nothing_else()
    {
        using var document = Open(Page("/Contents 4 0 R").Stream(4, "/Filter /FlateDecode", "not Flate at all"));
        Stamper.Stamp(document, Under);
        var (saved, result) = Save(document);

        using (saved)
        {
            StampedPage.OperatorsOf(StampedPage.Of(saved).Prefix).Should().Be($"q {Mark}");
            result.Report.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.ContentUnverified);
        }
    }

    [Fact]
    public void Content_that_leaves_more_open_than_any_does_is_wrapped_and_said_not_to_be_known()
    {
        foreach (var (repeated, known) in new[] { (PageContentScan.MostOpen, true), (PageContentScan.MostOpen + 1, false) })
        {
            using var document = Open(Page("/Contents 4 0 R").Stream(4, "", string.Concat(Enumerable.Repeat("q ", repeated))));
            Stamper.Stamp(document, Copy);
            var (saved, result) = Save(document);

            using (saved)
            {
                StampedPage.OperatorsOf(StampedPage.Of(saved).Suffix).Split(' ').Count(name => name == "Q").Should().Be(known ? repeated + 3 : 3, "the wrapper's, and the mark's own two");
                result.Report.Entries.Should().ContainSingle().Which.Code.Should().Be(known ? PdfOperationCode.ContentBalanced : PdfOperationCode.ContentUnverified);
            }
        }
    }

    [Theory]
    [InlineData("/Resources << /Font << /F1 6 0 R >> /ProcSet [/PDF] >>", "")]
    [InlineData("/Resources 5 0 R", "")]
    [InlineData("", "/Resources << /Font << /F1 6 0 R >> /ProcSet [/PDF] >>")]
    [InlineData("", "/Resources 5 0 R")]
    [InlineData("/Resources << /Font 7 0 R /ProcSet [/PDF] >>", "")]
    public void A_page_has_resources_of_its_own_and_the_ones_it_had_are_untouched(string page, string inherited)
    {
        foreach (var mode in new[] { PdfSaveMode.FullRewrite, PdfSaveMode.Incremental })
        {
            using var document = Open(new TestPdfBuilder()
                .WithObject(1, "<< /Type /Catalog /Pages 2 0 R /Kept 5 0 R >>")
                .WithObject(2, $"<< /Type /Pages /Kids [3 0 R 8 0 R] /Count 2 /MediaBox [0 0 200 200] {inherited} >>")
                .WithObject(3, $"<< /Type /Page /Parent 2 0 R /Contents 4 0 R {page} >>")
                .Stream(4, "", "BT /F1 12 Tf (a) Tj ET")
                .WithObject(5, "<< /Font << /F1 6 0 R >> /ProcSet [/PDF] >>")
                .WithObject(6, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>")
                .WithObject(7, "<< /F1 6 0 R >>")
                .WithObject(8, $"<< /Type /Page /Parent 2 0 R /Contents 4 0 R {page} >>"));
            Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("COPY {page}").OnPages(0).Build());
            using var saved = Save(document, mode).Saved;

            var fonts = StampedPage.Of(saved).Resources.Get(PdfName.Font).AsDictionary()!;
            fonts.Select(font => font.Key.Value).Should().BeEquivalentTo("F1", "AdcF1");
            StampedPage.Of(saved).Resources.Get(PdfName.Get("ProcSet")).Should().BeOfType<PdfArray>();

            var other = saved.Pages[(PdfPageIndex)1].Resources;
            other.Get(PdfName.Font).AsDictionary()!.Select(font => font.Key.Value).Should().Equal("F1");
            var kept = saved.Catalog!.Get(PdfName.Get("Kept")).AsDictionary()!;
            kept.Get(PdfName.Font).AsDictionary()!.Count.Should().Be(1);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("/Resources null")]
    [InlineData("/Resources [1 2]")]
    [InlineData("/Resources << /Font 12 >>")]
    public void A_page_with_no_resources_has_those_of_the_marks(string resources)
    {
        using var document = Open(Page($"/Contents 4 0 R {resources}").Stream(4, "", "0 0 10 10 re f"));
        Stamper.Stamp(document, Copy);
        using var saved = Save(document).Saved;

        StampedPage.Of(saved).Resources.Get(PdfName.Font).AsDictionary()!.Select(font => font.Key.Value).Should().Equal("AdcF1");
    }

    [Theory]
    [InlineData("/Resources << /Font << /AdcF1 6 0 R /AdcF7 6 0 R >> >>", "0 0 1 1 re f", "AdcF8")]
    [InlineData("", "BT /AdcF3 12 Tf (a) Tj ET", "AdcF4")]
    [InlineData("", "BT /Adc#463 12 Tf (a) Tj ET", "AdcF4")]
    [InlineData("/Resources << /XObject << /AdcF2 6 0 R >> >>", "0 0 1 1 re f", "AdcF3")]
    public void A_name_the_page_or_its_content_has_is_never_given(string resources, string content, string name)
    {
        using var document = Open(Page($"/Contents 4 0 R {resources}").Stream(4, "", content).WithObject(6, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"));
        Stamper.Stamp(document, Copy);
        using var saved = Save(document).Saved;

        var page = StampedPage.Of(saved);
        page.Resources.Get(PdfName.Font).AsDictionary()!.Select(font => font.Key.Value).Should().Contain(name);
        page.Suffix.Should().Contain($"/{name} ");
    }

    [Fact]
    public void Names_given_collide_with_none_and_are_the_same_every_run() =>
        Prop.ForAll(
            Gen.Elements("AdcF1", "AdcF2", "AdcF10", "AdcX1", "AdcGS1", "AdcF01", "AdcF", "F1", "AdcF99999999999999999999").ArrayOf().ToArbitrary(),
            Gen.Elements("AdcF1", "AdcF3", "AdcF12", "AdcX1", "Adc").ArrayOf().ToArbitrary(),
            (string[] held, string[] used) =>
            {
                var fonts = string.Concat(held.Distinct().Select(name => $"/{name} 6 0 R "));
                var content = string.Concat(used.Select(name => $"BT /{name} 12 Tf (a) Tj ET "));
                byte[] Stamped()
                {
                    using var document = Open(Page($"/Contents 4 0 R /Resources << /Font << {fonts} >> >>").Stream(4, "", content).WithObject(6, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>"));
                    Stamper.Stamp(document, Copy);
                    return Bytes(document);
                }

                var first = Stamped();
                using var saved = new PdfReader().Open(first);
                var names = StampedPage.Of(saved).Resources.Get(PdfName.Font).AsDictionary()!.Select(font => font.Key.Value).ToArray();
                var ours = names.Except(held).ToArray();
                return ours.Length == 1 && !used.Contains(ours[0]) && names.Length == held.Distinct().Count() + 1 && first.AsSpan().SequenceEqual(Stamped());
            }).Check(PropertyTests.Settings);

    [Theory]
    [MemberData(nameof(Modes))]
    public void Pages_that_share_a_large_dictionary_share_one_with_the_marks(PdfSaveMode mode)
    {
        var fonts = string.Concat(Enumerable.Range(1, PageResources.Small + 1).Select(i => string.Create(CultureInfo.InvariantCulture, $"/F{i} 6 0 R ")));
        var images = fonts.Replace("/F", "/X", StringComparison.Ordinal);
        using var document = Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, $"<< /Type /Pages /Kids [3 0 R 5 0 R 7 0 R] /Count 3 /MediaBox [0 0 200 200] /Resources << /Font << {fonts} >> /XObject << {images} >> >> >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>")
            .Stream(4, "", "0 0 10 10 re f")
            .WithObject(5, "<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>")
            .WithObject(6, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>")
            .WithObject(7, "<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>"));
        Stamper.Stamp(document, Copy);
        Stamper.Stamp(document, PdfStamp.CreateBuilder().KnownAs("alone").Line("ALONE {page}", PdfTextStyle.CreateBuilder().UseStandardFont(PdfStandardFont.HelveticaBold).Build()).OnPages(2).Build());
        using var saved = Save(document, mode).Saved;

        PdfObjectId[] Of(string category) => [.. Enumerable.Range(0, 3).Select(page => IdOf(StampedPage.Of(saved, page).Resources.GetRaw(PdfName.Get(category))!))];
        var (font, image) = (Of("Font"), Of("XObject"));
        font[1].Should().Be(font[0], "the two pages have the same added to the same dictionary");
        font[2].Should().NotBe(font[0], "the last has one more font");
        image.Distinct().Should().ContainSingle("nothing is added to it");
        StampedPage.Of(saved, 2).Resources.Get(PdfName.Font).AsDictionary()!.Count.Should().Be(PageResources.Small + 3);
        saved.Pages[(PdfPageIndex)0].Dictionary.Get(PdfName.Get("Parent")).AsDictionary()!.Get(PdfName.Resources).AsDictionary()!.Get(PdfName.Font).AsDictionary()!.Count.Should().Be(PageResources.Small + 1);
    }

    [Fact]
    public void An_update_writes_the_pages_marked_and_what_the_marks_need_alone()
    {
        var original = ThreePages();
        using var document = new PdfReader().Open(original);
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("COPY {page}").OnPages(0, 2).Build());
        var bytes = Bytes(document, PdfSaveMode.Incremental);
        bytes.AsSpan(0, original.Length).SequenceEqual(original).Should().BeTrue();

        using var saved = new PdfReader().Open(bytes);
        saved.WasRepaired.Should().BeFalse();
        var written = Regex.Matches(Encoding.Latin1.GetString(bytes.AsSpan(original.Length)), @"(?<=^|\n)(\d+) 0 obj").Select(match => int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)).ToArray();
        written.Where(number => number <= 6).Should().Equal(3, 6);
        written.Should().OnlyHaveUniqueItems();
        saved.Pages[(PdfPageIndex)1].Dictionary.GetRaw(PdfName.Contents).Should().BeOfType<PdfReference>();
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void Two_saves_of_the_same_marks_write_the_same_bytes(PdfSaveMode mode)
    {
        using var document = new PdfReader().Open(ThreePages());
        Stamper.Stamp(document, Copy);
        var first = Bytes(document, mode);
        Bytes(document, mode).Should().Equal(first);

        using var again = new PdfReader().Open(ThreePages());
        new PdfStamper().Stamp(again, Copy);
        Bytes(again, mode).Should().Equal(first);
    }

    [Fact]
    public void Marks_drawn_with_the_same_fonts_embed_them_once()
    {
        using var document = new PdfReader().Open(ThreePages());
        Stamper.Stamp(document, Copy);
        Stamper.Stamp(document, Under);
        using var saved = Save(document).Saved;

        Enumerable.Range(0, 3)
            .SelectMany(page => StampedPage.Of(saved, page).Resources.Get(PdfName.Font).AsDictionary()!)
            .Select(font => IdOf(font.Value))
            .Distinct().Should().ContainSingle();
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_mark_follows_its_page_through_the_edits_after_it(PdfSaveMode mode)
    {
        using var document = new PdfReader().Open(ThreePages());
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("COPY {page}").OnPages(0, 1).Build());
        document.Pages.Rotate((PdfPageIndex)0, PdfPageRotation.Clockwise90);
        document.Pages.Move((PdfPageIndex)0, (PdfPageIndex)2);
        document.Pages.RemoveAt((PdfPageIndex)0);
        using var saved = Save(document, mode).Saved;

        saved.Pages.Count.Should().Be(2);
        saved.Pages[(PdfPageIndex)0].Dictionary.GetRaw(PdfName.Contents).Should().BeOfType<PdfReference>("the third page has no mark, and is first now");
        StampedPage.OperatorsOf(StampedPage.Of(saved, 1).Suffix).Should().EndWith(Mark);
        saved.Pages[(PdfPageIndex)1].Rotate.Should().Be(PdfPageRotation.Clockwise90);
    }

    [Fact]
    public void A_page_the_tree_lists_twice_is_marked_once()
    {
        using var document = Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R 3 0 R] /Count 2 /MediaBox [0 0 200 200] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>")
            .Stream(4, "", "Q"));
        Stamper.Stamp(document, Copy);
        var (saved, result) = Save(document, PdfSaveMode.Incremental);

        using (saved)
        {
            StampedPage.OperatorsOf(StampedPage.Of(saved).Suffix).Should().Be($"Q {Mark}");
            result.Report.Entries.Should().ContainSingle().Which.PageIndex.Should().Be((PdfPageIndex)0);
        }
    }

    [Fact]
    public void A_document_with_no_page_has_nothing_to_mark()
    {
        using var document = Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [] /Count 0 >>"));
        Stamper.Stamp(document, Copy);
        var (saved, result) = Save(document, PdfSaveMode.Incremental);
        saved.Dispose();
        result.ObjectsWritten.Should().Be(0);
    }

    [Fact]
    public void A_page_that_is_no_object_of_its_own_is_refused_and_no_page_marked()
    {
        using var document = Open(new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R << /Type /Page /MediaBox [0 0 9 9] >>] /Count 2 /MediaBox [0 0 200 200] >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R >>"));
        FluentActions.Invoking(() => Stamper.Stamp(document, Copy)).Should().Throw<InvalidOperationException>().WithMessage("The page at index 1 is no page object*repair*");
        document.Changes?.PageEdits.Should().BeEmpty();
    }

    [Fact]
    public void Pages_marked_are_copied_nowhere_before_they_are_saved()
    {
        using var document = new PdfReader().Open(ThreePages());
        using var other = new PdfReader().Open(ThreePages());
        Stamper.Stamp(document, Copy);

        FluentActions.Invoking(() => document.Pages.Extract(new MemoryStream(), [(PdfPageIndex)0])).Should().Throw<InvalidOperationException>().WithMessage("Marks were put*");
        FluentActions.Invoking(() => other.Pages.Insert((PdfPageIndex)0, document)).Should().Throw<InvalidOperationException>().WithMessage("Marks were put*");
        FluentActions.Invoking(() => new PdfAssembler().Analyze([PdfAssemblyPart.FromDocument(document)])).Should().Throw<InvalidOperationException>().WithMessage("Marks were put*");
        FluentActions.Invoking(() => new PdfSplitter(options => options.SplitByPageCount(1)).Analyze(document)).Should().Throw<InvalidOperationException>().WithMessage("Marks were put*");
        FluentActions.Invoking(() => new PdfImposer().Analyze(document)).Should().Throw<InvalidOperationException>().WithMessage("Marks were put*");
    }

    [Fact]
    public void A_plan_of_sheets_does_not_outlive_a_mark_put_on_the_pages()
    {
        using var document = new PdfReader().Open(ThreePages());
        var imposer = new PdfImposer();
        var plan = imposer.Analyze(document);
        Stamper.Stamp(document, Copy);

        FluentActions.Invoking(() => imposer.Write(plan, new MemoryStream())).Should().Throw<ArgumentException>();
    }

    [Fact]
    public void A_stamper_refuses_what_it_cannot_mark()
    {
        var document = new PdfReader().Open(ThreePages());
        FluentActions.Invoking(() => Stamper.Stamp(null!, Copy)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Stamper.Stamp(document, (PdfStamp)null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Stamper.Stamp(Substitute.For<IPdfDocument>(), Copy)).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("COPY {page}").OnPages(3).Build())).Should().Throw<ArgumentOutOfRangeException>();
        document.Changes?.PageEdits.Should().BeEmpty();
        document.Dispose();
        FluentActions.Invoking(() => Stamper.Stamp(document, Copy)).Should().Throw<ObjectDisposedException>();
        FluentActions.Invoking(() => new PdfStamper(Substitute.For<IPdfFontRegistry>())).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => new PdfStamper(null!, static _ => { })).Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void A_stamper_draws_with_the_fonts_of_its_registry()
    {
        using var document = new PdfReader().Open(ThreePages());
        var stamper = new PdfStamper(new PdfFontRegistry(), _ => { });
        stamper.Options.Should().Be(PdfStampOptions.Default);
        stamper.Options.ToBuilder().Build().Should().Be(PdfStampOptions.CreateBuilder().Build());
        stamper.Stamp(document, Copy);
        Stamper.Stamp(document, Copy with { Elements = [new PdfStampLine((PdfStampText)"Payé 12 € {page}")], Id = PdfMarkId.Create("other") });
        using var saved = Save(document).Saved;

        var page = StampedPage.Of(saved);
        ShownText.Of(page.Suffix, page.Resources).Select(line => line.Text).Should().Equal("COPY 1", "Payé 12 € 1");
        page.Resources.Get(PdfName.Font).AsDictionary()!.Count.Should().Be(2, "each registry has its own");
    }

    [Fact]
    public void What_a_mark_says_that_no_font_has_is_reported()
    {
        using var document = new PdfReader().Open(ThreePages());
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("印").Build());
        var (saved, result) = Save(document);

        using (saved)
        {
            result.Diagnostics.Should().Contain(diagnostic => diagnostic.Code == PdfDiagnosticCode.TextCodePointNotCovered);
        }
    }

    [Fact]
    public void Content_pages_name_again_and_again_is_read_up_to_a_limit()
    {
        const int Pages = 40;
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, $"<< /Type /Pages /Kids [{string.Concat(Enumerable.Range(10, Pages).Select(page => $"{page} 0 R "))}] /Count {Pages} /MediaBox [0 0 200 200] >>")
            .Stream(4, "", "q " + new string(' ', 50_000))
            .Stream(5, "", "q " + new string(' ', 50_000));

        foreach (var page in Enumerable.Range(10, Pages))
        {
            _ = builder.WithObject(page, $"<< /Type /Page /Parent 2 0 R /Contents {4 + (page % 2)} 0 R >>");
        }

        var file = builder.BuildClassic(1);
        var limits = PdfReaderLimits.Default with { MaxContentCheckLength = 450_000 };
        using var document = new PdfReader(PdfReaderOptions.Default with { Limits = limits }).Open(file);
        Stamper.Stamp(document, Copy);
        var (saved, result) = Save(document);

        using (saved)
        {
            // Two streams read, then read again nine times, which reaches the limit; the last read is still known where a page names it.
            result.Report.Entries.Take(12).Select(entry => entry.Code.Value).Should().Equal([.. Enumerable.Repeat("stamp.content-balanced", 11), "stamp.content-unverified"]);
            result.Report.Count(PdfOperationCode.ContentUnverified).Should().Be((Pages - 11 + 1) / 2);
            result.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitContentCheck);
        }

        using var strict = new PdfReader(PdfReaderOptions.Default with { Limits = limits, ThrowOnLimit = true }).Open(file);
        Stamper.Stamp(strict, Copy);
        FluentActions.Invoking(() => Save(strict)).Should().Throw<PdfLimitExceededException>();
    }

    [Fact]
    public void Resources_pages_share_are_not_written_again_for_each_past_a_limit()
    {
        const int Pages = 40;
        var fonts = string.Concat(Enumerable.Range(1, 1000).Select(font => $"/F{font} 6 0 R "));
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, $"<< /Type /Pages /Kids [{string.Concat(Enumerable.Range(10, Pages).Select(page => $"{page} 0 R "))}] /Count {Pages} /MediaBox [0 0 200 200] /Resources << /Font << {fonts} >> >> >>")
            .WithObject(6, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");

        foreach (var page in Enumerable.Range(10, Pages))
        {
            // Each page's content has a name of its own that ours has to be past, so that none adds what another does.
            _ = builder.Stream(page + 100, "", $"/AdcF{page} 12 Tf").WithObject(page, $"<< /Type /Page /Parent 2 0 R /Contents {page + 100} 0 R >>");
        }

        var limits = PdfReaderLimits.Default with { MaxContentCheckLength = 640_000 };
        using var document = new PdfReader(PdfReaderOptions.Default with { Limits = limits }).Open(builder.BuildClassic(1));
        Stamper.Stamp(document, Copy);
        FluentActions.Invoking(() => Save(document)).Should().Throw<PdfLimitExceededException>().WithMessage("*resources*");
    }

    [Fact]
    public void Resources_pages_share_weigh_what_their_text_does()
    {
        // One entry, too long to be written in each page, and another in the page's own dictionary.
        ShouldPassTheLimit("/Resources SHARED", new string('n', 200_000), "<< /Foo (TEXT) >>", limit: 100_000);
        ShouldPassTheLimit("/Resources SHARED", new string('n', 2_000), "<< /Foo (TEXT) >>", limit: 20_000);
        ShouldPassTheLimit("/Resources SHARED", new string('n', 2_000), "<< /TEXT 1 >>", limit: 20_000);

        // Three hundred digits each, a number having no exponent.
        ShouldPassTheLimit("/Resources SHARED", string.Concat(Enumerable.Repeat($"1{new string('0', 300)}.0 ", 20)), "<< /Foo [TEXT] >>", limit: 100_000);
    }

    [Fact]
    public void Names_and_lists_of_streams_pages_share_are_not_gone_through_for_each_past_a_limit()
    {
        var spaces = string.Concat(Enumerable.Range(1, 200).Select(space => string.Create(CultureInfo.InvariantCulture, $"/C{space} [/CalGray] ")));

        // More large categories than are remembered, none of which a mark adds to.
        ShouldPassTheLimit("/Resources << /ColorSpace SHARED >>", spaces, "<< TEXT >>", limit: 50_000);
        ShouldPassTheLimit("/Contents SHARED", string.Concat(Enumerable.Repeat("5 0 R ", 1000)), "[ TEXT ]", limit: 100_000);
    }

    private static void ShouldPassTheLimit(string entry, string text, string shared, int limit)
    {
        const int Pages = 40;
        const int Shared = 10;

        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, $"<< /Type /Pages /Kids [{string.Concat(Enumerable.Range(20, Pages).Select(page => $"{page} 0 R "))}] /Count {Pages} /MediaBox [0 0 200 200] >>")
            .Stream(5, "", "q Q");

        foreach (var number in Enumerable.Range(6, Shared))
        {
            _ = builder.WithObject(number, shared.Replace("TEXT", text, StringComparison.Ordinal));
        }

        foreach (var page in Enumerable.Range(20, Pages))
        {
            _ = builder.WithObject(page, $"<< /Type /Page /Parent 2 0 R {entry.Replace("SHARED", string.Create(CultureInfo.InvariantCulture, $"{6 + (page % Shared)} 0 R"), StringComparison.Ordinal)} >>");
        }

        var file = builder.BuildClassic(1);

        using var document = new PdfReader(PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = limit } }).Open(file);
        Stamper.Stamp(document, Copy);
        FluentActions.Invoking(() => Save(document)).Should().Throw<PdfLimitExceededException>();

        using var trusted = new PdfReader().Open(file);
        Stamper.Stamp(trusted, Copy);
        Save(trusted).Saved.Dispose();
    }

    [Fact]
    public void Content_pages_take_turns_to_name_weighs_what_every_filter_gives()
    {
        const int Pages = 20;

        // A megabyte the first filter gives, and the second makes three bytes of.
        var inner = Deflated([.. Deflated("q Q"u8), .. new byte[1 << 20]]);
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, $"<< /Type /Pages /Kids [{string.Concat(Enumerable.Range(10, Pages).Select(page => $"{page} 0 R "))}] /Count {Pages} /MediaBox [0 0 200 200] >>")
            .Stream(4, "/Filter [/FlateDecode /FlateDecode]", inner)
            .Stream(5, "/Filter [/FlateDecode /FlateDecode]", inner);

        foreach (var page in Enumerable.Range(10, Pages))
        {
            _ = builder.WithObject(page, $"<< /Type /Page /Parent 2 0 R /Contents {4 + (page % 2)} 0 R >>");
        }

        using var document = new PdfReader(PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 5 << 20 } }).Open(builder.BuildClassic(1));
        Stamper.Stamp(document, Copy);
        var (saved, result) = Save(document);
        saved.Dispose();
        result.Diagnostics.Should().ContainSingle(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitContentCheck);
        result.Report.Count(PdfOperationCode.ContentUnverified).Should().Be(7, "six are read, and the last read is known where it is named again");
    }

    [Theory]
    [InlineData("{0} 0 R", 0, "the page before had the same content, which is not read again")]
    [InlineData("[{0} 0 R]", 14, "one page is read free, and five weigh")]
    public void A_stream_pages_reach_through_objects_that_only_refer_to_it_is_known(string contents, int unverified, string because) =>
        UnverifiedOf(
            20,
            1_000_000,
            contents,
            static (builder, number) => _ = builder.WithObject(number, "5 0 R"),
            new string(' ', 200_000)).Should().Be(unverified, because);

    [Fact]
    public void Streams_of_their_own_whose_filters_give_far_more_than_the_file_holds_weigh()
    {
        var inner = Deflated([.. Deflated("q Q"u8), .. new byte[1 << 20]]);

        UnverifiedOf(20, 5 << 20, "{0} 0 R", (builder, number) => _ = builder.Stream(number, "/Filter [/FlateDecode /FlateDecode]", inner), "").Should().BeInRange(12, 15);
    }

    [Fact]
    public void Content_pages_have_of_their_own_does_not_weigh_with_the_little_they_share() =>
        UnverifiedOf(
            50,
            100_000,
            "[5 0 R {0} 0 R 5 0 R]",
            static (builder, number) => _ = builder.Stream(number, "", new string(' ', 50_000)),
            "q Q").Should().Be(0);

    /// <summary>Stamps pages whose contents name an object each, and one they share, and gives how many are not certain.</summary>
    private static int UnverifiedOf(int pages, int limit, string contents, Action<TestPdfBuilder, int> own, string shared)
    {
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, $"<< /Type /Pages /Kids [{string.Concat(Enumerable.Range(10, pages).Select(page => $"{page} 0 R "))}] /Count {pages} /MediaBox [0 0 200 200] >>")
            .Stream(5, "", shared);

        foreach (var page in Enumerable.Range(10, pages))
        {
            own(builder, 1000 + page);
            _ = builder.WithObject(page, $"<< /Type /Page /Parent 2 0 R /Contents {string.Format(CultureInfo.InvariantCulture, contents, 1000 + page)} >>");
        }

        using var document = new PdfReader(PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = limit } }).Open(builder.BuildClassic(1));
        Stamper.Stamp(document, Copy);
        var (saved, result) = Save(document);
        saved.Dispose();
        result.Diagnostics.Count(diagnostic => diagnostic.Code == PdfDiagnosticCode.LimitContentCheck).Should().BeLessThanOrEqualTo(1);
        return result.Report.Count(PdfOperationCode.ContentUnverified);
    }

    [Fact]
    public void What_answers_the_content_pages_share_is_not_written_for_each_past_a_limit()
    {
        const int Pages = 20;
        var builder = new TestPdfBuilder()
            .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
            .WithObject(2, $"<< /Type /Pages /Kids [{string.Concat(Enumerable.Range(10, Pages).Select(page => $"{page} 0 R "))}] /Count {Pages} /MediaBox [0 0 200 200] >>")
            .Stream(4, "", string.Concat(Enumerable.Repeat("Q ", 1000)));

        foreach (var page in Enumerable.Range(10, Pages))
        {
            _ = builder.WithObject(page, "<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>");
        }

        using var document = new PdfReader(PdfReaderOptions.Default with { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 10 * 16_000 } }).Open(builder.BuildClassic(1));
        Stamper.Stamp(document, Copy);
        var (saved, result) = Save(document);
        saved.Dispose();
        result.Report.Count(PdfOperationCode.ContentBalanced).Should().Be(10);
        result.Report.Count(PdfOperationCode.ContentUnverified).Should().Be(10);
    }

    [Theory]
    [InlineData("BT (cut in a string")]
    [InlineData("BT [(whole) (cut")]
    [InlineData("BT [(whole) 12")]
    [InlineData("/P << /MCID 1")]
    [InlineData("BT <414")]
    [InlineData("BI /W 1 /H 1")]
    [InlineData("BI /W 1 /H 1 ID ab")]
    public void Content_cut_inside_a_value_is_said_not_to_be_certain(string content)
    {
        using var document = Open(Page("/Contents 4 0 R").Stream(4, "", content));
        Stamper.Stamp(document, Copy);
        var (saved, result) = Save(document);
        saved.Dispose();
        result.Report.Count(PdfOperationCode.ContentUnverified).Should().Be(1);
    }

    [Fact]
    public void A_name_the_page_has_is_never_given_twice()
    {
        // Past the digits of any name given: no name of ours can be this one.
        using var longer = Open(Page("/Resources << /Font << /AdcF1000000000000000000 5 0 R >> >>").WithObject(5, "<< /Type /Font /Subtype /Type1 /BaseFont /Courier >>"));
        Stamper.Stamp(longer, Copy);
        using var saved = Save(longer).Saved;
        StampedPage.Of(saved).Resources.Get(PdfName.Font).AsDictionary()!.Select(font => font.Key.Value).Should().BeEquivalentTo("AdcF1000000000000000000", "AdcF1");

        using var last = Open(Page("/Resources << /Font << /AdcF999999999999999999 5 0 R >> >>").WithObject(5, "<< /Type /Font /Subtype /Type1 /BaseFont /Courier >>"));
        Stamper.Stamp(last, Copy);
        FluentActions.Invoking(() => Save(last)).Should().Throw<PdfWriteException>().WithMessage("*/AdcF999999999999999999*");
    }

    private static byte[] Deflated(ReadOnlySpan<byte> data)
    {
        var output = new MemoryStream();

        using (var flate = new System.IO.Compression.ZLibStream(output, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
        {
            flate.Write(data);
        }

        return output.ToArray();
    }

    [Fact]
    public void Content_that_opens_states_by_the_million_costs_no_more_than_its_length()
    {
        const int Opened = 3_000_000;
        var file = Page("/Contents [4 0 R 5 0 R 4 0 R]")
            .Stream(4, "", string.Concat(Enumerable.Repeat("q ", Opened / 2)))
            .Stream(5, "", string.Concat(Enumerable.Repeat("BT /A BMC ", Opened / 10))).BuildClassic(1);
        using var document = new PdfReader().Open(file);
        Stamper.Stamp(document, Copy);
        var before = GC.GetAllocatedBytesForCurrentThread();
        var (saved, result) = Save(document, PdfSaveMode.Incremental);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        using (saved)
        {
            result.Report.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.ContentUnverified);
            result.BytesWritten.Should().BeLessThan(file.Length + 50_000);
            allocated.Should().BeLessThan(12L * file.Length);
        }
    }

    [Fact]
    public void Resources_that_hold_themselves_are_copied_once()
    {
        using var document = Open(Page("/Contents 4 0 R /Resources 5 0 R")
            .Stream(4, "", "0 0 10 10 re f")
            .WithObject(5, "<< /Font 5 0 R /XObject << /X1 5 0 R >> /Pattern 7 0 R >>")
            .WithObject(7, "7 0 R"));
        Stamper.Stamp(document, Copy);

        foreach (var mode in new[] { PdfSaveMode.FullRewrite, PdfSaveMode.Incremental })
        {
            using var saved = Save(document, mode).Saved;
            StampedPage.Of(saved).Resources.Get(PdfName.Font).AsDictionary()!.Select(font => font.Key.Value).Should().Contain("AdcF1");
        }
    }

    [Fact]
    public async Task An_asynchronous_save_writes_the_same()
    {
        foreach (var mode in new[] { PdfSaveMode.FullRewrite, PdfSaveMode.Incremental })
        {
            using var document = new PdfReader().Open(ThreePages());
            Stamper.Stamp(document, Copy);
            using var output = new MemoryStream();
            await document.SaveAsync(output, new PdfSaveOptions { Mode = mode }, cancellationToken: TestContext.Current.CancellationToken);
            output.ToArray().Should().Equal(Bytes(document, mode));
        }
    }

    private static PdfObjectId IdOf(PdfObject value) => value.Should().BeOfType<PdfReference>().Subject.Id;

    private static byte[] Deflated(string content)
    {
        using var output = new MemoryStream();

        using (var flate = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            flate.Write(Encoding.Latin1.GetBytes(content));
        }

        return output.ToArray();
    }

    private static TestPdfBuilder Page(string entries) => new TestPdfBuilder()
        .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
        .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 200] >>")
        .WithObject(3, $"<< /Type /Page /Parent 2 0 R {entries} >>");

    private static byte[] ThreePages() => new TestPdfBuilder()
        .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
        .WithObject(2, "<< /Type /Pages /Kids [3 0 R 5 0 R 6 0 R] /Count 3 /MediaBox [0 0 200 200] >>")
        .WithObject(3, "<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>")
        .Stream(4, "", "0 0 10 10 re f")
        .WithObject(5, "<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>")
        .WithObject(6, "<< /Type /Page /Parent 2 0 R /Contents 4 0 R >>")
        .BuildClassic(1);

    private static PdfDocument Open(TestPdfBuilder builder) => new PdfReader().Open(builder.BuildClassic(1));

    private static byte[] Bytes(PdfDocument document, PdfSaveMode mode = PdfSaveMode.FullRewrite)
    {
        using var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { Mode = mode });
        return output.ToArray();
    }

    private static (PdfDocument Saved, PdfSaveResult Result) Save(PdfDocument document, PdfSaveMode mode = PdfSaveMode.FullRewrite)
    {
        using var output = new MemoryStream();
        var result = document.Save(output, new PdfSaveOptions { Mode = mode });
        var saved = new PdfReader().Open(output.ToArray());
        saved.WasRepaired.Should().BeFalse();
        return (saved, result);
    }
}
