using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What a save makes of a change to a document that is signed, grants usage rights or is a dynamic XFA form: refused where the caller asked
/// (<see cref="PdfSignaturePolicy.RefuseSignedDocuments"/>), else reported, once a kind. What breaks a signature is
/// <see cref="SignatureGuard"/>'s, or the full rewrite's.
/// </summary>
internal static class SignedDocumentRules
{
    /// <summary>How many signatures a message names: a hostile file holds as many as it likes.</summary>
    private const int MaxNamed = 8;

    private static readonly PdfName NeedsRendering = PdfName.Get("NeedsRendering");
    private static readonly PdfName Perms = PdfName.Get("Perms");
    private static readonly PdfName UsageRights = PdfName.Get("UR3");
    private static readonly PdfName LegacyUsageRights = PdfName.Get("UR");

    /// <summary>Tells whether <paramref name="catalog"/> is that of a dynamic XFA form, whose pages are a placeholder.</summary>
    public static bool IsDynamicForm(PdfDictionary? catalog) => catalog.GetRaw(NeedsRendering).AsBoolean() == true;

    /// <summary>Refuses a change of a signed document where <paramref name="options"/> ask for it.</summary>
    /// <exception cref="PdfSignatureInvalidationException">The document holds a signature, and the policy refuses it.</exception>
    public static void Refuse(IReadOnlyList<FoundSignature> signatures, PdfSaveOptions options)
    {
        if (signatures.Count == 0 || options.Signatures != PdfSignaturePolicy.RefuseSignedDocuments)
        {
            return;
        }

        throw new PdfSignatureInvalidationException(string.Create(
            CultureInfo.InvariantCulture,
            $"The document is signed ({Names(signatures)}), and PdfSignaturePolicy.RefuseSignedDocuments refuses to change it: leave out the changes, and the version PdfSaveOptions.Version asks for, or save it with PdfSignaturePolicy.ProtectSignatures and PdfSaveMode.Incremental, which writes after the signatures what they allow."));
    }

    /// <summary>Gives <paramref name="report"/> followed by what an incremental update of a signed document says.</summary>
    /// <param name="report">What the edits, and the pages written, reported.</param>
    /// <param name="document">The document saved.</param>
    /// <param name="signatures">The signatures of the file.</param>
    /// <param name="broken">Those the update breaks a permission of, which its diagnostics name.</param>
    public static PdfOperationReport AfterUpdate(
        PdfOperationReport report, PdfDocument document, IReadOnlyList<FoundSignature> signatures, IReadOnlyList<PdfSignatureChanges> broken)
    {
        var changes = document.Changes?.PageChanges ?? PageChanges.None;
        var entries = new List<PdfOperationEntry>();
        var lost = new HashSet<PdfObjectId?>(broken.Select(static changed => changed.Signature.Id));
        var kept = signatures.Where(signature => !GrantsRightsAlone(signature) && !lost.Contains(signature.Reference?.Id)).ToList();

        if (kept.Count > 0)
        {
            entries.Add(new PdfOperationEntry(
                PdfOperationCode.ChangedAfterSignature,
                $"The document changed{What(changes)} after it was signed ({Names(kept)}): each signature still covers the bytes it signed, and none covers the change, which a validator shows."));
        }

        if (GrantsRights(document.Catalog))
        {
            entries.Add(Rights(changes));
        }

        return With(report, entries, document, changes);
    }

    /// <summary>
    /// Gives <paramref name="report"/> followed by what a full rewrite says, the signatures of the file broken and in its diagnostics.
    /// </summary>
    /// <param name="report">What the edits, and the pages written, reported.</param>
    /// <param name="document">The document saved.</param>
    /// <param name="signatures">The signatures of the file.</param>
    public static PdfOperationReport AfterRewrite(PdfOperationReport report, PdfDocument document, IReadOnlyList<FoundSignature> signatures)
    {
        if (document.Changes is not { IsEmpty: false } edits)
        {
            return report;
        }

        // Those of PDF 1.5 may cover no byte: no signature of the file is broken with them.
        var entries = new List<PdfOperationEntry>();

        if (GrantsRights(document.Catalog) && !signatures.Any(static signature => signature.IsUsageRights || signature.IsLegacyUsageRights))
        {
            entries.Add(Rights(edits.PageChanges));
        }

        return With(report, entries, document, edits.PageChanges);
    }

    private static PdfOperationReport With(PdfOperationReport report, List<PdfOperationEntry> entries, PdfDocument document, PageChanges changes)
    {
        if (changes != PageChanges.None && IsDynamicForm(document.Catalog))
        {
            entries.Add(new PdfOperationEntry(
                PdfOperationCode.XfaPlaceholderChanged,
                $"The document changed{What(changes)}, and it is a dynamic XFA form: a viewer that shows such forms draws pages of its own in place of these, without the change."));
        }

        return entries.Count == 0 ? report : new PdfOperationReport(report.Entries.Concat(entries));
    }

    private static PdfOperationEntry Rights(PageChanges changes) => new(
        PdfOperationCode.UsageRightsBroken,
        $"The document changed{What(changes)}, and it grants usage rights for the file it was: Adobe Reader withdraws them from the one written.");

    private static bool GrantsRights(PdfDictionary? catalog) =>
        catalog.GetDictionary(Perms) is { } perms && (perms.GetDictionary(UsageRights) ?? perms.GetDictionary(LegacyUsageRights)) is not null;

    /// <summary>Tells whether a signature is there for the usage rights alone, which have an entry of their own.</summary>
    private static bool GrantsRightsAlone(FoundSignature signature) => !signature.IsDocMdp && (signature.IsUsageRights || signature.IsLegacyUsageRights);

    /// <summary>Says what of the pages changed, between parentheses; nothing where none of them did.</summary>
    private static string What(PageChanges changes)
    {
        var parts = new List<string>(4);

        if (changes.HasFlag(PageChanges.Marks))
        {
            parts.Add("marks on its pages");
        }

        if (changes.HasFlag(PageChanges.Annotations))
        {
            parts.Add("annotations on its pages");
        }

        if (changes.HasFlag(PageChanges.Geometry))
        {
            parts.Add("the geometry of its pages");
        }

        if (changes.HasFlag(PageChanges.Pages))
        {
            parts.Add("its pages moved, turned, added or removed");
        }

        return parts.Count == 0 ? string.Empty : $" ({string.Join("; ", parts)})";
    }

    /// <summary>Names the first signatures by the objects that hold them, never by a string of the file.</summary>
    private static string Names(IReadOnlyList<FoundSignature> signatures)
    {
        var named = string.Join(", ", signatures.Take(MaxNamed).Select(static signature => signature.Describe()));
        return signatures.Count > MaxNamed ? string.Create(CultureInfo.InvariantCulture, $"{named} and {signatures.Count - MaxNamed} more") : named;
    }
}
