using System.Collections.ObjectModel;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The merge of <c>/PageLabels</c> (M06, *Page labels*): the labels of the document written are rebuilt from the plan
/// (<see cref="AssemblySettings.PageLabels"/>), written as the fewest ranges that give them, with a range at page 0.
/// </summary>
/// <remarks>
/// Under <see cref="PdfPageLabelPlan.Keep"/> and <see cref="PdfPageLabelPlan.PerPart"/>, each page's label is given in
/// output order as the parts are analyzed, and compressed as it comes (<see cref="PageLabelBuilder"/>): memory follows the
/// ranges written, never the pages. A part's labels are read as an edit reads them, unweighed against its reader's guard:
/// the merge carries ranges, and makes no label's text. The tree is written once every page is, its nodes but the root as
/// objects of their own, the root in the catalog.
/// </remarks>
internal sealed class PageLabelsMerge(PdfPageLabelPlan plan, IReadOnlyList<string> prefixes) : CatalogMerge
{
    private readonly PageLabelBuilder _labels = new();
    private bool _labeled;

    /// <summary>
    /// The label of each page of a document the parts' pages land among one another in (<see cref="CatalogOutput.Interleaved"/>),
    /// by its place in it: the labels are added once all are known, in the document's order.
    /// </summary>
    private PageLabel[]? _placed;

    /// <inheritdoc />
    public override bool Owns(PdfName key) => key == PageLabelReader.PageLabels;

    /// <inheritdoc />
    /// <exception cref="ArgumentException">
    /// The plan gives ranges and one starts past the last page written: checked as the first part is, before a page is copied.
    /// </exception>
    public override void Analyze(in CatalogSource part, CatalogOutput output)
    {
        switch (plan)
        {
            case PdfKeptPageLabels:
                {
                    // Unweighed against the guard: the merge carries ranges, and makes no label's text.
                    var own = PageLabelReader.Read(part.Document, part.Document.Pages.Count, weigh: false);
                    var labeled = own.Ranges.Count > 0;
                    _labeled |= labeled;

                    if (output.Interleaved)
                    {
                        _placed ??= new PageLabel[output.Tree.Count];

                        for (var i = 0; i < part.Pages.Length; i++)
                        {
                            var at = output.Tree.Position(part.FirstPage + i);
                            _placed[at] = labeled ? own.LabelAt(part.Pages[i]) : new PageLabel(PdfPageLabelStyle.Decimal, string.Empty, at + 1L);
                        }

                        break;
                    }

                    foreach (var page in part.Pages)
                    {
                        _labels.Add(labeled ? own.LabelAt(page) : new PageLabel(PdfPageLabelStyle.Decimal, string.Empty, _labels.Count + 1L));
                    }

                    break;
                }

            case PdfPerPartPageLabels:
                {
                    var prefix = part.Index < prefixes.Count ? prefixes[part.Index] : string.Empty;
                    _labeled = true;

                    if (output.Interleaved)
                    {
                        _placed ??= new PageLabel[output.Tree.Count];
                    }

                    for (var page = 0; page < part.Pages.Length; page++)
                    {
                        var label = new PageLabel(PdfPageLabelStyle.Decimal, prefix, page + 1L);

                        if (_placed is not null)
                        {
                            _placed[output.Tree.Position(part.FirstPage + page)] = label;
                        }
                        else
                        {
                            _labels.Add(label);
                        }
                    }

                    break;
                }

            case PdfExplicitPageLabels { Labels.Ranges: [.., var last] } when part.Index == 0 && (int)last.StartIndex >= output.Tree.Count:
                throw new ArgumentException(
                    $"The page-label plan gives a range at page {last.StartIndex}, past the last page written, page {output.Tree.Count - 1}.");

            case PdfExplicitPageLabels or PdfContinuousPageLabels:
                break;
        }
    }

    /// <inheritdoc />
    public override void Write(CatalogOutput output)
    {
        if (_labeled && _placed is { } placed)
        {
            foreach (var label in placed)
            {
                _labels.Add(label);
            }
        }

        IReadOnlyList<PdfPageLabelRange> ranges = plan switch
        {
            PdfKeptPageLabels => _labeled ? _labels.ToLabels().Ranges : [],
            PdfPerPartPageLabels => _labels.ToLabels().Ranges,
            PdfContinuousPageLabels => [new PdfPageLabelRange((PdfPageIndex)0, PdfPageLabelStyle.Decimal)],
            PdfExplicitPageLabels { Labels: var labels } => Explicit(labels.Ranges),
        };

        if (ranges.Count > 0)
        {
            output.Catalog.Set(PageLabelReader.PageLabels, PageLabelBuilder.Tree(ranges, new Sink(output)));
        }
    }

    /// <summary>The ranges a plan gives, a range with no label put first where they start past page 0.</summary>
    private static PdfPageLabelRange[] Explicit(ReadOnlyCollection<PdfPageLabelRange> ranges) =>
        ranges.Count == 0 || ranges[0].StartIndex == (PdfPageIndex)0
            ? [.. ranges]
            : [new PdfPageLabelRange((PdfPageIndex)0, PdfPageLabelStyle.None), .. ranges];

    /// <summary>Writes each node of the tree but the root as an object of the output, as it is built: a node's kids before it.</summary>
    private sealed class Sink(CatalogOutput output) : NumberTree.ISink
    {
        public PdfReference Add(PdfObject value)
        {
            var id = output.Writer.Reserve();
            output.Writer.WriteObject(id, value, BalancedPageTree.OwnNumbers.Instance, output.ObjectStreams);
            return new PdfReference(id);
        }
    }
}
