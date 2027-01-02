using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Hyphenation;

namespace AdCodicem.Pdf.Html.Tests.Text.Lines;

/// <summary>Cuts the words it is given, each written with a hyphen where it may be cut, in one language and those of its regions; and keeps what it is asked.</summary>
internal sealed class ListedHyphenator(string language, params string[] words) : IPdfHyphenator
{
    private readonly Dictionary<string, int[]> _words = words.ToDictionary(static word => word.Replace("-", string.Empty, StringComparison.Ordinal), PlacesIn, StringComparer.OrdinalIgnoreCase);

    public List<string> Asked { get; } = [];

    public bool Supports(PdfLanguage asked) => asked.Value == language || asked.Value.StartsWith(language + "-", StringComparison.Ordinal);

    public int Hyphenate(ReadOnlySpan<char> word, PdfLanguage asked, Span<int> positions)
    {
        positions.Length.Should().BeGreaterThanOrEqualTo(word.Length);
        Supports(asked).Should().BeTrue();
        Asked.Add(word.ToString());
        var places = _words.GetValueOrDefault(word.ToString(), []);
        places.CopyTo(positions);

        return places.Length;
    }

    private static int[] PlacesIn(string word) => [.. word.Index().Where(static one => one.Item == '-').Select(static (one, before) => one.Index - before)];
}
