using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using AdCodicem.Pdf.Hyphenation.Patterns;
using AdCodicem.Pdf.HyphenationPatterns;

namespace AdCodicem.Pdf.Tests.Hyphenation;

/// <summary>The committed tries are what their generator makes of the vendored files of hyph-utf8, which are those the license review read.</summary>
public class HyphenationPatternFileTests
{
    private static readonly string Repository = Generator.FindRepository(AppContext.BaseDirectory);

    public static TheoryData<string> Files() => new(HyphenationLanguages.Shipped.Select(language => language.File));

    [Theory]
    [MemberData(nameof(Files))]
    public void The_committed_trie_is_what_the_generator_writes(string file)
    {
        using var generated = new MemoryStream();
        Generator.Generate(Repository, file).Save(generated);

        // What Brotli writes may change with the runtime; what it holds does not.
        Inflate(File.ReadAllBytes(Generator.TrieOf(Repository, file))).AsSpan().SequenceEqual(Inflate(generated.ToArray()))
            .Should().BeTrue($"{file}.trie.br is what `dotnet run --project tools/AdCodicem.Pdf.HyphenationPatterns` writes");
    }

    [Theory]
    [InlineData("hyph-de-1996", "374ad1ce3263f8a2791ec070ef9b516c532dae64456f3fb656e617e8ae53a9d3")]
    [InlineData("hyph-en-gb", "e95bb4ab350f620c41c231c4785d7bdb4f91949d3e631b30e08b3ead3c340a52")]
    [InlineData("hyph-en-us", "f4ffcd96c5cbc886bdad23f95dcae8edc3cd3620eae62f7946eceda97c4e68f8")]
    [InlineData("hyph-es", "6a2e5f39a991a23d1cd8a23dbd0f6fe96a9f07561a6695f4f3320f47030e236c")]
    [InlineData("hyph-fr", "526cad6fe8f52fcd3caa3fcaf667cb1740cfc14bca198680e00dc343a84594de")]
    [InlineData("hyph-it", "6ce56ed6ed2ca7c0688838e366e6595e0429f984f4fc6e96ec045cebb1e76a47")]
    [InlineData("hyph-nl", "d21499bfbee53e4d50e867ef92a41fd28b65725d7c91c980e4f8f02889bf6b2a")]
    public void The_vendored_files_are_those_whose_licenses_were_read(string file, string sha256) =>
        Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(HyphenationWords.PathOf(file)))).Should().Be(sha256);

    [Fact]
    public void The_notices_hold_the_header_of_every_file()
    {
        var notices = File.ReadAllText(Path.Combine(Generator.SourceOf(Repository), "NOTICES.txt")).ReplaceLineEndings("\n");

        notices.Should().Be(Generator.Notices(Repository));
        notices.Should().ContainAll("Daniel Flipo", "Kuiken", "the resulting file is not named hyphen.tex", "Francesc Carmona", "Dominik Wujastyk", "Keno Wehr", "Javier Bezos", "Claudio Beccari", "Piet Tutelaers");
    }

    [Fact]
    public void The_minima_of_each_language_are_those_its_file_states()
    {
        foreach (var (_, file, before, after) in HyphenationLanguages.Shipped)
        {
            var stated = Regex.Match(File.ReadAllText(HyphenationWords.PathOf(file)), @"typesetting:\s*%\s*left:\s*(\d)\s*%\s*right:\s*(\d)");

            $"{before} {after}".Should().Be($"{stated.Groups[1].Value} {stated.Groups[2].Value}", file);
        }
    }

    private static byte[] Inflate(byte[] compressed)
    {
        using var stream = new BrotliStream(new MemoryStream(compressed), CompressionMode.Decompress);
        using var inflated = new MemoryStream();
        stream.CopyTo(inflated);
        return inflated.ToArray();
    }
}
