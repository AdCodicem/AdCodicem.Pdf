using System.Globalization;
using System.Reflection;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The drawings that know the page they lie on, of a stamp (<see cref="PdfStampPerPageDrawing"/>), an exhibit stamp (<see cref="PdfExhibitDrawing"/>) and a Bates
/// numbering (<see cref="PdfBatesDrawing"/>): what they are given, where they lie, what the pages share, and that the mark is found and removed as any other.
/// </summary>
public sealed class PerPageDrawingTests
{
    private const string Labels = "/PageLabels << /Nums [0 << /S /r >> 2 << /S /D /P (A-) >>] >>";
    private static readonly PdfStamper Stamper = new();
    private static readonly PdfPageIndex First = (PdfPageIndex)0;

    public static TheoryData<string> Marks => ["stamp", "exhibit", "bates"];

    public static TheoryData<string, PdfSaveMode> MarksAndModes => new(Marks.SelectMany(mark => Enum.GetValues<PdfSaveMode>().Select(mode => (mark.Data, mode))));

    [Fact]
    public void A_stamp_s_drawing_is_given_each_page_as_the_edits_leave_it()
    {
        using var document = Open(ImposedDocument.Of(4, Labels));
        var given = new List<PdfMarkPage>();
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Drawing(10, 10, (_, page) => given.Add(page)).OnPages(1..4).Build());
        document.Pages.RemoveAt(First);
        given.Should().BeEmpty("nothing is drawn before the save");

        using var saved = Saved(document);

        given.Should().BeEquivalentTo([new PdfMarkPage(1, 3, "ii"), new PdfMarkPage(2, 3, "A-1"), new PdfMarkPage(3, 3, "A-2")], "in no order to count on");
    }

    [Fact]
    public void A_drawing_is_given_an_empty_label_and_nothing_is_reported()
    {
        using var document = Open(ImposedDocument.Of(1, "/PageLabels << /Nums [0 << >>] >>"));
        var given = new List<PdfMarkPage>();
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Drawing(10, 10, (_, page) => given.Add(page)).Build());
        var (saved, result) = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite);
        saved.Dispose();

        given.Should().Equal(new PdfMarkPage(1, 1, ""));
        result.Report.IsEmpty.Should().BeTrue();
    }

    [Theory]
    [InlineData(PdfExhibitExtent.FirstPage, "2:2.1:1/2", "4:3:1/1")]
    [InlineData(PdfExhibitExtent.EveryPage, "2:2.1:1/2", "3:2.1:2/2", "4:3:1/1")]
    public void An_exhibit_s_drawing_is_given_the_place_of_its_page_where_the_stamp_is(PdfExhibitExtent extent, params string[] expected)
    {
        using var document = Open(ImposedDocument.Of(3));
        var given = new List<PdfExhibitPage>();
        var exhibit = PdfExhibitStamp.CreateBuilder().Line("Exhibit {piece}").NumberPages("{piece-page}").Drawing(10, 10, (canvas, page) =>
        {
            given.Add(page);
            Box(canvas);
        }).InsertSeparators().Build();
        exhibit = exhibit with { Extent = extent };
        PdfPiece[] pieces = [new(PdfExhibitNumber.Create("2.1"), PdfPageSelection.Create(0..2)) { Title = "Lease" }, new(PdfExhibitNumber.Create("3"), PdfPageSelection.Create(2))];
        Stamper.Stamp(document, exhibit, pieces);
        document.Pages.RemoveAt(First);

        using var saved = Saved(document);

        given.Select(page => $"{page.Number + 1}:{page.Piece.Number}:{page.PiecePage}/{page.PiecePages}")
            .Should().Equal(expected.Select((said, at) => at == expected.Length - 1 ? $"5{said[1..]}" : said), "the separator of the second piece is a page");
        given[0].Piece.Should().BeSameAs(pieces[0]);
        given.Should().OnlyContain(page => page.Count == 4 && page.Label == page.Number.ToString(CultureInfo.InvariantCulture));

        // On the pages the number is alone on, and on the separators, nothing of it.
        var drawn = Enumerable.Range(0, 4).Where(index => StampedPage.OperatorsOf(StampedPage.Of(saved, index).Suffix).Contains(" re ", StringComparison.Ordinal)).Select(index => index + 1);
        drawn.Should().Equal(given.Select(page => page.Number));
    }

    [Fact]
    public void A_numbering_s_drawing_is_given_the_number_the_page_shows()
    {
        using var document = Open(ImposedDocument.Of(3, Labels));
        var given = new List<PdfBatesPage>();
        var numbering = PdfBatesNumbering.CreateBuilder().Prefixed("ABC").PaddedTo(3).Suffixed("-X").Drawing(10, 10, (_, page) => given.Add(page)).Build();
        Stamper.Number(document, numbering, PdfBatesNumber.Create(98));
        document.Pages.RemoveAt(First);

        using var saved = Saved(document);

        given.Should().Equal(new PdfBatesPage(1, 2, "ii", "ABC099-X"), new PdfBatesPage(2, 2, "A-1", "ABC100-X"));
    }

    [Theory]
    [InlineData("", 40, 60)]
    [InlineData("/CropBox [20 30 120 230]", 60, 90)]
    [InlineData("/UserUnit 2", 20, 30)]
    [InlineData("/Rotate 90", 140, 40)]
    [InlineData("/Rotate 180", 160, 240)]
    [InlineData("/Rotate 270", 60, 260)]
    public void A_drawing_lies_as_a_drawing_the_same_on_every_page_does(string entries, double x, double y)
    {
        using var apart = Open(ImposedDocument.Of([entries]));
        using var alike = Open(ImposedDocument.Of([entries]));
        var stamp = PdfStamp.CreateBuilder().AtBottomLeft(40, 60);
        Stamper.Stamp(apart, stamp.Drawing(30, 20, (canvas, _) => Box(canvas)).Build());
        Stamper.Stamp(alike, PdfStamp.CreateBuilder().AtBottomLeft(40, 60).Drawing(30, 20, Box).Build());

        using var first = Saved(apart);
        using var second = Saved(alike);

        var box = Shapes(first)[^1];
        box.Origin.X.Should().BeApproximately(x, 0.001);
        box.Origin.Y.Should().BeApproximately(y, 0.001);
        var expected = Shapes(second)[^1];
        (box.Origin, box.Across, box.Up).Should().Be((expected.Origin, expected.Across, expected.Up));
    }

    [Fact]
    public void A_drawing_shows_nothing_past_its_box_and_leaves_nothing_set_after_it()
    {
        using var document = Open(ImposedDocument.Of(1));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Drawing(30, 20, (canvas, _) => canvas.Content.SetLineWidth(9)).Line("{page}").Build());
        using var saved = Saved(document);

        StampedPage.OperatorsOf(StampedPage.Of(saved).Suffix).Should().Be("Q BDC q cm q cm re W n w Q q Tf BT Td TJ ET Q Q EMC");
        var box = Shapes(saved)[0];
        ((box.Across.X - box.Origin.X), (box.Up.Y - box.Origin.Y)).Should().Be((30, 20));
    }

    [Fact]
    public void A_drawing_is_stacked_and_framed_with_the_others_and_what_no_page_changes_is_one_form()
    {
        using var document = Open(ImposedDocument.Of(3));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("RECEIVED").Rule().Drawing(30, 20, (canvas, _) => Box(canvas)).Drawing(50, 10, Box).Framed(PdfLineFrame.Default).AtCenter().Build());
        using var saved = Saved(document);

        var pages = Enumerable.Range(0, 3).Select(index => StampedPage.Of(saved, index)).ToArray();
        pages.Should().OnlyContain(page => StampedPage.OperatorsOf(page.Suffix) == "Q BDC q cm Do q cm re W n re f Q Q EMC");
        pages.Sum(page => Shapes(page)[^1].Forms.Count).Should().Be(0, "each page's own drawing is in its content");
        pages.Select(page => Shapes(page)[0].Forms[0]).Distinct().Should().ContainSingle("the frame, the line, the rule and the other drawing are written once");

        // Under the line and the rule, and above the drawing all pages share.
        var (own, shared) = (Shapes(pages[0])[^2], Shapes(pages[0]).Single(shape => shape.Forms.Count == 2));
        own.Origin.Y.Should().BeApproximately(shared.Origin.Y + 10, 0.001);
        ((own.Origin.X + own.Across.X) / 2).Should().BeApproximately(100, 0.001);
    }

    // Marked so that what it calls compiles: nothing else that calls it does.
    [Fact]
    [Obsolete("Calls what the compiler refuses.")]
    public void A_drawing_that_awaits_is_refused_as_it_compiles()
    {
        foreach (var draw in (Action[])[
            () => PdfStamp.CreateBuilder().Drawing(1, 1, async canvas => await Task.Yield()),
            () => PdfStamp.CreateBuilder().Drawing(1, 1, async (canvas, page) => await Task.Yield()),
            () => PdfExhibitStamp.CreateBuilder().Drawing(1, 1, async (canvas, page) => await Task.Yield()),
            () => PdfBatesNumbering.CreateBuilder().Drawing(1, 1, async (canvas, page) => await Task.Yield()),
            () => _ = new PdfStampDrawing(1, 1, async canvas => await Task.Yield()),
            () => _ = new PdfStampPerPageDrawing(1, 1, async (canvas, page) => await Task.Yield()),
            () => _ = new PdfExhibitDrawing(1, 1, async (canvas, page) => await Task.Yield()),
            () => _ = new PdfBatesDrawing(1, 1, async (canvas, page) => await Task.Yield())])
        {
            draw.Should().Throw<NotSupportedException>().WithMessage("*await the data before*");
        }

        foreach (var builder in (Type[])[typeof(PdfStampBuilder), typeof(PdfExhibitStampBuilder), typeof(PdfBatesNumberingBuilder)])
        {
            builder.GetMethods().Where(method => method.Name == "Drawing" && method.GetParameters()[2].ParameterType.Name.StartsWith("Func", StringComparison.Ordinal))
                .Should().NotBeEmpty().And.OnlyContain(method => method.GetCustomAttribute<ObsoleteAttribute>()!.IsError);
        }

        foreach (var drawing in (Type[])[typeof(PdfStampDrawing), typeof(PdfStampPerPageDrawing), typeof(PdfExhibitDrawing), typeof(PdfBatesDrawing)])
        {
            drawing.GetConstructors().Should().ContainSingle(constructor => constructor.GetParameters().Length == 3
                && constructor.GetParameters()[2].ParameterType.Name.StartsWith("Func", StringComparison.Ordinal))
                .Which.GetCustomAttribute<ObsoleteAttribute>()!.IsError.Should().BeTrue();
        }
    }

    [Fact]
    public void A_drawing_alone_in_a_frame_leaves_the_frame_shared()
    {
        using var document = Open(ImposedDocument.Of(2));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Drawing(30, 20, (canvas, _) => Box(canvas)).Framed(PdfLineFrame.Default).Build());
        using var saved = Saved(document);

        StampedPage.OperatorsOf(StampedPage.Of(saved).Suffix).Should().Be("Q BDC q cm Do q cm re W n re f Q Q EMC");
        Shapes(saved)[0].Forms.Should().Equal(Shapes(saved, 1)[0].Forms).And.ContainSingle();
    }

    [Fact]
    public void A_drawing_alone_writes_no_form()
    {
        using var document = Open(ImposedDocument.Of(2));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Drawing(30, 20, (canvas, _) => Box(canvas)).Build());
        using var saved = Saved(document);

        StampedPage.OperatorsOf(StampedPage.Of(saved).Suffix).Should().Be("Q BDC q cm q cm re W n re f Q Q EMC");
        StampedPage.Of(saved).Resources.ContainsKey(PdfName.XObject).Should().BeFalse();
    }

    /// <summary>On the journal's 1,000 pages: a small drawing costs each page the few operators it adds, and the file no object.</summary>
    [Fact]
    public void A_drawing_costs_a_page_what_it_draws_and_the_file_no_object()
    {
        var (alike, objects) = Written(PdfStamp.CreateBuilder().Drawing(60, 60, Box));
        var (apart, others) = Written(PdfStamp.CreateBuilder().Drawing(60, 60, (canvas, _) => Box(canvas)));

        others.Should().Be(objects - 2, "the forms the pages shared, of the stamp and of its drawing, are no more");
        ((apart - alike) / 1000d).Should().BeLessThan(40);

        static (long Length, int Objects) Written(PdfStampBuilder stamp)
        {
            using var document = new PdfReader().Open(Corpus.PathOf("documents/stress/reportlab-journal-1000-pages.pdf"));
            Stamper.Stamp(document, stamp.Build());
            var result = document.Save(Stream.Null, new PdfSaveOptions { Mode = PdfSaveMode.FullRewrite });
            return (result.BytesWritten, result.ObjectsWritten);
        }
    }

    [Fact]
    public void A_drawing_beside_a_line_with_fields_and_a_page_as_large_as_it_fits_is_drawn_once()
    {
        using var document = Open(ImposedDocument.Of(2));
        using var letterhead = Open(ImposedDocument.Of(1));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(letterhead, First, PdfStampSize.FitPage).Line("Page {page}").Drawing(30, 20, (canvas, _) => Box(canvas)).Framed(PdfLineFrame.Default).Build());
        using var saved = Saved(document);

        foreach (var index in (int[])[0, 1])
        {
            var page = StampedPage.Of(saved, index);
            Shapes(page).Count(shape => shape.Forms.Count == 0).Should().Be(3, "the frame, the box shown and what is drawn in it");
            ShownText.Of(page.Suffix, page.Resources).Select(line => line.Text).Should().Equal($"Page {index + 1}");
        }
    }

    [Theory]
    [MemberData(nameof(Marks))]
    public void A_faded_drawing_is_taken_as_one_object_with_its_mark(string mark)
    {
        using var document = Open(ImposedDocument.Of(2));
        Put(Stamper, document, mark, (canvas, _) => Box(canvas), isFaded: true);
        using var saved = Saved(document);

        foreach (var index in (int[])[0, 1])
        {
            var page = StampedPage.Of(saved, index);
            StampedPage.OperatorsOf(page.Suffix).Should().Be("Q BDC q gs cm Do Q EMC");
            var box = Shapes(page)[^1];
            box.Opacity.Should().Be(0.5);
            box.IsWhole.Should().BeTrue();
            ((PdfStream)saved.GetObject(box.Forms[0])).Dictionary.Get(PdfName.Get("Group")).AsDictionary()!.Get(PdfName.Get("S")).Should().Be(PdfName.Get("Transparency"));
        }

        Shapes(saved)[^1].Forms[0].Should().NotBe(Shapes(saved, 1)[^1].Forms[0], "each page has its own");
    }

    [Fact]
    public void A_numbering_s_drawing_is_above_the_number_and_both_are_centered()
    {
        using var document = Open(ImposedDocument.Of(1));
        Stamper.Number(document, PdfBatesNumbering.CreateBuilder().Prefixed("ABC").Drawing(100, 20, (canvas, _) => Box(canvas)).AtBottomRight(10, 12).Build(), PdfBatesNumber.Create(7));
        using var saved = Saved(document);

        var page = StampedPage.Of(saved);
        var box = Shapes(page)[^2];
        var line = ShownText.Of(page.Suffix, page.Resources).Should().ContainSingle().Subject;
        line.Text.Should().Be("ABC000007");
        line.Y.Should().BeInRange(12, box.Origin.Y);
        ((line.X + line.End) / 2).Should().BeApproximately(140, 0.01);
        (box.Origin.X, box.Across.X).Should().Be((90, 190));
        box.Origin.Y.Should().BeApproximately(12 + (PdfBatesNumbering.CreateBuilder().Build().Style.Size * 1.2), 0.001);
    }

    [Fact]
    public void A_number_wider_than_its_drawing_is_placed_as_it_was_without_it()
    {
        using var document = Open(ImposedDocument.Of(1));
        using var plain = Open(ImposedDocument.Of(1));
        var numbering = PdfBatesNumbering.CreateBuilder().Prefixed("ABCDEFGH");
        Stamper.Number(plain, numbering.Build(), PdfBatesNumber.Create(7));
        Stamper.Number(document, numbering.Drawing(5, 20, (canvas, _) => Box(canvas)).Build(), PdfBatesNumber.Create(7));
        using var saved = Saved(document);
        using var expected = Saved(plain);

        var (number, alone) = (Text(saved), Text(expected));
        number.X.Should().BeApproximately(alone.X, 0.001);
        number.Y.Should().BeApproximately(alone.Y, 0.001);

        static ShownText Text(PdfDocument document)
        {
            var page = StampedPage.Of(document);
            return ShownText.Of(page.Suffix, page.Resources).Should().ContainSingle().Subject;
        }
    }

    [Fact]
    public void An_exhibit_s_drawing_is_under_its_lines_and_its_page_number()
    {
        using var document = Open(ImposedDocument.Of(1));
        Stamper.Stamp(document, PdfExhibitStamp.CreateBuilder().Line("Exhibit {piece}").NumberPages("{piece-page}/{piece-pages}").Drawing(30, 20, (canvas, _) => Box(canvas)).Build(), [new(PdfExhibitNumber.Create("1"))]);
        using var saved = Saved(document);

        var page = StampedPage.Of(saved);
        var top = Shapes(page)[^1].Up.Y;
        ShownText.Of(page.Suffix, page.Resources).Should().OnlyContain(line => line.Y > top).And.HaveCount(2);
    }

    [Theory]
    [MemberData(nameof(MarksAndModes))]
    public void A_mark_with_a_drawing_is_found_replaced_and_removed(string mark, PdfSaveMode mode)
    {
        var file = ImposedDocument.Of(2);
        using var document = Open(file);
        Put(Stamper, document, mark, (canvas, number) => canvas.DrawText($"first {number}", 0, 0, PdfTextStyle.Default));
        using var marked = OverlaidDocument.Save(document, mode).Written;

        Stamper.Find(marked).Should().ContainSingle().Which.Pages.Select(page => page.Value).Should().Equal(0, 1);
        Put(Stamper, marked, mark, (canvas, number) => canvas.DrawText($"second {number}", 0, 0, PdfTextStyle.Default));
        using var updated = OverlaidDocument.Save(marked, mode).Written;

        for (var index = 0; index < 2; index++)
        {
            var page = StampedPage.Of(updated, index);
            ShownText.Of(page.Suffix, page.Resources).Select(line => line.Text).Should().Contain($"second {index + 1}").And.NotContain($"first {index + 1}");
        }

        Stamper.Remove(updated, Stamper.Find(updated)[0].Id).Should().Be(2);
        using var removed = OverlaidDocument.Save(updated, PdfSaveMode.FullRewrite).Written;
        using var plain = Open(file);
        using var rewritten = OverlaidDocument.Save(plain, PdfSaveMode.FullRewrite).Written;
        using var settled = OverlaidDocument.Save(removed, PdfSaveMode.FullRewrite).Written;
        PdfGraphComparer.Compare(rewritten, settled).Should().BeNull();
    }

    [Theory]
    [MemberData(nameof(MarksAndModes))]
    public void The_same_inputs_give_the_same_bytes_whatever_the_culture(string mark, PdfSaveMode mode)
    {
        Written("en-US").Should().Equal(Written("fr-FR"));

        byte[] Written(string culture)
        {
            var before = CultureInfo.CurrentCulture;

            try
            {
                CultureInfo.CurrentCulture = new CultureInfo(culture);
                using var document = Open(ImposedDocument.Of(3, Labels));
                Put(Stamper, document, mark, (canvas, number) =>
                {
                    canvas.DrawText($"{number}", 0.5, 0.5, PdfTextStyle.Default);
                    canvas.Content.Rectangle(number + 0.5, 0, 1.25, 9).Fill();
                });
                using var output = new MemoryStream();
                document.Save(output, new PdfSaveOptions { Mode = mode });
                return output.ToArray();
            }
            finally
            {
                CultureInfo.CurrentCulture = before;
            }
        }
    }

    [Theory]
    [MemberData(nameof(Marks))]
    public void What_a_drawing_throws_ends_the_save_whole_and_the_document_is_as_it_was(string mark)
    {
        foreach (var isFaded in (bool[])[false, true])
        {
            using var document = Open(ImposedDocument.Of(3));
            var failure = new TimeoutException("the data did not come");
            var fails = true;
            var kept = new List<IPdfCanvas>();
            Put(Stamper, document, mark, (canvas, number) =>
            {
                kept.Add(canvas);
                canvas.DrawText($"{number}", 0, 0, PdfTextStyle.Default);

                if (fails && number == 2)
                {
                    _ = canvas.Content.Save();
                    throw failure;
                }
            }, isFaded);

            FluentActions.Invoking(() => OverlaidDocument.Save(document, PdfSaveMode.FullRewrite)).Should().Throw<TimeoutException>().Which.Should().BeSameAs(failure);
            kept.Select(IsClosed).Should().Equal(true, true);
            fails = false;

            using var saved = Saved(document);
            Stamper.Find(saved).Should().ContainSingle().Which.Pages.Should().HaveCount(3);
            kept.Select(IsClosed).Should().Equal(true, true, true, true, true);
        }

        static bool IsClosed(IPdfCanvas canvas)
        {
            try
            {
                canvas.DrawText("late", 0, 0, PdfTextStyle.Default);
                return false;
            }
            catch (InvalidOperationException)
            {
                return true;
            }
        }
    }

    [Fact]
    public void A_drawing_cannot_end_what_is_around_it_nor_leave_anything_open()
    {
        foreach (var draw in (Action<PdfContentWriter>[])[
            content => content.Restore(), content => content.EndMarkedContent(), content => content.Save(), content => content.MoveTo(0, 0), content => content.Finish()])
        {
            using var document = Open(ImposedDocument.Of(1));
            Stamper.Stamp(document, PdfStamp.CreateBuilder().Drawing(10, 10, (canvas, _) => draw(canvas.Content)).Build());
            FluentActions.Invoking(() => OverlaidDocument.Save(document, PdfSaveMode.FullRewrite)).Should().Throw<InvalidOperationException>();
        }
    }

    [Theory]
    [MemberData(nameof(Marks))]
    public void A_canvas_gives_the_fonts_of_the_stamper(string mark)
    {
        var fonts = new PdfFontRegistry();
        var stamper = new PdfStamper(fonts);
        using var document = Open(ImposedDocument.Of(1));
        var given = new List<IPdfFontRegistry>();
        Put(stamper, document, mark, (canvas, _) => given.Add(canvas.Fonts));
        using var saved = Saved(document);

        given.Should().ContainSingle().And.OnlyContain(registry => ReferenceEquals(registry, fonts));
    }

    [Theory]
    [MemberData(nameof(Marks))]
    public void A_label_given_to_drawings_on_every_page_weighs_as_one_shown_does(string mark)
    {
        var file = ImposedDocument.Of(20, $"/PageLabels << /Nums [0 << /P ({new string('n', 1000)}) >>] >>");
        using var document = new PdfReader(new PdfReaderOptions { Limits = PdfReaderLimits.Default with { MaxContentCheckLength = 100_000 } }).Open(file);
        Put(Stamper, document, mark, (_, _) => { });

        FluentActions.Invoking(() => OverlaidDocument.Save(document, PdfSaveMode.FullRewrite)).Should().Throw<PdfLimitExceededException>().WithMessage("*title and labels*");
    }

    [Fact]
    public void A_page_given_refuses_a_place_that_is_none_and_a_text_that_is_missing()
    {
        var piece = new PdfPiece(PdfExhibitNumber.Create("1"));

        foreach (var (number, count) in ((int, int)[])[(0, 1), (2, 1), (-1, 3)])
        {
            FluentActions.Invoking(() => new PdfMarkPage(number, count, "")).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("number");
            FluentActions.Invoking(() => new PdfExhibitPage(number, count, "", piece, 1, 1)).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("number");
            FluentActions.Invoking(() => new PdfExhibitPage(1, 1, "", piece, number, count)).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("piecePage");
            FluentActions.Invoking(() => new PdfBatesPage(number, count, "", "1")).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("number");
        }

        FluentActions.Invoking(() => new PdfMarkPage(1, 1, null!)).Should().Throw<ArgumentNullException>().WithParameterName("label");
        FluentActions.Invoking(() => new PdfExhibitPage(1, 1, null!, piece, 1, 1)).Should().Throw<ArgumentNullException>().WithParameterName("label");
        FluentActions.Invoking(() => new PdfExhibitPage(1, 1, "", null!, 1, 1)).Should().Throw<ArgumentNullException>().WithParameterName("piece");
        FluentActions.Invoking(() => new PdfBatesPage(1, 1, null!, "1")).Should().Throw<ArgumentNullException>().WithParameterName("label");
        FluentActions.Invoking(() => new PdfBatesPage(1, 1, "", null!)).Should().Throw<ArgumentNullException>().WithParameterName("bates");
        FluentActions.Invoking(() => new PdfBatesPage(1, 1, "", "")).Should().Throw<ArgumentException>().WithParameterName("bates");
    }

    [Fact]
    public void A_drawing_refuses_a_size_that_is_none_and_no_way_to_draw()
    {
        foreach (var size in (double[])[0, -1, double.NaN, double.PositiveInfinity])
        {
            FluentActions.Invoking(() => new PdfStampPerPageDrawing(size, 1, (_, _) => { })).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("width");
            FluentActions.Invoking(() => new PdfExhibitDrawing(1, size, (_, _) => { })).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("height");
            FluentActions.Invoking(() => new PdfBatesDrawing(size, 1, (_, _) => { })).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("width");
        }

        FluentActions.Invoking(() => new PdfStampPerPageDrawing(1, 1, (Action<IPdfCanvas, PdfMarkPage>)null!)).Should().Throw<ArgumentNullException>().WithParameterName("draw");
        FluentActions.Invoking(() => new PdfExhibitDrawing(1, 1, (Action<IPdfCanvas, PdfExhibitPage>)null!)).Should().Throw<ArgumentNullException>().WithParameterName("draw");
        FluentActions.Invoking(() => new PdfBatesDrawing(1, 1, (Action<IPdfCanvas, PdfBatesPage>)null!)).Should().Throw<ArgumentNullException>().WithParameterName("draw");
    }

    /// <summary>Puts a mark of one drawing, given the number of its page, on every page.</summary>
    private static void Put(PdfStamper stamper, PdfDocument document, string mark, Action<IPdfCanvas, int> draw, bool isFaded = false)
    {
        var opacity = PdfOpacity.Create(isFaded ? 0.5 : 1);

        switch (mark)
        {
            case "stamp":
                stamper.Stamp(document, PdfStamp.CreateBuilder().Drawing(40, 20, (canvas, page) => draw(canvas, page.Number)).Build() with { Opacity = opacity });
                break;
            case "exhibit":
                var exhibit = PdfExhibitStamp.CreateBuilder().Line("Exhibit {piece}").OnEveryPage().Drawing(40, 20, (canvas, page) => draw(canvas, page.PiecePage)).Build();
                stamper.Stamp(document, exhibit with { Opacity = opacity }, [new(PdfExhibitNumber.Create("1"))]);
                break;
            default:
                var numbering = PdfBatesNumbering.CreateBuilder().Drawing(40, 20, (canvas, page) => draw(canvas, int.Parse(page.Bates, CultureInfo.InvariantCulture))).Build();
                stamper.Number(document, numbering with { Opacity = opacity }, PdfBatesNumber.Create(1));
                break;
        }
    }

    private static void Box(IPdfCanvas canvas) => canvas.Content.Rectangle(0, 0, 9, 9).Fill();

    private static List<DrawnShape> Shapes(PdfDocument document, int index = 0) => Shapes(StampedPage.Of(document, index));

    private static List<DrawnShape> Shapes(StampedPage page) => DrawnShape.Of(page.Suffix, page.Resources);

    private static PdfDocument Open(byte[] file) => new PdfReader().Open(file);

    private static PdfDocument Saved(PdfDocument document) => OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;
}
