using AdCodicem.Pdf.Hyphenation.Patterns;

namespace AdCodicem.Pdf.HyphenationPatterns;

/// <summary>
/// The command line: <c>dotnet run --project tools/AdCodicem.Pdf.HyphenationPatterns</c> writes the tries and the notices, which
/// <c>HyphenationPatternFileTests</c> compares with what generating gives.
/// </summary>
internal static class Program
{
    private static void Main()
    {
        var repository = Generator.FindRepository(AppContext.BaseDirectory);

        foreach (var (_, file, _, _) in HyphenationLanguages.Shipped)
        {
            var trie = Generator.Generate(repository, file);
            var path = Generator.TrieOf(repository, file);

            using (var stream = File.Create(path))
            {
                trie.Save(stream);
            }

            Console.WriteLine($"{Path.GetFileName(path)}  {trie.NodeCount} nodes  {new FileInfo(path).Length} bytes");
        }

        File.WriteAllText(Path.Combine(Generator.SourceOf(repository), "NOTICES.txt"), Generator.Notices(repository));
    }
}
