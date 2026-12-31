using System.Collections.ObjectModel;

namespace AdCodicem.Pdf.Annotations;

/// <summary>A list that does not change and equals another of the same items, so that a record that holds one is compared by what it holds.</summary>
/// <param name="items">The items, which nothing else keeps.</param>
/// <typeparam name="T">The type of an item.</typeparam>
internal sealed class ValueList<T>(IList<T> items) : ReadOnlyCollection<T>(items)
{
    /// <summary>Gets the list of nothing.</summary>
    public static new ValueList<T> Empty { get; } = new([]);

    /// <inheritdoc/>
    public override bool Equals(object? obj) =>
        ReferenceEquals(this, obj) || (obj is ValueList<T> other && Count == other.Count && this.SequenceEqual(other));

    /// <inheritdoc/>
    public override int GetHashCode() => Count == 0 ? 0 : HashCode.Combine(Count, this[0], this[^1]);
}
