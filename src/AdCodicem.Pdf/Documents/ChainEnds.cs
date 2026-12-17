using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Gives the object a reference's chain ends at, the one <see cref="PdfReference.Target"/> gives, reading each object of the
/// chains it follows once: an end, and each link, whatever the chain, the number of chains that meet it, or the number of
/// times one is followed.
/// </summary>
/// <remarks>
/// <see cref="PdfReference.Target"/> loads the object a chain ends at to learn that it holds no reference: a long array or a
/// long string that every page or field names, loaded again once the reader's cache has let it go. Here it is loaded once,
/// whatever number of references and chains lead to it, so that a memo keyed by the end costs what the file writes. A link
/// is remembered with the reference it holds, so that a chain that loops or runs past the links a resolution follows, which
/// ends where <see cref="PdfReference.Target"/> says, is followed again through what was read, 31 links at most, and none
/// read again: a link padded to any size, which many owners name, costs one read.
/// </remarks>
internal sealed class ChainEnds
{
    // Each link a chain went through, with the end it leads to and how many links on: a link met again stands for its end
    // when the chain that meets it still reaches that end within the links a resolution follows.
    private readonly Dictionary<PdfObjectId, (PdfObjectId End, int Links)> _ends = [];

    // The reference each link read holds, so that a chain is followed again without reading it.
    private readonly Dictionary<PdfObjectId, PdfReference> _links = [];

    /// <summary>Gives the object <paramref name="reference"/>'s chain ends at, as <see cref="PdfReference.Target"/> does.</summary>
    public PdfObjectId Of(PdfReference reference)
    {
        Span<PdfObjectId> path = stackalloc PdfObjectId[PdfReference.MaxChainLength];
        var current = reference;

        for (var links = 0; ; links++)
        {
            if (_ends.TryGetValue(current.Id, out var known))
            {
                if (links + known.Links >= PdfReference.MaxChainLength)
                {
                    // Past the links a resolution follows: the chain is cut before that end, at a link that holds a reference,
                    // the one the links read lead to.
                    return Follow(current, PdfReference.MaxChainLength - 1 - links);
                }

                Record(path[..links], known.End, known.Links + links);
                return known.End;
            }

            if (links == PdfReference.MaxChainLength - 1)
            {
                return current.Id;
            }

            path[links] = current.Id;

            if (Next(current) is not { } next)
            {
                Record(path[..(links + 1)], current.Id, links);
                return current.Id;
            }

            current = next;
        }
    }

    /// <summary>Gives the reference the link <paramref name="current"/> holds, read once, or null where it holds a value.</summary>
    private PdfReference? Next(PdfReference current)
    {
        if (_links.TryGetValue(current.Id, out var next))
        {
            return next;
        }

        if (current.Source?.GetObject(current.Id) is not PdfReference read)
        {
            return null;
        }

        _links.Add(current.Id, read);
        return read;
    }

    /// <summary>Gives the object <paramref name="links"/> links on from <paramref name="current"/>, or the end before them.</summary>
    private PdfObjectId Follow(PdfReference current, int links)
    {
        for (var link = 0; link < links && Next(current) is { } next; link++)
        {
            current = next;
        }

        return current.Id;
    }

    /// <summary>
    /// Records that the links of <paramref name="path"/> lead to <paramref name="end"/>, the first of them
    /// <paramref name="links"/> links from it.
    /// </summary>
    private void Record(ReadOnlySpan<PdfObjectId> path, PdfObjectId end, int links)
    {
        for (var i = 0; i < path.Length; i++)
        {
            _ = _ends.TryAdd(path[i], (end, links - i));
        }
    }
}
