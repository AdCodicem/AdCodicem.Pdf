using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.Filters;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleId.StreamDecodeParmsMismatch"/>: the <c>/DecodeParms</c> of every stream reachable from the
/// trailer matches its <c>/Filter</c> (ISO 32000-1, 7.3.8.2, Table 5).
/// </summary>
/// <remarks>
/// <para>
/// A <c>/DecodeParms</c> given without a <c>/Filter</c>; an array whose length is not the number of filters — one for a
/// single name —; a dictionary for several filters, which Table 5 asks to be given an array; a value, or an element, that
/// is neither a dictionary nor null; or a parameter whose value its filter does not allow, which decoding replaced as
/// other readers do (<see cref="PdfDiagnosticCode.FilterParametersInvalid"/>). The reader reads the stream all the same,
/// as it was evidently meant, or with the value other readers take: a warning (ADR 45). One finding per stream, naming its
/// first fault, at its object and where its data starts. The rule reads the entries and the filters' parameters, never the
/// data.
/// </para>
/// <para>
/// A filter named by the abbreviation an inline image may use is read as the filter it names, by every reader, and judged
/// by no rule here. An image filter's own parameters — DCT's <c>/ColorTransform</c>, CCITT's <c>/K</c> — are the image's
/// decoder's to read, and are not judged.
/// </para>
/// </remarks>
internal sealed class StreamDecodeParmsMismatchRule : IValidationRule
{
    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.StreamDecodeParmsMismatch;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Warning;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        var reader = context.Document.Reader;

        foreach (var id in context.Graph.Streams)
        {
            if (reader.GetObject(id) is not PdfStream stream)
            {
                continue;
            }

            var fault = Shape(stream.Dictionary) ?? Parameters(stream, reader.FilterChainBound);

            if (fault is not null && context.HasRoomFor(this))
            {
                context.Report(
                    this,
                    PdfValidationLocation.OfObject(id, stream.Data.Position >= 0 ? stream.Data.Position : null),
                    string.Create(CultureInfo.InvariantCulture, $"The stream in object {id.Number} {id.Generation}: {fault}"),
                    "Give /DecodeParms one parameter dictionary, or null, for each filter /Filter names.");
            }
        }
    }

    /// <summary>Says what is wrong with how <c>/DecodeParms</c> is shaped against <c>/Filter</c>, or null when nothing is.</summary>
    private static string? Shape(PdfDictionary dictionary)
    {
        var parameters = dictionary.Get(PdfName.DecodeParms);

        if (parameters is null or PdfNull)
        {
            return null;
        }

        var filter = dictionary.Get(PdfName.Filter);
        var filters = filter switch
        {
            PdfName => 1,
            PdfArray array => array.Count,
            _ => 0,
        };

        if (filter is null or PdfNull || (filters == 0 && filter is PdfArray))
        {
            return "its /DecodeParms is given without a filter to apply it to.";
        }

        // A /Filter neither a name nor an array is decoding's to report: no number of filters to weigh the parameters by.
        if (filter is not (PdfName or PdfArray))
        {
            return null;
        }

        switch (parameters)
        {
            case PdfDictionary when filters > 1:
                return string.Create(
                    CultureInfo.InvariantCulture,
                    $"its /DecodeParms is one dictionary for the {filters} filters /Filter names, where an array of one entry a filter is asked for.");

            case PdfDictionary:
                return null;

            case PdfArray array when array.Count != filters:
                return string.Create(
                    CultureInfo.InvariantCulture,
                    $"its /DecodeParms holds {CountText.Of(array.Count, "entry", "entries")}, for {CountText.Of(filters, "filter", "filters")}.");

            case PdfArray array:
                for (var index = 0; index < array.Count; index++)
                {
                    if (array.Resolved(index) is not (PdfDictionary or PdfNull))
                    {
                        return string.Create(
                            CultureInfo.InvariantCulture,
                            $"element {index} of its /DecodeParms is {RuleText.Kind(array.Resolved(index))}, neither a dictionary nor null.");
                    }
                }

                return null;

            default:
                return $"its /DecodeParms is {RuleText.Kind(parameters)}, neither a dictionary nor an array.";
        }
    }

    /// <summary>
    /// Says which parameter value decoding replaced, as the filter chain reads it, or null when it replaced none: the first of
    /// the chain's <see cref="PdfDiagnosticCode.FilterParametersInvalid"/> reports.
    /// </summary>
    private static string? Parameters(PdfStream stream, int maxFilters)
    {
        var chain = FilterChain.Resolve(stream.Dictionary, maxFilters);
        var reports = new PdfDiagnostics();
        chain.Report(reports, stream.Data);

        foreach (var report in reports)
        {
            if (report.Code == PdfDiagnosticCode.FilterParametersInvalid)
            {
                return $"its filters' parameters do not read as the file wrote them: {report.Message}";
            }
        }

        return null;
    }
}
