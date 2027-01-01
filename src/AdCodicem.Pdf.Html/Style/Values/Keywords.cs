using System.Collections.Frozen;
using System.Text;
using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>The names of <see cref="Keyword"/>, and a value for each.</summary>
internal static partial class Keywords
{
    /// <summary>Gets how many there are.</summary>
    internal static int Count => Names.Length;

    /// <summary>Finds a keyword, the case of ASCII letters aside.</summary>
    /// <param name="name">Its name.</param>
    /// <param name="keyword">The keyword.</param>
    /// <returns>Whether there is one of that name.</returns>
    internal static bool TryFind(ReadOnlySpan<char> name, out Keyword keyword)
    {
        keyword = default;

        return Ascii.IsValid(name) && ByName.Spans.TryGetValue(name, out keyword);
    }

    /// <summary>Finds the keyword that the value of a token is.</summary>
    /// <param name="tokens">The tokens.</param>
    /// <param name="token">The token: a name, or a function's.</param>
    /// <param name="keyword">The keyword.</param>
    /// <returns>Whether it is one.</returns>
    internal static bool TryFind(CssTokenList tokens, in CssToken token, out Keyword keyword) => tokens.TryDecode(token, stackalloc char[CssTokenList.NameLength], out var name) & TryFind(name, out keyword);

    /// <summary>Gives the name of a keyword.</summary>
    /// <param name="keyword">The keyword.</param>
    /// <returns>Its name.</returns>
    internal static string NameOf(Keyword keyword) => Names[(int)keyword];

    /// <summary>Gives the value that is a keyword.</summary>
    /// <param name="keyword">The keyword.</param>
    /// <returns>The one value there is for it.</returns>
    internal static KeywordValue ValueOf(Keyword keyword) => ByName.Values[(int)keyword];

    /// <summary>The names, apart from the generated ones for those to be made first.</summary>
    private static class ByName
    {
        private static readonly FrozenDictionary<string, Keyword> Keywords =
            Names.Select((name, index) => KeyValuePair.Create(name, (Keyword)index)).ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

        internal static readonly FrozenDictionary<string, Keyword>.AlternateLookup<ReadOnlySpan<char>> Spans = Keywords.GetAlternateLookup<ReadOnlySpan<char>>();

        internal static readonly KeywordValue[] Values = [.. Names.Select((_, index) => new KeywordValue((Keyword)index))];
    }
}
