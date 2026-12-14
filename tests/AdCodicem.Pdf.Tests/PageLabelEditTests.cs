using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// M06's fifth slice: an edit that moves pages keeps each page's label with it, the fewest ranges written back with a key 0,
/// and the labels compress into the fewest ranges that give them, for every sequence of labels and of edits.
/// </summary>
public class PageLabelEditTests
{
    private const string Catalog = "<< /Type /Catalog /Pages 2 0 R /PageLabels 4 0 R >>";

    /// <summary>Eight pages: i to iii, then 1 to 4, then a cover.</summary>
    private const string Tree = "<< /Nums [0 << /S /r >> 3 << /S /D >> 7 << /P (Cover) >>] >>";

    public static TheoryData<PdfSaveMode> Modes => [PdfSaveMode.FullRewrite, PdfSaveMode.Incremental];

    [Theory]
    [MemberData(nameof(Modes))]
    public void Removed_pages_take_their_labels_and_the_others_keep_theirs(PdfSaveMode mode)
    {
        using var document = PageLabelTests.Open(8, Catalog, Tree);

        document.Pages.RemoveAt((PdfPageIndex)1, (PdfPageIndex)4);

        var expected = new[] { "i", "iii", "1", "3", "4", "Cover" };
        PageLabelTests.Labels(document.Pages.Labels, 6).Should().Equal(expected);
        Ranges(document).Should().Equal("0 r 1", "1 r 3", "2 D 1", "3 D 3", "5 none Cover");

        using var saved = Reopen(document, mode);
        PageLabelTests.Labels(saved.Pages.Labels, 6).Should().Equal(expected);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_page_moved_takes_its_label_along(PdfSaveMode mode)
    {
        using var document = PageLabelTests.Open(8, Catalog, Tree);

        document.Pages.Move((PdfPageIndex)7, (PdfPageIndex)0);
        document.Pages.Move((PdfPageIndex)1, (PdfPageIndex)4);

        var expected = new[] { "Cover", "ii", "iii", "1", "i", "2", "3", "4" };
        PageLabelTests.Labels(document.Pages.Labels, 8).Should().Equal(expected);

        using var saved = Reopen(document, mode);
        PageLabelTests.Labels(saved.Pages.Labels, 8).Should().Equal(expected);
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_page_inserted_continues_the_label_before_it_or_has_none_first(PdfSaveMode mode)
    {
        using var document = PageLabelTests.Open(8, Catalog, Tree);

        document.Pages.InsertBlank((PdfPageIndex)3, PdfRectangle.Letter);
        document.Pages.AddBlank(PdfRectangle.Letter);
        document.Pages.InsertBlank((PdfPageIndex)0, PdfRectangle.Letter);

        var expected = new[] { "", "i", "ii", "iii", "iv", "1", "2", "3", "4", "Cover", "Cover" };
        PageLabelTests.Labels(document.Pages.Labels, 11).Should().Equal(expected);
        Ranges(document)[0].Should().Be("0 none", "the empty label of the page inserted first is a range at key 0");

        using var saved = Reopen(document, mode);
        PageLabelTests.Labels(saved.Pages.Labels, 11).Should().Equal(expected);
    }

    [Fact]
    public void A_rotation_leaves_the_labels_alone()
    {
        using var document = PageLabelTests.Open(8, Catalog, Tree);
        var before = document.Pages.Labels;

        document.Pages.Rotate((PdfPageIndex)0, PdfPageRotation.Clockwise90);

        document.Pages.Labels.Ranges.Should().Equal(before.Ranges);
        ((PdfDictionary)document.GetObject(1)).GetRaw(PdfName.Get("PageLabels")).Should().BeOfType<PdfReference>("the catalog was not touched");
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_document_without_labels_keeps_none(PdfSaveMode mode)
    {
        using var document = PageLabelTests.Open(4, "<< /Type /Catalog /Pages 2 0 R >>");

        document.Pages.RemoveAt((PdfPageIndex)0);
        document.Pages.Move((PdfPageIndex)0, (PdfPageIndex)2);
        document.Pages.InsertBlank((PdfPageIndex)1, PdfRectangle.Letter);

        using var saved = Reopen(document, mode);
        saved.Catalog!.ContainsKey(PdfName.Get("PageLabels")).Should().BeFalse();
        PageLabelTests.Labels(saved.Pages.Labels, 4).Should().Equal("1", "2", "3", "4");
    }

    [Fact]
    public void A_tree_that_gives_no_page_a_label_is_left_as_it_is()
    {
        using var document = PageLabelTests.Open(3, Catalog, "<< /Nums [7 << /S /D >>] >>");

        document.Pages.RemoveAt((PdfPageIndex)0);

        ((PdfDictionary)document.GetObject(1)).GetRaw(PdfName.Get("PageLabels")).Should().BeOfType<PdfReference>();
    }

    [Theory]
    [MemberData(nameof(Modes))]
    public void A_reorder_that_runs_numbers_down_costs_a_range_a_page_in_a_balanced_tree(PdfSaveMode mode)
    {
        const int pages = 100;
        using var document = PageLabelTests.Open(pages, Catalog, "<< /Nums [0 << /S /D >>] >>");

        // The last page moved first, a hundred times: the order runs backward.
        for (var turn = 1; turn < pages; turn++)
        {
            document.Pages.Move((PdfPageIndex)(pages - 1), (PdfPageIndex)(turn - 1));
        }

        var expected = Enumerable.Range(1, pages).Reverse().Select(n => n.ToString(CultureInfo.InvariantCulture)).ToArray();
        PageLabelTests.Labels(document.Pages.Labels, pages).Should().Equal(expected);
        document.Pages.Labels.Ranges.Should().HaveCount(pages, "no number follows the one before it");

        var root = (PdfDictionary)((PdfDictionary)document.GetObject(1)).GetRaw(PdfName.Get("PageLabels"))!;
        root.ContainsKey(PdfName.Get("Nums")).Should().BeFalse();
        root.GetArray(PdfName.Kids)!.Count.Should().Be(2, "a hundred ranges make two leaves of at most 64");
        Added(document).Should().Be(2, "each edit's tree took the numbers the one before it held");

        using var saved = Reopen(document, mode);
        PageLabelTests.Labels(saved.Pages.Labels, pages).Should().Equal(expected);
        // The pages this test builds carry no resources; the validator finds nothing else, the label tree's nodes included.
        new PdfValidator().Validate(saved, cancellationToken: TestContext.Current.CancellationToken).Findings
            .Should().OnlyContain(finding => finding.RuleId.Value == "page-tree.resources-missing");
    }

    [Fact]
    public void A_tree_that_shrinks_removes_the_nodes_an_earlier_edit_added()
    {
        const int pages = 70;
        using var document = PageLabelTests.Open(pages, Catalog, "<< /Nums [0 << /S /D >>] >>");

        for (var turn = 1; turn < pages; turn++)
        {
            document.Pages.Move((PdfPageIndex)(pages - 1), (PdfPageIndex)(turn - 1));
        }

        Added(document).Should().Be(2);

        // Every page but the first five removed: five ranges fit in the root.
        document.Pages.RemoveAt([.. Enumerable.Range(5, pages - 5).Select(index => (PdfPageIndex)index)]);

        Added(document).Should().Be(0);
        PageLabelTests.Labels(document.Pages.Labels, 5).Should().Equal("70", "69", "68", "67", "66");
    }

    [Fact]
    public void Labels_compress_into_the_fewest_ranges_that_give_them()
    {
        var styles = Gen.Elements(PdfPageLabelStyle.None, PdfPageLabelStyle.Decimal, PdfPageLabelStyle.LowerRoman, PdfPageLabelStyle.UpperLetters);
        var label =
            from style in styles
            from prefix in Gen.Elements(string.Empty, "A-", "B-")
            from number in Gen.Elements(1L, 2L, 3L, 4L, long.MaxValue - 1, long.MaxValue)
            select style == PdfPageLabelStyle.None ? new PageLabel(style, prefix, 1) : new PageLabel(style, prefix, number);

        // A label more often continues the one before it, so that runs form.
        var sequence =
            from count in Gen.Choose(1, 40)
            from labels in Gen.ArrayOf(label, count)
            from continues in Gen.ArrayOf(Gen.Elements(true, true, false), count)
            select Runs(labels, continues);

        Check.One(Settings, Prop.ForAll(sequence.ToArbitrary(), labels =>
        {
            var builder = new PageLabelBuilder();

            foreach (var each in labels)
            {
                builder.Add(each);
            }

            var compressed = builder.ToLabels();
            var ranges = compressed.Ranges;

            for (var index = 0; index < labels.Length; index++)
            {
                if (compressed.LabelAt(index) != labels[index])
                {
                    return false;
                }
            }

            // Fewest: no range's first page continues the page before it.
            for (var at = 1; at < ranges.Count; at++)
            {
                if (labels[(int)ranges[at].StartIndex].Continues(labels[(int)ranges[at].StartIndex - 1]))
                {
                    return false;
                }
            }

            return ranges[0].StartIndex == (PdfPageIndex)0;
        }));
    }

    [Fact]
    public void Every_sequence_of_edits_keeps_each_page_s_label_with_it()
    {
        var range =
            from style in Gen.Elements(PdfPageLabelStyle.None, PdfPageLabelStyle.Decimal, PdfPageLabelStyle.UpperRoman, PdfPageLabelStyle.LowerLetters)
            from prefix in Gen.Elements(string.Empty, "A-", "Annexe ")
            from first in Gen.Choose(1, 30)
            select (style, prefix, first);
        var edit =
            from kind in Gen.Choose(0, 2)
            from a in Gen.Choose(0, 1000)
            from b in Gen.Choose(0, 1000)
            select (kind, a, b);
        var scenario =
            from pages in Gen.Choose(1, 30)
            from starts in Gen.SubListOf(Enumerable.Range(1, 29).ToArray())
            from ranges in Gen.ArrayOf(range, starts.Count + 1)
            from edits in Gen.ArrayOf(edit, 6)
            select (pages, starts: (int[])[0, .. starts.Where(start => start < pages).Order()], ranges, edits);

        Check.One(Settings, Prop.ForAll(scenario.ToArbitrary(), test =>
        {
            var tree = new StringBuilder("<< /Nums [");

            for (var at = 0; at < test.starts.Length; at++)
            {
                var (style, prefix, first) = test.ranges[at];
                tree.Append(test.starts[at]).Append(" << ");
                tree.Append(style switch
                {
                    PdfPageLabelStyle.Decimal => "/S /D ",
                    PdfPageLabelStyle.UpperRoman => "/S /R ",
                    PdfPageLabelStyle.LowerLetters => "/S /a ",
                    _ => string.Empty,
                });
                tree.Append(prefix.Length > 0 ? $"/P ({prefix}) " : string.Empty).Append("/St ").Append(first).Append(" >> ");
            }

            using var document = PageLabelTests.Open(test.pages, Catalog, tree.Append("] >>").ToString());

            // The model: each page's label from the range it falls in, as the tree above writes it.
            var model = new List<PageLabel>(test.pages);

            for (var page = 0; page < test.pages; page++)
            {
                var at = test.starts.Length - 1;

                while (test.starts[at] > page)
                {
                    at--;
                }

                var (style, prefix, first) = test.ranges[at];
                model.Add(new PageLabel(style, prefix, first).After(page - test.starts[at]));
            }

            foreach (var (kind, a, b) in test.edits)
            {
                var count = model.Count;

                if (kind == 0 && count > 1)
                {
                    document.Pages.RemoveAt((PdfPageIndex)(a % count));
                    model.RemoveAt(a % count);
                }
                else if (kind == 1)
                {
                    var (from, to) = (a % count, b % count);
                    document.Pages.Move((PdfPageIndex)from, (PdfPageIndex)to);
                    var moved = model[from];
                    model.RemoveAt(from);
                    model.Insert(to, moved);
                }
                else
                {
                    var at = a % (count + 1);
                    document.Pages.InsertBlank((PdfPageIndex)at, PdfRectangle.Letter);
                    model.Insert(at, at == 0 ? PageLabel.Empty : model[at - 1].After(1));
                }

                if (!PageLabelTests.Labels(document.Pages.Labels, model.Count).SequenceEqual(Format(model)))
                {
                    return false;
                }
            }

            using var saved = Reopen(document, PdfSaveMode.Incremental);
            return PageLabelTests.Labels(saved.Pages.Labels, model.Count).SequenceEqual(Format(model));
        }));

        static IEnumerable<string> Format(List<PageLabel> model) =>
            model.Select(label => PdfPageLabels.Format(label, PdfReaderLimits.Default.MaxPageLabelLength));
    }

    private static Config Settings =>
        Config.QuickThrowOnFailure.WithMaxTest(100).WithReplay(0x5EED_0884UL, 0x9E37_79B9_7F4A_7C15UL).WithQuietOnSuccess(true);

    private static PageLabel[] Runs(PageLabel[] labels, bool[] continues)
    {
        for (var at = 1; at < labels.Length; at++)
        {
            if (continues[at])
            {
                labels[at] = labels[at - 1].After(1);
            }
        }

        return labels;
    }

    /// <summary>Counts the objects the change set added: the label tree's nodes, where no page was added.</summary>
    private static int Added(PdfDocument document)
    {
        var count = 0;

        for (var number = 1; number <= document.Changes!.HighestNumber; number++)
        {
            if (document.Changes.TryGet(number, out var change) && change.Kind == PdfChangeKind.Added)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Each range as its start, its style, its first number where it has a style, and its prefix where it has one.</summary>
    private static string[] Ranges(PdfDocument document) =>
    [
        .. document.Pages.Labels.Ranges.Select(range =>
        {
            var code = range.Style switch
            {
                PdfPageLabelStyle.LowerRoman => "r",
                PdfPageLabelStyle.Decimal => "D",
                PdfPageLabelStyle.None => "none",
                _ => "?",
            };
            var number = range.Style == PdfPageLabelStyle.None ? string.Empty : " " + range.FirstNumber.ToString(CultureInfo.InvariantCulture);
            var prefix = range.Prefix.Length > 0 ? " " + range.Prefix : string.Empty;
            return string.Create(CultureInfo.InvariantCulture, $"{(int)range.StartIndex} {code}{number}{prefix}");
        }),
    ];

    private static PdfDocument Reopen(PdfDocument document, PdfSaveMode mode)
    {
        using var output = new MemoryStream();
        _ = document.Save(output, new PdfSaveOptions { Mode = mode }, cancellationToken: TestContext.Current.CancellationToken);
        return new PdfReader().Open(output.ToArray(), cancellationToken: TestContext.Current.CancellationToken);
    }
}
