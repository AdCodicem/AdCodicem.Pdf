using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Objects;

/// <summary>How two definitions of one object compare (<see cref="PdfObjectComparer"/>).</summary>
internal enum PdfObjectComparison : byte
{
    /// <summary>The same value: direct content equal in depth, references to the same identifiers, streams byte for byte.</summary>
    Identical,

    /// <summary>
    /// Streams whose dictionaries are equal but for <c>/Length</c> and whose encoded bytes differ, but which decode, under the
    /// document's limits and with nothing to report, to the same bytes: recompressed, as Acrobat re-saves what it re-saves.
    /// </summary>
    RewrittenUnchanged,

    /// <summary>Anything else.</summary>
    Different,
}

/// <summary>
/// Compares two definitions of one object, read from two revisions of a document (M04 slice 4): direct content in depth,
/// references by identifier, streams by dictionary and encoded bytes, and, only where those bytes differ under the same
/// filters, by their decoded bytes.
/// </summary>
/// <remarks>
/// M03's graph comparer stays a test oracle, independent of what it checks: this one is the library's. The walk is
/// iterative, a stack of pairs: what it holds is bounded by the objects' own nesting, which the reader bounds by
/// <see cref="Documents.PdfReaderLimits.MaxNestingDepth"/>, and their entries. A dictionary entry whose value is null is one
/// that does not exist (ISO 32000-2, 7.3.7). Numbers compare by type and value: an integer and a real are different.
/// </remarks>
internal static class PdfObjectComparer
{
    private static readonly PdfName LengthKey = PdfName.Get("Length");
    private static readonly PdfName[] DecodingKeys = [PdfName.Filter, PdfName.Get("DecodeParms")];

    /// <summary>Compares <paramref name="older"/> with <paramref name="newer"/>.</summary>
    /// <exception cref="PdfLimitExceededException">
    /// Reading or decoding a stream's data reached one of its document's guards, and the document was opened to throw on one.
    /// </exception>
    /// <param name="older">The older definition.</param>
    /// <param name="newer">The newer definition.</param>
    /// <param name="limits">Where a guard a stream's decoding reaches is reported, under its own code; null for nowhere.</param>
    /// <param name="budget">
    /// What a validation's content rules may still decode, weighed before two streams are decoded and spent by what they
    /// read and decode; its kept verdict serves the same two streams again. Null outside a validation.
    /// </param>
    public static PdfObjectComparison Compare(PdfObject older, PdfObject newer, PdfDiagnostics? limits = null, IO.ContentBudget? budget = null)
    {
        if (older is PdfStream olderStream && newer is PdfStream newerStream)
        {
            return CompareStreams(olderStream, newerStream, limits, budget);
        }

        return DirectEqual(older, newer, skipLength: false) ? PdfObjectComparison.Identical : PdfObjectComparison.Different;
    }

    private static PdfObjectComparison CompareStreams(PdfStream older, PdfStream newer, PdfDiagnostics? limits, IO.ContentBudget? budget)
    {
        if (!DirectEqual(older.Dictionary, newer.Dictionary, skipLength: true))
        {
            return PdfObjectComparison.Different;
        }

        var olderRaw = older.GetRawBytes();
        var newerRaw = newer.GetRawBytes();

        // Data a guard cut — which reading it tells — is known in part: the bytes past the cut may differ, so the two are not
        // vouched the same.
        if (older.Data.CutByGuard || newer.Data.CutByGuard)
        {
            return PdfObjectComparison.Different;
        }

        if (olderRaw.Span.SequenceEqual(newerRaw.Span))
        {
            return PdfObjectComparison.Identical;
        }

        // Same filters, other bytes: equal decoded data is the same content recompressed. A decoding that reports anything —
        // a fault, a guard's cut — cannot vouch for what it decoded. Within a validation, two streams another classification
        // compared take its verdict, and none is decoded once the content rules' bound is spent: the comparison is then
        // refused, and the classification that asked is not judged (#740). A verdict is kept by where the two data lie and
        // how much of them each view read, and only where neither data hides its end and neither /Filter nor /DecodeParms
        // refers to anything: a filter written apart may read otherwise in another revision's view, the same bytes then
        // meaning other data.
        var keyed = budget is not null && !older.Data.EndHidden && !newer.Data.EndHidden
            && !DecodingRefersToAnything(older.Dictionary) && !DecodingRefersToAnything(newer.Dictionary);

        if (budget is not null)
        {
            if (keyed && budget.TryGetVerdict(older.Data.Position, olderRaw.Length, newer.Data.Position, newerRaw.Length, out var kept))
            {
                return kept;
            }

            if (budget.IsSpent)
            {
                budget.Refused = true;
                return PdfObjectComparison.Different;
            }
        }

        var reports = new PdfDiagnostics();
        var olderData = older.Decode(reports);
        var newerData = newer.Decode(reports);
        budget?.Spend((long)olderRaw.Length + newerRaw.Length + olderData.Length + newerData.Length);

        if (limits is not null)
        {
            foreach (var report in reports)
            {
                if (report.Code.StartsWith("limit.", StringComparison.Ordinal))
                {
                    limits.Add(report.Severity, report.Code, report.Message, report.Position);
                }
            }
        }

        var verdict = reports.Count == 0 && olderData.Span.SequenceEqual(newerData.Span) ? PdfObjectComparison.RewrittenUnchanged : PdfObjectComparison.Different;
        if (keyed)
        {
            budget!.KeepVerdict(older.Data.Position, olderRaw.Length, newer.Data.Position, newerRaw.Length, verdict);
        }

        return verdict;
    }

    /// <summary>
    /// Tells whether a stream's <c>/Filter</c> or <c>/DecodeParms</c> holds a reference at any depth of its direct values,
    /// which the parser nests no deeper than <see cref="Documents.PdfReaderLimits.MaxNestingDepth"/>.
    /// </summary>
    private static bool DecodingRefersToAnything(PdfDictionary dictionary)
    {
        var pending = new Stack<PdfObject>();

        foreach (var key in DecodingKeys)
        {
            if (dictionary.GetRaw(key) is { } value)
            {
                pending.Push(value);
            }
        }

        while (pending.TryPop(out var value))
        {
            switch (value)
            {
                case PdfReference:
                    return true;
                case PdfDictionary entries:
                    foreach (var (_, entry) in entries)
                    {
                        pending.Push(entry);
                    }

                    break;
                case PdfArray items:
                    foreach (var item in items)
                    {
                        pending.Push(item);
                    }

                    break;
            }
        }

        return false;
    }

    /// <summary>
    /// Tells whether two values are equal in depth, references by identifier; a stream nested inside a container — which no
    /// file can hold — is equal to another only as the same instance.
    /// </summary>
    /// <param name="older">The first value.</param>
    /// <param name="newer">The second value.</param>
    /// <param name="skipLength">Whether the outermost dictionary's <c>/Length</c> is left out: a stream's, which its data gives.</param>
    private static bool DirectEqual(PdfObject older, PdfObject newer, bool skipLength)
    {
        var pending = new Stack<(PdfObject Older, PdfObject Newer, bool SkipLength)>();
        pending.Push((older, newer, skipLength));

        while (pending.Count > 0)
        {
            var (a, b, skip) = pending.Pop();

            switch (a)
            {
                case PdfDictionary first when b is PdfDictionary second:
                    if (!PushEntries(first, second, skip, pending) || !HasNoOtherEntries(second, first, skip))
                    {
                        return false;
                    }

                    break;
                case PdfArray first when b is PdfArray second:
                    if (first.Count != second.Count)
                    {
                        return false;
                    }

                    for (var index = 0; index < first.Count; index++)
                    {
                        pending.Push((first[index], second[index], false));
                    }

                    break;
                default:
                    if (!ScalarEqual(a, b))
                    {
                        return false;
                    }

                    break;
            }
        }

        return true;
    }

    private static bool PushEntries(
        PdfDictionary first, PdfDictionary second, bool skipLength, Stack<(PdfObject Older, PdfObject Newer, bool SkipLength)> pending)
    {
        foreach (var (key, value) in first)
        {
            if (value is PdfNull || (skipLength && key.Equals(LengthKey)))
            {
                continue;
            }

            if (second.GetRaw(key) is not { } other || other is PdfNull)
            {
                return false;
            }

            pending.Push((value, other, false));
        }

        return true;
    }

    /// <summary>Tells whether <paramref name="second"/> holds no entry with a value that <paramref name="first"/> lacks.</summary>
    private static bool HasNoOtherEntries(PdfDictionary second, PdfDictionary first, bool skipLength)
    {
        foreach (var (key, value) in second)
        {
            if (value is not PdfNull && !(skipLength && key.Equals(LengthKey)) && first.GetRaw(key) is null or PdfNull)
            {
                return false;
            }
        }

        return true;
    }

    private static bool ScalarEqual(PdfObject a, PdfObject b) => (a, b) switch
    {
        (PdfNull, PdfNull) => true,
        (PdfBoolean x, PdfBoolean y) => x.Value == y.Value,
        (PdfInteger x, PdfInteger y) => x.Value == y.Value,
        (PdfReal x, PdfReal y) => x.Value.Equals(y.Value),
        (PdfName x, PdfName y) => x.Equals(y),
        (PdfString x, PdfString y) => x.Bytes.Span.SequenceEqual(y.Bytes.Span),
        (PdfReference x, PdfReference y) => x.Id == y.Id,
        _ => ReferenceEquals(a, b),
    };
}
