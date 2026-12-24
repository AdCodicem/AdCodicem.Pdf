using System.Globalization;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests;

/// <summary>What an assembly holds of the links between its parts (#1116), measured alone: a measure of the whole process, bounded from above.</summary>
[Collection(TimingCollection.Name)]
public class PieceLinksMemoryTests
{
    /// <summary>What the source's strings say after the name of a file is not held for each: 2,000 of 16 KB weigh 64 MB in memory, and a file compresses them to nothing.</summary>
    [Theory]
    [InlineData("c.pdf#", "/A << /S /URI /URI {0} 0 R >>", 60)]
    [InlineData("b.pdf#", "/A << /S /URI /URI {0} 0 R >>", 40)]
    [InlineData("", "/A << /S /GoToE /T << /R /C /P {0} 0 R /A 0 >> >>", 40)]
    [InlineData("", "/NM {0} 0 R /A << /S /GoToE /T << /R /C /P 0 /A (x) >> >>", 40)]
    public void What_a_long_string_says_is_not_kept(string file, string body, int most)
    {
        const int Links = 2_000;
        var name = new string('n', 16_000);
        using var a = PdfSplitterTests.Document(1, "", [
            (10, $"/Annots [{string.Concat(Enumerable.Range(0, Links).Select(link => $"{10_000 + link} 0 R "))}]"),
            .. Enumerable.Range(0, Links).Select(link => (10_000 + link, PieceLinksTests.Link(string.Format(CultureInfo.InvariantCulture, body, 20_000 + link)))),
            .. Enumerable.Range(0, Links).Select(link => (20_000 + link, $"({file}{name}{link})"))]);
        using var b = PieceLinksTests.Piece();
        var output = new PeakStream();
        var assembler = new PdfAssembler();
        var plan = assembler.Analyze([PieceLinksTests.Part(a, "a.pdf"), PieceLinksTests.Part(b, "b.pdf")]);
        output.Baseline = GC.GetTotalMemory(forceFullCollection: true);

        _ = assembler.Write(plan, output);

        output.Peak.Should().BePositive().And.BeLessThan(most << 20, "the strings themselves, which the reader holds, weigh 32 MB");
    }

    /// <summary>What the links know of the members of a portfolio left attached is not a path for each, which the bound on the members opened does not count.</summary>
    [Fact]
    public void The_names_of_members_left_attached_hold_no_path_of_their_own()
    {
        const int Members = 20_000;
        const int Depth = 1_500;
        var file = new PortfolioFile { Collection = "/Folders << /ID 0 /Child 100000 0 R >>" };

        for (var i = 1; i <= Depth; i++)
        {
            file.WithObject(99_999 + i, $"<< /ID {i} /Name (a) {(i < Depth ? $"/Child {100_000 + i} 0 R" : "")} >>");
        }

        file.Stored($"<{Depth}>one.pdf", PortfolioFile.Pages(1)).Stored($"<{Depth}>note.txt", "note"u8.ToArray());

        for (var i = 0; i < Members; i++)
        {
            file.Same($"<{Depth}>note{i}.txt", 1);
        }

        using var document = new PdfReader().Open(file.Build());
        var held = new PdfPieceLinks[] { PdfPieceLinks.Untouched, PdfPieceLinks.Internal(PdfPieceLinkMatching.RelativePath) }.Select(links =>
        {
            var before = GC.GetTotalAllocatedBytes(precise: true);
            var unpacker = new PdfUnpacker(new PdfUnpackOptions { AssemblyOptions = new PdfAssemblyOptions { PieceLinks = links } });
            using var plan = unpacker.Analyze(document);
            _ = unpacker.Write(plan, Stream.Null);
            return GC.GetTotalAllocatedBytes(precise: true) - before;
        }).ToArray();

        (held[1] - held[0]).Should().BeLessThan(20 << 20, "a path for each would weigh 120 MB");
    }

    /// <summary>The object a long key is written as is known to the part that names it alone, and let go of with it, where many parts of one document name thousands.</summary>
    [Fact]
    public void The_objects_a_part_s_long_keys_are_written_as_are_let_go_of_with_it()
    {
        const int Links = 5_000;
        const int Parts = 60;
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".pdf");
        var name = new string('n', 520);

        try
        {
            using (var a = PdfSplitterTests.Document(
                1,
                $"/Dests << {string.Concat(Enumerable.Range(0, Links).Select(link => $"/{name}{link} [10 0 R /Fit] "))}>>",
                (10, $"/Annots [{string.Concat(Enumerable.Range(0, Links).Select(link => PieceLinksTests.Link($"/Dest /{name}{link}")))}]")))
            {
                using var file = File.Create(path);
                a.Save(file);
            }

            var grown = Held(path, Parts, every: 40) - Held(path, 1, every: 40);

            grown.Should().BeLessThan(24 << 20, "the places of the objects written weigh 19 MB, and the keys of every part 9 more");
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>What is read of a part's links is let go of with the part, so that the memory follows the heaviest, not how many they are.</summary>
    [Theory]
    [InlineData("/A {0} 0 R", "<< /S /GoToR /F (b.pdf) >>", 40)]
    [InlineData("/A << /S /GoToR /F {0} 0 R >>", "<< /F (b.pdf) >>", 33)]
    [InlineData("/A << /S /URI /URI {0} 0 R >>", "(b.pdf)", 33)]
    [InlineData("/A << /S /GoToR /F (b.pdf) /D {0} 0 R >>", "[0 /Fit]", 29)]
    [InlineData("/A << /S /GoToE /T {0} 0 R >>", "<< /R /C /N (b.pdf) >>", 40)]
    [InlineData("/A << /S /GoToR /F (b.pdf) /D [0 /FitR {0} 0 R {1} 0 R {2} 0 R {3} 0 R] >>", "2000", 40, 4)]
    public void What_the_links_of_a_part_gave_is_let_go_of_with_it(string body, string shared, int most, int each = 1)
    {
        const int Links = 5_000;
        const int Parts = 12;
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".pdf");

        try
        {
            using (var a = PdfSplitterTests.Document(1, "", [
                (10, $"/Annots [{string.Concat(Enumerable.Range(0, Links).Select(link => $"{10_000 + link} 0 R "))}]"),
                .. Enumerable.Range(0, Links).Select(link => (10_000 + link, PieceLinksTests.Link(string.Format(CultureInfo.InvariantCulture, body, [.. Enumerable.Range(0, 4).Select(at => (object)(20_000 + (at * Links) + link))])))),
                .. Enumerable.Range(0, each * Links).Select(link => (20_000 + link, shared))]))
            {
                using var file = File.Create(path);
                a.Save(file);
            }

            using var b = PieceLinksTests.Piece();
            var held = new[] { Held(path, 1, 4, b), Held(path, Parts, 4, b) };

            (held[1] - held[0]).Should().BeLessThan(most << 20, "the report and the places of the objects weigh 23 to 35 MB, and what is read of the links 12 to 32 more");
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Gives the most memory an assembly holds as it is written: of the parts <paramref name="before"/>, then of the file at <paramref name="path"/>, <paramref name="parts"/> times.</summary>
    private static long Held(string path, int parts, int every, params PdfDocument[] before)
    {
        var gone = 0L;

        for (var attempt = 0; attempt < 10; attempt++)
        {
            var output = new PeakStream { Every = every };
            var assembler = new PdfAssembler();
            var plan = assembler.Analyze([.. before.Select(part => PieceLinksTests.Part(part, "b.pdf")), .. Enumerable.Range(0, parts).Select(_ => PdfAssemblyPart.FromFile(path))]);
            output.Baseline = GC.GetTotalMemory(forceFullCollection: true);
            _ = assembler.Write(plan, output);
            gone = output.Baseline - GC.GetTotalMemory(forceFullCollection: true);
            GC.KeepAlive(plan);

            // The shared pool lets go of a buffer it has not lent for 30 seconds, an earlier test's of 16 MB among them: gone
            // during the measure, it is taken off what the assembly holds, which lets go of nothing it held before.
            if (gone < 1 << 20)
            {
                return output.Peak;
            }
        }

        throw new InvalidOperationException($"What the process held before each measure went away during it, {gone} bytes the last time.");
    }

    /// <summary>A stream that writes nowhere, and measures the memory alive now and then.</summary>
    private sealed class PeakStream : MemoryStream
    {
        private int _writes;

        /// <summary>Gets how many writes a measure is taken after, each a collection of the whole memory.</summary>
        public int Every { get; init; } = 4;

        public long Baseline { get; set; }

        public long Peak { get; private set; }

        public override void Write(ReadOnlySpan<byte> buffer) => Measure();

        public override void Write(byte[] buffer, int offset, int count) => Measure();

        private void Measure()
        {
            if (_writes++ % Every == 0)
            {
                Peak = Math.Max(Peak, GC.GetTotalMemory(forceFullCollection: true) - Baseline);
            }
        }
    }
}
