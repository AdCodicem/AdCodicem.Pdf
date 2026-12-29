using System.Buffers.Binary;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Fonts;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Tests.Fonts;

/// <summary>
/// The font programs' target of the mutation campaign (<see cref="FuzzingTests"/>): a mutant of a test font either reads as a face,
/// all it gives within the budgets, or is refused as no font.
/// </summary>
public sealed class FuzzingFontTests
{
    /// <summary>How many mutants of one seed a commit makes for each one of a document's: a font's cost some hundred microseconds each.</summary>
    private const int Share = 5;

    [Theory]
    [InlineData(TestFonts.NotoSansLatin)]
    [InlineData(TestFonts.NotoSansCollection)]
    [InlineData(TestFonts.NotoSansCjk)]
    [InlineData(TestFonts.NotoSansCjk, true)]
    [InlineData(TestFonts.Stix)]
    public void A_mutated_font_reads_as_a_face_or_is_refused(string file, bool isCffAlone = false)
    {
        var original = isCffAlone ? FontPrograms.Open(TestFonts.Read(file)).Program.LoadTable(FontTag.Cff).ToArray() : TestFonts.Read(file);
        var (read, refused) = (0, 0);

        for (var seed = 0; seed < FuzzingTests.Iterations * Share; seed++)
        {
            var mutated = seed % 4 == 0 ? FuzzingTests.Mutate(original, seed) : MutateNumbers(original, seed);

            FuzzingTests.Survives(
                () =>
                {
                    try
                    {
                        using var source = PdfFileSource.FromMemory(mutated);

                        for (var face = 0; face < Math.Min(PdfFontProgram.CountFaces(source), 4); face++)
                        {
                            FontPrograms.ReadAll(PdfFontProgram.Open(source, PdfLimitGuard.Default, new PdfDiagnostics(), face));
                        }

                        read++;
                    }
                    catch (PdfFontFormatException)
                    {
                        refused++;
                    }
                },
                mutated,
                $"{file}, CFF alone {isCffAlone}, seed {seed}",
                allowTypedExceptions: false);
        }

        read.Should().BePositive($"some mutants of {file} are still fonts");
        refused.Should().BePositive($"some mutants of {file} are none");
    }

    /// <summary>
    /// Writes a few numbers of the directory and of the tables the library reads over with others, the ends of their ranges more often
    /// than not. A CFF font alone has no such directory: its first bytes are its DICTs, its subroutines and what places its glyphs.
    /// </summary>
    private static byte[] MutateNumbers(byte[] original, int seed)
    {
        var random = new Random(seed);
        var mutated = (byte[])original.Clone();
        var directory = original[0] == (byte)'t' ? 20 : 0;
        var tables = CffFont.IsCff(original) ? 0 : original[directory + 5];
        List<(int Offset, int Length)> places = [(0, directory + 12 + (16 * 12)), (0, tables == 0 ? original.Length : directory + 12 + (16 * 12))];

        for (var at = directory + 12; at < directory + 12 + (16 * tables); at += 16)
        {
            places.Add(((int)BinaryPrimitives.ReadUInt32BigEndian(original.AsSpan(at + 8)), (int)BinaryPrimitives.ReadUInt32BigEndian(original.AsSpan(at + 12))));
        }

        for (var i = 0; i < 1 + random.Next(6); i++)
        {
            var (offset, length) = places[random.Next(places.Count)];

            // A table's first bytes say how the others are read.
            var at = Math.Min(offset + (2 * random.Next(Math.Max(1, (random.Next(2) == 0 ? Math.Min(length, 64) : length) / 2))), mutated.Length - 4);
            uint[] ends = [0, 1, 0x7FFF, 0x8000, 0xFFFF, 0x7FFFFFFF, 0xFFFFFFFF, (uint)mutated.Length, (uint)random.Next()];
            var value = ends[random.Next(ends.Length)];

            if (random.Next(2) == 0)
            {
                BinaryPrimitives.WriteUInt32BigEndian(mutated.AsSpan(at), value);
            }
            else
            {
                BinaryPrimitives.WriteUInt16BigEndian(mutated.AsSpan(at), (ushort)value);
            }
        }

        return mutated;
    }
}
