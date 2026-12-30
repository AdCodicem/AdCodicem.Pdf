using System.Globalization;
using AdCodicem.Pdf.Barcodes;
using AdCodicem.Pdf.Gs1Dictionary;
using Table = AdCodicem.Pdf.Barcodes.Gs1Dictionary;

namespace AdCodicem.Pdf.Tests.Barcodes;

/// <summary>The committed table of Application Identifiers is what its generator makes of GS1's dictionary, and is searched as its order allows.</summary>
public class Gs1DictionaryTests
{
    [Fact]
    public void The_committed_table_is_what_the_generator_writes()
    {
        var (path, text) = Generator.Generate(Generator.FindRepository(AppContext.BaseDirectory)).Should().ContainSingle().Subject;

        (File.ReadAllText(path).ReplaceLineEndings("\n") == text).Should().BeTrue(
            $"{Path.GetFileName(path)} is what `dotnet run --project tools/AdCodicem.Pdf.Gs1Dictionary -- generate` writes");
    }

    [Fact]
    public void Every_identifier_is_found_by_its_digits_and_none_starts_another()
    {
        var all = Table.All.ToArray();
        var expected = new Dictionary<string, Gs1Identifier>();

        foreach (var identifier in all)
        {
            identifier.Last[..^1].Should().Be(identifier.First[..^1], "a row is found by comparing its first and its last");

            for (var code = int.Parse(identifier.First, CultureInfo.InvariantCulture); code <= int.Parse(identifier.Last, CultureInfo.InvariantCulture); code++)
            {
                expected.Add(code.ToString($"D{identifier.First.Length}", CultureInfo.InvariantCulture), identifier);
            }
        }

        expected.Keys.Should().BeInAscendingOrder(StringComparer.Ordinal);
        expected.Keys.Max(code => code.Length).Should().Be(Table.LongestCode);

        for (var number = 0; number < 10_000; number++)
        {
            var text = number.ToString("D4", CultureInfo.InvariantCulture);
            var starts = expected.Where(pair => text.StartsWith(pair.Key, StringComparison.Ordinal)).Select(pair => pair.Value).ToArray();
            starts.Length.Should().BeLessThanOrEqualTo(1, text);
            Table.Find(text + "9").Should().BeSameAs(starts.SingleOrDefault(), text);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("31")]
    [InlineData("310")]
    [InlineData("310A")]
    [InlineData("310/")]
    [InlineData("9A")]
    [InlineData("9/")]
    [InlineData("A")]
    [InlineData("\uFF10\uFF11")]
    public void What_is_not_the_digits_of_an_identifier_finds_none(string text) => Table.Find(text).Should().BeNull();

    [Fact]
    public void The_lists_of_codes_have_as_many_as_their_sources()
    {
        Count(Table.Countries).Should().Be(Count(Table.CountryLetters)).And.Be(249);
        Table.Lists(Table.Packages, "8").Should().BeTrue();
        Table.Lists(Table.Packages, "A").Should().BeFalse("a part of a code is not one");

        static int Count(string list) => list.Split(' ', StringSplitOptions.RemoveEmptyEntries).Distinct().Count();
    }
}
