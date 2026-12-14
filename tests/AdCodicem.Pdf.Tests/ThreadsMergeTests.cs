using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06's catalog table, the articles' row: an article is carried with the beads on pages copied, those on pages left out
/// cut from its ring (<c>ThreadsMerge</c>).
/// </summary>
public class ThreadsMergeTests
{
    private static readonly PdfName Threads = PdfName.Get("Threads");
    private static readonly PdfName F = PdfName.Get("F");
    private static readonly PdfName P = PdfName.Get("P");
    private static readonly PdfName R = PdfName.Get("R");
    private static readonly PdfName T = PdfName.Get("T");
    private static readonly PdfName V = PdfName.Get("V");

    /// <summary>A ring of three beads, one on each of the three pages, the article titled.</summary>
    private static readonly string[] Ring =
    [
        "<< /Type /Thread /F 7 0 R /I << /Title (Story) >> >>",
        "<< /Type /Bead /T 6 0 R /N 8 0 R /V 9 0 R /P 3 0 R /R [0 0 5 5] >>",
        "<< /Type /Bead /N 9 0 R /V 7 0 R /P 4 0 R /R [1 1 5 5] >>",
        "<< /Type /Bead /N 7 0 R /V 8 0 R /P 5 0 R /R [2 2 5 5] >>",
    ];

    [Fact]
    public void An_article_keeps_the_beads_on_the_pages_copied_in_a_ring_of_their_own()
    {
        using var document = Articles("[6 0 R]", Ring);

        var (result, merged) = Write(new PageAssemblyWriter.Part(document, [0, 2]));

        using (merged)
        {
            var thread = (PdfDictionary)merged.Catalog!.GetArray(Threads)!.Resolved(0);
            thread.GetDictionary(PdfName.Get("I"))!.GetText(PdfName.Get("Title")).Should().Be("Story");
            var beads = Beads(thread);
            beads.Select(bead => Page(merged, bead)).Should().Equal(0, 1);
            beads.Select(bead => ((PdfInteger)bead.GetArray(R)![0]).Value).Should().Equal(0, 2);
            beads[0].GetRaw(T).Should().BeOfType<PdfReference>().Which.Resolve().Should().BeSameAs(thread);
            beads[1].ContainsKey(T).Should().BeFalse("only the first bead names its article");
            beads[0].GetRaw(V)!.Resolve().Should().BeSameAs(beads[1], "the ring closes both ways");
            beads[1].GetRaw(V)!.Resolve().Should().BeSameAs(beads[0]);
        }

        var entry = result.Report.Entries.Should().ContainSingle().Which;
        entry.Code.Should().Be(PdfOperationCode.ThreadShortened);
        entry.Message.Should().StartWith("1 bead(s)");
        entry.ObjectId.Should().Be(new PdfObjectId(6, 0));
    }

    [Fact]
    public void An_article_with_no_bead_on_a_page_copied_is_left_out_and_reported()
    {
        using var document = Articles("[6 0 R]", Ring[0], Ring[1], Ring[2].Replace("/P 4 0 R", "/P 3 0 R", StringComparison.Ordinal), Ring[3].Replace("/P 5 0 R", "/P 3 0 R", StringComparison.Ordinal));

        var (result, merged) = Write(new PageAssemblyWriter.Part(document, [1, 2]));

        using (merged)
        {
            merged.Catalog!.ContainsKey(Threads).Should().BeFalse();
        }

        result.Report.Entries.Should().ContainSingle().Which.Code.Should().Be(PdfOperationCode.ThreadShortened);
    }

    [Fact]
    public void An_article_whole_on_the_pages_copied_is_carried_unreported_and_listed_once()
    {
        using var document = Articles("[6 0 R 6 0 R]", Ring);

        var (result, merged) = Write(new PageAssemblyWriter.Part(document, [0, 1, 2]));

        using (merged)
        {
            var threads = merged.Catalog!.GetArray(Threads)!;
            threads.Count.Should().Be(1, "an article listed twice is written once");
            Beads((PdfDictionary)threads.Resolved(0)).Select(bead => Page(merged, bead)).Should().Equal(0, 1, 2);
        }

        result.Report.Entries.Should().BeEmpty();
    }

    [Fact]
    public void A_ring_that_loops_back_elsewhere_ends_where_a_bead_would_repeat()
    {
        // The third bead leads back to the second, not the first.
        using var document = Articles("[6 0 R]", Ring[0], Ring[1], Ring[2], Ring[3].Replace("/N 7 0 R", "/N 8 0 R", StringComparison.Ordinal));

        var (result, merged) = Write(new PageAssemblyWriter.Part(document, [0, 1, 2]));

        using (merged)
        {
            Beads((PdfDictionary)merged.Catalog!.GetArray(Threads)!.Resolved(0)).Should().HaveCount(3);
        }

        result.Report.Entries.Should().BeEmpty();
    }

    [Fact]
    public void Each_part_s_articles_are_carried_with_their_pages()
    {
        using var first = Articles("[6 0 R]", Ring);
        using var second = Articles("[6 0 R]", Ring);

        var (result, merged) = Write(new PageAssemblyWriter.Part(first, [2]), new PageAssemblyWriter.Part(second, [0, 1]));

        using (merged)
        {
            var threads = merged.Catalog!.GetArray(Threads)!;
            threads.Count.Should().Be(2);
            Beads((PdfDictionary)threads.Resolved(0)).Select(bead => Page(merged, bead)).Should().Equal(0);
            Beads((PdfDictionary)threads.Resolved(1)).Select(bead => Page(merged, bead)).Should().Equal(1, 2);
        }

        result.Report.Entries.Select(entry => entry.Part).Should().Equal(0, 1);
    }

    [Theory]
    [InlineData("[6 0 R 7 0 R]")]
    [InlineData("[6 0 R]")]
    public void What_is_no_article_or_leads_to_no_bead_is_passed_over(string threads)
    {
        // Object 7 is a bead, not an article; the article's first bead is missing.
        using var document = Articles(threads, Ring[0].Replace("/F 7 0 R", "/F 40 0 R", StringComparison.Ordinal), Ring[1], Ring[2], Ring[3]);

        var (result, merged) = Write(new PageAssemblyWriter.Part(document, [0, 1, 2]));

        using (merged)
        {
            merged.Catalog!.ContainsKey(Threads).Should().BeFalse();
        }

        result.Report.Entries.Should().OnlyContain(entry => entry.Code == PdfOperationCode.ThreadShortened);
    }

    [Theory]
    [InlineData("article")]
    [InlineData("next bead")]
    [InlineData("page")]
    public void A_reference_the_caller_wrote_names_no_article_bead_or_page(string where)
    {
        using var document = Articles("[6 0 R]", Ring);

        // A reference the caller built reads no object of the file: it names nothing, though its number is one of the file's.
        switch (where)
        {
            case "article":
                var catalog = document.Catalog!.Clone();
                catalog.Set(Threads, new PdfArray(new PdfObject[] { new PdfReference(new PdfObjectId(6)) }));
                document.SetObject(new PdfObjectId(1), catalog);
                break;
            case "next bead":
                var second = ((PdfDictionary)document.GetObject(new PdfObjectId(8))).Clone();
                second.Set(PdfName.N, new PdfReference(new PdfObjectId(9)));
                document.SetObject(new PdfObjectId(8), second);
                break;
            default:
                var bead = ((PdfDictionary)document.GetObject(new PdfObjectId(8))).Clone();
                bead.Set(P, new PdfReference(new PdfObjectId(4)));
                document.SetObject(new PdfObjectId(8), bead);
                break;
        }

        var (result, merged) = Write(new PageAssemblyWriter.Part(document, [0, 1, 2]));

        using (merged)
        {
            var threads = merged.Catalog!.GetArray(Threads);

            if (where == "article")
            {
                threads.Should().BeNull("the caller's reference names no article");
            }
            else
            {
                Beads((PdfDictionary)threads!.Resolved(0)).Select(bead => Page(merged, bead)).Should().Equal(where == "page" ? [0, 2] : [0, 1]);
            }
        }

        result.Report.Entries.Should().HaveCount(where == "page" ? 1 : 0);
    }

    /// <summary>The beads of an article of the output, from its first along <c>/N</c>, each once.</summary>
    private static List<PdfDictionary> Beads(PdfDictionary thread)
    {
        var beads = new List<PdfDictionary>();

        for (var bead = (PdfDictionary)thread.GetRaw(F)!.Resolve(); !beads.Contains(bead); bead = (PdfDictionary)bead.GetRaw(PdfName.N)!.Resolve())
        {
            beads.Add(bead);
        }

        return beads;
    }

    /// <summary>The index of the page of the output a bead lies on.</summary>
    private static int Page(PdfDocument document, PdfDictionary bead)
    {
        var page = ((PdfReference)bead.GetRaw(P)!).Id;

        for (var i = 0; i < document.Pages.Count; i++)
        {
            if (document.Pages[(PdfPageIndex)i].Id == page)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>A three-page document whose catalog lists <paramref name="threads"/>, objects 6 and on given in order.</summary>
    private static PdfDocument Articles(string threads, params string[] objects)
    {
        var builder = new TestPdfBuilder();
        builder.WithObject(1, $"<< /Type /Catalog /Pages 2 0 R /Threads {threads} >>");
        builder.WithObject(2, "<< /Type /Pages /Kids [3 0 R 4 0 R 5 0 R] /Count 3 /MediaBox [0 0 10 10] >>");

        for (var page = 3; page <= 5; page++)
        {
            builder.WithObject(page, "<< /Type /Page /Parent 2 0 R >>");
        }

        for (var i = 0; i < objects.Length; i++)
        {
            builder.WithObject(6 + i, objects[i]);
        }

        return new PdfReader().Open(builder.BuildClassic(rootNumber: 1));
    }

    private static (PdfSaveResult Result, PdfDocument Merged) Write(params PageAssemblyWriter.Part[] parts)
    {
        var output = new MemoryStream();
        var result = PageAssemblyWriter.Write(parts, output, null, default);
        return (result, new PdfReader().Open(output.ToArray()));
    }
}
