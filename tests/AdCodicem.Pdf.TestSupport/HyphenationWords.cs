using System.Text.RegularExpressions;

namespace AdCodicem.Pdf.TestSupport;

/// <summary>The files of hyph-utf8 the hyphenator's patterns come from, and the words its answers are compared over.</summary>
public static partial class HyphenationWords
{
    /// <summary>Gives the path of a file of hyph-utf8, as it is vendored.</summary>
    /// <param name="file">Its name, without its extension.</param>
    public static string PathOf(string file) =>
        Path.GetFullPath(Path.Combine(Corpus.Root, "..", "..", "tools", "AdCodicem.Pdf.HyphenationPatterns", "source", file + ".tex"));

    /// <summary>Reads what the braces of a command hold, in a file of hyph-utf8.</summary>
    /// <param name="file">The name of the file.</param>
    /// <param name="command">The command, <c>patterns</c> or <c>hyphenation</c>.</param>
    public static string[] Block(string file, string command)
    {
        var text = Comment().Replace(File.ReadAllText(PathOf(file)), string.Empty);
        var match = Regex.Match(text, $@"\\{command}\s*\{{([^}}]*)\}}", RegexOptions.CultureInvariant);
        return match.Groups[1].Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>
    /// Gives the letters of every pattern of a file, each as a word, alone and after the one before it, and the words of the contract of the corpus. The words with an
    /// exception are left out, and so are those that hold an apostrophe at an edge, which is no letter of a word.
    /// </summary>
    /// <param name="file">The name of the file.</param>
    public static string[] Of(string file)
    {
        var fragments = Block(file, "patterns").Select(pattern => NoLetter().Replace(pattern, string.Empty)).ToArray();
        var contract = Word().Matches(Markup().Replace(File.ReadAllText(Path.Combine(Corpus.Root, "sources", "contract-fr.html")), " ")).Select(match => match.Value);
        var exceptions = Block(file, "hyphenation").Select(word => word.Replace("-", string.Empty, StringComparison.Ordinal)).ToHashSet(StringComparer.Ordinal);

        return [.. fragments.Concat(fragments.Zip(fragments.Skip(1), string.Concat)).Concat(contract)
            .Where(word => word[0] != '\'' && word[^1] != '\'' && !exceptions.Contains(word.ToLowerInvariant()))
            .Distinct(StringComparer.Ordinal)];
    }

    [GeneratedRegex("%.*")]
    private static partial Regex Comment();

    [GeneratedRegex(@"[\d.]")]
    private static partial Regex NoLetter();

    [GeneratedRegex(@"<style>.*?</style>|<[^>]*>|&\w+;", RegexOptions.Singleline)]
    private static partial Regex Markup();

    [GeneratedRegex(@"\p{L}+")]
    private static partial Regex Word();
}
