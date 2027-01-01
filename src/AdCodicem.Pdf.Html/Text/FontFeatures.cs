using HarfBuzzSharp;

namespace AdCodicem.Pdf.Html.Text;

/// <summary>The OpenType features a text is shaped with besides those its script asks for: each once, in the order of their tags. Compared by what it holds.</summary>
internal sealed class FontFeatures : IEquatable<FontFeatures>
{
    /// <summary>How many features are set at most, the first a style names: more than any font has.</summary>
    internal const int MostSet = 128;

    private readonly Feature[] _features;
    private readonly int _hash;

    private FontFeatures(Feature[] features)
    {
        _features = features;
        var hash = default(HashCode);

        foreach (var feature in features)
        {
            hash.Add((uint)feature.Tag);
            hash.Add(feature.Value);
        }

        _hash = hash.ToHashCode();
    }

    /// <summary>Gets what sets none.</summary>
    public static FontFeatures None { get; } = new([]);

    /// <summary>Gets the features, for HarfBuzz, which changes none.</summary>
    public Feature[] ForShaper => _features;

    /// <summary>Gathers features, the last of a tag being the one that counts.</summary>
    /// <param name="features">The features, in the order they apply.</param>
    /// <returns>The features, <see cref="MostSet"/> at most.</returns>
    public static FontFeatures Of(IEnumerable<FontFeature> features)
    {
        var set = new SortedDictionary<uint, uint>();

        foreach (var (tag, value) in features)
        {
            if (set.Count < MostSet || set.ContainsKey(tag))
            {
                set[tag] = value;
            }
        }

        return set.Count == 0 ? None : new FontFeatures([.. set.Select(static feature => new Feature(feature.Key, feature.Value))]);
    }

    /// <summary>Gives these features, and others, which count where both set one.</summary>
    /// <param name="others">The others.</param>
    /// <returns>The features.</returns>
    public FontFeatures With(FontFeatures others) => Of([.. _features.Concat(others._features).Select(static feature => new FontFeature(feature.Tag, feature.Value))]);

    /// <inheritdoc/>
    public bool Equals(FontFeatures? other) => ReferenceEquals(this, other) || (other is not null && _hash == other._hash && _features.AsSpan().SequenceEqual(other._features));

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as FontFeatures);

    /// <inheritdoc/>
    public override int GetHashCode() => _hash;
}
