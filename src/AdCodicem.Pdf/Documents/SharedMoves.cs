using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The values that several annotations or pages share by reference, as each move of a page's geometry writes them: once for all the owners
/// that move alike, in an object they share too. A value written again for owners that move otherwise is counted, under
/// <see cref="PdfReaderLimits.MaxGeometryCopies"/>.
/// </summary>
internal sealed class SharedMoves(PdfDocument document)
{
    private readonly ChainEnds _ends = new();
    private readonly Dictionary<Key, PdfObject?> _moved = [];
    private readonly HashSet<Key> _once = [];
    private long _copies;
    private bool _again;

    /// <summary>What a value is read as, which says how it moves.</summary>
    public enum Shape
    {
        Points,
        Paths,
        Lengths,
        Dashes,
        Style,
        Appearances,
        States,
        Appearance,
        Characteristics,
        Resources,
        Patterns,
        Pattern,

        /// <summary>The resources a node of the page tree holds, known by the node's place in the list of pages.</summary>
        NodeResources,
    }

    /// <summary>
    /// Gives what <paramref name="raw"/> becomes, by <paramref name="move"/>: a reference to one object for all that share it and move alike,
    /// or the value itself where no reference leads to it. Null where nothing moves.
    /// </summary>
    public PdfObject? Move(PdfObject? raw, Shape shape, PageMatrix matrix, Func<PdfObject, PdfObject?> move) => raw switch
    {
        null => null,
        PdfReference reference => Move(_ends.Of(reference), raw, shape, matrix, move),
        _ => move(raw),
    };

    /// <summary>Gives what <paramref name="raw"/>, which <paramref name="id"/> tells from any other of its shape, becomes, in an object.</summary>
    public PdfObject? Move(PdfObjectId id, PdfObject raw, Shape shape, PageMatrix matrix, Func<PdfObject, PdfObject?> move)
    {
        var key = new Key(id, shape, matrix);

        if (_moved.TryGetValue(key, out var known))
        {
            return known;
        }

        var again = _again;
        _again |= !_once.Add(key with { Matrix = PageMatrix.Identity });
        var moved = move(raw);
        _again = again;
        return _moved[key] = moved is null ? null : document.AddObject(moved);
    }

    /// <summary>Counts <paramref name="values"/> about to be written, where they were written before.</summary>
    /// <exception cref="Diagnostics.PdfLimitExceededException">They pass <see cref="PdfReaderLimits.MaxGeometryCopies"/>.</exception>
    public void Count(int values)
    {
        if (!_again)
        {
            return;
        }

        _copies += values;
        var guard = document.Reader.Guard;
        var bound = guard.Bound(PdfLimit.GeometryCopies);

        if (bound != int.MaxValue && _copies > bound)
        {
            throw guard.Refusal(
                PdfLimit.GeometryCopies,
                $"The pages' new geometry writes again more than {CountText.Of(bound, "value", "values")} that annotations or pages share without moving alike.");
        }
    }

    /// <summary>A value shared, and the move it takes. Hashed with .NET's seed, for a file chooses the numbers.</summary>
    private readonly record struct Key(PdfObjectId Id, Shape Shape, PageMatrix Matrix)
    {
        public override int GetHashCode() => HashCode.Combine(Id, Shape, Matrix.A, Matrix.B, Matrix.C, Matrix.D, Matrix.E, Matrix.F);
    }
}
