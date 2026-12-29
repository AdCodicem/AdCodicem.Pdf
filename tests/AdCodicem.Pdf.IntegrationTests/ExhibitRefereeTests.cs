using System.Globalization;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>M09's case file held to poppler and qpdf: what <c>pdftotext</c> reads on each page of each piece, and the pages qpdf counts, separators included.</summary>
[Collection(RefereeCollection.Name)]
public class ExhibitRefereeTests(RefereeContainer referee, RefereeOutput output)
{
    [Fact]
    public async Task Each_document_carries_its_number_and_its_pages()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var stamped = new List<(string Path, PdfStampedPiece Piece)>();
        ExhibitSet.EachDocument((file, document, piece) =>
        {
            var path = output.PathOf($"exhibit-{Path.GetFileName(file)}");
            _ = document.Save(path);
            stamped.Add((path, piece));
        });

        foreach (var (path, piece) in stamped)
        {
            ShouldCarry(await PagesAsync(path, piece.Pages.Count + 1), piece);
        }
    }

    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public async Task A_volume_carries_the_numbers_and_the_pages_of_its_pieces(PdfSaveMode mode)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var path = output.PathOf($"exhibits-volume-{mode}.pdf");
        IReadOnlyList<PdfStampedPiece> stamped = [];
        ExhibitSet.AsVolume((document, pieces) =>
        {
            _ = document.Save(path, new PdfSaveOptions { Mode = mode });
            stamped = pieces;
        });

        var pages = await PagesAsync(path, 84 + 6);
        stamped.Should().HaveCount(6);

        foreach (var piece in stamped)
        {
            ShouldCarry(pages, piece);
        }
    }

    /// <summary>Gives the text of each page, which qpdf counts as many of and finds no fault with.</summary>
    private async Task<string[]> PagesAsync(string path, int count)
    {
        var (_, counted, _) = await referee.RunAsync("qpdf", "--show-npages", referee.Map(path));
        counted.Trim().Should().Be(count.ToString(CultureInfo.InvariantCulture), path);
        var (exitCode, text, stderr) = await referee.RunAsync("pdftotext", "-enc", "UTF-8", referee.Map(path), "-");
        exitCode.Should().Be(0, stderr);
        return text.Split('\f')[..^1];
    }

    private static void ShouldCarry(string[] pages, PdfStampedPiece piece)
    {
        // pdftotext writes a no-break space as a space.
        var name = $"Pièce n° {piece.Piece.Number}";

        // The separator says the number and the title, on as many lines as it takes, and nothing else.
        string.Join(' ', pages[piece.Separator!.Value.Value].Split('\n', StringSplitOptions.RemoveEmptyEntries)).Should().Be($"{name} {piece.Piece.Title}");
        pages[piece.Pages[0].Value].Should().Contain(name).And.Contain(ExhibitSet.Firm);

        for (var at = 0; at < piece.Pages.Count; at++)
        {
            pages[piece.Pages[at].Value].Should().Contain(string.Create(CultureInfo.InvariantCulture, $"p. {at + 1}/{piece.Pages.Count}"), $"page {at} of piece {name}");
        }
    }
}
