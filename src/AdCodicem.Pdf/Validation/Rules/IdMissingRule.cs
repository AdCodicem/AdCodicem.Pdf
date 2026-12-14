using AdCodicem.Pdf.IO.XRef;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Validation.Rules;

/// <summary>
/// <see cref="PdfValidationRuleId.MetadataIdMissing"/>: the trailer gives the file identifier <c>/ID</c> where ISO 32000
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
    /// <inheritdoc/>
    public PdfValidationRuleId Id => PdfValidationRuleId.MetadataIdMissing;

    /// <inheritdoc/>
    public PdfValidationSeverity Severity => PdfValidationSeverity.Warning;

    /// <inheritdoc/>
    public void Check(ValidationContext context)
    {
        var trailer = context.Document.Trailer;

        var reader = context.Document.Reader;
        var written = trailer.GetRaw(PdfName.ID);
        var encrypted = trailer.GetRaw(PdfName.Encrypt)?.Resolve() is not (null or PdfNull) || context.Document.IsEncrypted;

        // An /ID that names an object a guard cut or left out may be one; a trailer a rebuild merged from none the file
        // holds — a truncated file that lost them — is the rebuild's own, with nothing the file wrote to judge.
        if (TrailersCutByGuard(context) || (written is PdfReference guarded && reader.LeftByGuard(guarded)) ||
            (!context.Structure.ChainRead && reader.TrailerLocation < 0))
        {
            return;
        }

        if (written?.Resolve() is not (null or PdfNull))
        {
            CheckNewestTrailer(context, encrypted);
            return;
        }
        var pdf20 = ArlingtonWalk.DeclaredVersion(context.Document) == 20;

        if (!encrypted && !pdf20)
        {
            return;
        }

        context.Report(
            this,
            reader.TrailerLocation >= 0 ? PdfValidationLocation.AtPosition(reader.TrailerLocation) : default,
            encrypted
                ? "The trailer gives /Encrypt and no /ID, which ISO 32000-1 requires of an encrypted document (Table 15): the standard security handler computes the document's key from it."
                : "The trailer gives no /ID, which ISO 32000-2 requires of a file that declares PDF 2.0 (Table 15).",
            "Write an /ID of two byte strings in the trailer; an encrypted document's must be the one its key was computed with.");
    }

    /// <summary>
    /// Reports an encrypted document whose newest trailer leaves out the <c>/ID</c> an older one gives: an update's trailer
    /// repeats every entry of the one before but <c>/Prev</c> (7.5.6), and a reader that reads the newest trailer alone, as
    /// poppler does, has no identifier to compute the key with.
    /// </summary>
    private void CheckNewestTrailer(ValidationContext context, bool encrypted)
    {
        var sections = context.Structure.Sections;

        if (!encrypted || !context.Structure.ChainRead || sections.Count < 2 || sections[0] is not { State: XRefSectionState.Read, Trailer: { } newest } ||
            newest.GetRaw(PdfName.ID) is not null)
        {
            return;
        }

        context.Report(
            this,
            PdfValidationLocation.AtPosition(sections[0].TrailerLocation),
            "The newest trailer gives no /ID, which an older trailer gives: ISO 32000-1 has an update's trailer repeat it (7.5.6), and a reader that reads the newest trailer alone has no identifier, from which the standard security handler's revisions before 5 compute the key.",
            "Repeat the /ID of the trailer before in the newest trailer.");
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
