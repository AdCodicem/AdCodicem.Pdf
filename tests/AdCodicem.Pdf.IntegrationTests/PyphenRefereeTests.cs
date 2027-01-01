using System.Globalization;
using System.Text.Json;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Hyphenation;
using AdCodicem.Pdf.Hyphenation.Patterns;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// The places our hyphenator cuts words at are those Pyphen gives for the same patterns: over the letters of every pattern of each language the package carries, and over the
/// words of the contract of the corpus.
/// </summary>
/// <remarks>Pyphen knows no exceptions: <c>PdfHyphenatorTests</c> holds those of each file to the file.</remarks>
[Collection(PythonRefereeCollection.Name)]
public class PyphenRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    public static TheoryData<string, string, int, int> Languages() => new(HyphenationLanguages.Shipped.Select(language => (language.Language, language.File, language.MinimumBefore, language.MinimumAfter)));

    [Theory]
    [MemberData(nameof(Languages))]
    public async Task Words_are_cut_where_pyphen_cuts_them(string language, string file, int minimumBefore, int minimumAfter)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var words = HyphenationWords.Of(file);
        var patterns = output.PathOf($"{file}.tex");
        var listed = output.PathOf($"{file}-words.txt");
        File.Copy(HyphenationWords.PathOf(file), patterns, overwrite: true);
        await File.WriteAllLinesAsync(listed, words, TestContext.Current.CancellationToken);

        var (exitCode, stdout, stderr) = await referee.RunScriptAsync(
            "pyphen_referee.py",
            referee.Map(patterns),
            minimumBefore.ToString(CultureInfo.InvariantCulture),
            minimumAfter.ToString(CultureInfo.InvariantCulture),
            referee.Map(listed));

        exitCode.Should().Be(0, stderr);
        var expected = JsonSerializer.Deserialize<int[][]>(stdout)!;
        expected.Should().HaveSameCount(words);
        expected.Count(positions => positions.Length > 0).Should().BeGreaterThan(words.Length / 10, "most languages cut many of these words");

        var hyphenator = new PdfHyphenator();
        var tag = PdfLanguage.Create(language);
        var positions = new int[words.Max(word => word.Length)];
        var differences = words.Zip(expected)
            .Select(pair => (Word: pair.First, Pyphen: pair.Second, Ours: positions[..hyphenator.Hyphenate(pair.First, tag, positions)]))
            .Where(answer => !answer.Ours.SequenceEqual(answer.Pyphen))
            .Select(answer => $"{answer.Word}: ours {string.Join(',', answer.Ours)}, Pyphen {string.Join(',', answer.Pyphen)}");
        differences.Should().BeEmpty();
    }
}
