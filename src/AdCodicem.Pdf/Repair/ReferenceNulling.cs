using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Repair;

/// <summary>
/// The remedy for a reference to an object the file lacks or could not read, in a conservative repair: the object that holds
/// it, copied with each such reference left out of a dictionary and written <c>null</c> in an array, as a full rewrite writes
/// it (ISO 32000-1, 7.3.10) — but in the array a page's <c>/Contents</c> holds, which lists streams only (7.7.3.3, Table 30),
/// where it is left out: readers refuse a <c>null</c> there, and an array without it draws what the page still has (#840) —
/// whether the page holds the array itself or names it, stored as an object of its own (#848).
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
    /// The remedy in a rebuild, whose full rewrite takes the other dangling references out itself: gives
    /// <paramref name="value"/>, a dictionary whose <c>/Contents</c> is an array holding references to nothing, as a writable
    /// copy with them left out; or null when it holds none. Counts in <paramref name="nulled"/> each reference left out.
    /// </summary>
    internal static PdfDictionary? LeaveOutOfContents(PdfDocument document, PdfObject value, ref int nulled)
    {
        if (value is not PdfDictionary page || page.GetRaw(PdfName.Contents) is not PdfArray contents)
        {
            return null;
        }

        if (Dangling(document, contents) == 0)
        {
            return null;
        }

        var copy = page.Clone();
        LeaveOut(document, (PdfArray)copy.GetRaw(PdfName.Contents)!, ref nulled);
        return copy;
    }

    /// <summary>
    /// The remedy for an array of content streams stored as an object of its own, which a page's <c>/Contents</c> names, in
    /// both modes: gives <paramref name="contents"/> as a writable copy with its references to nothing left out, as the array
    /// a page holds itself has them; or null when it holds none. Counts in <paramref name="nulled"/> each reference left out.
    /// </summary>
    internal static PdfArray? LeaveOutOfContentArray(PdfDocument document, PdfArray contents, ref int nulled)
    {
        if (Dangling(document, contents) == 0)
        {
            return null;
        }

        var copy = contents.Clone();
        LeaveOut(document, copy, ref nulled);
        return copy;
    }

    /// <summary>The items of <paramref name="contents"/> that are references naming nothing the document can read.</summary>
    internal static int Dangling(PdfDocument document, PdfArray contents)
    {
        var dangling = 0;

        for (var index = 0; index < contents.Count; index++)
        {
            if (contents[index] is PdfReference reference && Dangles(document, reference))
            {
                dangling++;
            }
        }

        return dangling;
    }

    /// <summary>
    /// Whether <paramref name="reference"/> names nothing the document can read: an object the file lacks, one under another
    /// generation, or one the reader could not produce. The object is read before its presence is asked, as the full rewrite
    /// asks it (invariant 6) — as recorded, so that a page a repair attached is not put together to ask it, which leaving the
    /// references to nothing out of its content array asks in turn, and would loop where the page names itself (#851).
    /// </summary>
    internal static bool Dangles(PdfDocument document, PdfReference reference)
    {
        if (reference.Source is null)
        {
            return true;
        }

        _ = document.GetRecorded(reference.Id);
        return document.Reader.GetReferencePresence(reference.Id) != ObjectPresence.Defined;
    }

    /// <summary>
    /// Whether <paramref name="value"/> is, or holds among its direct values, a reference that names nothing the document
    /// can read.
    /// </summary>
    // The containers walked are direct values a parsed object holds, whose depth the reader bounds (PdfLimit.NestingDepth):
    // the recursion goes no deeper than the parser went.
    internal static bool Holds(PdfDocument document, PdfObject value) => value switch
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
                case PdfArray inner when key == PdfName.Contents:
                    // Only a page's /Contents is an array — an annotation's and a signature's are strings —, and it lists the
                    // page's content streams, one after the other.
                    LeaveOut(document, inner, ref nulled);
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

    /// <summary>Takes out of a page's content array each reference that dangles.</summary>
    /// <remarks>
    /// Compacted in place: each item kept is moved once, to the next place free, and the tail is cut from its end, so that the
    /// work is linear in the items — taking each out where it lies would move every item after it, quadratic in a file's
    /// array of references to nothing. The loop reads only the array the parser built, held already, no object of the file
    /// but each item's, read once by <see cref="Dangles"/>.
    /// </remarks>
    private static void LeaveOut(PdfDocument document, PdfArray contents, ref int nulled)
    {
        var kept = 0;

        for (var index = 0; index < contents.Count; index++)
        {
            var item = contents[index];

            if (item is PdfReference reference && Dangles(document, reference))
            {
                nulled++;
                continue;
            }

            if (kept != index)
            {
                contents.Set(kept, item);
            }

            kept++;
        }

        for (var index = contents.Count - 1; index >= kept; index--)
        {
            contents.RemoveAt(index);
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
