using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>What placing an annotation in a document's structure asks of all its pages, read once for the many put in a row.</summary>
/// <remarks>
/// A document put together by a tool that knows no structure has pages and annotations with the keys they had where they came from, which its parent
/// tree has no entry for: a key given to another would have them read as what it leads to.
/// </remarks>
internal sealed class StructuredPages
{
    /// <summary>The largest key held to be one: a larger is no tool's, and would leave none to give.</summary>
    private const long MaxKey = int.MaxValue / 2;

    private static readonly PdfName StructParent = PdfName.Get("StructParent");
    private static readonly PdfName StructParents = PdfName.Get("StructParents");

    private readonly Dictionary<PdfObjectId, int> _pages = [];

    /// <summary>Reads the pages of <paramref name="document"/>, and their annotations, an object once however many list it.</summary>
    public StructuredPages(PdfDocument document)
    {
        var read = new HashSet<PdfObjectId>();

        // Which object each reference leads to is known without reading it again, where the reader has let it go.
        var chain = new ReferenceChain();

        foreach (var page in document.Pages)
        {
            if (page.Id is { } id)
            {
                _ = _pages.TryAdd(id, _pages.Count);
            }

            Ask(page.Dictionary.GetRaw(StructParents));

            if (page.Dictionary.GetRaw(AnnotationKeys.Annots) is not { } listed || (listed is PdfReference held && !IsNew(held)))
            {
                continue;
            }

            foreach (var annotation in listed.AsArray() ?? [])
            {
                if (annotation is not PdfReference reference || IsNew(reference))
                {
                    Ask(annotation.AsDictionary().GetRaw(StructParent));
                }
            }
        }

        bool IsNew(PdfReference reference) => chain.Holder(reference) is { } held && read.Add(held);
    }

    /// <summary>Gets the keys looked for in the parent tree, which has none of them.</summary>
    public HashSet<long> Missing { get; } = new(SeededComparer.Instance);

    /// <summary>Gets the last element put after another for the annotations of a page: those before it are not looked at again.</summary>
    public Dictionary<(PdfObjectId Page, PdfObjectId Element), PdfObjectId> LastPlaced { get; } = [];

    /// <summary>Gets the largest key a page or an annotation asks for, -1 for none.</summary>
    public long LargestKey { get; private set; } = -1;

    /// <summary>Tells whether <paramref name="page"/> is <paramref name="other"/>, or comes before it.</summary>
    public bool IsUpTo(PdfObjectId page, PdfObjectId other) => _pages.TryGetValue(page, out var at) && _pages.TryGetValue(other, out var limit) && at <= limit;

    private void Ask(PdfObject? key)
    {
        if (key.AsInteger() is { } asked and <= MaxKey)
        {
            LargestKey = Math.Max(LargestKey, asked);
        }
    }
}
