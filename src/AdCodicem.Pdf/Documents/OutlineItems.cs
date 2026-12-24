using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>The items of a document's outline a part of a split by bookmark carries.</summary>
/// <remarks>
/// An outline whose items share the items below them, which no valid file has, gives these to one part: walked again from each
/// part's items, they would be written once a part, a small file making gigabytes.
/// </remarks>
/// <param name="Roots">The part's own items, in order, each carried with those below it.</param>
/// <param name="Owners">The part that carries each item of the document's outline that one does, by its object.</param>
/// <param name="Part">The part, counted from 0.</param>
internal sealed record OutlineItems(IReadOnlyList<PdfObjectId> Roots, Dictionary<PdfObjectId, int> Owners, int Part)
{
    /// <summary>Gives the items of each part of a split, null for one no bookmark cut.</summary>
    /// <param name="outlines">The part's own items, by part.</param>
    public static OutlineItems?[] Of(IReadOnlyList<IReadOnlyList<PdfOutlineItem>?> outlines)
    {
        var owners = new Dictionary<PdfObjectId, int>();
        var items = new OutlineItems?[outlines.Count];

        for (var part = 0; part < items.Length; part++)
        {
            if (outlines[part] is not { } roots)
            {
                continue;
            }

            foreach (var item in CrossPartTargets.Items(roots))
            {
                owners[item.Origin!.Id] = part;
            }

            items[part] = new OutlineItems([.. roots.Select(static item => item.Origin!.Id)], owners, part);
        }

        return items;
    }

    /// <summary>Tells whether the part carries item <paramref name="id"/>.</summary>
    public bool Holds(PdfObjectId id) => Owners.TryGetValue(id, out var owner) && owner == Part;
}
