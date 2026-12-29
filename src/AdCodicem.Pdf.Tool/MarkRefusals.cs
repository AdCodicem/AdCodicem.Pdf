using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Cli;

/// <summary>Turns what a stamper refuses into what the tool's user asked for.</summary>
internal static class MarkRefusals
{
    /// <summary>
    /// Gives the refusal of a mark where a page of <paramref name="input"/> has one of its identifier, which <c>--refuse-replacement</c>
    /// asks; null where <paramref name="exception"/> says something else.
    /// </summary>
    public static ToolRefusedException? OfReplacement(InvalidOperationException exception, string input)
    {
        // How the library ends the message: its options, which the tool's user does not have.
        const string Remedy = ": remove it, name the other (KnownAs), or replace it (ReplaceMarks).";

        return exception.Message.EndsWith(Remedy, StringComparison.Ordinal)
            ? new ToolRefusedException($"{input}: {exception.Message[..^Remedy.Length]}. Leave out --refuse-replacement to replace it.", exception)
            : null;
    }

    /// <summary>
    /// Gives <paramref name="exception"/>'s message, where it says that a mark breaks a claim, with the option that puts it all the same in
    /// place of the stamper's, which the tool's user does not have.
    /// </summary>
    public static string OfClaim(PdfConformanceException exception) =>
        exception.Message.Replace("have the stamper take the claim out (RemoveBrokenClaims)", "pass --remove-broken-claims", StringComparison.Ordinal);
}
