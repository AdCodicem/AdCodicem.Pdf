using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The values that several annotations or pages share by reference, as each move of a page's geometry writes them: once for all the owners
/// that move alike, in an object they share too. One that does not move is looked at once, whatever number of moves its owners make: whether
/// a value moves is what it holds to say. A value written again for owners that move otherwise is counted, under
/// <see cref="PdfReaderLimits.MaxGeometryCopies"/>.
/// </summary>
internal sealed class SharedMoves(PdfDocument document)
{
    private readonly ChainEnds _ends = new();
    private readonly Dictionary<Key, PdfObject> _moved = [];

    /// <summary>Whether each value met moves, known by its key without a matrix.</summary>
    private readonly Dictionary<Key, bool> _moves = [];

    /// <summary>How much of what a container holds weighs as one value more, in bytes: long text is not written again for nothing.</summary>
    private const int ValueSize = 256;

    /// <summary>How many values a container written in another counts for, itself one of them, and an object added: an empty one takes as much memory.</summary>
    internal const int ContainerValues = 8;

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
        PropertyLists,
        PropertyList,

        /// <summary>The resources a node of the page tree holds, known by the node's place in the list of pages.</summary>
        NodeResources,
    }

    /// <summary>
    /// Gives what <paramref name="raw"/> becomes, by <paramref name="move"/>: a reference to one object for all that share it and move alike,
    /// or the value itself where no reference leads to it. Null where nothing moves, which holds for any other matrix.
    /// </summary>
    /// <remarks>
    /// <paramref name="move"/> gives null for what the value is, never for what the matrix is: it is not asked again. Where a matrix moves
    /// nothing, as a scale of 1 leaves lengths, the caller does not come here.
    /// </remarks>
    public PdfObject? Move(PdfObject? raw, Shape shape, PageMatrix matrix, Func<PdfObject, PdfObject?> move) => raw switch
    {
        null => null,
        PdfReference reference => Move(_ends.Of(reference), raw, shape, matrix, move),
        _ => move(raw),
    };

    /// <summary>Gives what <paramref name="raw"/>, which <paramref name="id"/> tells from any other of its shape, becomes, in an object.</summary>
    public PdfObject? Move(PdfObjectId id, PdfObject raw, Shape shape, PageMatrix matrix, Func<PdfObject, PdfObject?> move)
    {
        var any = new Key(id, shape, PageMatrix.Identity);
        var isMet = _moves.TryGetValue(any, out var moves);

        if (isMet && !moves)
        {
            return null;
        }

        var key = any with { Matrix = matrix };

        if (_moved.TryGetValue(key, out var known))
        {
            return known;
        }

        var again = _again;
        _again |= isMet;
        _moves[any] = true;
        var moved = move(raw);

        if (moved is null)
        {
            _again = again;
            _moves[any] = false;
            return null;
        }

        Count(ContainerValues);
        _again = again;

        return _moved[key] = document.AddObject(moved);
    }

    /// <summary>
    /// Counts what <paramref name="container"/> holds, about to be copied, where it was before: all that is written in it, which the copy holds
    /// too, and <paramref name="data"/> bytes beside it, those of the stream it describes.
    /// </summary>
    /// <exception cref="Diagnostics.PdfLimitExceededException">What was written again passes <see cref="PdfReaderLimits.MaxGeometryCopies"/>.</exception>
    public void Count(PdfObject container, int data = 0)
    {
        if (_again)
        {
            var (count, containers, size) = PageResources.Measure(container, long.MaxValue);
            Count(count + (containers * (ContainerValues - 1)) + ((size + data) / ValueSize));
        }
    }

    /// <summary>Counts <paramref name="values"/> about to be written, where they were written before.</summary>
    /// <exception cref="Diagnostics.PdfLimitExceededException">They pass <see cref="PdfReaderLimits.MaxGeometryCopies"/>.</exception>
    public void Count(long values)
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
