namespace AdCodicem.Pdf.Html.Css;

/// <summary>
/// Gives each name of a document and of its selectors a number, the same for the same characters, so that a selector is matched by
/// comparing numbers. The numbers count up from <see cref="None"/>, and index arrays.
/// </summary>
/// <remarks>The table is one render's, and goes with it. The names a section adds go with the section (<see cref="Forget"/>): a document has as many as it likes.</remarks>
internal sealed class CssNames
{
    /// <summary>The number of the empty name, which an element without an id or a namespace has.</summary>
    internal const int None = 0;

    private readonly Dictionary<string, int> _numbers = new(StringComparer.Ordinal) { [string.Empty] = None };
    private readonly Dictionary<string, int>.AlternateLookup<ReadOnlySpan<char>> _lookup;
    private readonly List<string> _names = [string.Empty];

    /// <summary>Makes a table that has the empty name.</summary>
    internal CssNames() => _lookup = _numbers.GetAlternateLookup<ReadOnlySpan<char>>();

    /// <summary>Gets how many names there are, each number being under it.</summary>
    internal int Count => _names.Count;

    /// <summary>Gives the name of a number.</summary>
    /// <param name="number">The number.</param>
    /// <returns>The name.</returns>
    internal string this[int number] => _names[number];

    /// <summary>Gives the number of a name, a new one where it has none.</summary>
    /// <param name="name">The name.</param>
    /// <returns>Its number.</returns>
    internal int NumberOf(ReadOnlySpan<char> name)
    {
        if (_lookup.TryGetValue(name, out var number))
        {
            return number;
        }

        number = _names.Count;
        var text = name.ToString();
        _numbers.Add(text, number);
        _names.Add(text);

        return number;
    }

    /// <summary>Forgets the names that came last, whose numbers are given again.</summary>
    /// <param name="count">How many names are kept, the first.</param>
    internal void Forget(int count)
    {
        for (var number = count; number < _names.Count; number++)
        {
            _numbers.Remove(_names[number]);
        }

        _names.RemoveRange(count, _names.Count - count);
    }

    /// <summary>Gives the number of a name with its ASCII letters in lowercase.</summary>
    /// <param name="name">The name.</param>
    /// <returns>Its number.</returns>
    internal int LowercaseNumberOf(ReadOnlySpan<char> name)
    {
        if (!name.ContainsAnyInRange('A', 'Z'))
        {
            return NumberOf(name);
        }

        if (name.Length > CssTokenList.NameLength)
        {
            return NumberOf(Lowercase(name));
        }

        Span<char> lowercase = stackalloc char[name.Length];
        Lowercase(name, lowercase);

        return NumberOf(lowercase);
    }

    /// <summary>Gives a text with its ASCII letters in lowercase, and no other character changed.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The text in lowercase.</returns>
    internal static string Lowercase(ReadOnlySpan<char> text) => string.Create(text.Length, text, static (lowercase, source) => Lowercase(source, lowercase));

    private static void Lowercase(ReadOnlySpan<char> text, Span<char> lowercase)
    {
        for (var i = 0; i < text.Length; i++)
        {
            lowercase[i] = char.IsAsciiLetterUpper(text[i]) ? (char)(text[i] | 0x20) : text[i];
        }
    }
}
