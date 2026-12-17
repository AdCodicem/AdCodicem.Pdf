using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06: the keys of a merged name tree — the base keeps its own, a later key whose text collides takes the smallest suffix
/// that collides with nothing, in its own encoding, the same every run.
/// </summary>
public class NameKeysTests
{
    private static readonly Config Settings =
        Config.QuickThrowOnFailure.WithMaxTest(200).WithReplay(0x5EED_0883UL, 0x9E37_79B9_7F4A_7C15UL).WithQuietOnSuccess(true);

    [Fact]
    public void A_key_given_first_keeps_itself_and_a_later_one_like_it_takes_the_smallest_free_suffix()
    {
        var keys = new NameKeys(["chap1", "chap2"]);

        Give(keys, "chap1").Should().Be("chap1");
        Give(keys, "chap2").Should().Be("chap2");
        Give(keys, "chap1").Should().Be("chap1~2");
        Give(keys, "chap1").Should().Be("chap1~3");
        Give(keys, "chap2").Should().Be("chap2~2");
    }

    [Fact]
    public void A_key_free_is_given_as_the_instance_held()
    {
        var keys = new NameKeys([]);
        var key = PdfString.FromText("a");

        keys.Give(key, "a").Should().BeSameAs(key);
        keys.Give(key, "a").Should().NotBeSameAs(key);
    }

    [Fact]
    public void A_suffix_another_part_holds_as_its_own_key_is_passed_over()
    {
        // The second part holds "a" and "a~2": its "a" must not land on the key it also keeps.
        var keys = new NameKeys(["a", "a~2"]);

        Give(keys, "a").Should().Be("a");
        Give(keys, "a").Should().Be("a~3");
        Give(keys, "a~2").Should().Be("a~2");
    }

    [Fact]
    public void A_suffix_given_already_to_another_key_is_passed_over()
    {
        var keys = new NameKeys(["a"]);

        Give(keys, "a").Should().Be("a");
        Give(keys, "a").Should().Be("a~2");

        // "a~2" was given as a suffix; a key written so later is renamed in its turn.
        Give(keys, "a~2").Should().Be("a~2~2");
    }

    [Fact]
    public void Keys_that_read_alike_in_two_encodings_are_one_key_and_the_later_takes_its_suffix_in_its_own_encoding()
    {
        // A producer writing UTF-16BE keys and another writing PDFDocEncoding: viewers read the two as one key.
        var utf16 = new PdfString((byte[])[0xFE, 0xFF, 0x00, (byte)'c', 0x00, (byte)'h'], hexadecimal: true);
        var plain = new PdfString("ch"u8.ToArray());
        var keys = new NameKeys(["ch"]);

        keys.Give(utf16, utf16.ToText()).Should().BeSameAs(utf16);
        var renamed = keys.Give(plain, plain.ToText());

        renamed.Bytes.ToArray().Should().Equal("ch~2"u8.ToArray(), "the later key keeps PDFDocEncoding");
        renamed.IsHexadecimal.Should().BeFalse();
        keys.Give(utf16, utf16.ToText()).Bytes.ToArray().Should().Equal(
            [0xFE, 0xFF, 0x00, (byte)'c', 0x00, (byte)'h', 0x00, (byte)'~', 0x00, (byte)'3'],
            "a key in UTF-16BE takes its suffix in UTF-16BE, past the text ch~2 given before");
    }

    [Fact]
    public void A_key_in_utf16_takes_its_suffix_in_units_of_its_byte_order()
    {
        byte[] big = [0xFE, 0xFF, 0x00, (byte)'A'];
        byte[] little = [0xFF, 0xFE, (byte)'A', 0x00];

        NameKeys.Suffixed(new PdfString(big), "A", 12).Bytes.ToArray().Should().Equal(
            [0xFE, 0xFF, 0x00, (byte)'A', 0x00, (byte)'~', 0x00, (byte)'1', 0x00, (byte)'2']);
        NameKeys.Suffixed(new PdfString(little), "A", 2).Bytes.ToArray().Should().Equal(
            [0xFF, 0xFE, (byte)'A', 0x00, (byte)'~', 0x00, (byte)'2', 0x00]);
        NameKeys.Suffixed(new PdfString(little), "A", 2).ToText().Should().Be("A~2");
    }

    [Fact]
    public void A_key_in_utf16_of_an_odd_length_is_written_anew_with_its_suffix()
    {
        // The last byte is half a unit: an ASCII suffix after it would be read in a unit with it.
        var key = new PdfString((byte[])[0xFE, 0xFF, 0x00, (byte)'A', 0x42]);

        var suffixed = NameKeys.Suffixed(key, key.ToText(), 2);

        suffixed.ToText().Should().Be(key.ToText() + "~2");
    }

    [Theory]
    [InlineData(new byte[] { 0xFE }, "þ~3")]
    [InlineData(new byte[] { 0xFF }, "ÿ~3")]
    [InlineData(new byte[] { 0xEF, 0xBB }, "ï»~3")]
    [InlineData(new byte[] { }, "~3")]
    [InlineData(new byte[] { 0xEF, 0xBB, 0xBF, (byte)'k' }, "k~3")]
    public void A_key_that_is_not_utf16_takes_its_suffix_in_ascii(byte[] bytes, string expected)
    {
        var key = new PdfString(bytes);

        var suffixed = NameKeys.Suffixed(key, key.ToText(), 3);

        suffixed.Bytes.ToArray().Should().Equal([.. bytes, (byte)'~', (byte)'3']);
        suffixed.ToText().Should().Be(expected);
    }

    [Fact]
    public void A_key_whose_language_escape_has_no_end_still_takes_a_suffix_of_its_own()
    {
        // U+001B then "en": an escape the suffix does not close, so the suffix reads as text after it.
        var key = new PdfString((byte[])[0xFE, 0xFF, 0x00, (byte)'a', 0x00, 0x1B, 0x00, (byte)'e', 0x00, (byte)'n']);
        var text = key.ToText();
        var keys = new NameKeys([text]);

        _ = keys.Give(key, text);
        var renamed = keys.Give(key, text);

        renamed.ToText().Should().Be(text + "~2");
    }

    [Fact]
    public void Many_parts_holding_one_key_cost_one_step_a_key()
    {
        var keys = new NameKeys(["k"]);
        var given = new List<string>(20_000);
        var before = GC.GetAllocatedBytesForCurrentThread();

        for (var i = 0; i < 20_000; i++)
        {
            given.Add(Give(keys, "k"));
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        given[^1].Should().Be("k~20000");
        given.Should().OnlyHaveUniqueItems();
        allocated.Should().BeLessThan(40_000_000, "each key tries one suffix, where trying them again from ~2 would try some 200 million");
    }

    [Fact]
    public void Every_key_given_reads_as_a_text_of_its_own_and_lands_on_no_text_held_but_its_own()
    {
        // Each key in PDFDocEncoding or in UTF-16BE: two of one text collide whatever their encodings.
        var alphabet = Gen.Elements("a", "b", "a~2", "b~2", "a~3", "c");
        var encoded = Gen.Zip(alphabet, Gen.Elements(false, true)).Select(pair => Encode(pair.Item1, pair.Item2));

        Check.One(Settings, Prop.ForAll(Gen.ListOf(encoded).ToArbitrary(), sequence =>
        {
            var held = new HashSet<string>(sequence.Select(key => key.ToText()), StringComparer.Ordinal);
            var keys = new NameKeys(held);
            var given = new HashSet<string>(StringComparer.Ordinal);
            var order = new List<string>();

            foreach (var key in sequence)
            {
                var text = key.ToText();
                var free = !given.Contains(text);
                var written = keys.Give(key, text);
                var writtenText = written.ToText();
                given.Add(writtenText).Should().BeTrue("a text is given once");
                order.Add(Encoding.Latin1.GetString(written.Bytes.Span));
                PdfTextDecoder.FormOf(written.Bytes.Span, out _).Should().Be(PdfTextDecoder.FormOf(key.Bytes.Span, out _), "a key keeps its encoding");

                if (free)
                {
                    written.Should().BeSameAs(key, "a key whose text is not given yet keeps itself");
                }
                else
                {
                    held.Should().NotContain(writtenText, "a suffix never lands on a text a part holds");
                }
            }

            // The same keys in the same order give the same keys.
            var again = new NameKeys(held);
            var replay = new List<string>();

            foreach (var key in sequence)
            {
                replay.Add(Encoding.Latin1.GetString(again.Give(key, key.ToText()).Bytes.Span));
            }

            replay.Should().Equal(order);
        }));
    }

    [Theory]
    [InlineData("chapter", "chapter", true)]
    [InlineData("\u0000\u0017\u007F\u00A1\u00FF", "\u0000\u0017\u007F\u00A1\u00FF", true)]
    [InlineData("\u00FE", "\u00FE", true)]
    [InlineData("\u009F", "\u009F", true)]
    [InlineData("\u00EF\u00BB", "\u00EF\u00BB", true)]
    [InlineData("\u00FE\u00FF\u0000a", "a", false)]
    [InlineData("\u00FF\u00FEa\u0000", "a", false)]
    [InlineData("\u00EF\u00BB\u00BFa", "a", false)]
    [InlineData("a\u0018", "a\u02D8", false)]
    [InlineData("a\u001F", "a\u02DC", false)]
    [InlineData("\u0080", "\u2022", false)]
    [InlineData("\u00A0", "\u20AC", false)]
    [InlineData("\u03A9", "?", false)]
    public void A_key_reads_as_its_bytes_unless_a_mark_starts_it_or_a_byte_reads_as_another_character(string bytes, string text, bool itself)
    {
        // A key's bytes, a character each, as a name or a merged tree's key holds them; a character past FF is written as ?.
        var read = NameKeys.TextOf(bytes);

        read.Should().Be(text);
        ReferenceEquals(read, bytes).Should().Be(itself, "a key that reads as its bytes is its own text, allocating nothing");
        NameKeys.ReadsAsItsBytes(bytes).Should().Be(itself);
    }

    private static string Give(NameKeys keys, string key) => keys.Give(PdfString.FromText(key), key).ToText();

    private static PdfString Encode(string text, bool utf16)
    {
        if (!utf16)
        {
            return new PdfString(Encoding.ASCII.GetBytes(text));
        }

        return new PdfString((byte[])[0xFE, 0xFF, .. Encoding.BigEndianUnicode.GetBytes(text)]);
    }
}
