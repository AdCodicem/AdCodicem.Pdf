using System.Buffers.Binary;
using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Fonts;

namespace AdCodicem.Pdf.Tests.Fonts;

/// <summary>What a font registry holds in memory, measured alone: measures of the whole process, bounded from above.</summary>
[Collection(TimingCollection.Name)]
public class FontRegistryMemoryTests
{
    [Fact]
    public void A_web_font_measured_does_not_keep_what_it_decodes_to()
    {
        // Some thirty kilobytes, which decode to thirty megabytes.
        const int Decoded = 30_000_000;
        var font = WebFontDecoderTests.Woff([.. TablesOf(FaceFile.Of("Test", "a").With("zzzz", new byte[Decoded]).ToArray()).Select(table => (table.Tag, table.Data, (int?)null))]);
        font.Length.Should().BeLessThan(100_000);
        var registry = new PdfFontRegistry(options => options.AddFont(font));
        var style = PdfTextStyle.CreateBuilder().InFamily((PdfFontFamily)"Test").Build();
        var before = GC.GetTotalMemory(forceFullCollection: true);

        registry.Measure("a", style).Should().BeApproximately(12 * 0.501, 1e-9);

        (GC.GetTotalMemory(forceFullCollection: true) - before).Should().BeLessThan(Decoded / 10);
        GC.KeepAlive(registry);
    }

    [Fact]
    public void What_no_font_has_is_remembered_for_so_many_characters_and_no_more()
    {
        var registry = new PdfFontRegistry(options => options.AddFont(FaceFile.Of("Test", "a").ToArray()));

        // As many as are remembered, and ten times as many: the same is held.
        var (few, more) = (Missing(9_000), Missing(90_000));
        var some = Allocations.Least(() => registry.Resolve(few, PdfTextFont.OfFamily(PdfFontFamily.SansSerif)), out var runs);
        var many = Allocations.Least(() => registry.Resolve(more, PdfTextFont.OfFamily(PdfFontFamily.SansSerif)), out _);

        runs.Should().ContainSingle().Which.IsMissing.Should().BeTrue();
        many.Should().BeCloseTo(some, 10_000);

        static string Missing(int count) => string.Create(2 * count, 0xF0000, static (text, first) =>
        {
            for (var i = 0; i < text.Length / 2; i++)
            {
                new Rune(first + i + (i / 0xFFFE * 2)).EncodeToUtf16(text[(2 * i)..]);
            }
        });
    }

    /// <summary>Reads the tables of a font back out of its file.</summary>
    private static IEnumerable<(string Tag, byte[] Data)> TablesOf(byte[] file)
    {
        for (var i = 0; i < file[5]; i++)
        {
            var record = file.AsMemory(12 + (16 * i), 16).Span;
            var offset = BinaryPrimitives.ReadInt32BigEndian(record[8..]);
            var length = BinaryPrimitives.ReadInt32BigEndian(record[12..]);
            yield return (Encoding.ASCII.GetString(record[..4]), file[offset..(offset + length)]);
        }
    }
}
