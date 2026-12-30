using System.Reflection;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.TestSupport;
using NSubstitute;

namespace AdCodicem.Pdf.Tests;

/// <summary>What a caller draws on an existing page (<see cref="IPdfStamper.Draw(IPdfDocument, PdfPageIndex, Action{IPdfCanvas}, PdfMarkDepth)"/>): in which space, when, and what it cannot do.</summary>
public sealed class StampDrawingTests
{
    private static readonly PdfStamper Stamper = new();
    private static readonly PdfPageIndex First = (PdfPageIndex)0;

    [Theory]
    [InlineData("", 100, 200, 110, 220)]
    [InlineData("/UserUnit 2", 100, 200, 105, 210)]
    [InlineData("/Rotate 90", 300, 200, 280, 210)]
    [InlineData("/Rotate 180", 300, 500, 290, 480)]
    [InlineData("/Rotate 270", 100, 500, 120, 490)]
    [InlineData("/Rotate 270 /UserUnit 2", 100, 500, 110, 495)]
    public void A_drawing_starts_at_the_bottom_left_of_the_page_as_its_reader_sees_it(string entries, double x, double y, double farX, double farY)
    {
        using var document = Open(ImposedDocument.Of([$"/MediaBox [0 0 900 900] /CropBox [100 200 300 500] {entries}"]));
        Stamper.Draw(document, First, canvas => canvas.Content.MoveTo(0, 0).LineTo(10, 20).Stroke());

        using var saved = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;

        var suffix = StampedPage.Of(saved).Suffix;
        StampedPage.OperatorsOf(suffix).Should().Be("Q BMC q cm m l S Q EMC");
        suffix.Should().Contain("/Artifact BMC").And.NotContain("Pagination");
        var numbers = suffix.Split('\n').First(line => line.EndsWith(" cm", StringComparison.Ordinal))[..^3].Split(' ')
            .Select(number => double.Parse(number, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        var matrix = new ContentMatrix(numbers[0], numbers[1], numbers[2], numbers[3], numbers[4], numbers[5]);
        matrix.Apply(0, 0).Should().Be((x, y));
        matrix.Apply(10, 20).Should().Be((farX, farY));
        matrix.Then(ContentMatrix.OfPage(document.Pages[First])).Should().Be(ContentMatrix.Identity);
    }

    [Fact]
    public void A_drawing_and_marks_are_drawn_in_the_order_they_were_put_over_the_page_or_under_it()
    {
        using var document = Open(ImposedDocument.Of(2));
        Stamper.Draw(document, First, canvas => canvas.Content.Rectangle(0, 0, 1, 1).Fill());
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("COPY").Build());
        Stamper.Draw(document, First, canvas => canvas.DrawText("Received", 40, 40, PdfTextStyle.Default));
        Stamper.Draw(document, First, canvas => canvas.Content.MoveTo(0, 0).LineTo(1, 1).Stroke(), PdfMarkDepth.Under);

        foreach (var mode in Enum.GetValues<PdfSaveMode>())
        {
            var (saved, result) = OverlaidDocument.Save(document, mode);

            using (saved)
            {
                var page = StampedPage.Of(saved);
                StampedPage.OperatorsOf(page.Prefix).Should().Be("q BMC q cm m l S Q EMC");
                StampedPage.OperatorsOf(page.Suffix).Should().Be("Q BMC q cm re f Q EMC BDC q cm Do Q EMC BMC q cm q Tf BT Td TJ ET Q Q EMC");
                StampedPage.OperatorsOf(StampedPage.Of(saved, 1).Suffix).Should().NotContain("BMC");
            }

            result.Report.Entries.Should().BeEmpty();
        }
    }

    [Fact]
    public void A_drawing_is_run_by_each_save_and_by_no_call()
    {
        using var document = Open(ImposedDocument.Of(1));
        var runs = 0;
        Stamper.Draw(document, First, _ => runs++);
        runs.Should().Be(0);

        OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written.Dispose();
        runs.Should().Be(1);
        OverlaidDocument.Save(document, PdfSaveMode.Incremental).Written.Dispose();

        runs.Should().Be(2);
    }

    [Fact]
    public void What_a_drawing_throws_ends_the_save_and_the_document_is_as_it_was()
    {
        using var document = Open(ImposedDocument.Of(1));
        var fails = true;
        Stamper.Draw(document, First, canvas =>
        {
            canvas.Content.Save();

            if (fails)
            {
                throw new TimeoutException("the data did not come");
            }

            canvas.Content.Restore();
        });

        FluentActions.Invoking(() => OverlaidDocument.Save(document, PdfSaveMode.FullRewrite)).Should().Throw<TimeoutException>();
        fails = false;

        using var saved = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;
        StampedPage.OperatorsOf(StampedPage.Of(saved).Suffix).Should().Be("Q BMC q cm q Q Q EMC");
    }

    [Fact]
    public void A_drawing_cannot_end_what_is_around_it_nor_leave_anything_open()
    {
        Drawing(canvas => canvas.Content.Restore()).Should().Throw<InvalidOperationException>();
        Drawing(canvas => canvas.Content.EndMarkedContent()).Should().Throw<InvalidOperationException>();
        Drawing(canvas => canvas.Content.Save()).Should().Throw<InvalidOperationException>();
        Drawing(canvas => canvas.Content.MoveTo(0, 0)).Should().Throw<InvalidOperationException>();
        Drawing(canvas => canvas.Content.Finish()).Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void A_canvas_draws_nothing_once_its_drawing_is_over()
    {
        using var document = Open(ImposedDocument.Of(1));
        IPdfCanvas? kept = null;
        Stamper.Draw(document, First, canvas => kept = canvas);
        OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written.Dispose();

        FluentActions.Invoking(() => kept!.DrawText("late", 0, 0, PdfTextStyle.Default)).Should().Throw<InvalidOperationException>().WithMessage("The drawing is finished.");
    }

    [Fact]
    public void A_canvas_draws_nothing_once_its_drawing_failed()
    {
        using var document = Open(ImposedDocument.Of(1));
        IPdfCanvas? kept = null;
        Stamper.Draw(document, First, canvas =>
        {
            kept = canvas;
            canvas.Content.Save();
            Fail();
        });
        FluentActions.Invoking(() => OverlaidDocument.Save(document, PdfSaveMode.FullRewrite)).Should().Throw<TimeoutException>();

        FluentActions.Invoking(() => kept!.DrawText("late", 0, 0, PdfTextStyle.Default)).Should().Throw<InvalidOperationException>().WithMessage("The drawing is finished.");

        static void Fail() => throw new TimeoutException("the data did not come");
    }

    [Fact]
    public void A_unit_too_small_to_undo_is_drawn_on_with_numbers_a_file_holds()
    {
        using var document = Open(ImposedDocument.Of([$"/UserUnit 0.{new string('0', 309)}1"]));
        Stamper.Draw(document, First, canvas => canvas.Content.Rectangle(0, 0, 9, 9).Fill());

        using var saved = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written;

        var matrix = StampedPage.Of(saved).Suffix.Split('\n').First(line => line.EndsWith(" cm", StringComparison.Ordinal))[..^3].Split(' ');
        matrix.Should().HaveCount(6).And.OnlyContain(number => number.Trim('-').All(digit => char.IsAsciiDigit(digit) || digit == '.'));
        matrix[1..3].Should().Equal("0", "0");
        matrix[0].Length.Should().BeGreaterThan(30, "a point is as many units as a file holds");
    }

    [Fact]
    public void The_document_does_not_change_while_a_drawing_runs()
    {
        using var document = Open(ImposedDocument.Of(1));
        Drawing(_ => document.Pages.Rotate(First, PdfPageRotation.Clockwise90), document).Should().Throw<InvalidOperationException>().WithMessage("The document cannot change*");
    }

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void A_drawing_shows_the_forms_of_the_document_and_no_others(PdfSaveMode mode)
    {
        using var document = Open(ImposedDocument.Of(1));
        using var other = Open(ImposedDocument.Of(1));
        var form = new PdfFormWriter(new PdfRectangle(0, 0, 9, 9));
        form.Content.Rectangle(0, 0, 9, 9).Fill();
        var reference = new PdfFormReference(document.AddObject(form.Finish()));
        Stamper.Draw(document, First, canvas => canvas.Content.DrawForm(reference));

        using (var saved = OverlaidDocument.Save(document, mode).Written)
        {
            StampedPage.Of(saved).Resources.GetDictionary(PdfName.XObject)!.Get(PdfName.Get("AdcX1")).Should().BeOfType<PdfStream>();
        }

        Stamper.Draw(document, First, canvas => canvas.Content.DrawForm(new PdfFormReference(other.ReferenceTo(new PdfObjectId(10, 0)))));
        FluentActions.Invoking(() => OverlaidDocument.Save(document, mode)).Should().Throw<PdfWriteException>().WithMessage("*another source*");
    }

    [Theory]
    [InlineData("/MarkInfo << /Marked true >>", 1)]
    [InlineData("/StructTreeRoot << /Type /StructTreeRoot >>", 1)]
    [InlineData("/MarkInfo << /Marked false >>", 0)]
    public void A_drawing_on_a_tagged_document_is_said_to_be_untagged_once_a_page(string catalog, int entries)
    {
        using var document = Open(ImposedDocument.Of(2, catalog));
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("COPY").Build());
        Stamper.Draw(document, (PdfPageIndex)1, _ => { });
        Stamper.Draw(document, (PdfPageIndex)1, _ => { }, PdfMarkDepth.Under);

        var (saved, result) = OverlaidDocument.Save(document, PdfSaveMode.FullRewrite);
        saved.Dispose();

        result.Report.Entries.Should().HaveCount(entries).And.OnlyContain(entry => entry.Code == PdfOperationCode.StampDrawingNotTagged && entry.PageIndex == (PdfPageIndex)1
            && entry.Message.StartsWith("What was drawn on the page at index 1 of this tagged document is an artifact", StringComparison.Ordinal));
    }

    [Fact]
    public void A_drawing_that_goes_on_past_a_text_it_left_half_drawn_ends_the_save()
    {
        using var document = Open(ImposedDocument.Of(1));
        using var output = new MemoryStream();
        using var writer = new PdfWriter(output, "1.7");
        using var fonts = new MarkFonts(new PdfFontRegistry(), writer, PdfGenerationOptions.Default);
        fonts.ThrowIfOver();

        FluentActions.Invoking(() => MarkCanvas.Draw(
                new PageEdit.PlacedDrawing(new PageEdit.NoMark(), _ => fonts.Fail(), PdfMarkDepth.Over, new PdfFontRegistry(), PdfConformancePolicy.RefuseConformanceLoss), document.Pages[First], fonts, new System.Buffers.ArrayBufferWriter<byte>(), new PdfResourceScope(), ClaimJudge.None))
            .Should().Throw<InvalidOperationException>().WithMessage("*half drawn*");
        FluentActions.Invoking(() => new MarkForms(writer, BalancedPageTree.OwnNumbers.Instance, grouped: false, version: 17).FormOf(new PdfStampDrawing(9, 9, _ => fonts.Fail()), fonts, ClaimJudge.None))
            .Should().Throw<InvalidOperationException>().WithMessage("*half drawn*");
    }

    // Marked so that what it calls compiles: nothing else that calls it does.
    [Fact]
    [Obsolete("Calls what the compiler refuses.")]
    public void A_drawing_that_awaits_is_refused_as_it_compiles()
    {
        using var document = Open(ImposedDocument.Of(1));

        FluentActions.Invoking(() => Stamper.Draw(document, First, async canvas => await Task.Yield())).Should().Throw<NotSupportedException>().WithMessage("*await the data before*");
        FluentActions.Invoking(() => new Bare().Stamping.Draw(document, First, async canvas => await Task.Yield())).Should().Throw<NotSupportedException>();

        foreach (var type in new[] { typeof(IPdfStamper), typeof(PdfStamper) })
        {
            type.GetMethod(nameof(IPdfStamper.Draw), [typeof(IPdfDocument), typeof(PdfPageIndex), typeof(Func<IPdfCanvas, Task>), typeof(PdfMarkDepth)])!
                .GetCustomAttribute<ObsoleteAttribute>()!.IsError.Should().BeTrue();
        }
    }

    [Fact]
    public void A_drawing_that_cannot_be_put_is_refused_by_the_call()
    {
        using var document = Open(ImposedDocument.Of(1));

        FluentActions.Invoking(() => Stamper.Draw(null!, First, _ => { })).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Stamper.Draw(document, First, (Action<IPdfCanvas>)null!)).Should().Throw<ArgumentNullException>();
        FluentActions.Invoking(() => Stamper.Draw(Substitute.For<IPdfDocument>(), First, _ => { })).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => Stamper.Draw(document, (PdfPageIndex)1, _ => { })).Should().Throw<ArgumentOutOfRangeException>();
        FluentActions.Invoking(() => Stamper.Draw(document, First, _ => { }, (PdfMarkDepth)2)).Should().Throw<ArgumentOutOfRangeException>().WithParameterName("depth");
        (document.Changes is null || document.Changes.IsEmpty).Should().BeTrue();
    }

    private static Action Drawing(Action<IPdfCanvas> draw, PdfDocument? on = null) => () =>
    {
        using var opened = on is null ? Open(ImposedDocument.Of(1)) : null;
        var document = on ?? opened!;
        Stamper.Draw(document, First, draw);
        OverlaidDocument.Save(document, PdfSaveMode.FullRewrite).Written.Dispose();
    };

    private static PdfDocument Open(byte[] file) => new PdfReader().Open(file);

    /// <summary>A stamper of a caller's own, which has the interface's own refusal.</summary>
    private sealed class Bare : IPdfStamper
    {
        public IPdfStamper Stamping => this;

        public PdfStampOptions Options => PdfStampOptions.Default;

        public void Stamp(IPdfDocument document, PdfStamp stamp) => throw new InvalidOperationException();

        public void Stamp(IPdfDocument document, PdfHeaderFooter headerFooter) => throw new NotSupportedException();

        public IReadOnlyList<PdfStampedPiece> Stamp(IPdfDocument document, PdfExhibitStamp exhibit, IReadOnlyList<PdfPiece> pieces) => throw new NotSupportedException();

        public PdfBatesRange Number(IPdfDocument document, PdfBatesNumbering numbering, PdfBatesNumber first) => throw new NotSupportedException();

        public IReadOnlyList<PdfPlacedMark> Find(IPdfDocument document) => throw new NotSupportedException();

        public int Remove(IPdfDocument document, PdfMarkId mark) => throw new NotSupportedException();

        public void Draw(IPdfDocument document, PdfPageIndex page, Action<IPdfCanvas> draw, PdfMarkDepth depth = PdfMarkDepth.Over) => throw new InvalidOperationException();
    }
}
