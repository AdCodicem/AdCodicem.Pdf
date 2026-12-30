using System.Numerics;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>The modules of a matrix code, dark or light, a bit each, without the quiet zone.</summary>
internal sealed class ModuleMatrix : IEquatable<ModuleMatrix>
{
    private readonly ulong[] _words;

    /// <summary>Initializes a matrix from modules an encoder set, in a rented buffer for one: they are copied into an array of the exact size.</summary>
    /// <param name="rows">How many rows it has, from the top.</param>
    /// <param name="columns">How many columns it has, from the left.</param>
    /// <param name="words">
    /// The rows, each of <see cref="WordsPerRow"/> words, a dark module at one: column 0 is the lowest bit of a row's first word. What a row has
    /// past its last column is ignored.
    /// </param>
    public ModuleMatrix(int rows, int columns, ReadOnlySpan<ulong> words)
    {
        Rows = rows;
        Columns = columns;
        var stride = WordsPerRow(columns);
        _words = words[..(rows * stride)].ToArray();

        // Two matrices are equal by their words, and a run ends at the last column.
        if (columns % 64 is not 0 and var used)
        {
            for (var last = stride - 1; last < _words.Length; last += stride)
            {
                _words[last] &= (1UL << used) - 1;
            }
        }
    }

    /// <summary>Gets how many rows it has.</summary>
    public int Rows { get; }

    /// <summary>Gets how many columns it has.</summary>
    public int Columns { get; }

    /// <summary>Gives how many words a row of so many columns takes.</summary>
    public static int WordsPerRow(int columns) => (columns + 63) / 64;

    /// <summary>Tells whether a module is dark; one outside the matrix is light, as the quiet zone is.</summary>
    public bool IsDark(int row, int column) =>
        (uint)row < (uint)Rows && (uint)column < (uint)Columns && (_words[(row * WordsPerRow(Columns)) + (column / 64)] >> (column % 64) & 1) != 0;

    /// <summary>Finds the next run of dark modules in a row, or of those dark in two rows alike.</summary>
    /// <param name="row">The row.</param>
    /// <param name="other">The row whose modules must be dark too: <paramref name="row"/> itself for one alone.</param>
    /// <param name="column">The column to look from.</param>
    /// <param name="start">The run's first column.</param>
    /// <param name="end">The column after its last.</param>
    /// <returns>False when no module is dark from there on.</returns>
    public bool TryNextRun(int row, int other, int column, out int start, out int end)
    {
        start = Next(row, other, column, dark: true);
        end = start < Columns ? Next(row, other, start, dark: false) : start;
        return start < Columns;
    }

    /// <inheritdoc/>
    public bool Equals(ModuleMatrix? other) =>
        other is not null && Rows == other.Rows && Columns == other.Columns && _words.AsSpan().SequenceEqual(other._words);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as ModuleMatrix);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Columns);

        foreach (var word in _words)
        {
            hash.Add(word);
        }

        return hash.ToHashCode();
    }

    /// <summary>Gives the first column, from one on, whose module is as asked in both rows, or <see cref="Columns"/>.</summary>
    private int Next(int row, int other, int column, bool dark)
    {
        var stride = WordsPerRow(Columns);

        while (column < Columns)
        {
            var place = column / 64;
            var word = _words[(row * stride) + place] & _words[(other * stride) + place];
            var rest = (dark ? word : ~word) >> (column % 64);

            if (rest != 0)
            {
                return int.Min(column + BitOperations.TrailingZeroCount(rest), Columns);
            }

            column = (place + 1) * 64;
        }

        return Columns;
    }
}
