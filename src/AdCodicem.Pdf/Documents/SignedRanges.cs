using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Tells a signature dictionary that signed bytes from a placeholder, each indirect range and integer read once by its
/// number: what <see cref="SignatureFinder.Find"/> counts, and what an assembly refuses or reports (M06).
/// </summary>
internal sealed class SignedRanges
{
    private static readonly PdfName ByteRange = PdfName.Get("ByteRange");

    private readonly Dictionary<PdfObjectId, bool> _ranges = [];
    private readonly Dictionary<PdfObjectId, bool> _integers = [];

    /// <summary>
    /// Whether <paramref name="signature"/> signed bytes: its <c>/ByteRange</c>, direct or indirect, is pairs of integers,
    /// two pairs or more (ISO 32000-1, 12.8.1, Table 252; ADR 60) — a placeholder a signing tool has not filled signs nothing.
    /// </summary>
    public bool IsSigned(PdfDictionary signature)
    {
        var range = signature.GetRaw(ByteRange);

        if (range is not PdfReference reference)
        {
            return IsPairsOfIntegers(range);
        }

        if (!_ranges.TryGetValue(reference.Id, out var pairs))
        {
            pairs = IsPairsOfIntegers(reference.Resolve());
            _ranges.Add(reference.Id, pairs);
        }

        return pairs;
    }

    /// <summary>
    /// Whether <paramref name="value"/> is a range of two pairs or more, each an offset and a length: an even count of
    /// four integers or more (ADR 60). A count the parser read bounds the elements read, each indirect one once.
    /// </summary>
    private bool IsPairsOfIntegers(PdfObject? value)
    {
        if (value is not PdfArray range || range.Count < 4 || range.Count % 2 != 0)
        {
            return false;
        }

        for (var i = 0; i < range.Count; i++)
        {
            if (!IsInteger(range[i]))
            {
                return false;
            }
        }

        return true;
    }

    private bool IsInteger(PdfObject element)
    {
        if (element is not PdfReference reference)
        {
            return element is PdfInteger;
        }

        if (!_integers.TryGetValue(reference.Id, out var integer))
        {
            integer = reference.Resolve() is PdfInteger;
            _integers.Add(reference.Id, integer);
        }

        return integer;
    }
}
