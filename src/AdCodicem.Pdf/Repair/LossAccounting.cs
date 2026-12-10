using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Validation;

namespace AdCodicem.Pdf.Repair;

/// <summary>
/// Gathers what a repair lost, or found already lost (ADR 62): what the reader reported it could not read, the findings
/// whose content is gone, and what the save gave up.
/// </summary>
internal static class LossAccounting
{
    public static List<PdfRepairLoss> Collect(
        PdfDocument document, PdfRepairPlan plan, IReadOnlyList<PdfRepairRemedy> applied, int nulled, PdfDiagnostics saved)
    {
        var losses = new List<PdfRepairLoss>();

        foreach (var report in document.Diagnostics)
        {
            var kind = report.Code switch
            {
                PdfDiagnosticCodes.StreamTruncated => PdfRepairLossKind.StreamData,
                PdfDiagnosticCodes.SyntaxTruncatedObject => PdfRepairLossKind.ObjectContent,
                PdfDiagnosticCodes.ObjectRedefined => PdfRepairLossKind.Definition,
                _ => (PdfRepairLossKind?)null,
            };

            if (kind is { } lost)
            {
                losses.Add(new PdfRepairLoss(lost, report.Message, report.Position < 0 ? null : report.Position));
            }
        }

        foreach (var exclusion in plan.LeftAlone)
        {
            if (exclusion.Reason == PdfRepairExclusionReason.NotRestorable)
            {
                var location = exclusion.Finding.Location;
                // The data a stream lost, or a chain of references that never reaches a value, which reads as null.
                var kind = exclusion.Finding.RuleId == PdfValidationRuleIds.StreamDataLost ? PdfRepairLossKind.StreamData : PdfRepairLossKind.Reference;
                losses.Add(new PdfRepairLoss(kind, exclusion.Finding.Message, location.Position, location.PageIndex));
            }
        }

        foreach (var remedy in applied)
        {
            if (remedy.Kind == PdfRepairRemedyKind.RewriteHeader && document.Reader.HeaderOffset > 0)
            {
                losses.Add(new PdfRepairLoss(PdfRepairLossKind.LeadingBytes, $"The {document.Reader.HeaderOffset} bytes before the header were dropped.", 0));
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
}
