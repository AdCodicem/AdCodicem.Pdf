using System.Collections.ObjectModel;

namespace AdCodicem.Pdf.Documents;

/// <summary>The strategy that makes a part of each selection of pages given (<see cref="PdfSplitStrategy.ByRanges"/>).</summary>
public sealed record PdfRangeSplitStrategy : PdfSplitStrategy
{
    private readonly PdfPageSelection[] _selections;

    internal PdfRangeSplitStrategy(PdfPageSelection[] selections)
    {
        _selections = selections;
        Selections = Array.AsReadOnly(selections);
    }

    /// <summary>Gets the pages of each part, in order; one part at least.</summary>
    public ReadOnlyCollection<PdfPageSelection> Selections { get; }

    /// <summary>Determines whether <paramref name="other"/> gives the same selections, in the same order.</summary>
    /// <param name="other">The other strategy.</param>
    /// <returns>Whether it does.</returns>
    public bool Equals(PdfRangeSplitStrategy? other) => other is not null && _selections.AsSpan().SequenceEqual(other._selections);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = default(HashCode);

        foreach (var selection in _selections)
        {
            hash.Add(selection);
        }

        return hash.ToHashCode();
    }
}
