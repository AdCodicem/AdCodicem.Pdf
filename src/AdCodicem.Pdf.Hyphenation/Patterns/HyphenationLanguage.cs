using AdCodicem.Pdf.Content;

namespace AdCodicem.Pdf.Hyphenation.Patterns;

/// <summary>A language a hyphenator knows.</summary>
/// <param name="Tag">Its tag.</param>
/// <param name="MinimumBefore">The fewest letters before a cut.</param>
/// <param name="MinimumAfter">The fewest letters after a cut.</param>
/// <param name="Trie">Its patterns, loaded with the first word they are asked for.</param>
internal sealed record HyphenationLanguage(PdfLanguage Tag, int MinimumBefore, int MinimumAfter, Lazy<HyphenationTrie> Trie);
