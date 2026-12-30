using System.Diagnostics;
using System.Globalization;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using static AdCodicem.Pdf.Tests.ImposedDocument;

namespace AdCodicem.Pdf.Tests;

/// <summary>M09's twelfth slice: links, bookmarks and named destinations follow the pages onto the sheets; the other annotations do not.</summary>
public sealed class ImposedLinkTests
{
    private const string Link = "/Type /Annot /Subtype /Link";
    private const string Turned = "/MediaBox [0 0 300 200]";

    [Theory]
    [InlineData("/Fit", "/FitR 200 0 400 300")]
    [InlineData("/FitB", "/FitR 200 0 400 300")]
    [InlineData("/XYZ 20 250 0", "/XYZ 220 250 0.0")]
    [InlineData("/XYZ 20 250 1.5", "/XYZ 220 250 1.5")]
    [InlineData("/XYZ null null null", "/XYZ 200 300 null")]
    [InlineData("/XYZ null 250", "/XYZ 200 250 null")]
    [InlineData("/XYZ 20", "/XYZ 220 300 null")]
    [InlineData("/FitH 250", "/FitH 250")]
    [InlineData("/FitH null", "/FitH 300")]
    [InlineData("/FitBH 250", "/FitBH 250")]
    [InlineData("/FitV 20", "/FitV 220")]
    [InlineData("/FitBV", "/FitBV 200")]
    [InlineData("/FitR 10 20 30 40", "/FitR 210 20 230 40")]
    [InlineData("/FitR 10 20 30", "/FitR 200 0 400 300")]
    [InlineData("/Unknown 3", "/XYZ 200 300 null")]
    [InlineData("", "/XYZ 200 300 null")]
    [InlineData("(Fit)", "/XYZ 200 300 null")]
    public void A_destination_shows_on_the_sheet_the_place_it_showed_on_the_page(string given, string expected) =>
        Destination("", given).Should().Be(expected);

    [Theory]
    [InlineData("/Fit", "/FitR 200 0 400 300")]
    [InlineData("/XYZ 20 150 2", "/XYZ 250 20 2.0")]
    [InlineData("/XYZ null 150 null", "/XYZ 250 300 null")]
    [InlineData("/XYZ 20 null null", "/XYZ 200 20 null")]
    [InlineData("/FitH 150", "/FitV 250")]
    [InlineData("/FitBH null", "/FitBV 200")]
    [InlineData("/FitV 20", "/FitH 20")]
    [InlineData("/FitBV null", "/FitBH 300")]
    [InlineData("/FitR 10 20 30 40", "/FitR 360 10 380 30")]
    public void A_destination_on_a_turned_page_turns_with_it(string given, string expected) =>
        Destination(Turned, given).Should().Be(expected);

    [Theory]
    [InlineData("[20 190 120 220]")]
    [InlineData("[20 190 200 220]")]
    [InlineData("[400 190 420 220]")]
    [InlineData("[220 300 240 320]")]
    [InlineData("[220 -20 240 0]")]
    public void A_link_the_crop_box_hides_is_not_laid_over_the_page_beside(string rectangle)
    {
        var file = Of(["", $"/MediaBox [0 -50 500 400] /CropBox [200 0 400 300] /Annots [<< {Link} /Rect {rectangle} /A << /S /URI /URI (https://example.org) >> >>]"]);

        var (output, report, _) = Impose(file, _ => { });

        report.Entries.Select(entry => (entry.Code, entry.PageIndex?.Value)).Should().Equal((PdfOperationCode.ImposedAnnotationsDropped, (int?)1));
        using var written = new PdfReader().Open(output);
        Annotations(written, 0).Should().BeEmpty();
    }

    [Fact]
    public void A_link_written_in_the_array_itself_keeps_its_areas_too()
    {
        var (output, _, _) = Impose(Of(["", $"/Annots [<< {Link} /Rect [10 20 30 40] /QuadPoints [10 40 30 40 10 20 30 20] >>]"]), _ => { });

        using var written = new PdfReader().Open(output);
        Numbers(Annotations(written, 0).Should().ContainSingle().Which.Entry("QuadPoints")).Should().Equal(210, 40, 230, 40, 210, 20, 230, 20);
    }

    [Theory]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NaN)]
    public void A_link_an_application_gave_a_side_that_is_no_number_is_not_placed(double side)
    {
        // The parser gives none: only a document edited before its analysis holds one.
        var link = new PdfDictionary();
        link.Set(PdfName.Get("Rect"), new PdfArray([PdfInteger.Create(0), PdfInteger.Create(0), new PdfReal(side), PdfInteger.Create(9)]));

        new PagePlacement(ContentMatrix.Identity, new PdfRectangle(0, 0, 200, 300)).TryPlace(link, out _, out _).Should().BeFalse();
    }

    [Fact]
    public void A_link_the_crop_box_cuts_is_cut_as_its_page_is_and_so_are_its_areas()
    {
        // Three lines: one hidden, one cut at the left, one whole; then a link whose areas are all hidden, whose rectangle is all there is to click.
        var file = Of(
            ["", $"/MediaBox [0 0 500 400] /CropBox [200 0 400 300] /Annots [130 0 R 131 0 R]"],
            more: builder => builder
                .WithObject(130, $"<< {Link} /Rect [150 250 250 350] /QuadPoints [150 350 190 350 150 320 190 320 150 290 250 290 150 280 250 280 210 270 250 270 210 260 250 260] >>")
                .WithObject(131, $"<< {Link} /Rect [150 100 450 120] /QuadPoints [150 120 190 120 150 100 190 100] >>"));

        var (output, report, _) = Impose(file, _ => { });

        report.Entries.Should().BeEmpty();
        using var written = new PdfReader().Open(output);
        var links = Annotations(written, 0);
        Numbers(links[0].Entry("Rect")).Should().Equal(200, 250, 250, 300);
        Numbers(links[0].Entry("QuadPoints")).Should().Equal(200, 290, 250, 290, 200, 280, 250, 280, 210, 270, 250, 270, 210, 260, 250, 260);
        Numbers(links[1].Entry("Rect")).Should().Equal(200, 100, 400, 120);
        links[1].ContainsKey(PdfName.Get("QuadPoints")).Should().BeFalse();
    }

    [Fact]
    public void A_link_lies_where_its_page_does_with_the_areas_it_covers()
    {
        var file = Of(
            ["", "/Annots [130 0 R << /Type /Annot /Subtype /Link /Rect [0 0 10 10] /A << /S /URI /URI (https://example.org) >> >> 131 0 R]"],
            more: builder => builder
                .WithObject(130, $"<< {Link} /Rect [10 20 30 40] /QuadPoints [10 40 30 40 10 20 30 20] /Border [0 0 0] /Dest [10 0 R /FitH 9] >>")
                .WithObject(131, $"<< {Link} /Rect 132 0 R /QuadPoints 133 0 R /Contents (kept) /P 20 0 R >>")
                .WithObject(132, "[10 20 30 40]")
                .WithObject(133, "[10 40 30 40 10 20 (a) 20]"));

        var (output, report, _) = Impose(file, options => options.OnSheets(new(200, 150)));

        report.Entries.Should().BeEmpty();
        using var written = new PdfReader().Open(output);
        var links = Annotations(written, 0);
        links.Should().HaveCount(3);
        Numbers(links[0].Entry("Rect")).Should().Equal(105, 10, 115, 20);
        Numbers(links[0].Entry("QuadPoints")).Should().Equal(105, 20, 115, 20, 105, 10, 115, 10);
        Place(written, links[0].Entry("Dest")).Should().Be("0 /FitH 4.5");
        Numbers(links[1].Entry("Rect")).Should().Equal(100, 0, 105, 5);
        links[1].Entry("A")!.AsDictionary()!.Entry("URI")!.ToString().Should().Contain("https://example.org");
        Numbers(links[2].Entry("Rect")).Should().Equal(105, 10, 115, 20);
        links[2].ContainsKey(PdfName.Get("QuadPoints")).Should().BeFalse("areas that cannot be read leave the rectangle");
        links[2].Entry("P").Should().BeSameAs(written.Pages[(PdfPageIndex)0].Dictionary);
    }

    [Fact]
    public void Bookmarks_names_and_the_place_the_file_opens_at_lead_to_the_sheets()
    {
        var file = Of(
            ["/Annots [130 0 R 131 0 R]", "", "", ""],
            "/OpenAction [20 0 R /FitH 9] /Outlines 150 0 R /Names << /Dests << /Names [(last) [20 0 R /XYZ 5 6 0]] >> >>",
            builder => builder
                .WithObject(130, $"<< {Link} /Rect [0 0 9 9] /Dest (last) >>")
                .WithObject(131, $"<< {Link} /Rect [0 0 9 9] /A << /S /GoTo /D [2 /Fit] >> >>")
                .WithObject(150, "<< /Type /Outlines /First 151 0 R /Last 151 0 R /Count 1 >>")
                .WithObject(151, "<< /Title (Three) /Parent 150 0 R /Dest [20 0 R /FitV 7] >>"));

        var (output, report, _) = Impose(file, _ => { });

        report.Entries.Should().BeEmpty();
        using var written = new PdfReader().Open(output);
        Place(written, written.Catalog!.Entry("OpenAction")).Should().Be("0 /FitH 9");
        Place(written, written.Catalog!.Entry("Outlines")!.AsDictionary()!.Entry("First")!.AsDictionary()!.Entry("Dest")).Should().Be("0 /FitV 207");
        Place(written, ((PdfArray)written.Catalog!.Entry("Names")!.AsDictionary()!.Entry("Dests")!.AsDictionary()!.Entry("Names")!)[1]).Should().Be("0 /XYZ 205 6 0.0");
        Annotations(written, 0)[0].Entry("Dest")!.ToString().Should().Be("\"last\"");
        Place(written, Annotations(written, 0)[1].Entry("A")!.AsDictionary()!.Entry("D")).Should().Be("1 /FitR 0 0 200 300");
    }

    [Fact]
    public void Links_alike_stay_apart_and_name_their_destination_as_the_output_does_after_a_page_with_resources()
    {
        // The catalog's /Dests becomes a name tree, whose keys are strings.
        var file = Of(
            ["/Resources << /ExtGState << /G 140 0 R >> >> /Annots [130 0 R 131 0 R]", ""],
            "/Dests << /there [20 0 R /Fit] >>",
            builder => builder
                .WithObject(130, $"<< {Link} /Rect [0 0 9 9] /Dest /there >>")
                .WithObject(131, $"<< {Link} /Rect [0 0 9 9] /Dest /there >>")
                .WithObject(140, "<< /CA 1 >>")
                .Stream(11, "", "/G gs"));

        using var written = new PdfReader().Open(Impose(file, _ => { }).Output);

        Annotations(written, 0).Should().HaveCount(2).And.OnlyHaveUniqueItems().And.OnlyContain(link => link.Entry("Dest")!.ToString() == "\"there\"");
    }

    [Fact]
    public void Other_annotations_are_dropped_and_counted_for_each_page()
    {
        var file = Of(
            ["/Annots [130 0 R 131 0 R 132 0 R null 99 0 R]", "/Annots [132 0 R 130 0 R 132 0 R]", "/Annots 134 0 R", "/Annots 134 0 R", "/Annots (none)"],
            more: builder => builder
                .WithObject(130, "<< /Type /Annot /Subtype /Text /Rect [0 0 9 9] /Popup 131 0 R >>")
                .WithObject(131, "<< /Type /Annot /Subtype /Popup /Rect [0 0 9 9] /Parent 130 0 R >>")
                .WithObject(132, $"<< {Link} /Rect [0 0 9 9] /Dest [10 0 R /Fit] >>")
                .WithObject(133, $"<< {Link} /Rect [0 0 9 9] /Dest [10 0 R /Fit] >>")
                .WithObject(134, "[133 0 R]"));

        var (output, report, _) = Impose(file, _ => { });

        report.Entries.Should().OnlyContain(entry => entry.Code == PdfOperationCode.ImposedAnnotationsDropped);
        report.Entries.Select(entry => (entry.PageIndex!.Value.Value, entry.Message)).Should().Equal(
            (0, "The page at index 0 has 2 annotations the sheet does not hold: only links on what the page shows are carried, each once."),
            (1, "The page at index 1 has 3 annotations the sheet does not hold: only links on what the page shows are carried, each once."),
            (3, "The page at index 3 has its annotations in an array another page has too: the sheet holds them once, where that page lies."));
        using var written = new PdfReader().Open(output);
        Annotations(written, 0).Should().ContainSingle();
        Annotations(written, 1).Should().ContainSingle();
        Annotations(written, 2).Should().BeEmpty();
    }

    [Theory]
    [InlineData("/Rect [0 0 9]")]
    [InlineData("/Rect (a)")]
    [InlineData("/Rect [0 0 /a 9]")]
    [InlineData("")]
    public void A_link_that_lies_nowhere_is_dropped(string rectangle)
    {
        var (output, report, _) = Impose(Of(["/Annots [130 0 R]"], more: builder => builder.WithObject(130, $"<< {Link} {rectangle} /Dest [10 0 R /Fit] >>")), _ => { });

        report.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.ImposedAnnotationsDropped);
        using var written = new PdfReader().Open(output);
        Annotations(written, 0).Should().BeEmpty();
    }

    [Fact]
    public void A_link_that_is_a_page_or_a_node_of_the_tree_as_well_is_dropped()
    {
        var file = Of(["/Annots [20 0 R 2 0 R]", "/Subtype /Link /Rect [0 0 9 9]"], more: builder => builder
            .WithObject(2, "<< /Type /Pages /Subtype /Link /Rect [0 0 9 9] /Count 2 /MediaBox [0 0 200 300] /Kids [10 0 R 20 0 R] >>"));

        var (output, report, _) = Impose(file, _ => { });

        report.Entries.Should().ContainSingle().Which.Message.Should().Contain("2 annotations");
        using var written = new PdfReader().Open(output);
        written.Pages.Count.Should().Be(1);
        Annotations(written, 0).Should().BeEmpty();
        Drawn(written, 0).Should().Equal(0, 1);
    }

    [Theory]
    [InlineData(80_008, true)]
    [InlineData(12, false)]
    public void A_link_keeps_its_areas_whatever_their_number(int numbers, bool carried)
    {
        var points = string.Join(' ', Enumerable.Repeat("1", numbers));

        var (output, report, _) = Impose(
            Of(["/Annots [130 0 R]"], more: builder => builder.WithObject(130, $"<< {Link} /Rect [0 0 9 9] /QuadPoints [{points}] >>")),
            options => options.AsGrid(1, 1));

        report.Entries.Should().BeEmpty();
        using var written = new PdfReader().Open(output);
        var areas = Annotations(written, 0).Should().ContainSingle().Which.Entry("QuadPoints") as PdfArray;
        areas?.Count.Should().Be(numbers);
        (areas is not null).Should().Be(carried, "an area cut short leaves the rectangle");
    }

    [Theory]
    [InlineData("/Border [0 0 1]", "[0 0 0.5]", null)]
    [InlineData("/Border [4 2 1 [3 1]]", "[2 1 0.5 [1.5 0.5]]", null)]
    [InlineData("/Border 140 0 R", "[2 1 0.5 [1.5 0.5]]", null)]
    [InlineData("/Border [0 0 /a]", "[0 0 /a]", null)]
    [InlineData("/Border [0 0 1 [/a]]", "[0 0 1 [/a]]", null)]
    [InlineData("/Border [0 0 1 2 [3]]", "[0 0 1 2 [3]]", null)]
    [InlineData("/BS << /W 2 /S /D /D [3 1] >>", null, "/W 1 /S /D /D [1.5 0.5]")]
    [InlineData("/BS 142 0 R", null, "/W 1 /S /D /D [1.5 0.5]")]
    [InlineData("/BS << /S /U >>", null, "/W 0.5 /S /U")]
    [InlineData("/BS << /D /a >>", null, "/W 0.5")]
    [InlineData("/Border [0 0 1] /BS << /W 2 >>", "[0 0 0.5]", "/W 1")]
    [InlineData("", null, null)]
    public void A_links_border_is_scaled_with_its_page(string entries, string? border, string? style)
    {
        var link = $"<< {Link} /Rect [0 0 9 9] {entries} >>";
        var file = Of(["", $"/Annots [130 0 R {link}]"], more: builder => builder
            .WithObject(130, link)
            .WithObject(140, "[4 2 1 141 0 R]")
            .WithObject(141, "[3 1]")
            .WithObject(142, "<< /W 2 /S /D /D 141 0 R >>"));

        using var halved = new PdfReader().Open(Impose(file, options => options.OnSheets(new(200, 150))).Output);
        Annotations(halved, 0).Should().HaveCount(2).And.AllSatisfy(annotation =>
        {
            Text(annotation.Entry("Border")).Should().Be(border);
            Text(annotation.Entry("BS")).Should().Be(style);
        });

        using var whole = new PdfReader().Open(Impose(file, _ => { }).Output);
        using var source = new PdfReader().Open(file);
        var given = (PdfDictionary)source.GetObject(new PdfObjectId(130));
        Annotations(whole, 0).Should().HaveCount(2).And.AllSatisfy(annotation =>
        {
            Text(annotation.Entry("Border")).Should().Be(Text(given.Entry("Border")), "a page of its own size keeps it");
            Text(annotation.Entry("BS")).Should().Be(Text(given.Entry("BS")));
        });

        static string? Text(PdfObject? value) => value?.Resolve() switch
        {
            null => null,
            PdfArray array => $"[{string.Join(' ', array.Select(Text))}]",
            PdfDictionary dictionary => string.Join(' ', dictionary.Select(entry => $"/{entry.Key.Value} {Text(entry.Value)}")),
            PdfName name => "/" + name.Value,
            var number => number.AsNumber()!.Value.ToString(CultureInfo.InvariantCulture),
        };
    }

    [Theory]
    [InlineData("/Border 140 0 R", "[1 1 1 141 0 R]", "DASHES")]
    [InlineData("/Border 140 0 R", "[1 1 1 DASHES]", "null")]
    [InlineData("/Border 140 0 R", "DASHES", "null")]
    [InlineData("/BS 140 0 R", "<< /D DASHES >>", "null")]
    [InlineData("/BS << /D 140 0 R >>", "141 0 R", "DASHES")]
    [InlineData("/Border EACH", "DASHES", "null")]
    public void A_long_border_many_links_share_is_weighed(string border, string first, string second)
    {
        Imposing(17, 100).Should().Throw<PdfLimitExceededException>().WithMessage("*streams or arrays*");
        Imposing(16, 100).Should().NotThrow("a short one is no more than a link holds");
        Imposing(17, 1).Should().NotThrow("each is read once before it counts");
        Imposing(17, 100, isScaled: false).Should().NotThrow("a page that keeps its size keeps the borders it has");

        Action Imposing(int numbers, int links, bool isScaled = true)
        {
            var dashes = $"[{string.Join(' ', Enumerable.Repeat("1", numbers))}]";
            var file = Of(
                [$"/Annots [{string.Join(' ', Enumerable.Range(200, links).Select(i => string.Create(CultureInfo.InvariantCulture, $"{i} 0 R")))}]"],
                more: builder =>
                {
                    _ = builder
                        .WithObject(140, first.Replace("DASHES", dashes, StringComparison.Ordinal))
                        .WithObject(141, second.Replace("DASHES", dashes, StringComparison.Ordinal));

                    for (var i = 200; i < 200 + links; i++)
                    {
                        _ = builder.WithObject(i, $"<< {Link} /Rect [0 0 9 9] {border.Replace("EACH", string.Create(CultureInfo.InvariantCulture, $"{i + 10_000} 0 R"), StringComparison.Ordinal)} >>").WithObject(i + 10_000, "140 0 R");
                    }
                });
            return () => Impose(file, options => options.OnSheets(isScaled ? new(200, 150) : new(400, 300)), new PdfReaderOptions { Limits = new PdfReaderLimits { MaxContentCheckLength = 200_000 } });
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Areas_many_links_share_are_weighed(bool isEachThroughAnother)
    {
        // Two thousand links name one array of eighty thousand numbers: placed for each, it would be 160 million, held until the sheet is written.
        var file = Of(
            [$"/Annots [{string.Join(' ', Enumerable.Range(200, 2_000).Select(i => string.Create(CultureInfo.InvariantCulture, $"{i} 0 R")))}]"],
            more: builder =>
            {
                _ = builder.WithObject(130, $"[{string.Join(' ', Enumerable.Repeat("1", 80_000))}]");

                for (var i = 200; i < 2_200; i++)
                {
                    _ = builder.WithObject(i, $"<< {Link} /Rect [0 0 9 9] /QuadPoints {(isEachThroughAnother ? i + 10_000 : 130)} 0 R >>").WithObject(i + 10_000, "130 0 R");
                }
            });
        var clock = Stopwatch.StartNew();

        var before = GC.GetAllocatedBytesForCurrentThread();

        FluentActions.Invoking(() => Impose(file, _ => { })).Should().Throw<PdfLimitExceededException>().WithMessage("*streams or arrays*");
        (GC.GetAllocatedBytesForCurrentThread() - before).Should().BeLessThan(400_000_000);
        clock.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(20));
    }

    [Fact]
    public void The_areas_of_a_node_of_the_page_tree_listed_as_a_link_are_not_read()
    {
        const int Times = 2_000;
        var file = Of(
            [$"/Annots [{string.Join(' ', Enumerable.Repeat("2 0 R", Times))}]"],
            more: builder => builder
                .WithObject(2, "<< /Type /Pages /Count 1 /MediaBox [0 0 200 300] /Kids [10 0 R] /Subtype /Link /Rect [0 0 9 9] /QuadPoints 130 0 R >>")
                .WithObject(130, $"[{string.Join(' ', Enumerable.Repeat("1", 800))}]"));

        // Each time it is listed, they would weigh again: 1.6 million numbers in all.
        var (_, report, _) = Impose(file, _ => { }, new PdfReaderOptions { Limits = new PdfReaderLimits { MaxContentCheckLength = 1_000_000 } });

        report.Entries.Should().ContainSingle().Which.Message.Should().Contain("2000 annotations");
    }

    /// <summary>Gives the destination <paramref name="given"/> to the second of two pages becomes on their sheet, without its page.</summary>
    private static string Destination(string entries, string given)
    {
        // The third page and the fourth make the document stand: the second alone is turned.
        var file = Of(["/Annots [130 0 R]", entries, "", ""], more: builder => builder.WithObject(130, $"<< {Link} /Rect [0 0 9 9] /Dest [20 0 R {given}] >>"));
        using var written = new PdfReader().Open(Impose(file, _ => { }).Output);
        var place = Place(written, Annotations(written, 0).Should().ContainSingle().Which.Entry("Dest"));
        place.Should().StartWith("0 ");
        return place[2..];
    }

    /// <summary>Gives a destination as the index of its page and the rest of its array.</summary>
    private static string Place(PdfDocument document, PdfObject? destination)
    {
        var array = (PdfArray)destination!.Resolve();
        var page = document.Pages.Single(page => ReferenceEquals(page.Dictionary, array[0].Resolve()));
        return string.Create(CultureInfo.InvariantCulture, $"{page.Index.Value} {string.Join(' ', array.Skip(1).Select(item => item.ToString()))}");
    }

    private static PdfDictionary[] Annotations(PdfDocument document, int sheet) =>
        document.Pages[(PdfPageIndex)sheet].Dictionary.Get(PdfName.Annots) is PdfArray annotations ? [.. annotations.Select(item => (PdfDictionary)item.Resolve())] : [];
}
