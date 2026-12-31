using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Unicode;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Where an outline item (ISO 32000-1, 12.3.3) or a link on a page (12.5.6.5) leads: one of <see cref="PdfPageTarget"/>,
/// <see cref="PdfNamedDestinationTarget"/>, <see cref="PdfRemoteTarget"/>, <see cref="PdfEmbeddedTarget"/>,
/// <see cref="PdfUriTarget"/> and <see cref="PdfOtherTarget"/>, each with what it alone gives.
/// </summary>
/// <remarks>
/// A caller makes every case but the last through the methods below. All are immutable, and two are equal where they are the
/// same case and all they give is equal.
/// </remarks>
public closed record PdfLinkTarget
{
    private protected PdfLinkTarget()
    {
    }

    /// <summary>Gives the target that opens the whole of the page at <paramref name="page"/>.</summary>
    /// <param name="page">The page's index in the document that leads to it.</param>
    /// <returns>The target.</returns>
    public static PdfPageTarget ToPage(PdfPageIndex page) => new(new PdfDestination(page));

    /// <summary>Gives the target that opens a page as <paramref name="destination"/> shows it.</summary>
    /// <param name="destination">The page of the document that leads to it, and how it is shown.</param>
    /// <returns>The target.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="destination"/> is null.</exception>
    public static PdfPageTarget ToPage(PdfDestination destination)
    {
        ArgumentNullException.ThrowIfNull(destination);
        return new(destination);
    }

    /// <summary>Gives the target that opens the destination the document that leads to it names <paramref name="name"/>.</summary>
    /// <param name="name">The destination's name.</param>
    /// <returns>The target.</returns>
    /// <exception cref="ArgumentException"><paramref name="name"/> is null or empty, or holds a lone surrogate.</exception>
    public static PdfNamedDestinationTarget ToNamedDestination(string name) => new(Text(name));

    /// <summary>Gives the target that opens another PDF file.</summary>
    /// <param name="file">The file, relative to the document that leads to it or absolute, its separators <c>/</c>.</param>
    /// <param name="destination">
    /// Where the file opens: a page of it, or the name of a destination it gives; as it opens itself by default, and for one
    /// that holds null.
    /// </param>
    /// <returns>The target.</returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="file"/> is null, or it or the name <paramref name="destination"/> gives is empty or holds a lone surrogate.
    /// </exception>
    public static PdfRemoteTarget ToRemote(string file, PdfRemoteDestination destination = default) =>
        new(Text(file), Checked(destination));

    /// <summary>Gives the target that opens a PDF embedded in the document that leads to it.</summary>
    /// <param name="attachment">The file's name among the document's embedded files.</param>
    /// <param name="destination">
    /// Where the file opens: a page of it, or the name of a destination it gives; as it opens itself by default, and for one
    /// that holds null.
    /// </param>
    /// <returns>The target.</returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="attachment"/> is null, or it or the name <paramref name="destination"/> gives is empty or holds a lone
    /// surrogate.
    /// </exception>
    public static PdfEmbeddedTarget ToEmbedded(string attachment, PdfRemoteDestination destination = default) =>
        new(Text(attachment), Checked(destination));

    /// <summary>Gives the target that follows <paramref name="uri"/>.</summary>
    /// <param name="uri">The URI, absolute or relative to the base the document gives, percent-encoded: ASCII alone (ISO 32000-1, 12.6.4.7).</param>
    /// <returns>The target.</returns>
    /// <exception cref="ArgumentException"><paramref name="uri"/> is null or empty, or holds a character past ASCII.</exception>
    public static PdfUriTarget ToUri(string uri)
    {
        ArgumentException.ThrowIfNullOrEmpty(uri);

        return System.Text.Ascii.IsValid(uri)
            ? new(uri)
            : throw new ArgumentException("A URI action's URI is ASCII: percent-encode what it holds past it.", nameof(uri));
    }

    private static PdfRemoteDestination Checked(PdfRemoteDestination destination) => destination switch
    {
        PdfDestination page => page,
        string name => Text(name, nameof(destination)),
        null => default,
    };

    /// <summary>Refuses a text no PDF text string encodes, or an empty one, which names nothing.</summary>
    private static string Text(string value, [CallerArgumentExpression(nameof(value))] string name = "")
    {
        ArgumentException.ThrowIfNullOrEmpty(value, name);
        ThrowIfLoneSurrogate(value, name);
        return value;
    }

    /// <summary>Refuses a text that holds a lone surrogate, which no PDF text string encodes (<see cref="Objects.PdfString.FromText"/>).</summary>
    internal static void ThrowIfLoneSurrogate(string value, string name)
    {
        if (Utf16.IndexOfInvalidSubsequence(value) is var at and >= 0)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"The text holds a lone surrogate, U+{(int)value[at]:X4} at character {at}, which UTF-16 does not encode."),
                name);
        }
    }
}
