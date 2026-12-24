using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Reads what an explicit destination's array holds beside its page object — the fit's name, its operands, a page's number —, each of which may be
/// an object of its own (ISO 32000-1, 7.3.10): read once, however many destinations share it.
/// </summary>
/// <param name="weigh">Weighs each object read; null weighs nothing.</param>
internal sealed class DestinationOperands(Action<PdfObject>? weigh = null)
{
    private ReferenceChain _chain = new();

    /// <summary>What each object read is, null for one that is neither a name, a number nor null: an array or a text is not held.</summary>
    private readonly Dictionary<PdfObjectId, PdfObject?> _read = [];

    /// <summary>Gives the name, the number or the null <paramref name="entry"/> is, resolved; null for anything else.</summary>
    public PdfObject? Read(PdfObject entry)
    {
        if (entry is not PdfReference reference)
        {
            return Scalar(entry);
        }

        if (!_chain.TryRecall(reference, _read, out var key, out var read))
        {
            var held = _chain.Value(reference, key);
            weigh?.Invoke(held);
            read = Scalar(held);
            ReferenceChain.Remember(reference, _read, key, read);
        }

        return read;
    }

    /// <summary>Forgets what was read, whose document is let go.</summary>
    public void Clear()
    {
        _read.Clear();
        _chain = new();
    }

    private static PdfObject? Scalar(PdfObject value) => value is PdfName or PdfInteger or PdfReal or PdfNull ? value : null;
}
