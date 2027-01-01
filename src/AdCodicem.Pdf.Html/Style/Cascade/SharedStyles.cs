using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>
/// Keeps the style of elements by all it comes from: their parent's style, the rules that match them, in order, and what their attributes declare. The cells of a
/// column of a thousand rows have one style, computed once.
/// </summary>
/// <remarks>As <see cref="StyleInterner"/>, it forgets them all once it has <see cref="StyleInterner.MostKept"/>, or those of <see cref="MostRules"/>.</remarks>
internal sealed class SharedStyles
{
    /// <summary>How many numbers of rules the styles kept may be found by, in all: four megabytes.</summary>
    internal const int MostRules = 1_048_576;

    private readonly Dictionary<Key, ComputedStyle> _styles = [];
    private long _rules;

    /// <summary>What is looked for, one for all the lookups.</summary>
    private readonly Key _asked = new();

    /// <summary>Finds the style of an element, or of a part of it.</summary>
    /// <param name="parent">The style it inherits from; null for the root.</param>
    /// <param name="byDefault">What it has where nothing else says.</param>
    /// <param name="hints">What its attributes say.</param>
    /// <param name="attribute">What its <c>style</c> attribute declares.</param>
    /// <param name="rules">The rules that match it, each a number of its own, in the order of the cascade.</param>
    /// <returns>The style; null where there is none yet, which <see cref="Add"/> is then to be given.</returns>
    internal ComputedStyle? Find(ComputedStyle? parent, DeclarationBlock byDefault, DeclarationBlock hints, DeclarationBlock attribute, List<int> rules)
    {
        _asked.Set(parent, byDefault, hints, attribute, rules);

        return _styles.GetValueOrDefault(_asked);
    }

    /// <summary>Keeps the style of what was last looked for.</summary>
    /// <param name="style">The style.</param>
    internal void Add(ComputedStyle style)
    {
        _rules += _asked.RuleCount;

        if (_styles.Count == StyleInterner.MostKept || _rules > MostRules)
        {
            _styles.Clear();
            _rules = _asked.RuleCount;
        }

        _styles.Add(new Key(_asked), style);
    }

    private sealed class Key : IEquatable<Key>
    {
        private readonly List<int> _rules;
        private ComputedStyle? _parent;
        private DeclarationBlock _default = DeclarationBlock.Empty;
        private DeclarationBlock _hints = DeclarationBlock.Empty;
        private DeclarationBlock _attribute = DeclarationBlock.Empty;
        private int _hash;

        internal Key() => _rules = [];

        internal Key(Key other) =>
            (_rules, _parent, _default, _hints, _attribute, _hash) = ([.. other._rules], other._parent, other._default, other._hints, other._attribute, other._hash);

        internal int RuleCount => _rules.Count;

        internal void Set(ComputedStyle? parent, DeclarationBlock byDefault, DeclarationBlock hints, DeclarationBlock attribute, List<int> rules)
        {
            (_parent, _default, _hints, _attribute) = (parent, byDefault, hints, attribute);
            _rules.Clear();
            _rules.AddRange(rules);

            var hash = default(HashCode);
            hash.Add(RuntimeHelpers.GetHashCode(parent));
            hash.Add(RuntimeHelpers.GetHashCode(byDefault));
            hash.Add(RuntimeHelpers.GetHashCode(hints));
            hash.Add(RuntimeHelpers.GetHashCode(attribute));
            hash.AddBytes(MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(rules)));
            _hash = hash.ToHashCode();
        }

        /// <inheritdoc/>
        public bool Equals(Key? other) => other is not null
            && _hash == other._hash
            && ReferenceEquals(_parent, other._parent)
            && ReferenceEquals(_default, other._default)
            && ReferenceEquals(_hints, other._hints)
            && ReferenceEquals(_attribute, other._attribute)
            && CollectionsMarshal.AsSpan(_rules).SequenceEqual(CollectionsMarshal.AsSpan(other._rules));

        /// <inheritdoc/>
        public override bool Equals(object? obj) => Equals(obj as Key);

        /// <inheritdoc/>
        public override int GetHashCode() => _hash;
    }
}
