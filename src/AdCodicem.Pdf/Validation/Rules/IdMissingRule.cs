using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleIds.MetadataIdMissing"/>: the trailer gives the file identifier <c>/ID</c> where ISO 32000
/// requires it.
/// </summary>
/// <remarks>
/// <para>
/// ISO 32000-1 requires <c>/ID</c> of an encrypted document — "required if an Encrypt entry is present" (Table 15) —, whose
/// standard security handler computes its key from the identifier's first string (Algorithm 2); ISO 32000-2 requires it of
/// every file that declares PDF 2.0. Elsewhere it is optional, and its absence is not judged. An <c>/Encrypt</c> is present
/// where the trailer gives one that does not read as null (7.3.7), whatever it reads as; the version is the one the file
/// declares, as <see cref="Documents.PdfDocument.Version"/> gives it.
/// </para>
/// <para>
/// The trailer judged is the one the reader reads the document with, its sections merged as readers merge them: an
/// <c>/ID</c> an older section's trailer gives counts, as readers read it. An <c>/ID</c> that reads as null — a <c>null</c>,
/// a reference to an object the file lacks — is none. Not judged where one of the reader's limits kept a trailer from being
/// read whole, or, the index rebuilt as the document opened, left objects out of it: the <c>/ID</c> may lie past the cut.
/// </para>
/// <para>
/// The structure reads without it, as the reader reads it; what the identifier is for — the key of an encrypted document,
/// telling a file's revisions apart — is lost or left to a guess: a warning (ADR 45).
/// </para>
/// </remarks>
internal sealed class IdMissingRule : IValidationRule
{
    /// <summary>The trailer's <c>/ID</c> key, the file identifier (Table 15).</summary>
    internal static readonly PdfName IdKey = PdfName.Get("ID");

    /// <inheritdoc/>
    public string Id => PdfValidationRuleIds.MetadataIdMissing;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Warning;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        var trailer = context.Document.Trailer;

        if (trailer.GetRaw(IdKey)?.Resolve() is not (null or PdfNull) || TrailersCutByGuard(context))
        {
            return;
        }

        var encrypted = trailer.GetRaw(PdfName.Encrypt)?.Resolve() is not (null or PdfNull) || context.Document.IsEncrypted;
        var pdf20 = ArlingtonWalk.DeclaredVersion(context.Document) == 20;

        if (!encrypted && !pdf20)
        {
            return;
        }

        var reader = context.Document.Reader;
        context.Report(
            this,
            reader.TrailerLocation >= 0 ? PdfValidationLocation.AtPosition(reader.TrailerLocation) : default,
            encrypted
                ? "The trailer gives /Encrypt and no /ID, which ISO 32000-1 requires of an encrypted document (Table 15): the standard security handler computes the document's key from it."
                : "The trailer gives no /ID, which ISO 32000-2 requires of a file that declares PDF 2.0 (Table 15).",
            "Write an /ID of two byte strings in the trailer; an encrypted document's must be the one its key was computed with.");
    }

    /// <summary>
    /// Determines whether one of the reader's limits kept a trailer from being read whole — cut it, or kept the chain from
    /// the older sections whose trailers may give what the trailers read lack —, or, the index rebuilt as the document
    /// opened, left objects out of it, a cross-reference stream's dictionary among them: a key the trailer lacks may lie
    /// there.
    /// </summary>
    internal static bool TrailersCutByGuard(ValidationContext context)
    {
        var structure = context.Structure;

        if (!structure.ChainRead)
        {
            return context.Document.Reader.ObjectsLeftOutByGuard;
        }

        if (structure.TrailersHiddenByGuard)
        {
            return true;
        }

        foreach (var section in structure.Sections)
        {
            if (section.TrailerCutByLimit)
            {
                return true;
            }
        }

        return false;
    }
}
