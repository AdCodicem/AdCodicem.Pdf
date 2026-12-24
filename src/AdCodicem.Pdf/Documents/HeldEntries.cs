using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>Counts what a document's objects hold.</summary>
internal static class HeldEntries
{
    /// <summary>How many bytes of a string count for an entry.</summary>
    private const int BytesPerEntry = 64;

    /// <summary>
    /// Counts the entries of the dictionaries and arrays reached from <paramref name="document"/>'s catalog, each reference
    /// followed once, a long string counted for its length: the count stops past <paramref name="bound"/>.
    /// </summary>
    public static long Count(PdfDocument document, long bound, ref OperationMonitor monitor)
    {
        var entered = new HashSet<PdfObjectId>();
        var pending = new Stack<PdfObject>();
        var count = 0L;
        Take(document.Catalog);

        while (count <= bound && pending.TryPop(out var next))
        {
            monitor.Check();

            switch (next)
            {
                case PdfReference reference when entered.Add(reference.Id):
                    if (reference.Resolve() is { } held)
                    {
                        Take(held);
                    }

                    break;

                case PdfStream stream:
                    pending.Push(stream.Dictionary);
                    break;

                case PdfDictionary dictionary:
                    foreach (var (_, value) in dictionary)
                    {
                        count++;
                        Take(value);
                    }

                    break;

                case PdfArray array:
                    for (var i = 0; i < array.Count && count <= bound; i++)
                    {
                        count++;
                        Take(array[i]);
                    }

                    break;
            }
        }

        return count;

        void Take(PdfObject? value)
        {
            if (value is PdfString text)
            {
                count += text.Bytes.Length / BytesPerEntry;
            }
            else if (value is PdfReference or PdfStream or PdfDictionary or PdfArray)
            {
                pending.Push(value);
            }
        }
    }
}
