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
/// again on each call through its links, 31 at most, references all, small.
/// </remarks>
internal sealed class ChainEnds
{
    // Each link a chain went through, with the end it leads to and how many links on: a link met again stands for its end
    // when the chain that meets it still reaches that end within the links a resolution follows.
    private readonly Dictionary<PdfObjectId, (PdfObjectId End, int Links)> _ends = [];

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
                    return reference.Target();
                }

                Record(path[..links], known.End, known.Links + links);
                return known.End;
            }

            if (links == PdfReference.MaxChainLength - 1)
            {
                return current.Id;
            }

            path[links] = current.Id;

            if (current.Source?.GetObject(current.Id) is not PdfReference next)
            {
                Record(path[..(links + 1)], current.Id, links);
                return current.Id;
            }

            current = next;
        }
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
