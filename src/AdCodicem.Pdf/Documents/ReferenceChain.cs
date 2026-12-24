using System.Diagnostics.CodeAnalysis;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The chains of references a copy of one part met: recalls, in a memo of the copy, what a reference reaches — under the
/// reference held, where the memo knows it, or else under the object holding a value that a chain of objects whose values
/// are references leads to —, and gives that value, the chain followed through what it read before.
/// </summary>
/// <remarks>
/// <para>
/// A valid file never chains references (ISO 32000-1, 7.3.10); a hostile one can give each of many referrers a chain of its
/// own to one object, which a memo keyed by the reference held alone would miss each time. Keyed by the object reached as
/// well, it does not.
/// </para>
/// <para>
/// A reference a memo knows is not read at all. A chain is followed through the reference each of its objects was found to
/// hold, each object read once, and stops at an object found to hold a value; that value is read again once for each memo
/// that misses it, a fixed number of times for the part, so that a large object — a value, or a reference padded with white
/// space — that the reader's cache let go is not parsed again for each referrer. A chain is followed as
/// <see cref="PdfReference.Resolve"/> follows it, through 32 objects; one cut there gives no key, as the object it stops at
/// means a value or nothing depending on where the chain started, and reads as null, which the document is told of as a
/// resolution tells it, described from the objects already followed rather than read again.
/// </para>
/// </remarks>
internal sealed class ReferenceChain
{
    /// <summary>The objects read that hold a value, rather than a reference.</summary>
    private readonly HashSet<PdfObjectId> _holders = [];

    /// <summary>The reference each object read that holds one holds.</summary>
    private readonly Dictionary<PdfObjectId, PdfReference> _links = [];

    /// <summary>
    /// Records in <paramref name="memo"/> what <paramref name="reference"/> reaches, <paramref name="value"/>, under the key
    /// <see cref="TryRecall"/> gave, where there is one, and under the reference held.
    /// </summary>
    public static void Remember<T>(PdfReference reference, Dictionary<PdfObjectId, T> memo, PdfObjectId? key, T value)
    {
        if (key is { } id)
        {
            memo.Add(id, value);
        }

        _ = memo.TryAdd(reference.Id, value);
    }

    /// <summary>
    /// Recalls what <paramref name="memo"/> holds for <paramref name="reference"/>: true with it, recorded under the reference
    /// held as well; false with the key to <see cref="Remember"/> it under, null when the chain is cut, which
    /// <see cref="Value"/> reads.
    /// </summary>
    public bool TryRecall<T>(PdfReference reference, Dictionary<PdfObjectId, T> memo, out PdfObjectId? key, [MaybeNullWhen(false)] out T value)
    {
        key = memo.ContainsKey(reference.Id) ? reference.Id : Holder(reference);

        if (key is { } id && memo.TryGetValue(id, out value))
        {
            _ = memo.TryAdd(reference.Id, value);
            return true;
        }

        value = default;
        return false;
    }

    /// <summary>
    /// Gives what <paramref name="reference"/> reaches, read from the object <paramref name="key"/>, which
    /// <see cref="TryRecall"/> or <see cref="Holder"/> gave, names. Where neither gave one, the
    /// chain is cut: its source is told (<see cref="ReportCut"/>), and the value is the null object, as a resolution reads it.
    /// </summary>
    public PdfObject Value(PdfReference reference, PdfObjectId? key)
    {
        if (key is { } id)
        {
            // An index rebuilt since the holder was read may give its number another definition: a reference then reads as a
            // resolution reads it.
            return reference.Source?.GetObject(id) switch
            {
                PdfReference => reference.Resolve(),
                { } value => value,
                null => PdfNull.Instance,
            };
        }

        ReportCut(reference);
        return PdfNull.Instance;
    }

    /// <summary>Tells the source of <paramref name="reference"/> that its chain, which <see cref="Holder"/> found to reach no value, is cut.</summary>
    public void ReportCut(PdfReference reference) =>
        (reference.Source as IPdfReferenceChainObserver)?.ChainCut(reference, LoopsBackTo(reference.Id));

    /// <summary>Gives the object holding a value that <paramref name="reference"/> reaches, or null when the chain is cut.</summary>
    public PdfObjectId? Holder(PdfReference reference)
    {
        var current = reference;

        for (var objects = 1; ; objects++)
        {
            if (_holders.Contains(current.Id))
            {
                return current.Id;
            }

            if (!_links.TryGetValue(current.Id, out var next))
            {
                if (current.Source?.GetObject(current.Id) is not PdfReference read)
                {
                    _ = _holders.Add(current.Id);
                    return current.Id;
                }

                next = read;
                _links.Add(current.Id, read);
            }

            if (objects == PdfReference.MaxChainLength)
            {
                return null;
            }

            current = next;
        }
    }

    /// <summary>
    /// Gives the object the chain from <paramref name="start"/>, which <see cref="Holder"/> found cut, loops back to — the
    /// first it names again —, or one numbered 0 for a chain that only runs too long, as the reader describes a cut chain,
    /// from the links already followed.
    /// </summary>
    private PdfObjectId LoopsBackTo(PdfObjectId start)
    {
        Span<PdfObjectId> named = stackalloc PdfObjectId[PdfReference.MaxChainLength + 1];
        named[0] = start;

        for (var link = 1; link <= PdfReference.MaxChainLength; link++)
        {
            var next = _links[named[link - 1]].Id;

            if (named[..link].Contains(next))
            {
                return next;
            }

            named[link] = next;
        }

        return default;
    }
}
