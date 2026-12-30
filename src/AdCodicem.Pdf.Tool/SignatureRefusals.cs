using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Cli;

/// <summary>Turns what a save or a copy refuses for a signature into what the tool's user can do: its options, not the library's.</summary>
internal static class SignatureRefusals
{
    /// <summary>What the tool ends a refusal with where the option alone writes the file.</summary>
    private const string Insist = "Pass --allow-invalidating-signatures to write it anyway";

    private const string Certification = "the certification";

    // How the library ends its messages: its own options, which the tool's user does not have.
    private const string OfRewrite = ": save it with PdfSaveMode.Incremental, which keeps them";
    private const string OfUpdate = ": leave the change out, or set PdfSignaturePolicy.AllowInvalidatingSignatures to write it all the same.";
    private const string OfSigned = ": the policy for signed parts, ";
    private const string OfPart = $" {nameof(PdfCertifiedPartPolicy)}.";

    /// <summary>Gives the refusal of a save or a copy no option but the one that insists lets through.</summary>
    public static ToolRefusedException Of(PdfSignatureInvalidationException exception) => new(Said(exception.Message), exception) { Remedy = $"{Insist}." };

    /// <summary>
    /// Gives the refusal of a save of <paramref name="document"/> as a full rewrite by a verb that has <c>--incremental</c>: that option
    /// keeps a signature, but where a permission it declares refuses the change, which only the update tells. A certification
    /// refuses most changes, so that the option is not what its refusal advises.
    /// </summary>
    public static ToolRefusedException OfFullRewrite(PdfSignatureInvalidationException exception, IPdfDocument document) => new(Said(exception.Message), exception)
    {
        Remedy = RestrictionOf(document) switch
        {
            Certification => $"{Insist}: the document is certified, and its certification may refuse the change with --incremental too.",
            var restriction => Keeping("--incremental", restriction),
        },
    };

    /// <summary>
    /// Gives the refusal of a repair of <paramref name="document"/> as a rebuild: the conservative one is an update, which keeps a
    /// signature but where a permission it declares refuses a remedy.
    /// </summary>
    public static ToolRefusedException OfRebuild(PdfSignatureInvalidationException exception, IPdfDocument document) =>
        new(Said(exception.Message), exception) { Remedy = Keeping("--mode conservative", RestrictionOf(document)) };

    /// <summary>Gives the refusal of a signed part by the <c>signedParts</c> of the plan at <paramref name="plan"/>, which no option lifts.</summary>
    public static ToolRefusedException OfSignedPart(PdfSignatureInvalidationException exception, string plan) => new(Said(exception.Message), exception)
    {
        Remedy = $"{plan}: signedParts is refuse; carryUnsigned copies the pages without the signature, attachOriginal attaches the signed file as well.",
    };

    private static string Keeping(string option, string? restriction) =>
        $"Pass {option} to keep what is signed{(restriction is not null ? $", unless {restriction} refuses the change" : string.Empty)}, or --allow-invalidating-signatures to write it anyway.";

    /// <summary>Says what of the signatures made of <paramref name="document"/> may refuse an update; null where nothing does.</summary>
    private static string? RestrictionOf(IPdfDocument document)
    {
        string? restriction = null;

        try
        {
            foreach (var signature in document.GetSignatures())
            {
                // One not made yet declares permissions nobody signed.
                if (signature.Coverage == PdfSignatureCoverage.Placeholder)
                {
                    continue;
                }

                if (signature.Kind == PdfSignatureKind.Certification)
                {
                    return Certification;
                }

                restriction = signature.Permissions.FieldLock is null ? restriction : "a field lock";
            }
        }
        catch (PdfException)
        {
            // The save is refused whatever the listing meets, a limit most often: what it could not read may refuse the change.
            return "a permission of the signatures";
        }

        return restriction;
    }

    private static string Said(string message)
    {
        foreach (var remedy in (ReadOnlySpan<string>)[OfRewrite, OfSigned, OfPart])
        {
            var at = message.LastIndexOf(remedy, StringComparison.Ordinal);

            if (at >= 0)
            {
                return $"{message[..at].TrimEnd('.')}.";
            }
        }

        // What follows it says of the comparison, not of an option.
        return message.Replace(OfUpdate, ".", StringComparison.Ordinal);
    }
}
