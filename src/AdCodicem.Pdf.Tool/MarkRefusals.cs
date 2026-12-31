using System.Globalization;
using System.Text.RegularExpressions;
using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Cli;

/// <summary>Turns what a stamper refuses into what the tool's user asked for.</summary>
internal static partial class MarkRefusals
{
    private const string RemoveBrokenClaims = "pass --remove-broken-claims";

    /// <summary>
    /// Gives the refusal of a mark where a page of <paramref name="input"/> has one of its identifier, which <c>--refuse-replacement</c>
    /// asks; null where <paramref name="exception"/> says something else.
    /// </summary>
    public static ToolRefusedException? OfReplacement(InvalidOperationException exception, string input)
    {
        // How the library ends the message: its options, which the tool's user does not have.
        const string Remedy = ": remove it, name the other (KnownAs), or replace it (ReplaceMarks).";

        return exception.Message.EndsWith(Remedy, StringComparison.Ordinal)
            ? new ToolRefusedException($"{input}: {PagesFromOne(exception.Message[..^Remedy.Length])}. Leave out --refuse-replacement to replace it.", exception)
            : null;
    }

    /// <summary>Gives <paramref name="message"/>, one of the library's, which counts pages from 0, with its pages counted from 1 as every option does; a
    /// name it quotes is left as it is.</summary>
    public static string PagesFromOne(string message) => PageNumber().Replace(
        message,
        static page => page.Groups["index"] is { Success: true } index
            ? string.Create(CultureInfo.InvariantCulture, $"{(page.Value[0] is 'T' or 'P' ? "Page" : "page")} {int.Parse(index.ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture) + 1}")
            : page.Value);

    // A quoted name first, so that what it says of a page is passed over.
    [GeneratedRegex("\"[^\"]*\"|\\b(?:(?:[Tt]he )?page at index|[Pp]age) (?<index>[0-9]{1,9})\\b", RegexOptions.CultureInvariant)]
    private static partial Regex PageNumber();

    /// <summary>
    /// Gives <paramref name="exception"/>'s message, where it says that a mark or an annotation breaks a claim, with the option that puts it all the same in
    /// place of the stamper's or the annotator's, which the tool's user does not have.
    /// </summary>
    public static string OfClaim(PdfConformanceException exception) =>
        exception.Message
            .Replace("have the stamper take the claim out (RemoveBrokenClaims)", RemoveBrokenClaims, StringComparison.Ordinal)
            .Replace("have the annotator take the claim out (RemoveBrokenClaims)", RemoveBrokenClaims, StringComparison.Ordinal)
            .Replace("seen everywhere (EverywhereAlike)", "seen everywhere", StringComparison.Ordinal);
}
