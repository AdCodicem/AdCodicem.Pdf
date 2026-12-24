using System.Collections.ObjectModel;

namespace AdCodicem.Pdf.Documents;

/// <summary>A list of names that is equal to one holding the same names in the same order, so that the options that hold it are equal by value.</summary>
internal sealed class NameList(string[] names) : ReadOnlyCollection<string>(names)
{
    /// <summary>The list of no name.</summary>
    public static new NameList Empty { get; } = new([]);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is NameList other && this.SequenceEqual(other, StringComparer.Ordinal);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = default(HashCode);

        foreach (var name in this)
        {
            hash.Add(name, StringComparer.Ordinal);
        }

        return hash.ToHashCode();
    }
}
