using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>Takes annotations out of a document's logical structure, with the elements that held nothing else.</summary>
internal static class AnnotationStructure
{
    /// <summary><c>/StructParent</c>, an annotation's key in the parent tree.</summary>
    private static readonly PdfName StructParent = PdfName.Get("StructParent");

    /// <summary>Takes <paramref name="removed"/> out of the structure of <paramref name="document"/>, where it has one.</summary>
    /// <param name="document">The document.</param>
    /// <param name="removed">The annotations.</param>
    /// <exception cref="Diagnostics.PdfLimitExceededException">The elements name the same lists again and again, for more than may be read.</exception>
    public static void Remove(PdfDocument document, HashSet<PdfObjectId> removed)
    {
        if (removed.Count == 0 || document.Catalog.GetDictionary(PdfName.StructTreeRoot) is null)
        {
            return;
        }

        var objects = new HashSet<int>(removed.Count, SeededComparer.Instance);
        var keys = new HashSet<long>(SeededComparer.Instance);

        foreach (var id in removed)
        {
            _ = objects.Add(id.Number);

            if (document.GetObject(id).AsDictionary().GetInteger(StructParent) is { } key)
            {
                _ = keys.Add(key);
            }
        }

        using var marks = new MarksInFile(document);
        new StructurePruning(document, new(SeededComparer.Instance), objects, keys, size => marks.Weigh(size, "The lists the elements of the document's structure share, gone through again for each, are more than may be read."))
        {
            KeepsLists = true,
        }.Run();
    }
}
