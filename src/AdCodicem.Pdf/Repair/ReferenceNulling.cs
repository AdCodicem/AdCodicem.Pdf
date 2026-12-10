using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Repair;

/// <summary>
/// The remedy for a reference to an object the file lacks or could not read, in a conservative repair: the object that holds
/// it, copied with each such reference left out of a dictionary and written <c>null</c> in an array, as a full rewrite writes
/// it (ISO 32000-1, 7.3.10).
/// </summary>
internal static class ReferenceNulling
{
    /// <summary>
    /// Gives <paramref name="value"/> with its dangling references taken out, a writable copy; or <paramref name="value"/>
    /// itself when it holds none. Counts in <paramref name="nulled"/> each reference taken out.
    /// </summary>
    public static PdfObject Null(PdfDocument document, PdfObject value, ref int nulled)
    {
        switch (value)
        {
            case PdfStream stream when Holds(document, stream.Dictionary):
                var dictionary = stream.Dictionary.Clone();
                NullIn(document, dictionary, ref nulled);
                return new PdfStream(dictionary, stream.Data);

            case PdfDictionary held when Holds(document, held):
                var copy = held.Clone();
                NullIn(document, copy, ref nulled);
                return copy;

            case PdfArray held when Holds(document, held):
                var items = held.Clone();
                NullIn(document, items, ref nulled);
                return items;

            case PdfReference reference when Dangles(document, reference):
                // An object whose whole value is a reference to nothing is the null it reads as.
                nulled++;
                return PdfNull.Instance;

            default:
                return value;
        }
    }

    /// <summary>
    /// Whether <paramref name="reference"/> names nothing the document can read: an object the file lacks, one under another
    /// generation, or one the reader could not produce. The object is read before its presence is asked, as the full rewrite
    /// asks it (invariant 6).
    /// </summary>
    internal static bool Dangles(PdfDocument document, PdfReference reference)
    {
        if (reference.Source is null)
        {
            return true;
        }

        _ = document.GetObject(reference.Id);
        return document.Reader.GetReferencePresence(reference.Id) != ObjectPresence.Defined;
    }

    // The containers walked are direct values a parsed object holds, whose depth the reader bounds (PdfLimit.NestingDepth):
    // the recursion goes no deeper than the parser went.
    private static bool Holds(PdfDocument document, PdfObject value) => value switch
    {
        PdfReference reference => Dangles(document, reference),
        PdfDictionary dictionary => HoldsIn(document, dictionary),
        PdfArray array => HoldsIn(document, array),
        _ => false,
    };

    private static bool HoldsIn(PdfDocument document, PdfDictionary dictionary)
    {
        foreach (var (_, item) in dictionary)
        {
            if (Holds(document, item))
            {
                return true;
            }
        }

        return false;
    }

    private static bool HoldsIn(PdfDocument document, PdfArray array)
    {
        for (var index = 0; index < array.Count; index++)
        {
            if (Holds(document, array[index]))
            {
                return true;
            }
        }

        return false;
    }

    private static void NullIn(PdfDocument document, PdfDictionary dictionary, ref int nulled)
    {
        List<PdfName>? dropped = null;

        foreach (var (key, item) in dictionary)
        {
            switch (item)
            {
                case PdfReference reference when Dangles(document, reference):
                    (dropped ??= []).Add(key);
                    break;
                case PdfDictionary inner:
                    NullIn(document, inner, ref nulled);
                    break;
                case PdfArray inner:
                    NullIn(document, inner, ref nulled);
                    break;
            }
        }

        if (dropped is not null)
        {
            foreach (var key in dropped)
            {
                _ = dictionary.Remove(key);
                nulled++;
            }
        }
    }

    private static void NullIn(PdfDocument document, PdfArray array, ref int nulled)
    {
        for (var index = 0; index < array.Count; index++)
        {
            switch (array[index])
            {
                case PdfReference reference when Dangles(document, reference):
                    array.Set(index, PdfNull.Instance);
                    nulled++;
                    break;
                case PdfDictionary inner:
                    NullIn(document, inner, ref nulled);
                    break;
                case PdfArray inner:
                    NullIn(document, inner, ref nulled);
                    break;
            }
        }
    }
}
