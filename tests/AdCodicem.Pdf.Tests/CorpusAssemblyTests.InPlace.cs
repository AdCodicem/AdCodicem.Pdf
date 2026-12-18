using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06's insertion in place on the corpus ([#1038]): the three PDF/UA-1 documents of <see cref="TaggedVolume"/>, the German
/// chapter edited in place — the invoice inserted before its eleventh page, the form after its last —, keep their logical
/// structure in either save mode: each inserted document under a <c>Part</c> element that names its language, between the
/// elements that hold the content of the pages around it, and every piece of marked content the three trees reach reached
/// once, from the element the parent tree names for it.
/// </summary>
/// <remarks>
/// What veraPDF's PDF/UA-1 profile says of the document, and the walk of its content streams' marked content, are the
/// integration suite's <c>PageInsertVeraPdfRefereeTests</c> and <c>PageInsertPikepdfRefereeTests</c>.
/// </remarks>
public partial class CorpusAssemblyTests
{
    [Theory]
    [InlineData(PdfSaveMode.FullRewrite)]
    [InlineData(PdfSaveMode.Incremental)]
    public void Tagged_pages_inserted_in_place_stay_tagged(PdfSaveMode mode)
    {
        var token = TestContext.Current.CancellationToken;
        using var invoice = new PdfReader().Open(Corpus.PathOf(TaggedVolume[0].File), cancellationToken: token);
        using var chapter = new PdfReader().Open(Corpus.PathOf(TaggedVolume[1].File), cancellationToken: token);
        using var form = new PdfReader().Open(Corpus.PathOf(TaggedVolume[2].File), cancellationToken: token);
        var expected = MarkedContentOf(invoice).Count + MarkedContentOf(chapter).Count + MarkedContentOf(form).Count;
        var pages = chapter.Pages.Count;

        chapter.Pages.Insert((PdfPageIndex)10, invoice);
        chapter.Pages.Insert((PdfPageIndex)(pages + 1), form);

        var output = new MemoryStream();
        var result = chapter.Save(output, new PdfSaveOptions { Mode = mode }, cancellationToken: token);
        using var edited = new PdfReader().Open(output.ToArray(), cancellationToken: token);

        edited.Pages.Should().HaveCount(pages + 2);
        edited.Catalog!.GetText(PdfName.Lang).Should().Be("de-DE", "the document keeps its language");
        var number = PageNumbers(edited);
        var english = PartOf(edited, "en");
        var british = PartOf(edited, "en-GB");
        Around(english, number).Should().Be((9, 11), "the invoice lies between the content of the pages around it");
        Around(british, number).Before.Should().Be(pages, "the form follows the content of the chapter's last page");

        var reached = MarkedContentOf(edited);
        reached.Count.Should().Be(expected, "every piece of marked content the three trees reach is reached in the document");

        foreach (var (content, element) in reached)
        {
            ParentTreeElement(edited, content).Should().Be(element, $"the parent tree names the element that holds MCID {content.Mcid} of {content.Holder}");
        }

        result.Report.Contains(PdfOperationCode.StructurePruned).Should().BeFalse("every page of the documents inserted is given");
        result.Report.Contains(PdfOperationCode.ConformanceClaimRemoved).Should().BeFalse("the pages inserted keep the PDF/UA-1 claim");
    }

    /// <summary>Each page's object number, with the page's index.</summary>
    private static Dictionary<PdfObjectId, int> PageNumbers(PdfDocument document)
    {
        var numbers = new Dictionary<PdfObjectId, int>();

        for (var index = 0; index < document.Pages.Count; index++)
        {
            numbers.Add(document.Pages[(PdfPageIndex)index].Id!.Value, index);
        }

        return numbers;
    }

    /// <summary>The <c>Part</c> element that declares <paramref name="language"/>: the one the document inserted with it.</summary>
    private static (PdfObjectId Id, PdfDictionary Element) PartOf(PdfDocument document, string language)
    {
        var found = new List<(PdfObjectId, PdfDictionary)>();
        var size = document.Trailer.GetInteger(PdfName.Size)!.Value;

        for (var number = 1; number < size; number++)
        {
            if (document.GetObject((int)number) is PdfDictionary element && element.GetName(PdfName.Get("S"))?.Value == "Part"
                && element.GetText(PdfName.Lang) == language)
            {
                found.Add((new PdfObjectId((int)number), element));
            }
        }

        return found.Should().ContainSingle($"one Part element declares {language}").Which;
    }

    /// <summary>
    /// The greatest page index the kid of <paramref name="part"/>'s parent just before it reaches, and the least the kid just
    /// after it reaches; -1 where no such kid is, or it reaches no page.
    /// </summary>
    private static (int Before, int After) Around((PdfObjectId Id, PdfDictionary Element) part, Dictionary<PdfObjectId, int> number)
    {
        var parent = part.Element.GetDictionary(PdfName.Get("P"))!;
        var kids = parent.GetArray(PdfName.Get("K"))!;
        var at = -1;

        for (var index = 0; index < kids.Count; index++)
        {
            at = kids[index] is PdfReference { Id: var id } && id == part.Id ? index : at;
        }

        at.Should().BeGreaterThanOrEqualTo(0, "the Part element's parent lists it");
        var before = at > 0 ? PagesOf(kids[at - 1], number) : [];
        var after = at + 1 < kids.Count ? PagesOf(kids[at + 1], number) : [];
        return (before.Count > 0 ? before.Max() : -1, after.Count > 0 ? after.Min() : -1);
    }

    /// <summary>The indexes of the pages whose content <paramref name="kid"/> and the elements under it hold.</summary>
    private static List<int> PagesOf(PdfObject kid, Dictionary<PdfObjectId, int> number)
    {
        var pages = new List<int>();
        var visited = new HashSet<PdfObjectId>();
        var pending = new Stack<PdfObject>();
        pending.Push(kid);

        while (pending.TryPop(out var value))
        {
            if (value is PdfReference reference && !visited.Add(reference.Id))
            {
                continue;
            }

            if (value.Resolve() is not PdfDictionary element)
            {
                continue;
            }

            if (element.GetRaw(PdfName.Get("Pg")) is PdfReference page && number.TryGetValue(page.Id, out var index))
            {
                pages.Add(index);
            }

            switch (element.GetRaw(PdfName.Get("K"))?.Resolve())
            {
                case PdfArray kids:
                    foreach (var item in kids)
                    {
                        pending.Push(item);
                    }

                    break;
                case PdfDictionary or PdfReference:
                    pending.Push(element.GetRaw(PdfName.Get("K"))!);
                    break;
            }
        }

        return pages;
    }
}
