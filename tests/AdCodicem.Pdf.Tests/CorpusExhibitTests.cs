using System.Globalization;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests;

/// <summary>A case file of the corpus's documents stamped piece by piece (M09, slice 7), as our own reader finds it.</summary>
public sealed class CorpusExhibitTests
{
    /// <summary>As six documents, then as one volume; in both modes of a save.</summary>
    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void Every_piece_carries_its_number_and_its_pages(PdfSaveMode mode)
    {
        ExhibitSet.EachDocument((file, document, piece) =>
        {
            using var saved = Saved(document, mode);
            saved.Pages.Count.Should().Be(Corpus.Get(file).Expect.Pages + 1);
            ShouldCarry(saved, piece, Corpus.Get(file).Expect.Pages!.Value);
        });

        ExhibitSet.AsVolume((document, pieces) =>
        {
            using var saved = Saved(document, mode);
            saved.Pages.Count.Should().Be(84 + 6);
            pieces.Select(piece => piece.Piece.Number.Value).Should().Equal("4", "3", "2.2", "2.1", "2", "1");
            pieces.Reverse().SelectMany(piece => piece.Pages.Prepend(piece.Separator!.Value)).Select(page => page.Value).Should().Equal(Enumerable.Range(0, 90));

            foreach (var (piece, (_, _, file)) in pieces.Reverse().Zip(ExhibitSet.Pieces))
            {
                ShouldCarry(saved, piece, Corpus.Get(file).Expect.Pages!.Value);
            }
        });
    }

    private static void ShouldCarry(PdfDocument saved, PdfStampedPiece piece, int count)
    {
        var name = $"Pièce n°\u00A0{piece.Piece.Number}";
        var separator = Said(saved, piece.Separator!.Value);
        separator[0].Should().Be(name);
        string.Join(' ', separator.Skip(1)).Should().Be(piece.Piece.Title);
        piece.Pages.Should().HaveCount(count);

        for (var at = 0; at < count; at++)
        {
            var number = string.Create(CultureInfo.InvariantCulture, $"p. {at + 1}/{count}");
            Said(saved, piece.Pages[at]).Should().Equal(at == 0 ? [ExhibitSet.Firm, name, number] : [number], $"page {at} of piece {piece.Piece.Number}");
        }
    }

    /// <summary>What the mark of a page says, from its top.</summary>
    private static List<string> Said(PdfDocument saved, PdfPageIndex index)
    {
        var page = StampedPage.Of(saved, index.Value);
        var seen = ContentMatrix.OfPage(saved.Pages[index]);
        var drawn = new[] { page.Prefix, page.Suffix }.Single(content => content.Contains("/Artifact", StringComparison.Ordinal));
        return [.. ShownText.Of(drawn[drawn.IndexOf("/Artifact", StringComparison.Ordinal)..], page.Resources).OrderByDescending(line => seen.Apply(line.X, line.Y).Y).Select(line => line.Text)];
    }

    private static PdfDocument Saved(IPdfDocument document, PdfSaveMode mode)
    {
        var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { Mode = mode });
        return new PdfReader().Open(output.ToArray());
    }
}
