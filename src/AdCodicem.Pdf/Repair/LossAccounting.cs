using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.XRef;
using AdCodicem.Pdf.Objects;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Repair;

/// <summary>
/// Gathers what a repair lost, or found already lost (ADR 62): what the reader reported it could not read, the findings
/// whose content is gone, and what the save gave up. A loss that touches a page's content — a content stream cut short or
/// that does not decode, a reference to nothing the page draws with — names the page, so that no page is written blank in
/// silence.
/// </summary>
/// <remarks>
/// Read from the document as the file holds it, the repair's edits taken back: a page is numbered as the analysis numbered
/// it, in the order its tree lists it, as a finding's <see cref="PdfValidationLocation.PageIndex"/> is.
/// </remarks>
internal static class LossAccounting
{
    public static List<PdfRepairLoss> Collect(
        PdfDocument document, PdfRepairPlan plan, IReadOnlyList<PdfRepairRemedy> applied, int nulled, PdfDiagnostics saved)
    {
        var losses = new List<PdfRepairLoss>();
        PageContents? contents = null;

        // The reports the reading made so far: placing a loss on its page reads the page tree, which may add its own.
        var read = document.Diagnostics;

        for (int i = 0, count = read.Count; i < count; i++)
        {
            var report = read[i];
            var kind = report.Code switch
            {
                PdfDiagnosticCodes.StreamTruncated => PdfRepairLossKind.StreamData,
                PdfDiagnosticCodes.SyntaxTruncatedObject => PdfRepairLossKind.ObjectContent,
                PdfDiagnosticCodes.ObjectRedefined => PdfRepairLossKind.Definition,
                _ => (PdfRepairLossKind?)null,
            };

            if (kind is { } lost)
            {
                var position = report.Position < 0 ? (long?)null : report.Position;
                var page = position is { } at ? (contents ??= PageContents.Of(document)).PageAt(at) : null;
                losses.Add(new PdfRepairLoss(lost, report.Message, position, page));
            }
        }

        foreach (var exclusion in plan.LeftAlone)
        {
            if (exclusion.Reason == PdfRepairExclusionReason.NotRestorable)
            {
                var location = exclusion.Finding.Location;
                // The data a stream lost, or a chain of references that never reaches a value, which reads as null.
                var kind = exclusion.Finding.RuleId == PdfValidationRuleIds.StreamDataLost ? PdfRepairLossKind.StreamData : PdfRepairLossKind.Reference;
                var page = location.PageIndex ?? (location.Object is { } id ? (contents ??= PageContents.Of(document)).PageOf(id.Number) : null);
                losses.Add(new PdfRepairLoss(kind, exclusion.Finding.Message, location.Position, page));
            }
        }

        // A reference to nothing written null on a page — its content, a font, an image it draws with —: what it named is not
        // on the page, which is said once a page.
        HashSet<int>? pages = null;

        foreach (var remedy in applied)
        {
            if (remedy.Kind == PdfRepairRemedyKind.NullReference && remedy.Finding.Location.PageIndex is { } page && (pages ??= new(SeededComparer.Instance)).Add(page))
            {
                losses.Add(new PdfRepairLoss(
                    PdfRepairLossKind.Reference,
                    string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Page {page + 1} named an object the file lacks or could not read — its content, or a resource it draws with —: the reference was written null, and what it named is not on the page."),
                    null,
                    page));
            }
        }

        foreach (var remedy in applied)
        {
            if (remedy.Kind == PdfRepairRemedyKind.RewriteHeader && document.Reader.HeaderOffset > 0)
            {
                losses.Add(new PdfRepairLoss(PdfRepairLossKind.LeadingBytes, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"The {document.Reader.HeaderOffset} bytes before the header were dropped."), 0));
                break;
            }
        }

        if (nulled > 0)
        {
            losses.Add(new PdfRepairLoss(
                PdfRepairLossKind.Reference,
                string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{nulled} {(nulled == 1 ? "reference" : "references")} to an object the file lacks or could not read, left out of the dictionaries that held them and written null in arrays.")));
        }

        foreach (var report in saved)
        {
            var kind = report.Code switch
            {
                PdfDiagnosticCodes.WriteDanglingReference => PdfRepairLossKind.Reference,
                PdfDiagnosticCodes.WriteUnreferencedDropped => PdfRepairLossKind.UnreferencedObjects,
                _ => (PdfRepairLossKind?)null,
            };

            if (kind is { } lost)
            {
                losses.Add(new PdfRepairLoss(lost, report.Message, report.Position < 0 ? null : report.Position));
            }
        }

        return losses;
    }

    /// <summary>
    /// The pages whose content each object is, and where each object the file writes starts: built at the first loss that
    /// may touch a page, once a repair.
    /// </summary>
    private sealed class PageContents
    {
        private readonly Dictionary<int, int> _pages;
        private readonly long[] _starts;
        private readonly int[] _numbers;

        private PageContents(Dictionary<int, int> pages, long[] starts, int[] numbers)
        {
            _pages = pages;
            _starts = starts;
            _numbers = numbers;
        }

        /// <summary>
        /// Reads which page each content stream belongs to — the first page that draws it, whatever order the pages are met
        /// in — through the page tree's walk, bounded as a validation's is, and where each object the index places in the file
        /// starts.
        /// </summary>
        public static PageContents Of(PdfDocument document)
        {
            var pages = new Dictionary<int, int>(SeededComparer.Instance);
            var index = document.Reader.Index;

            foreach (var (number, page) in PageTreeWalk.Run(document).PageIndexes)
            {
                if (!index.TryGet(number, out var entry) || entry.Kind == XRefEntryKind.Free ||
                    document.GetObject(new PdfObjectId(number, entry.Kind == XRefEntryKind.Regular ? entry.Generation : 0)) is not PdfDictionary dictionary)
                {
                    continue;
                }

                var contents = dictionary.GetRaw(PdfName.Contents);

                if (contents is PdfReference reference)
                {
                    Draws(pages, reference.Id.Number, page);
                    contents = document.GetObject(reference.Id);
                }

                if (contents is PdfArray array)
                {
                    foreach (var item in array)
                    {
                        if (item is PdfReference part)
                        {
                            Draws(pages, part.Id.Number, page);
                        }
                    }
                }
            }

            var starts = new List<long>();
            var numbers = new List<int>();

            foreach (var (number, entry) in index)
            {
                if (entry.Kind == XRefEntryKind.Regular)
                {
                    starts.Add(entry.Offset + document.Reader.HeaderOffset);
                    numbers.Add(number);
                }
            }

            var startArray = starts.ToArray();
            var numberArray = numbers.ToArray();
            Array.Sort(startArray, numberArray);
            return new PageContents(pages, startArray, numberArray);
        }

        /// <summary>Gives the index of the page whose content object <paramref name="number"/> is, or null.</summary>
        public int? PageOf(int number) => _pages.TryGetValue(number, out var page) ? page : null;

        /// <summary>
        /// Gives the index of the page whose content holds <paramref name="position"/>: the object the file writes last before
        /// it, when that is a page's content; null otherwise.
        /// </summary>
        public int? PageAt(long position)
        {
            var found = Array.BinarySearch(_starts, position);

            // Not found, the complement of the next start's index: the object before it holds the position.
            var at = found >= 0 ? found : ~found - 1;
            return at >= 0 ? PageOf(_numbers[at]) : null;
        }

        private static void Draws(Dictionary<int, int> pages, int number, int page)
        {
            if (!pages.TryGetValue(number, out var drawn) || page < drawn)
            {
                pages[number] = page;
            }
        }
    }
}
