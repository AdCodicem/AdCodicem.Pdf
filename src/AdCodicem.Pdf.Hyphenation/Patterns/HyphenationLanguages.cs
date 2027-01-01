using System.Diagnostics.CodeAnalysis;
using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Hyphenation.Patterns;

/// <summary>The languages a hyphenator knows, and which of them a tag means.</summary>
internal sealed class HyphenationLanguages
{
    /// <summary>The languages the package carries, with the file of hyph-utf8 each comes from and the minima its header states.</summary>
    internal static readonly (string Language, string File, int MinimumBefore, int MinimumAfter)[] Shipped =
    [
        ("de", "hyph-de-1996", 2, 2),
        ("en-GB", "hyph-en-gb", 2, 3),
        ("en-US", "hyph-en-us", 2, 3),
        ("es", "hyph-es", 2, 2),
        ("fr", "hyph-fr", 2, 2),
        ("it", "hyph-it", 2, 2),
        ("nl", "hyph-nl", 2, 2),
    ];

    private readonly HyphenationLanguage[] _languages;

    /// <summary>Gathers the languages the package carries and those the application gives, which come first.</summary>
    public HyphenationLanguages(IReadOnlyList<PdfHyphenationPatterns> given)
    {
        var languages = new List<HyphenationLanguage>();

        foreach (var patterns in given)
        {
            languages.RemoveAll(language => language.Tag == patterns.Language);
            languages.Add(new HyphenationLanguage(patterns.Language, patterns.MinimumBefore, patterns.MinimumAfter, new Lazy<HyphenationTrie>(patterns.Trie)));
        }

        foreach (var (tag, file, before, after) in Shipped)
        {
            var language = PdfLanguage.Create(tag);

            if (!languages.Exists(known => known.Tag == language))
            {
                languages.Add(new HyphenationLanguage(language, before, after, new Lazy<HyphenationTrie>(() => Load(file))));
            }
        }

        _languages = [.. languages];
        Tags = Array.AsReadOnly([.. languages.Select(language => language.Tag).Order()]);
    }

    /// <summary>Gets the tags of the languages, in order.</summary>
    public IReadOnlyList<PdfLanguage> Tags { get; }

    /// <summary>Refuses the default value, which names no language.</summary>
    public static void ThrowIfNone(PdfLanguage language, string name)
    {
        if (language.Value.Length == 0)
        {
            throw new ArgumentException("The value is the default one, which is no language.", name);
        }
    }

    /// <summary>
    /// Finds the language a tag means: its own, or the one left once its last subtags are taken off. English has patterns by region alone: a tag of another
    /// region, or of none, means one of the two.
    /// </summary>
    public bool TryFind(PdfLanguage language, [NotNullWhen(true)] out HyphenationLanguage? found)
    {
        var tag = language.Value.AsSpan();

        for (var prefix = tag; prefix.Length > 0; prefix = prefix[..int.Max(prefix.LastIndexOf('-'), 0)])
        {
            if (Is(prefix, "de") && HasSubtag(tag, "1901"))
            {
                // The orthography of before 1996 cuts words elsewhere: "Zuk-ker".
                break;
            }

            if (TryFindExactly(prefix, out found))
            {
                return true;
            }

            if (Is(prefix, "en"))
            {
                return TryFindExactly(IsAmerican(tag) ? "en-US" : "en-GB", out found);
            }
        }

        found = null;
        return false;
    }

    private bool TryFindExactly(ReadOnlySpan<char> tag, [NotNullWhen(true)] out HyphenationLanguage? found)
    {
        foreach (var language in _languages)
        {
            if (Is(language.Tag.Value, tag))
            {
                found = language;
                return true;
            }
        }

        found = null;
        return false;
    }

    /// <summary>Tells whether English is American: with no region, or with the United States or one of their territories.</summary>
    private static bool IsAmerican(ReadOnlySpan<char> tag)
    {
        foreach (var range in tag[2..].Split('-'))
        {
            var subtag = tag[2..][range];

            if (subtag.Length == 1)
            {
                // What follows a singleton is an extension's, or private.
                return true;
            }

            if (subtag.Length == 2 || (subtag.Length == 3 && char.IsAsciiDigit(subtag[0])))
            {
                return Is(subtag, "US") || Is(subtag, "PR") || Is(subtag, "GU") || Is(subtag, "VI") || Is(subtag, "AS") || Is(subtag, "MP") || Is(subtag, "UM");
            }
        }

        return true;
    }

    private static bool HasSubtag(ReadOnlySpan<char> tag, ReadOnlySpan<char> subtag)
    {
        foreach (var range in tag.Split('-'))
        {
            if (Is(tag[range], subtag))
            {
                return true;
            }

            if (tag[range].Length == 1)
            {
                // What follows a singleton is an extension's, or private.
                return false;
            }
        }

        return false;
    }

    private static bool Is(ReadOnlySpan<char> tag, ReadOnlySpan<char> other) => tag.Equals(other, StringComparison.OrdinalIgnoreCase);

    private static HyphenationTrie Load(string file)
    {
        using var stream = typeof(HyphenationLanguages).Assembly.GetManifestResourceStream(file + ".trie.br")!;
        return HyphenationTrie.Load(stream);
    }
}
