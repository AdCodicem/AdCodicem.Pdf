using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Gives the object a reference's chain ends at, the one <see cref="PdfReference.Target"/> gives, reading once each end and
/// each link of a chain that ends within the links a resolution follows: a link such a chain went through is followed no
/// further.
/// </summary>
/// <remarks>
/// <see cref="PdfReference.Target"/> loads the object a chain ends at to learn that it holds no reference: a long array or a
/// long string that every page or field names, loaded again once the reader's cache has let it go. Here it is loaded once,
/// whatever number of references and chains lead to it, so that a memo keyed by the end costs what the file writes. A chain
/// that loops or runs past the links a resolution follows ends where <see cref="PdfReference.Target"/> says, and is followed
/// again on each call through the reference each of its links was found to hold, 31 at most, none read again: a link can be
/// large too, a reference padded with white space.
/// </remarks>
internal sealed class ChainEnds
{
    // Each link a chain went through, with the end it leads to and how many links on: a link met again stands for its end
    // when the chain that meets it still reaches that end within the links a resolution follows.
    private readonly Dictionary<PdfObjectId, (PdfObjectId End, int Links)> _ends = [];

    // The reference each object read that holds one holds, whether its chain ends or is cut.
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
                    // Past the links a resolution follows: the chain is cut before that end, at a link that holds a reference.
                    return CutEnd(reference);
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

    /// <summary>
    /// Gives the object a chain from <paramref name="reference"/> too long for a resolution ends at, its 32nd, as
    /// <see cref="PdfReference.Target"/> does, through the links read before.
    /// </summary>
    private PdfObjectId CutEnd(PdfReference reference)
    {
        var current = reference;

        for (var objects = 1; objects < PdfReference.MaxChainLength && Next(current) is { } next; objects++)
        {
            current = next;
        }

        return current.Id;
    }

    /// <summary>Gives the reference the object <paramref name="link"/> names holds, read once; null where it holds none.</summary>
    private PdfReference? Next(PdfReference link)
    {
        if (_links.TryGetValue(link.Id, out var next))
        {
            return next;
        }

        if (link.Source?.GetObject(link.Id) is not PdfReference read)
        {
            return null;
        }

        _links.Add(link.Id, read);
        return read;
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
