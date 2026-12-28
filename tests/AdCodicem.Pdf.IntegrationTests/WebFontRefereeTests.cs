using System.Buffers.Binary;
using System.Text.Json;
using AdCodicem.Pdf.Fonts.WebFonts;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Holds what the library decodes of web fonts to what they were made from and to what Google's <c>woff2_decompress</c> makes of them.</summary>
[Collection(PythonRefereeCollection.Name)]
public class WebFontRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    private const int MaxLength = 64 * 1024 * 1024;
    private const uint Head = 0x68656164;

    [Fact]
    public async Task Every_test_font_made_a_web_font_decodes_to_what_the_referee_makes_of_it()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        byte[][] fonts = [.. TestFonts.Faces.Select(face => face.File).Distinct().Select(TestFonts.Read)];

        await Holds(fonts, [.. TestFonts.Faces.Select(face => face.File).Distinct()]);
    }

    [Fact]
    public async Task Every_sound_truetype_program_the_corpus_embeds_made_a_web_font_decodes_to_what_the_referee_makes_of_it()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);

        // One font of each producer's document: subsets, with glyphs left empty and tables left out.
        var fonts = Corpus.PathsWhere(document => !document.Expect.Encrypted && document.Origin != "remote")
            .SelectMany(file => EmbeddedFonts.Of(file, "FontFile2").Where(font => font.Bytes.Length < 200_000).Take(1))
            .Take(60)
            .ToList();

        await Holds([.. fonts.Select(font => font.Bytes)], [.. fonts.Select(font => font.Name)]);
    }

    private async Task Holds(byte[][] fonts, string[] names)
    {
        var paths = new List<string>();

        foreach (var font in fonts)
        {
            var path = output.PathOf($"web-{Guid.NewGuid():N}.sfnt");
            await File.WriteAllBytesAsync(path, font, TestContext.Current.CancellationToken);
            paths.Add(referee.Map(path));
        }

        var listed = output.PathOf($"web-{Guid.NewGuid():N}.txt");
        await File.WriteAllLinesAsync(listed, paths, TestContext.Current.CancellationToken);
        var (exitCode, stdout, stderr) = await referee.RunScriptAsync("woff_referee.py", referee.Map(listed), Path.GetDirectoryName(referee.Map(listed))!);
        exitCode.Should().Be(0, stderr);
        var made = JsonSerializer.Deserialize<RefereeWebFont[]>(stdout, JsonSerializerOptions.Web)!;

        // Google's tool takes no font without a table it needs, as some subsets are; fontTools takes them.
        made.Select(font => font.Source).Distinct().Should().HaveCountGreaterThan(fonts.Length * 9 / 10);

        foreach (var (source, maker, path, decoded) in made)
        {
            var name = $"{names[source]} by {maker}";
            var data = await File.ReadAllBytesAsync(output.PathOf(path), TestContext.Current.CancellationToken);

            var font = WebFontDecoder.Decode(data, MaxLength).Value.Should().BeOfType<SfntData>(name).Which.Bytes;

            if (decoded is not null)
            {
                var expectedFont = await File.ReadAllBytesAsync(output.PathOf(decoded), TestContext.Current.CancellationToken);
                WithoutAdjustments(font.ToArray()).AsSpan().SequenceEqual(WithoutAdjustments(expectedFont)).Should().BeTrue(name);
                continue;
            }

            // WOFF keeps every table as it is; fontTools computes again the checksum that head keeps of the whole file.
            var (actual, expected) = (Tables(font.Span), Tables(fonts[source]));
            actual.Keys.Should().BeEquivalentTo(expected.Keys, name);

            foreach (var (tag, table) in expected)
            {
                actual[tag].AsSpan().SequenceEqual(table).Should().BeTrue($"{tag} of {name}");
            }
        }
    }

    /// <summary>
    /// Clears what the <c>head</c> tables of a collection keep of a checksum, which OpenType has readers ignore there: the referee
    /// computes one all the same, and the library leaves it zero. A font alone is given back as it is.
    /// </summary>
    private static byte[] WithoutAdjustments(byte[] font)
    {
        const uint Collection = 0x74746366;

        if (BinaryPrimitives.ReadUInt32BigEndian(font) != Collection)
        {
            return font;
        }

        for (var face = 0; face < BinaryPrimitives.ReadInt32BigEndian(font.AsSpan(8)); face++)
        {
            var start = BinaryPrimitives.ReadInt32BigEndian(font.AsSpan(12 + (4 * face)));

            for (var i = 0; i < BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(start + 4)); i++)
            {
                var entry = font.AsSpan(start + 12 + (16 * i), 16);

                if (BinaryPrimitives.ReadUInt32BigEndian(entry) == Head)
                {
                    font.AsSpan(BinaryPrimitives.ReadInt32BigEndian(entry[8..]) + 8, sizeof(uint)).Clear();
                }
            }
        }

        return font;
    }

    private static Dictionary<uint, byte[]> Tables(ReadOnlySpan<byte> font)
    {
        var tables = new Dictionary<uint, byte[]>();

        for (var i = 0; i < BinaryPrimitives.ReadUInt16BigEndian(font[4..]); i++)
        {
            var entry = font.Slice(12 + (16 * i), 16);
            var table = font.Slice((int)BinaryPrimitives.ReadUInt32BigEndian(entry[8..]), (int)BinaryPrimitives.ReadUInt32BigEndian(entry[12..])).ToArray();
            var tag = BinaryPrimitives.ReadUInt32BigEndian(entry);

            if (tag == Head)
            {
                table.AsSpan(8, sizeof(uint)).Clear();
            }

            tables.Add(tag, table);
        }

        return tables;
    }

    /// <summary>A web font the referee made.</summary>
    private sealed record RefereeWebFont(int Source, string Maker, string Path, string? Decoded);
}
