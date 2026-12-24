using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// What the parts of a split read once for them all — the outline, the named destinations, the field tree —, held to what a copy of the same
/// pages reads for itself: each part is <see cref="IPdfPageCollection.Extract"/>'s bytes, and its report says the same, the first
/// entries of a code and the count of the others.
/// </summary>
public class SplitIndexTests
{
    /// <summary>The document's pages: five, the third listed again as the last, and one written in the tree itself.</summary>
    private const string Pages = "[3 0 R 4 0 R 5 0 R 6 0 R << /Type /Page >> 5 0 R]";

    public static TheoryData<string, string, string> Documents => new()
    {
        {
            "items at every level, one that leads nowhere above one that stays, one with nothing below",
            "",
            """
            /First 20 0 R
            20: /Title (a) /Dest [3 0 R /Fit] /First 21 0 R /Count 2 /Next 24 0 R
            21: /Title (b) /Dest [4 0 R /Fit] /First 22 0 R /Count -1 /Next 23 0 R
            22: /Title (c) /A << /S /GoTo /D [5 0 R /Fit] >>
            23: /Title (d) /Dest [2 /Fit]
            24: /Title (e) /First 25 0 R /Count 1 /Next 26 0 R
            25: /Title (f) /Dest [6 0 R /Fit]
            26: /Title (g) /Next 27 0 R
            27: /Title (h) /A << /S /URI /URI (https://example.com) >> /Next 28 0 R
            28: /Title (i) /Dest [4 /Fit] /Next 29 0 R
            29: /Title (j) /Dest [99 /Fit] /Next 30 0 R
            30: /Title (k) /Dest [7 0 R /Fit] /First 20 0 R /Next 31 0 R
            31: /Title (l) /Dest [5 /Fit]
            """
        },
        {
            "more items that are no items than a report lists, below some with a destination and some without",
            "",
            "/First 20 0 R\n" + string.Join('\n', Enumerable.Range(20, 45).Select(i => string.Create(CultureInfo.InvariantCulture, $"{i}: /Title (t) {(i % 6 == 0 ? "" : $"/Dest [{(i % 4) + 3} 0 R /Fit]")} /First {(i % 3 == 0 ? "<< /Title (direct) >>" : "8 0 R")} /Next {i + 1} 0 R")))
        },
        {
            "names of both kinds, renamed ones, one that is no destination, and links by each",
            """
            /Dests << /one [3 0 R /Fit] /two [4 0 R /Fit] /#E9t#E9 [6 0 R /Fit] /both 40 0 R /direct [4 /Fit] /any [null /Fit] >>
            /Names << /Dests << /Names [(both) [4 0 R /Fit] (last) [5 /Fit] (none) (text) (one) 40 0 R <FEFF00740077006F> [3 0 R /Fit] (two) << /D [5 0 R /XYZ 1 2 3] >> (void) [77 /Fit] (z) [6 0 R /Fit]] >> >>
            """,
            """
            /First 20 0 R
            20: /Title (a) /Dest (one) /Next 21 0 R
            21: /Title (b) /Dest /two /Next 22 0 R
            22: /Title (c) /Dest <FEFF006F006E0065> /Next 23 0 R
            23: /Title (d) /Dest /last /Next 24 0 R
            24: /Title (e) /Dest (void) /Next 25 0 R
            25: /Title (f) /Dest (missing) /Next 26 0 R
            26: /Title (g) /Dest /any /Next 27 0 R
            27: /Title (h) /Dest <FEFF00E9007400E9> /Next 28 0 R
            28: /Title (i) /Dest (direct) /Next 29 0 R
            29: /Title (j) /Dest (none)
            40: /D [5 0 R /Fit]
            """
        },
        { "an outline whose first item is written in it", "", "/First << /Title (direct) >>" },
        {
            "a form whose fields have widgets on several pages, one listed twice, one written in it, and more than a report lists",
            "/AcroForm << /CO [21 0 R 50 0 R] /Fields [20 0 R 24 0 R (direct) 20 0 R " + string.Concat(Enumerable.Range(50, 20).Select(i => string.Create(CultureInfo.InvariantCulture, $"{i} 0 R "))) + "] >>",
            """

            20: /T (group) /FT /Tx /Kids [21 0 R 22 0 R]
            21: /T (a) /Parent 20 0 R /Kids [23 0 R 25 0 R]
            22: /T (b) /Parent 20 0 R /Subtype /Widget /P 4 0 R
            23: /Parent 21 0 R /Subtype /Widget /P 3 0 R
            24: /T (none) /FT /Btn
            25: /Parent 20 0 R /Subtype /Widget /P 6 0 R

            """ + string.Join('\n', Enumerable.Range(50, 20).Select(i => string.Create(CultureInfo.InvariantCulture, $"{i}: /T (f{i}) /FT /Tx /V (v) /Subtype /Widget /P {(i % 4) + 3} 0 R")))
        },
        {
            "more names and items left out than a report lists",
            "/Names << /Dests << /Names [" + string.Concat(Enumerable.Range(100, 40).Select(i => string.Create(CultureInfo.InvariantCulture, $"(n{i}) [{(i % 4) + 3} 0 R /Fit] "))) + "] >> >>",
            "/First 20 0 R\n" + string.Join('\n', Enumerable.Range(20, 40).Select(i => string.Create(CultureInfo.InvariantCulture, $"{i}: /Title (t) /Dest (n{i + 80}) /Next {i + 1} 0 R")))
        },
    };

    [Theory]
    [MemberData(nameof(Documents))]
    public void A_part_is_what_a_copy_of_its_pages_alone_is(string what, string catalog, string outline)
    {
        var file = Build(catalog, outline);
        using var document = new PdfReader().Open(file);
        var written = new List<MemoryStream>();
        var splitter = new PdfSplitter(split => split.SplitByRanges("1", "2", "3", "4", "5", "6", "2-4", "5-1").DropCrossPartLinks());

        var result = splitter.Write(splitter.Analyze(document), PdfSplitOutput.To(_ =>
        {
            written.Add(new MemoryStream());
            return written[^1];
        }));

        foreach (var part in result.Parts)
        {
            using var alone = new PdfReader().Open(file);
            using var extracted = new MemoryStream();
            var report = alone.Pages.Extract(extracted, [.. part.Part.Pages]).Report;

            var index = part.Part.Index;
            Encoding.Latin1.GetString(written[index].ToArray()).Should().Be(Encoding.Latin1.GetString(extracted.ToArray()), "{0}, part {1}", what, index);
            Listed(part.Report).Should().Equal(Shortened(report), "{0}, part {1}", what, index);
        }
    }

    private static List<string> Listed(PdfOperationReport report) => [.. report.Entries.Select(static entry => $"{entry.Code} {entry.ObjectId} {entry.PageIndex} {entry.Message}")];

    /// <summary>Gives <paramref name="report"/> as a split writes it: ten entries of each code the document's catalog fills, then how many more there are of it.</summary>
    private static List<string> Shortened(PdfOperationReport report)
    {
        var codes = report.Entries.GroupBy(static entry => entry.Code).ToList();
        var first = codes.SelectMany(static code => IsCatalog(code.Key) ? code.Take(10) : code).ToHashSet(ReferenceEqualityComparer.Instance);
        var listed = Listed(new PdfOperationReport([.. report.Entries.Where(first.Contains)]));
        listed.AddRange(codes.Where(static code => IsCatalog(code.Key) && code.Count() > 10).Select(static code => $"{code.Key}   {code.Count() - 10} more, as the 10 entries of this code before."));
        return listed;
    }

    private static bool IsCatalog(PdfOperationCode code) =>
        code == PdfOperationCode.OutlineItemDropped || code == PdfOperationCode.OutlineDestinationRemoved || code == PdfOperationCode.NamedDestinationRemoved
            || code == PdfOperationCode.FieldRemoved;

    /// <summary>Builds the document, each line of <paramref name="outline"/> past the first an object, its number before it.</summary>
    private static byte[] Build(string catalog, string outline)
    {
        var lines = outline.Split('\n');
        var builder = new TestPdfBuilder()
            .WithObject(1, $"<< /Type /Catalog /Pages 2 0 R /Outlines 10 0 R {catalog} >>")
            .WithObject(2, $"<< /Type /Pages /Kids {Pages} /Count 6 /MediaBox [0 0 10 10] >>");

        for (var page = 3; page <= 6; page++)
        {
            builder = builder.WithObject(page, "<< /Type /Page /Parent 2 0 R /Annots [<< /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest (two) >> << /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest /one >> << /Type /Annot /Subtype /Link /Rect [0 0 1 1] /Dest <FEFF007A> >>] >>");
        }

        builder = builder.WithObject(7, "<< /Type /Page /Parent 2 0 R >>").WithObject(8, "(no item)").WithObject(10, $"<< /Type /Outlines {lines[0]} >>");

        foreach (var line in lines.Skip(1).Where(static line => line.Length > 0))
        {
            var at = line.IndexOf(':', StringComparison.Ordinal);
            builder = builder.WithObject(int.Parse(line.AsSpan(0, at), CultureInfo.InvariantCulture), $"<< {line[(at + 1)..]} >>");
        }

        return builder.BuildClassic(rootNumber: 1);
    }
}
