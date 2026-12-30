namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The place each page marked by one call has in the pieces of a case file: the page's from then on, wherever an edit moves it.
/// </summary>
/// <remarks>What it holds for a page is three integers.</remarks>
internal sealed class PiecePages
{
    private readonly int[] _pages;
    private readonly (int Piece, int Place)[] _places;
    private readonly IReadOnlyList<(PdfPiece Piece, int Count)> _pieces;

    /// <summary>Records the places of pages.</summary>
    /// <param name="places">Each page marked, once: its object's number, its piece's place in <paramref name="pieces"/>, and its own in the piece, from 1; 0 for the piece's separator.</param>
    /// <param name="pieces">The pieces, and how many pages each has.</param>
    public PiecePages(IReadOnlyList<(int Page, int Piece, int Place)> places, IReadOnlyList<(PdfPiece Piece, int Count)> pieces)
    {
        _pieces = pieces;
        _pages = new int[places.Count];
        _places = new (int, int)[places.Count];

        for (var i = 0; i < _pages.Length; i++)
        {
            (_pages[i], _places[i].Piece, _places[i].Place) = places[i];
        }

        Array.Sort(_pages, _places);
    }

    /// <summary>Gets what a mark that names no piece gave the pages.</summary>
    public static PiecePages None { get; } = new([], []);

    /// <summary>Gets the pages marked: the number of each one's object, ascending.</summary>
    public ReadOnlySpan<int> Pages => _pages;

    /// <summary>Whether the page whose object <paramref name="page"/> numbers is a separator the call put.</summary>
    public bool IsSeparator(int page) => Array.BinarySearch(_pages, page) is >= 0 and var at && _places[at].Place == 0;

    /// <summary>Gives the place of the page whose object <paramref name="page"/> numbers, one of <see cref="Pages"/>.</summary>
    public PiecePlace.OfPiece PlaceOf(int page)
    {
        var (piece, place) = _places[Array.BinarySearch(_pages, page)];
        var (named, count) = _pieces[piece];
        return place == 0 ? new PiecePlace.Separator(named, count) : new PiecePlace.Page(named, count, place);
    }
}
