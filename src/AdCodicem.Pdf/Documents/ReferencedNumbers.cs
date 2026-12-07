using System.Buffers;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.IO.XRef;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The highest object number a file names anywhere: what a new object is numbered above, so that no reference the file
/// already holds — one that dangles, naming an object the file lacks — resolves to it (#654).
/// </summary>
/// <remarks>
/// <para>
/// The file names a number by defining it — an entry of the index, free ones included —, by a trailer — a reference it holds
/// but where an offset belongs, <c>/Prev</c> and <c>/XRefStm</c>, or its <c>/Size</c>, one above the numbers it claims —, by a compressed entry's object stream, or by a reference inside an
/// object the index defines, compressed ones included. qpdf's <c>fixDanglingReferences</c> takes the same view: a reference to a number the file lacks reads as
/// null, and stays so only while nothing takes its number.
/// </para>
/// <para>
/// Every object the index places is read once, through the reader as any read is — its cache bounded, its guards and
/// depth bounds in force, a damaged object read as far as the reader reads it, with the diagnostics it gives —, and let
/// go once its values are walked: what the scan keeps is the highest number and one pooled array of the containers still to
/// walk in the object being read, which holds at most as many as that object holds, reused from one object to the next
/// and returned to the pool at the end. The reader keeps what any read of an object keeps — its cache, bounded, and the
/// generation each object carries, which the index bounds. References are not followed: a value read from a file nests no reference inside itself, and the walk ends
/// with the object's values. What a guard cut from an object is not seen, as nothing else sees it. The scan is one of the
/// reader's walks, so that the object streams it decodes again count against
/// <see cref="PdfReaderLimits.MaxObjectStreamDecodePasses"/>, past which the objects a stream holds read as null for it.
/// </para>
/// </remarks>
internal static class ReferencedNumbers
{
    /// <summary>The containers the walk's array has room for at first: a dictionary nests a few levels deep at most.</summary>
    private const int InitialRoom = 16;

    /// <summary>
    /// Gives the highest object number <paramref name="reader"/>'s file names — defined, named by a trailer or by a
    /// reference inside an object it defines —, or 0 for none. The index is read as it stands: the caller settles it first.
    /// </summary>
    /// <param name="reader">
    /// The file's reader, whose monitor — a save's token, when a save scans; none for <see cref="PdfDocument.AddObject"/> — is
    /// checked before each object is read.
    /// </param>
    /// <exception cref="OperationCanceledException">The monitor's token was canceled.</exception>
    /// <exception cref="Diagnostics.PdfLimitExceededException">
    /// A read reached one of the reader's guards, and the document was opened to throw on one.
    /// </exception>
    public static long Highest(PdfFileReader reader)
    {
        var pending = ArrayPool<PdfObject>.Shared.Rent(InitialRoom);
        reader.BeginWalk("scan for the numbers the file names");

        try
        {
            long highest = Walk(reader.Trailer, trailer: true, ref pending);
            var sections = reader.Structure.Sections;

            for (var i = 0; i < sections.Count; i++)
            {
                if (sections[i].Trailer is { } trailer)
                {
                    highest = Math.Max(highest, Walk(trailer, trailer: true, ref pending));
                }
            }

            var index = reader.Index;

            foreach (var number in index.Numbers)
            {
                highest = Math.Max(highest, number);

                if (index.TryGet(number, out var entry) && entry.Kind != XRefEntryKind.Free)
                {
                    // A compressed entry names the object stream that holds it, which a damaged index may not define.
                    if (entry.Kind == XRefEntryKind.Compressed)
                    {
                        highest = Math.Max(highest, entry.ObjectStreamNumber);
                    }

                    reader.Monitor.Check();
                    highest = Math.Max(highest, Walk(reader.GetIndexedObject(number), trailer: false, ref pending));
                }
            }

            return highest;
        }
        finally
        {
            reader.EndWalk();
            ArrayPool<PdfObject>.Shared.Return(pending, clearArray: true);
        }
    }

    /// <summary>
    /// Gives the highest number a reference inside <paramref name="value"/> names — and, of a <paramref name="trailer"/>, its
    /// <c>/Size</c> less one —, or 0 for none: its containers walked from an array, <paramref name="pending"/>, grown when
    /// full, never from the stack.
    /// </summary>
    private static long Walk(PdfObject value, bool trailer, ref PdfObject[] pending)
    {
        long highest = 0;
        var count = 0;

        if (trailer && value is PdfDictionary top)
        {
            // A trailer's /Prev and /XRefStm are offsets, not objects: a reference an invalid file writes there names no
            // number — a linearized tiff2pdf scan's first trailer holds /Prev 297298 0 R, which a number given above would
            // put past what qpdf reads (jhove-hul-157).
            foreach (var (key, entry) in top)
            {
                if (key != PdfName.Prev && key != PdfName.XRefStm)
                {
                    Push(entry, ref pending, ref count, ref highest);
                }
            }
        }
        else
        {
            pending[count++] = value;
        }

        while (count > 0)
        {
            var item = pending[--count];
            pending[count] = null!;

            switch (item)
            {
                case PdfReference reference:
                    highest = Math.Max(highest, reference.Id.Number);
                    break;
                case PdfArray array:
                    foreach (var element in array)
                    {
                        Push(element, ref pending, ref count, ref highest);
                    }

                    break;
                case PdfDictionary dictionary:
                    foreach (var (_, entry) in dictionary)
                    {
                        Push(entry, ref pending, ref count, ref highest);
                    }

                    break;
                case PdfStream stream:
                    Push(stream.Dictionary, ref pending, ref count, ref highest);
                    break;
                default:
                    break;
            }
        }

        // A trailer's /Size claims the numbers below it: one past every object number leaves none to give. A size that is not
        // positive claims none, and less one would wrap past the least long.
        if (trailer && value is PdfDictionary dictionaryValue && dictionaryValue[PdfName.Size] is PdfInteger { Value: > 0 } size)
        {
            highest = Math.Max(highest, size.Value - 1);
        }

        return highest;
    }

    /// <summary>
    /// Counts <paramref name="value"/> when it is a reference, and keeps it to walk when it is a container: a scalar holds no
    /// number.
    /// </summary>
    private static void Push(PdfObject value, ref PdfObject[] pending, ref int count, ref long highest)
    {
        switch (value)
        {
            case PdfReference reference:
                highest = Math.Max(highest, reference.Id.Number);
                return;
            case PdfArray or PdfDictionary or PdfStream:
                if (count == pending.Length)
                {
                    var larger = ArrayPool<PdfObject>.Shared.Rent(Math.Min(2 * pending.Length, Array.MaxLength));
                    pending.AsSpan(0, count).CopyTo(larger);
                    ArrayPool<PdfObject>.Shared.Return(pending, clearArray: true);
                    pending = larger;
                }

                pending[count++] = value;
                return;
            default:
                return;
        }
    }
}
