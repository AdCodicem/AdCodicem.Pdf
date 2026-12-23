using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Unicode;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Where an outline item leads (ISO 32000-1, 12.3.3): a page of its document, a named destination, another file, an embedded
/// file, a URI, or another action.
/// </summary>
/// <remarks>
/// <para>
/// One a caller makes, through the methods below, is immutable and safe to share. One read from a document
/// (<see cref="IPdfDocument.Outline"/>) whose item runs an action gives that action too (<see cref="Action"/>), as the
/// document holds it: a reference it holds is resolved through the document when read, so it is read while the document is
/// open.
/// </para>
/// <para>
/// Two targets are equal where all they give is, their actions being the same dictionary, the same object.
/// </para>
/// </remarks>
public sealed record PdfOutlineTarget
{
    private PdfOutlineTarget(PdfOutlineTargetKind kind) => Kind = kind;

    /// <summary>Gets where the item leads, which says which of the values below are given.</summary>
    public PdfOutlineTargetKind Kind { get; }

    /// <summary>
    /// Gets the page the item opens and how it is shown: of the item's document for <see cref="PdfOutlineTargetKind.Page"/>,
    /// of the other file for <see cref="PdfOutlineTargetKind.Remote"/> and <see cref="PdfOutlineTargetKind.Embedded"/>, null
    /// where that action names none or gives a name. For a <see cref="PdfOutlineTargetKind.NamedDestination"/> read from a
    /// document, where the document said the name led when the outline was read; null where it leads to no page of it, and for
    /// one a caller makes.
    /// </summary>
    public PdfDestination? Destination { get; private init; }

    /// <summary>
    /// Gets the name of the destination the item opens, as text: for a <see cref="PdfOutlineTargetKind.NamedDestination"/>, and
    /// for a <see cref="PdfOutlineTargetKind.Remote"/> or an <see cref="PdfOutlineTargetKind.Embedded"/> that names one in the
    /// other file; null otherwise.
    /// </summary>
    public string? DestinationName { get; private init; }

    /// <summary>
    /// Gets the file the item opens, as its file specification writes it, its separators <c>/</c> under ISO 32000-1 (7.11.2):
    /// for a
    /// <see cref="PdfOutlineTargetKind.Remote"/>, and for an <see cref="PdfOutlineTargetKind.Embedded"/> whose file is embedded
    /// in another document than the item's; null otherwise.
    /// </summary>
    public string? File { get; private init; }

    /// <summary>
    /// Gets the name, among its document's embedded files, of the file an <see cref="PdfOutlineTargetKind.Embedded"/> opens;
    /// null otherwise, and where the file is reached another way — through an annotation, a parent, or a file embedded in an
    /// embedded file —, which <see cref="Action"/> then gives.
    /// </summary>
    public string? Attachment { get; private init; }

    /// <summary>
    /// Gets the URI a <see cref="PdfOutlineTargetKind.Uri"/> follows, in ASCII: each byte past it a document writes is
    /// percent-encoded; null otherwise.
    /// </summary>
    public string? Uri { get; private init; }

    /// <summary>
    /// Gets the action the item runs, as the document it was read from holds it; null for an item that gives its destination
    /// without one, and for a target a caller makes.
    /// </summary>
    public PdfDictionary? Action { get; private init; }

    /// <summary>
    /// Gets the type of <see cref="Action"/>, its <c>/S</c>, such as <c>GoTo</c> or <c>JavaScript</c>; null where it names none,
    /// and where there is no action.
    /// </summary>
    public PdfName? ActionType { get; private init; }

    /// <summary>Gives the target that opens the whole of the page at <paramref name="page"/>.</summary>
    /// <param name="page">The page's index in the item's document.</param>
    /// <returns>The target.</returns>
    public static PdfOutlineTarget ToPage(PdfPageIndex page) => ToPage(new PdfDestination(page));

    /// <summary>Gives the target that opens a page as <paramref name="destination"/> shows it.</summary>
    /// <param name="destination">The page of the item's document, and how it is shown.</param>
    /// <returns>The target.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="destination"/> is null.</exception>
    public static PdfOutlineTarget ToPage(PdfDestination destination)
    {
        ArgumentNullException.ThrowIfNull(destination);
        return new(PdfOutlineTargetKind.Page) { Destination = destination };
    }

    /// <summary>Gives the target that opens the destination the item's document names <paramref name="name"/>.</summary>
    /// <param name="name">The destination's name.</param>
    /// <returns>The target.</returns>
    /// <exception cref="ArgumentException"><paramref name="name"/> is null or empty, or holds a lone surrogate.</exception>
    public static PdfOutlineTarget ToNamedDestination(string name) =>
        new(PdfOutlineTargetKind.NamedDestination) { DestinationName = Text(name) };

    /// <summary>Gives the target that opens another PDF file, at a page of it or as it opens itself.</summary>
    /// <param name="file">The file, relative to the item's document or absolute, its separators <c>/</c>.</param>
    /// <param name="destination">The page of that file, counted in it, and how it is shown; null to open the file as it opens itself.</param>
    /// <returns>The target.</returns>
    /// <exception cref="ArgumentException"><paramref name="file"/> is null or empty, or holds a lone surrogate.</exception>
    public static PdfOutlineTarget ToRemote(string file, PdfDestination? destination = null) =>
        new(PdfOutlineTargetKind.Remote) { File = Text(file), Destination = destination };

    /// <summary>Gives the target that opens another PDF file at the destination it names <paramref name="destinationName"/>.</summary>
    /// <param name="file">The file, relative to the item's document or absolute, its separators <c>/</c>.</param>
    /// <param name="destinationName">The destination's name in that file.</param>
    /// <returns>The target.</returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="file"/> or <paramref name="destinationName"/> is null or empty, or holds a lone surrogate.
    /// </exception>
    public static PdfOutlineTarget ToRemote(string file, string destinationName) =>
        new(PdfOutlineTargetKind.Remote) { File = Text(file), DestinationName = Text(destinationName) };

    /// <summary>Gives the target that opens a PDF embedded in the item's document, at a page of it or as it opens itself.</summary>
    /// <param name="attachment">The file's name among the document's embedded files.</param>
    /// <param name="destination">The page of that file, counted in it, and how it is shown; null to open the file as it opens itself.</param>
    /// <returns>The target.</returns>
    /// <exception cref="ArgumentException"><paramref name="attachment"/> is null or empty, or holds a lone surrogate.</exception>
    public static PdfOutlineTarget ToEmbedded(string attachment, PdfDestination? destination = null) =>
        new(PdfOutlineTargetKind.Embedded) { Attachment = Text(attachment), Destination = destination };

    /// <summary>
    /// Gives the target that opens a PDF embedded in the item's document at the destination it names
    /// <paramref name="destinationName"/>.
    /// </summary>
    /// <param name="attachment">The file's name among the document's embedded files.</param>
    /// <param name="destinationName">The destination's name in that file.</param>
    /// <returns>The target.</returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="attachment"/> or <paramref name="destinationName"/> is null or empty, or holds a lone surrogate.
    /// </exception>
    public static PdfOutlineTarget ToEmbedded(string attachment, string destinationName) =>
        new(PdfOutlineTargetKind.Embedded) { Attachment = Text(attachment), DestinationName = Text(destinationName) };

    /// <summary>Gives the target that follows <paramref name="uri"/>.</summary>
    /// <param name="uri">The URI, absolute or relative to the base the document gives, percent-encoded: ASCII alone (ISO 32000-1, 12.6.4.7).</param>
    /// <returns>The target.</returns>
    /// <exception cref="ArgumentException"><paramref name="uri"/> is null or empty, or holds a character past ASCII.</exception>
    public static PdfOutlineTarget ToUri(string uri)
    {
        ArgumentException.ThrowIfNullOrEmpty(uri);

        return System.Text.Ascii.IsValid(uri)
            ? new(PdfOutlineTargetKind.Uri) { Uri = uri }
            : throw new ArgumentException("A URI action's URI is ASCII: percent-encode what it holds past it.", nameof(uri));
    }

    /// <summary>
    /// Gives the target an item of a document leads to, as its reader read it: its texts decoded by the library, which holds
    /// no lone surrogate, are not read again, so that targets sharing a long one cost no more than one.
    /// </summary>
    internal static PdfOutlineTarget Read(
        PdfOutlineTargetKind kind,
        PdfDictionary? action = null,
        PdfName? type = null,
        PdfDestination? destination = null,
        string? destinationName = null,
        string? file = null,
        string? attachment = null,
        string? uri = null) =>
        new(kind)
        {
            Action = action,
            ActionType = type,
            Destination = destination,
            DestinationName = destinationName,
            File = file,
            Attachment = attachment,
            Uri = uri,
        };

    /// <summary>Refuses a text no PDF text string encodes, or an empty one, which names nothing.</summary>
    private static string Text(string value, [CallerArgumentExpression(nameof(value))] string? name = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(value, name);
        ThrowIfLoneSurrogate(value, name);
        return value;
    }

    /// <summary>Refuses a text that holds a lone surrogate, which no PDF text string encodes (<see cref="PdfString.FromText"/>).</summary>
    internal static void ThrowIfLoneSurrogate(string value, string? name)
    {
        if (Utf16.IndexOfInvalidSubsequence(value) is var at and >= 0)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"The text holds a lone surrogate, U+{(int)value[at]:X4} at character {at}, which UTF-16 does not encode."),
                name);
        }
    }
}
