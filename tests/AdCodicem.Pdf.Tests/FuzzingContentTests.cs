using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The page content's target of the mutation campaign (<see cref="FuzzingTests"/>): whether a page is blank by its content
/// (<see cref="BlankPages"/>) is told of every mutant the reader opens, its index settled as a split settles it, the same way
/// twice, inside the same budgets.
/// </summary>
/// <remarks>
/// The seed is a small document made here, whose content, forms and annotations are not compressed, so that a mutation falls in
/// an operator, an operand or the name of a form more often than not.
/// </remarks>
public sealed class FuzzingContentTests
{
    /// <summary>How many mutants a commit makes for each one of a corpus document's: each costs a few microseconds.</summary>
    private const int Share = 40;

    [Fact]
    public void Whether_a_mutated_page_is_blank_is_told_the_same_way_twice()
    {
        var original = Seed();
        var told = new int[2];

        for (var seed = 0; seed < FuzzingTests.Iterations * Share; seed++)
        {
            var mutated = FuzzingTests.Mutate(original, seed);

            FuzzingTests.Survives(
                () =>
                {
                    using var document = new PdfReader(FuzzingTests.ReaderOptions).Open(mutated);
                    document.Reader.SettleIndex();
                    var blank = new BlankPages(document, new DocumentReads());

                    foreach (var page in document.Pages)
                    {
                        var first = blank.IsBlank(page, default);

                        if (blank.IsBlank(page, default) != first || new BlankPages(document, new DocumentReads()).IsBlank(page, default) != first)
                        {
                            throw new InvalidOperationException("a page is blank once and not the next time");
                        }

                        told[first ? 1 : 0]++;
                    }
                },
                mutated,
                $"the content of a page, seed {seed}");
        }

        told.Should().OnlyContain(count => count > 0, "mutants reach both answers");
    }

    private static byte[] Seed()
    {
        const string content =
            "q 1 0 0 1 0 0 cm /G gs [1 2] 0 d 0 0 m 1 1 l h W n BT /F 12 Tf (a \\) f) Td ET Q /T << /A (f) /B <66> >> BDC /A Do EMC % f\n/B Do";
        var builder = new TestPdfBuilder();
        builder.WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>");
        builder.WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 /MediaBox [0 0 9 9] /Resources << /XObject << /A 7 0 R /B 8 0 R >> >> >>");
        builder.WithObject(3, "<< /Type /Page /Parent 2 0 R /Contents [5 0 R 6 0 R] /Annots [9 0 R] >>");
        builder.WithObject(4, "<< /Type /Page /Parent 2 0 R /Contents 6 0 R >>");
        builder.Stream(5, string.Empty, content);
        builder.Stream(6, string.Empty, "q /B Do Q");
        builder.Stream(7, "/Subtype /Form /BBox [0 0 9 9] /Resources << /XObject << /A 7 0 R /C 8 0 R >> >>", "/A Do /C Do");
        builder.Stream(8, "/Subtype /Form /BBox [0 0 9 9]", "0 0 1 1 re n");
        builder.WithObject(9, "<< /Subtype /Link /Rect [0 0 1 1] /AP null >>");
        return builder.BuildClassic(rootNumber: 1);
    }
}
