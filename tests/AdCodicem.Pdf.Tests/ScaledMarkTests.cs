using System.Globalization;
using AdCodicem.Pdf.Barcodes;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests;

/// <summary>What a save says of a mark whose drawing it scaled down to fit a page (<see cref="PdfOperationCode.MarkScaledDown"/>), and of what it does not say it.</summary>
public sealed class ScaledMarkTests
{
    private const string Small = "/MediaBox [0 0 100 100]";
    private const string Smaller = "/MediaBox [0 0 50 100]";
    private const string Large = "/MediaBox [0 0 600 800]";
    private static readonly PdfStamper Stamper = new();

    /// <summary>Marks 200 points wide at least, whose drawing is one for every page or made for each.</summary>
    public static TheoryData<string> Marks => ["stamp, shared", "stamp, faded", "stamp, per page", "exhibit, shared", "exhibit, per page", "bates, shared", "bates, per page"];

    [Theory]
    [MemberData(nameof(Marks))]
    public void A_mark_scaled_down_with_its_drawing_is_reported_once_with_its_first_page(string mark)
    {
        using var document = Open(Large, Small, Large, Smaller, Small);
        Put(document, mark);

        var entry = Reported(document).Should().ContainSingle().Subject;

        entry.Code.Should().Be(PdfOperationCode.MarkScaledDown);
        entry.PageIndex.Should().Be((PdfPageIndex)1);
        entry.Part.Should().BeNull();
        entry.Message.Should().Be("A mark was larger than its room on 3 pages, the first at index 1: it was scaled down, its drawing with it, to 25% of the size asked at the smallest. A code in it may be too small to scan.");
    }

    [Theory]
    [MemberData(nameof(Marks))]
    public void A_mark_that_fits_is_not_reported(string mark)
    {
        using var document = Open(Large, "/MediaBox [0 0 200 800]");
        Put(document, mark);

        Reported(document).Should().BeEmpty();
    }

    [Theory]
    [InlineData(PdfSaveMode.Incremental)]
    [InlineData(PdfSaveMode.FullRewrite)]
    public void The_first_page_is_the_first_of_the_document_saved_whatever_the_order_it_is_written_in(PdfSaveMode mode)
    {
        using var document = Open(Small, Large, Large, Small);
        document.Pages.Move((PdfPageIndex)0, (PdfPageIndex)3);
        document.Pages.Move((PdfPageIndex)2, (PdfPageIndex)1);
        Put(document, "stamp, per page");

        var entry = Reported(document, mode).Should().ContainSingle().Subject;

        entry.PageIndex.Should().Be((PdfPageIndex)1);
        entry.Message.Should().Contain("on 2 pages, the first at index 1:");
    }

    [Theory]
    [InlineData(199.9, false)]
    [InlineData(199.7, true)]
    public void A_drawing_a_hair_smaller_is_not_reported(double width, bool isReported)
    {
        using var document = Open(string.Create(CultureInfo.InvariantCulture, $"/MediaBox [0 0 {width} 800]"));
        Put(document, "stamp, shared");

        Reported(document).Should().HaveCount(isReported ? 1 : 0);
    }

    [Fact]
    public void The_line_beside_a_code_that_makes_it_smaller_is_reported()
    {
        using var document = Open("/MediaBox [0 0 595 842]");
        var code = Code128.Create("CASE-24-118");
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line(new string('m', 200)).Barcode(code, 144, 40).Build());

        Reported(document).Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.MarkScaledDown);
    }

    [Fact]
    public void A_mark_without_a_drawing_is_not_reported()
    {
        using var letterhead = Open(Large);
        using var document = Open(Smaller, Smaller);
        var wide = new string('m', 60);
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Line(wide).Rule().Build());
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Page(letterhead).Under().KnownAs("letterhead").Build());
        Stamper.Stamp(document, PdfHeaderFooter.CreateBuilder().Header(header => header.Center(wide)).Build());
        _ = Stamper.Number(document, PdfBatesNumbering.CreateBuilder().Prefixed(wide).Build(), PdfBatesNumber.First);

        Reported(document).Should().BeEmpty();
    }

    [Fact]
    public void An_exhibit_stamp_is_not_reported_where_its_drawing_is_not()
    {
        using var document = Open("/MediaBox [0 0 3000 800]", Smaller);
        var exhibit = PdfExhibitStamp.CreateBuilder().Line("{piece}").NumberPages($"{new string('m', 60)} {{piece-page}}").Drawing(1, 1, static (_, _) => { })
            .InsertSeparators(new string('m', 200)).Build();
        Stamper.Stamp(document, exhibit, [new PdfPiece(PdfExhibitNumber.Create("1"), PdfPageSelection.Create(..))]);

        // The separator and the page that has its number alone are smaller than what they say.
        Reported(document).Should().BeEmpty();
    }

    [Fact]
    public void Each_stamp_and_each_call_has_its_entry()
    {
        using var document = Open(Small, Small, Small);
        var exhibit = PdfExhibitStamp.CreateBuilder().Line("{piece}").AtTopRight(0, 0).Drawing(200, 10, static (_, _) => { }).Build();
        Stamper.Stamp(document, exhibit, [new PdfPiece(PdfExhibitNumber.Create("1"), PdfPageSelection.Create(2))]);
        Stamper.Stamp(document, exhibit, [new PdfPiece(PdfExhibitNumber.Create("2"), PdfPageSelection.Create(1))]);
        Stamper.Stamp(document, PdfStamp.CreateBuilder().Drawing(400, 10, static _ => { }).Build());

        Reported(document).Select(entry => $"{entry.PageIndex}: {entry.Message.Split(':')[0]}{entry.Message[entry.Message.IndexOf(", to ", StringComparison.Ordinal)..].Split('%')[0]}%").Should().Equal(
            "0: A mark was larger than its room on 3 pages, the first at index 0, to 25%",
            "1: A mark was larger than its room on 1 page, the first at index 1, to 50%",
            "2: A mark was larger than its room on 1 page, the first at index 2, to 50%");
    }

    private static void Put(PdfDocument document, string mark)
    {
        const double Width = 200;
        PdfPiece[] pieces = [new(PdfExhibitNumber.Create("1"), PdfPageSelection.Create(..))];

        switch (mark)
        {
            case "stamp, shared":
                Stamper.Stamp(document, PdfStamp.CreateBuilder().Drawing(Width, 10, static _ => { }).Build());
                break;
            case "stamp, faded":
                Stamper.Stamp(document, PdfStamp.CreateBuilder().Line("{page}").Drawing(Width, 10, static _ => { }).Faded(0.5).Build());
                break;
            case "stamp, per page":
                Stamper.Stamp(document, PdfStamp.CreateBuilder().Drawing(Width, 10, static (_, _) => { }).Build());
                break;
            case "exhibit, shared":
                Stamper.Stamp(document, PdfExhibitStamp.CreateBuilder().Line("{piece}").OnEveryPage().AtTopRight(0, 0).Barcode(Code128.Create("A"), Width, 10).Build(), pieces);
                break;
            case "exhibit, per page":
                Stamper.Stamp(document, PdfExhibitStamp.CreateBuilder().Line("{piece}").OnEveryPage().AtTopRight(0, 0).Drawing(Width, 10, static (_, _) => { }).Build(), pieces);
                break;
            case "bates, shared":
                _ = Stamper.Number(document, PdfBatesNumbering.CreateBuilder().AtBottomRight(0, 0).Barcode(Code128.Create("A"), Width, 10).Build(), PdfBatesNumber.First);
                break;
            default:
                _ = Stamper.Number(document, PdfBatesNumbering.CreateBuilder().AtBottomRight(0, 0).Drawing(Width, 10, static (_, _) => { }).Build(), PdfBatesNumber.First);
                break;
        }
    }

    private static PdfDocument Open(params string[] pages) => (PdfDocument)new PdfReader().Open(ImposedDocument.Of(pages));

    private static IReadOnlyList<PdfOperationEntry> Reported(PdfDocument document, PdfSaveMode mode = PdfSaveMode.FullRewrite)
    {
        var (written, result) = OverlaidDocument.Save(document, mode);
        written.Dispose();
        return result.Report.Entries;
    }
}
