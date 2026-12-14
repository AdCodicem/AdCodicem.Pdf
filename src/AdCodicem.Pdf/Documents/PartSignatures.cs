using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The signatures of a document whose pages an assembly copies, found before a byte is written (M06, slice 10): what the
/// copy leaves out, what the policies refuse, and what the report names.
/// </summary>
/// <remarks>
/// <para>
/// Found by M04's walk (<see cref="SignatureFinder.Search"/>), which needs no cryptography and reads no revision: the values of
/// the signature fields, and what <c>/Perms</c> names. A signature covers the bytes of the file it was made in, and a document
/// made of copied pages is new bytes, so every value found is left out of the copy, whether it signed bytes or is a
/// placeholder a signing tool has not filled: a value written as an object of its own by its number — every reference to
/// it is then written as nothing, its field's <c>/V</c> and any other —, one written direct in its field by that field's
/// <c>/V</c>. A value written direct in a field itself written direct, which ISO 32000 forbids twice — a signature field's
/// value and a kid are both indirect references (ISO 32000-1, 12.7.3.1 and 12.7.4.5) —, has no object the copy could
/// leave it out of: it stays, covering no byte of the document written, and its entry says so (<see cref="Signature.Removed"/>).
/// </para>
/// <para>
/// A part is signed when one of its signature fields holds a value that signed bytes (<see cref="SignedRanges"/>), and
/// certified when <c>/Perms /DocMDP</c> names one that did: a placeholder signs nothing a copy could void.
/// </para>
/// </remarks>
internal sealed class PartSignatures : SignatureSink
{
    private static readonly PdfName SubFilter = PdfName.Get("SubFilter");

    private readonly SignedRanges _ranges = new();

    private PartSignatures()
    {
    }

    /// <summary>Gets the signature dictionaries written as objects of their own: every reference to one is written as nothing.</summary>
    public List<PdfObjectId> Values { get; } = [];

    /// <summary>Gets the fields whose <c>/V</c> is a signature dictionary written direct in them: their <c>/V</c> is left out.</summary>
    public List<PdfObjectId> DirectHolders { get; } = [];

    /// <summary>Gets the values the signature fields hold, in the order of the field tree.</summary>
    public List<Signature> Fields { get; } = [];

    /// <summary>Gets the certification — the signature <c>/Perms /DocMDP</c> names, when it signed bytes —, or null.</summary>
    public Signature? Certification { get; private set; }

    /// <summary>Gets a value indicating whether a signature field holds a value that signed bytes.</summary>
    public bool IsSigned
    {
        get
        {
            foreach (var found in Fields)
            {
                if (found.Signed)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>
    /// Finds the signatures <paramref name="document"/>'s catalog holds, as a copy of its pages reads them: under the walk
    /// and the operation already begun on its reader, its token checked as each node of the field tree is entered, and no
    /// progress reported.
    /// </summary>
    /// <exception cref="Diagnostics.PdfLimitExceededException">A guard cut a read: a signature could have been missed.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static PartSignatures Find(PdfDocument document)
    {
        var found = new PartSignatures();
        var reader = document.Reader;
        var cuts = reader.WalkCuts;
        var monitor = reader.Monitor;
        reader.Monitor = monitor.WithoutProgress();

        try
        {
            _ = SignatureFinder.Search(document.Catalog, found, reader, document.Trailer.GetRaw(PdfName.Root) as PdfReference);
        }
        finally
        {
            var checks = reader.Monitor.Checks;
            reader.Monitor = monitor;
            reader.Monitor.CountOn(checks);
        }

        // A field the guard read as null may have held a signature the copy would then carry.
        DocumentRewriter.ThrowIfCut(reader, cuts);
        return found;
    }

    /// <inheritdoc/>
    public override void Take(FoundSignature signature, PdfDictionary dictionary)
    {
        var removed = true;

        if (signature.Reference is { } reference)
        {
            Values.Add(reference.Id);
        }
        else if (signature.InField && signature.Container is { } field)
        {
            DirectHolders.Add(field.Id);
        }
        else
        {
            // A direct entry of /Perms goes with the catalog key, which no copy carries; a direct value in a direct field stays.
            removed = !signature.InField;
        }

        var found = new Signature(
            signature.Name?.ToQualifiedName(),
            signature.Holder?.Id ?? signature.Reference?.Id,
            SignatureDescriber.KindOf(signature, dictionary, dictionary.GetName(SubFilter)),
            _ranges.IsSigned(dictionary),
            removed,
            signature.Describe());

        if (signature.InField)
        {
            Fields.Add(found);
        }

        if (signature.IsDocMdp && found.Signed && Certification is null)
        {
            Certification = found;
        }
    }

    /// <summary>A signature found.</summary>
    /// <param name="Name">The fully qualified name of its field, or null.</param>
    /// <param name="Object">Its field, when indirect, else its dictionary, when indirect; null otherwise.</param>
    /// <param name="Kind">What it is for.</param>
    /// <param name="Signed">Whether it signed bytes, rather than being a placeholder.</param>
    /// <param name="Removed">Whether the copy leaves it out: all but a value written direct in a field written direct.</param>
    /// <param name="Where">Where it stands, for a message that names no string of the file: <c>the signature field 4 0 R</c>.</param>
    internal readonly record struct Signature(string? Name, PdfObjectId? Object, PdfSignatureKind Kind, bool Signed, bool Removed, string Where);
}
