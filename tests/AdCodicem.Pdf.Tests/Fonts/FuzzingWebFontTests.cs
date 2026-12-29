using System.Buffers.Binary;
using System.IO.Compression;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.Fonts.WebFonts;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Tests.Fonts;

/// <summary>
/// The web fonts' target of the mutation campaign (<see cref="FuzzingTests"/>): a mutant of a web font decodes to a font the parser
/// reads, or is refused as no font.
/// </summary>
public sealed class FuzzingWebFontTests
{
    private const int Share = 5;

    /// <summary>Where WOFF 2.0 gives the length of its compressed data.</summary>
    private const int CompressedLengthOffset = 20;

    /// <summary>
    /// A length a mutant states is taken at its word up to the guard, whose default is the campaign's budget itself: a lower one keeps
    /// what is measured to what the decoding adds.
    /// </summary>
    private static readonly PdfLimitGuard Guard = new(PdfReaderLimits.Default with { MaxFontLength = 8 * 1024 * 1024 }, throwOnLimit: false);

    [Theory]
    [InlineData(TestFonts.NotoSansLatinWoff)]
    [InlineData(TestFonts.NotoSansLatinWoff2)]
    [InlineData(TestFonts.NotoSansLatinMetricsWoff2)]
    [InlineData(TestFonts.NotoSansCollectionWoff2)]
    [InlineData(TestFonts.NotoSansCjkWoff2)]
    public void A_mutated_web_font_decodes_to_a_font_or_is_refused(string file)
    {
        var web = TestFonts.Read(file);

        // Brotli finds nearly every change of its data, so WOFF 2.0 is mutated decompressed, and its decompression made a copy.
        var original = file.EndsWith('2') ? Decompressed(web) : web;
        var (read, refused) = (0, 0);

        for (var seed = 0; seed < FuzzingTests.Iterations * Share; seed++)
        {
            var mutated = seed % 4 == 0 ? FuzzingTests.Mutate(original, seed) : MutateStart(original, seed);

            FuzzingTests.Survives(
                () =>
                {
                    try
                    {
                        using var source = PdfFileSource.FromMemory(mutated);
                        using var font = WebFontSource.Open(source, Guard, new PdfDiagnostics(), Copy)!;

                        for (var face = 0; face < Math.Min(PdfFontProgram.CountFaces(font), 4); face++)
                        {
                            FontPrograms.ReadAll(PdfFontProgram.Open(font, Guard, new PdfDiagnostics(), face));
                        }

                        read++;
                    }
                    catch (Exception exception) when (exception is PdfFontFormatException or PdfLimitExceededException)
                    {
                        refused++;
                    }
                },
                mutated,
                $"{file}, seed {seed}",
                allowTypedExceptions: false);
        }

        read.Should().BePositive($"some mutants of {file} are still fonts");
        refused.Should().BePositive($"some mutants of {file} are none");
    }

    /// <summary>Changes a few bytes, half of them in the header and the directory, where every byte says something.</summary>
    private static byte[] MutateStart(byte[] original, int seed)
    {
        var random = new Random(seed);
        var mutated = (byte[])original.Clone();

        for (var edits = random.Next(1, 4); edits > 0; edits--)
        {
            var at = random.Next(sizeof(uint), random.Next(2) == 0 ? 400 : mutated.Length);
            mutated[at] = random.Next(3) switch
            {
                0 => 0xFF,
                1 => (byte)(mutated[at] ^ (1 << random.Next(8))),
                _ => (byte)random.Next(256),
            };
        }

        return mutated;
    }

    /// <summary>Puts what the Brotli stream of a WOFF 2.0 file holds in its place.</summary>
    private static byte[] Decompressed(byte[] file)
    {
        var length = (int)BinaryPrimitives.ReadUInt32BigEndian(file.AsSpan(CompressedLengthOffset));
        var data = new byte[1 << 20];

        // The stream ends the file but for the zeros that fill its last four bytes.
        for (var start = file.Length - length; start > file.Length - length - sizeof(uint); start--)
        {
            if (BrotliDecoder.TryDecompress(file.AsSpan(start, length), data, out var written))
            {
                byte[] decompressed = [.. file.AsSpan(0, start), .. data.AsSpan(0, written)];
                BinaryPrimitives.WriteUInt32BigEndian(decompressed.AsSpan(CompressedLengthOffset), (uint)written);
                return decompressed;
            }
        }

        throw new InvalidDataException("The Brotli stream does not end the file.");
    }

    private static bool Copy(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        source[..Math.Min(source.Length, destination.Length)].CopyTo(destination);
        return source.Length == destination.Length;
    }
}
