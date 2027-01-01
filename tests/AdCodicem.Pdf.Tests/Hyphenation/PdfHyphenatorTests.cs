using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Hyphenation;
using AdCodicem.Pdf.Hyphenation.Patterns;

namespace AdCodicem.Pdf.Tests.Hyphenation;

/// <summary>The hyphenator cuts words by their language's patterns, whatever they are written like, and knows which language a tag means.</summary>
public class PdfHyphenatorTests
{
    private static readonly PdfHyphenator Hyphenator = new();

    [Theory]
    [InlineData("fr", "signature", "si-gna-ture")]
    [InlineData("fr", "développement", "dé-ve-lop-pe-ment")]
    [InlineData("en-US", "hyphenation", "hy-phen-ation")]
    [InlineData("en-GB", "hyphenation", "hy-phen-a-tion")]
    [InlineData("de", "Silbentrennung", "Sil-ben-tren-nung")]
    [InlineData("de", "Zucker", "Zu-cker")]
    [InlineData("es", "documento", "do-cu-men-to")]
    [InlineData("it", "documento", "do-cu-men-to")]
    [InlineData("nl", "lettergrepen", "let-ter-gre-pen")]
    public void A_word_is_cut_as_its_language_cuts_it(string language, string word, string expected) =>
        Cut(Hyphenator, word, language).Should().Be(expected);

    [Theory]
    [InlineData("en-US", "hyph-en-us", 14)]
    [InlineData("en-GB", "hyph-en-gb", 8)]
    [InlineData("nl", "hyph-nl", 40)]
    public void The_exceptions_of_a_file_are_followed_within_the_minima(string language, string file, int count)
    {
        var exceptions = HyphenationWords.Block(file, "hyphenation");
        var (_, _, before, after) = HyphenationLanguages.Shipped.Single(shipped => shipped.File == file);
        exceptions.Should().HaveCount(count);

        foreach (var exception in exceptions)
        {
            var parts = exception.Split('-').ToList();

            while (parts.Count > 1 && parts[0].Length < before)
            {
                parts[1] = parts[0] + parts[1];
                parts.RemoveAt(0);
            }

            while (parts.Count > 1 && parts[^1].Length < after)
            {
                parts[^2] += parts[^1];
                parts.RemoveAt(parts.Count - 1);
            }

            Cut(Hyphenator, exception.Replace("-", string.Empty, StringComparison.Ordinal), language).Should().Be(string.Join('-', parts));
        }
    }

    [Theory]
    [InlineData("SIGNATURE", "SI-GNA-TURE")]
    [InlineData("DÉVELOPPEMENT", "DÉ-VE-LOP-PE-MENT")]
    [InlineData("aujourd'hui", "au-jour-d'hui")]
    [InlineData("aujourd\u2019hui", "au-jour-d\u2019hui")]
    [InlineData("(signature),", "(si-gna-ture),")]
    [InlineData("'signature'", "'si-gna-ture'")]
    [InlineData("porte-monnaie", "porte-mon-naie")]
    [InlineData("la signature du document", "la si-gna-ture du do-cu-ment")]
    [InlineData("A4", "A4")]
    [InlineData("", "")]
    [InlineData("12 345,67", "12 345,67")]
    public void A_word_is_cut_whatever_its_case_and_what_is_around_it(string text, string expected) => Cut(Hyphenator, text, "fr").Should().Be(expected);

    [Fact]
    public void An_accent_written_apart_is_read_with_its_letter_and_never_parted_from_it()
    {
        // Each accent after its letter, in both orders, and one no character holds with its letter.
        Cut(Hyphenator, "de\u0301veloppement", "fr").Should().Be("de\u0301-ve-lop-pe-ment");
        Cut(Hyphenator, "signature\u0301", "fr").Should().Be("si-gna-tu-re\u0301");
        Cut(With("zz", "\\patterns{a1 1\u1ed9 \u03051 1x\u0305}"), "bba\u0305xx\u0305ba\u0305bbo\u0302\u0323bb", "zz")
            .Should().Be("bba\u0305-x-x\u0305-ba\u0305-bb-o\u0302\u0323bb");
    }

    [Fact]
    public void A_word_of_any_length_is_cut_as_its_parts_are()
    {
        // The buffers of a word leave the stack from 126 letters on.
        var hyphenator = With("zz", @"\patterns{a1b}");

        foreach (var count in new[] { 62, 63, 64, 5_000 })
        {
            Cut(hyphenator, string.Concat(Enumerable.Repeat("ab", count)), "zz")
                .Should().Be("aba-" + string.Join('-', Enumerable.Repeat("ba", count - 2)) + "b", $"{count} times");
        }
    }

    [Fact]
    public void A_cut_keeps_the_letters_its_minima_ask()
    {
        const string Patterns = @"\patterns{1a} \hyphenation{b-b-b-b-b}";

        Cut(With("zz", Patterns), "aaaaaa", "zz").Should().Be("aa-a-a-aa");
        Cut(With("zz", Patterns, 1, 1), "aaaaaa", "zz").Should().Be("a-a-a-a-a-a");
        Cut(With("zz", Patterns, 3, 1), "aaaaaa", "zz").Should().Be("aaa-a-a-a");
        Cut(With("zz", Patterns, 1, 4), "aaaaaa", "zz").Should().Be("a-a-aaaa");
        Cut(With("zz", Patterns, 4, 4), "aaaaaa", "zz").Should().Be("aaaaaa");
        Cut(With("zz", Patterns, int.MaxValue, int.MaxValue), "aaaaaa", "zz").Should().Be("aaaaaa");
        Cut(With("zz", Patterns), "a\u0305aaaa\u0305a", "zz").Should().Be("a\u0305a-a-a-a\u0305a", "a letter with its accent is one letter");
        Cut(With("zz", Patterns), "bbbbb", "zz").Should().Be("bb-b-bb", "an exception is held to them too");
    }

    [Theory]
    [InlineData("fr", "fr")]
    [InlineData("FR-ca", "fr")]
    [InlineData("fr-Latn-CH-x-private", "fr")]
    [InlineData("de-AT", "de")]
    [InlineData("de-CH-1996", "de")]
    [InlineData("de-x-1901", "de")]
    [InlineData("en", "en-US")]
    [InlineData("EN-us", "en-US")]
    [InlineData("en-US-x-house", "en-US")]
    [InlineData("en-Latn", "en-US")]
    [InlineData("en-Latn-US", "en-US")]
    [InlineData("en-PR", "en-US")]
    [InlineData("en-GU", "en-US")]
    [InlineData("en-VI", "en-US")]
    [InlineData("en-AS", "en-US")]
    [InlineData("en-MP", "en-US")]
    [InlineData("en-UM", "en-US")]
    [InlineData("en-x-GB", "en-US")]
    [InlineData("en-GB", "en-GB")]
    [InlineData("en-GB-oxendict", "en-GB")]
    [InlineData("en-Latn-GB", "en-GB")]
    [InlineData("en-AU", "en-GB")]
    [InlineData("en-ie", "en-GB")]
    [InlineData("en-001", "en-GB")]
    [InlineData("en-boont", "en-US")]
    public void A_tag_means_a_language_the_package_carries(string tag, string language)
    {
        // Words each of the languages cuts its own way.
        const string Words = "hyphenation signature documento lettergrepen Zucker";

        Hyphenator.Supports(PdfLanguage.Create(tag)).Should().BeTrue();
        Cut(Hyphenator, Words, tag).Should().Be(Cut(Hyphenator, Words, language));
        Cut(Hyphenator, Words, "en-US").Should().NotBe(Cut(Hyphenator, Words, "en-GB"));
    }

    [Theory]
    [InlineData("sv")]
    [InlineData("fra")]
    [InlineData("f")]
    [InlineData("de-1901")]
    [InlineData("de-CH-1901")]
    [InlineData("eng")]
    public void A_language_not_known_is_cut_nowhere(string tag)
    {
        Hyphenator.Supports(PdfLanguage.Create(tag)).Should().BeFalse();
        Cut(Hyphenator, "signature", tag).Should().Be("signature");
    }

    [Fact]
    public void Patterns_given_add_a_language_or_take_the_place_of_one()
    {
        var hyphenator = new PdfHyphenator(options => options
            .AddPatterns("sv", @"\patterns{1x}")
            .AddPatterns("de-1901", @"\patterns{1x}")
            .AddPatterns("en", @"\patterns{1x}")
            .AddPatterns("FR", @"\patterns{1y}")
            .AddPatterns("fr", @"\patterns{1x}"));

        foreach (var tag in new[] { "sv-FI", "de-1901", "de-1901-x-a", "en", "en-AU", "fr-CA" })
        {
            Cut(hyphenator, "aaxaayaa", tag).Should().Be("aa-xaayaa", tag);
        }

        Cut(hyphenator, "signature", "fr").Should().Be("signature", "the patterns the package carries are replaced whole");
        Cut(hyphenator, "hyphenation", "en-GB").Should().Be("hy-phen-a-tion", "a region that has its own keeps them");
        Cut(hyphenator, "Zucker", "de-CH-1901").Should().Be("Zucker", "de-1901 is no prefix of it");
        hyphenator.Languages.Select(language => language.Value).Should().Equal("de", "de-1901", "en", "en-GB", "en-US", "es", "fr", "it", "nl", "sv");
        hyphenator.Options.Patterns.Should().HaveCount(5);
    }

    [Fact]
    public void The_languages_are_those_the_package_carries()
    {
        Hyphenator.Languages.Select(language => language.Value).Should().Equal("de", "en-GB", "en-US", "es", "fr", "it", "nl");
        Hyphenator.Options.Should().BeSameAs(PdfHyphenatorOptions.Default);
        new PdfHyphenator(null).Options.Should().BeSameAs(PdfHyphenatorOptions.Default);
    }

    [Fact]
    public void A_buffer_shorter_than_the_word_and_no_language_are_refused()
    {
        var french = (PdfLanguage)"fr";

        Refuses<ArgumentException>(() => Hyphenator.Hyphenate("signature", french, new int[8]), "positions");
        Refuses<ArgumentException>(() => Hyphenator.Hyphenate("signature", (PdfLanguage)"sv", new int[8]), "positions");
        Hyphenator.Hyphenate("signature", french, new int[9]).Should().Be(2);
#pragma warning disable VO0010 // The default value is what is refused.
        Refuses<ArgumentException>(() => Hyphenator.Hyphenate("signature", default, new int[9]), "language");
        Refuses<ArgumentException>(() => Hyphenator.Supports(default), "language");
        Refuses<ArgumentException>(() => new PdfHyphenationPatterns(default, @"\patterns{a}"), "language");
#pragma warning restore VO0010
        Refuses<ArgumentNullException>(() => new PdfHyphenator((Action<PdfHyphenatorOptionsBuilder>)null!), "configure");
    }

    [Fact]
    public void Finding_the_places_of_a_word_allocates_nothing()
    {
        string[] words = ["développement", "de\u0301veloppement", "l\u2019administration", new string('a', 300), new string('a', 126), new string('a', 125), "signature"];
        var languages = Hyphenator.Languages.Append((PdfLanguage)"fr-CA").Append((PdfLanguage)"en-AU").Append((PdfLanguage)"sv").ToArray();
        var positions = new int[300];

        // The patterns are loaded, and the pool has its arrays; an array kept from it would empty it.
        for (var i = 0; i < 20; i++)
        {
            Walk();
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        var count = 0;

        for (var i = 0; i < 20; i++)
        {
            count += Walk();
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        count.Should().BePositive();
        allocated.Should().Be(0);

        int Walk()
        {
            var total = 0;

            foreach (var language in languages)
            {
                foreach (var word in words)
                {
                    total += Hyphenator.Hyphenate(word, language, positions);
                }
            }

            return total;
        }
    }

    [Fact]
    public async Task One_instance_serves_many_threads_from_its_first_word()
    {
        var hyphenator = new PdfHyphenator();
        var words = HyphenationWords.Of("hyph-fr");
        var expected = words.Select(word => Cut(Hyphenator, word, "fr")).ToArray();

        var answers = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => words.Select(word => Cut(hyphenator, word, "fr")).ToArray())));

        answers.Should().AllSatisfy(answer => answer.Should().Equal(expected));
    }

    private static PdfHyphenator With(string language, string patterns, int minimumBefore = 2, int minimumAfter = 2) =>
        new(options => options.AddPatterns(language, patterns, minimumBefore, minimumAfter));

    private static string Cut(PdfHyphenator hyphenator, string text, string language)
    {
        var positions = new int[text.Length];
        var count = hyphenator.Hyphenate(text, PdfLanguage.Create(language), positions);
        var cut = new StringBuilder(text);

        for (var i = count - 1; i >= 0; i--)
        {
            cut.Insert(positions[i], '-');
        }

        return cut.ToString();
    }

    private static void Refuses<TException>(Func<object> action, string parameter)
        where TException : ArgumentException =>
        action.Should().Throw<TException>().WithParameterName(parameter);
}
