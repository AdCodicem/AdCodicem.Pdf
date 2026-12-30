using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Cli;

/// <summary>Turns what a save or a copy refuses for a signature into what the tool's user can do: its options, not the library's.</summary>
internal static class SignatureRefusals
{
    /// <summary>What the tool ends a refusal with where the option alone writes the file.</summary>
    private const string Insist = "Pass --allow-invalidating-signatures to write it anyway";

    // How the library ends its messages: its own options, which the tool's user does not have.
    private const string OfRewrite = ": save it with PdfSaveMode.Incremental, which keeps them";
    private const string OfUpdate = ": leave the change out, or set PdfSignaturePolicy.AllowInvalidatingSignatures to write it all the same.";
    private const string OfPart = $" {nameof(PdfCertifiedPartPolicy)}.";

    /// <summary>Gives the refusal of a save or a copy no option but the one that insists lets through.</summary>
    public static ToolRefusedException Of(PdfSignatureInvalidationException exception) => new(Said(exception.Message), exception) { Remedy = $"{Insist}." };

    /// <summary>
    /// Gives the refusal of a save as a full rewrite by a verb that has <c>--incremental</c>: that option keeps an approval signature,
    /// and a certification refuses most changes as well, which only the update tells.
    /// </summary>
    public static ToolRefusedException OfFullRewrite(PdfSignatureInvalidationException exception) => new(Said(exception.Message), exception)
    {
        Remedy = exception.Message.Contains($"{OfRewrite},", StringComparison.Ordinal)
            ? "Pass --incremental to keep what is signed, or --allow-invalidating-signatures to write it anyway."
            : $"{Insist}: the document is certified, and its certification may refuse the change with --incremental too.",
    };

    private static string Said(string message)
    {
        foreach (var remedy in (ReadOnlySpan<string>)[OfRewrite, OfPart])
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
