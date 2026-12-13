using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The parser's target of the mutation campaign (<see cref="FuzzingTests"/>): the object at each header a scan of the
/// mutant finds is parsed whole, under the same budgets, and no exception is allowed.
/// </summary>
public sealed class FuzzingParserTests
{
    /// <summary>
    /// The most object headers the parser target parses in one mutant. The seed document with the most held 312 on
    /// 2026-11-30, so every header of every seed is parsed. A header's parse, with what the target checks around it, took
    /// some 1.5 microseconds of processor time where the objects are small, and up to 7.6 where they hold streams, whose
    /// data the parse reads: 512 headers cost a mutant some 0.8 to 4 ms over the seeds measured, which bounds the target's
    /// cost on a commit and nightly.
    /// </summary>
    private const int MaxParsedHeaders = 512;

    [Theory]
    [MemberData(nameof(FuzzingTests.SeedDocuments), MemberType = typeof(FuzzingTests))]
    public void Parsing_each_object_header_of_a_mutated_document_reports_rather_than_throws(string file)
    {
        // Each object is parsed at its header, whole, its stream and endobj included, so that the parse reaches what the
        // mutation changed wherever it fell: parsed from its first byte alone, a mutant gave the first object's number,
        // which 2 mutations in 6,240 changed (#158). The members of an object stream, which have no header, are read as
        // its data, not parsed as objects.
        var original = Corpus.Read(file);
        var name = Corpus.Get(file).Name;

        for (var seed = 0; seed < FuzzingTests.Iterations; seed++)
        {
            var mutated = FuzzingTests.Mutate(original, seed);
            var headers = ObjectHeaders(mutated);
            var parsed = Math.Min(headers.Count, MaxParsedHeaders);

            // Past the cap, the headers parsed move on with each round of the six ways a seed mutates, so that each way
            // still reaches every header over the rounds: moved with the seed itself, a way would meet only the windows
            // its own seeds start, each a multiple of six apart.
            var first = headers.Count > MaxParsedHeaders ? (int)((long)(seed / 6) * MaxParsedHeaders % headers.Count) : 0;

            for (var index = 0; index < parsed; index++)
            {
                var header = headers[(first + index) % headers.Count];

                // The parser is below the point where failure is expressed as an exception: whatever it is
                // given, it reports through diagnostics and returns an object.
                FuzzingTests.Survives(
                    () =>
                    {
                        var parser = new PdfObjectParser(mutated, diagnostics: new PdfDiagnostics()) { Position = header };
                        parser.TryReadIndirectObject(out _, out _);
                    },
                    mutated,
                    $"parsing {name} at {header}, seed {seed}",
                    allowTypedExceptions: false);
            }
        }
    }

    [Fact]
    public void The_parser_target_finds_each_object_header_and_nothing_that_only_looks_like_one()
    {
        var bytes = "1 0 obj\n<< >>\nendobj\n12  3\r\nobj(x)endobj 4 0 objx 5 0obj endobj 6 x 0 obj 7 0 obj"u8.ToArray();

        ObjectHeaders(bytes).Should().Equal(0, 21, 74);
    }

    /// <summary>
    /// Finds where each object header of <paramref name="bytes"/> starts: an <c>obj</c> keyword no regular byte follows,
    /// after two runs of digits each followed by white space. A comment between a header's tokens, which the syntax reads
    /// as white space, is not taken: such a header is not found. A scan of its own rather than the reader's, so that where
    /// the parser target parses does not depend on the code it tests.
    /// </summary>
    private static List<int> ObjectHeaders(byte[] bytes)
    {
        var headers = new List<int>();
        var searched = 0;

        while (bytes.AsSpan(searched).IndexOf("obj"u8) is var found and >= 0)
        {
            var keyword = searched + found;
            searched = keyword + "obj".Length;

            if (searched < bytes.Length && PdfCharacters.IsRegular(bytes[searched]))
            {
                continue;
            }

            var afterGeneration = RunStart(bytes, keyword, PdfCharacters.IsWhitespace);
            var generation = RunStart(bytes, afterGeneration, PdfCharacters.IsDigit);
            var afterNumber = RunStart(bytes, generation, PdfCharacters.IsWhitespace);
            var number = RunStart(bytes, afterNumber, PdfCharacters.IsDigit);

            // Each run starts after a byte that is not of its kind, so digits found before the number's white space mean
            // that white space and the generation's digits are there too; the white space before the keyword, which
            // "5 0obj" lacks, is checked on its own.
            if (number < afterNumber && afterGeneration < keyword)
            {
                headers.Add(number);
            }
        }

        return headers;
    }

    /// <summary>Gets where the run of bytes <paramref name="belongs"/> to that ends at <paramref name="end"/> starts.</summary>
    private static int RunStart(byte[] bytes, int end, Func<byte, bool> belongs)
    {
        var start = end;

        while (start > 0 && belongs(bytes[start - 1]))
        {
            start--;
        }

        return start;
    }
}
