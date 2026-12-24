using System.Globalization;
using System.Text;
using System.Text.Unicode;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The PDF file a link opens (M07, <i>Links between pieces</i>): its path, as segments the pieces of a volume are compared by
/// (<see cref="PieceNames"/>), and where in it the link says it opens.
/// </summary>
/// <param name="Text">The path, decoded, as the link writes it.</param>
/// <param name="Opens">Where the address's open parameters open it, and how.</param>
/// <remarks>
/// <para>
/// <b>Which files.</b> One whose name ends in <c>.pdf</c>, whatever the case: a link to anything else opens no piece. A URI is
/// a file's where it is relative or of the <c>file</c> scheme (RFC 8089), without a query: one of any other scheme is on a
/// server, whatever its path ends in.
/// </para>
/// <para>
/// <b>What is compared.</b> A document does not say where it lies, so that a relative path cannot be made whole: the segments
/// are what the link wrote, and what climbs past the first stays as <c>..</c>. A backslash separates as a slash does, which
/// Windows producers write in either form. Each segment is composed (NFC), as macOS writes the names of files decomposed.
/// </para>
/// <para>
/// <b>What a long one is.</b> Its last segment is its name, the only part read of it unless whole paths are compared. No system
/// has a file whose name is longer than <see cref="MaxSegment"/>, nor one whose path is longer than <see cref="MaxPath"/>: the first is
/// none of the parts, nor is the second where paths are compared, and it is told as any other that is none.
/// </para>
/// </remarks>
internal sealed record LinkedFile(string Text, PdfOpenParameters Opens)
{
    /// <summary>Gets the file's name, composed, cut to <see cref="MaxSegment"/> characters; null where the path has none.</summary>
    public string? Name { get; } = NameOf(Text) is { Length: > 0 } name ? Composed(name.Length > MaxSegment ? name[..MaxSegment] : name) : null;

    /// <summary>Gets a value indicating whether the name is longer than any file's.</summary>
    public bool IsTooLong { get; } = NameOf(Text).Length > MaxSegment;

    /// <summary>Gets the path's segments, <c>.</c> and <c>..</c> worked out, the file's name last; none where no system has such a path.</summary>
    public string[] Path => Segments(Text);

    /// <summary>Gets a value indicating whether the path starts from a root — a drive's, a server's, the file system's —, rather than from the document's folder.</summary>
    public bool IsWhole { get; init; }

    /// <summary>Gets a value indicating whether it is embedded in a document, which gives its name and no folder.</summary>
    public bool IsEmbedded { get; init; }

    /// <summary>
    /// The longest path a system opens, in characters: Windows' extended ones, those of Linux and macOS being shorter. A path is
    /// compared with the caller's files, and none has a longer one, so that no link that means a part is left out for it.
    /// </summary>
    internal const int MaxPath = 32_767;

    /// <summary>The longest run of combining marks composed: Unicode's Stream-Safe Text Format (UAX #15, section 13) has 30, which no language nears.</summary>
    private const int MaxMarks = 30;

    /// <summary>The longest segment of a path, in characters: no file system in use names a file or a folder with more, and none of the caller's files has a longer name.</summary>
    internal const int MaxSegment = 255;

    /// <summary>Gets the name of a destination as the address writes it, before <see cref="PdfOpenParameters"/> decodes it; null for none.</summary>
    public string? WrittenName { get; init; }

    /// <summary>Gets a file no name is known of, which is none of the parts: an embedded one its chain does not name.</summary>
    public static LinkedFile Unnamed { get; } = new(string.Empty, PdfOpenParameters.None);

    private static readonly PdfName Dos = PdfName.Get("DOS");
    private static readonly PdfName F = PdfName.Get("F");
    private static readonly PdfName Fs = PdfName.Get("FS");
    private static readonly PdfName Mac = PdfName.Get("Mac");
    private static readonly PdfName UF = PdfName.Get("UF");
    private static readonly PdfName Unix = PdfName.Get("Unix");
    private static readonly PdfName Url = PdfName.Get("URL");

    /// <summary>
    /// Gives the file specification <paramref name="value"/> names, a string or a dictionary (ISO 32000-1, 7.11.2 and 7.11.3):
    /// <c>/UF</c>, then <c>/F</c>, then the keys of single platforms ISO 32000 made obsolete, an empty one passed over. One of
    /// the <c>URL</c> file system names a URI. Null where it names no PDF file.
    /// </summary>
    /// <param name="value">The specification, resolved.</param>
    /// <param name="onServer">Whether the document's relative addresses are of a server's (<see cref="OfUri"/>).</param>
    public static LinkedFile? OfSpecification(PdfObject? value, bool onServer = false)
    {
        if (Named(value) is not { } named || named.Text.Resolve() is not PdfString text)
        {
            return null;
        }

        return named.IsAddress ? OfUri(text, onServer) : OfPath(text);
    }

    /// <summary>
    /// Gives the string of the file specification <paramref name="value"/> that names its file, as the specification holds it,
    /// and whether it is an address; null where it has none (<see cref="OfSpecification"/>).
    /// </summary>
    public static (PdfObject Text, bool IsAddress)? Named(PdfObject? value)
    {
        if (value is PdfString)
        {
            return (value, false);
        }

        if (value is not PdfDictionary specification)
        {
            return null;
        }

        var system = specification.Get(Fs);

        if (system is PdfName kind && kind == Url)
        {
            return specification.GetRaw(F) is { } address ? (address, true) : null;
        }

        if (system is not (null or PdfNull))
        {
            return null;
        }

        foreach (var key in (ReadOnlySpan<PdfName>)[UF, F, Dos, Mac, Unix])
        {
            if (specification.Get(key) is PdfString { Bytes.Length: > 0 })
            {
                return (specification.GetRaw(key)!, false);
            }
        }

        return null;
    }

    /// <summary>
    /// Tells whether <paramref name="address"/>, the base a document's catalog gives its relative addresses, is on a server:
    /// of a scheme that is not <c>file</c>.
    /// </summary>
    public static bool IsOnServer(PdfString? address) =>
        address is not null && Scheme(address.ToText()) is { } scheme && !scheme.Equals("file", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Gives the file the URI <paramref name="value"/> names: a relative one, or one of the <c>file</c> scheme. Null for any
    /// other, and where it names no PDF file.
    /// </summary>
    /// <param name="value">The URI; null for none.</param>
    /// <param name="onServer">
    /// Whether a relative URI is one of a server's, which the base the document's catalog gives makes it (ISO 32000-1,
    /// 12.6.4.7).
    /// </param>
    public static LinkedFile? OfUri(PdfString? value, bool onServer = false)
    {
        if (value is null)
        {
            return null;
        }

        var uri = value.Bytes.Span is [0xFE, 0xFF, ..] or [0xFF, 0xFE, ..] or [0xEF, 0xBB, 0xBF, ..] || !Utf8.IsValid(value.Bytes.Span) ? value.ToText() : Encoding.UTF8.GetString(value.Bytes.Span);
        var hash = uri.IndexOf('#', StringComparison.Ordinal);
        var path = hash < 0 ? uri : uri[..hash];

        if (Scheme(path) is { } scheme)
        {
            if (!scheme.Equals("file", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            path = path[(scheme.Length + 1)..];

            // file://host/path: the host is none of the path's segments.
            if (path.StartsWith("//", StringComparison.Ordinal))
            {
                var root = path.IndexOf('/', 2);

                // A name alone there, file://piece.pdf, is a file's, which some producers write so.
                path = root < 0 ? path[2..] : path[root..];
            }
        }
        else if (onServer || path.StartsWith("//", StringComparison.Ordinal))
        {
            return null;
        }

        return path.Contains('?', StringComparison.Ordinal) ? null : Of(Uri.UnescapeDataString(path), hash < 0 ? string.Empty : uri[(hash + 1)..]);
    }

    /// <summary>Gives the file the string <paramref name="value"/> names in a document it is embedded in, whatever its extension.</summary>
    public static LinkedFile OfEmbedded(PdfString value) => new(Unfoldered(value.ToText()), PdfOpenParameters.None) { IsEmbedded = true };

    /// <summary>Gives the segments of <paramref name="path"/>, <c>.</c>, <c>..</c> and empty ones worked out; none where the path is longer than <see cref="MaxPath"/> or one of them than <see cref="MaxSegment"/>.</summary>
    public static string[] Segments(string path)
    {
        if (path.Length > MaxPath)
        {
            return [];
        }

        var segments = new List<string>();

        foreach (var range in path.AsSpan().SplitAny('/', '\\'))
        {
            var segment = path.AsSpan(range);

            switch (segment)
            {
                case "" or ".":
                    break;
                case ".." when segments is [.., not ".."]:
                    segments.RemoveAt(segments.Count - 1);
                    break;
                case { Length: > MaxSegment }:
                    return [];
                default:
                    segments.Add(Composed(segment.ToString()));
                    break;
            }
        }

        return [.. segments];
    }

    /// <summary>
    /// Gives the file a path of a file specification names, or the address some producers write in its place. An address's open parameters are written after it by some
    /// producers, where a file's name may hold a number sign: they are read only after a name that ends in <c>.pdf</c>.
    /// </summary>
    public static LinkedFile? OfPath(PdfString value)
    {
        var path = value.ToText();

        // LibreOffice writes a link to a server so, where it is asked to open links with a PDF reader. A colon alone parts the
        // folders of an old Mac path.
        if (Scheme(path) is { } scheme && (scheme.Equals("file", StringComparison.OrdinalIgnoreCase) || path.AsSpan(scheme.Length + 1).StartsWith("//")))
        {
            return OfUri(value);
        }

        if (IsPdf(path))
        {
            return Of(path, string.Empty);
        }

        var hash = path.IndexOf(".pdf#", StringComparison.OrdinalIgnoreCase) + ".pdf".Length;
        return hash < ".pdf".Length ? null : Of(path[..hash], path[(hash + 1)..]);
    }

    private static LinkedFile? Of(string path, string parameters)
    {
        if (!IsPdf(path))
        {
            return null;
        }

        var opens = PdfOpenParameters.Parse(parameters);
        return new LinkedFile(path, opens)
        {
            IsWhole = path is ['/' or '\\', ..] or [_, ':', ..],
            WrittenName = opens.NamedDestination is null ? null : NameWritten(parameters),
        };
    }

    /// <summary>Gives the name <see cref="PdfOpenParameters.Parse(string)"/> reads in <paramref name="parameters"/>, as it is written there.</summary>
    private static string NameWritten(string parameters)
    {
        // A fragment without an equal sign is one name, whatever it holds.
        var written = parameters.TrimStart('#');

        if (!written.Contains('=', StringComparison.Ordinal))
        {
            return written;
        }

        foreach (var range in parameters.AsSpan().SplitAny('&', '#'))
        {
            var parameter = parameters.AsSpan(range);

            if (parameter.StartsWith("ef=", StringComparison.OrdinalIgnoreCase))
            {
                break;
            }

            if (parameter.StartsWith("nameddest=", StringComparison.OrdinalIgnoreCase) && parameter.Length > "nameddest=".Length)
            {
                written = parameter["nameddest=".Length..].ToString();
            }
        }

        return written;
    }

    /// <summary>Gives the last segment of <paramref name="path"/>, as it is written; empty for none.</summary>
    private static string NameOf(string path)
    {
        var name = path.AsSpan().TrimEnd(['/', '\\']);
        return name[(name.LastIndexOfAny('/', '\\') + 1)..].ToString();
    }

    /// <summary>Gives the name of the file at <paramref name="path"/>; null where it has none, or one longer than <see cref="MaxSegment"/>, which is not copied.</summary>
    public static string? FileNameOf(string path)
    {
        var name = path.AsSpan().TrimEnd(['/', '\\']);
        name = name[(name.LastIndexOfAny('/', '\\') + 1)..];
        return name.IsWhiteSpace() || name.Length > MaxSegment ? null : name.Length == path.Length ? path : name.ToString();
    }

    /// <summary>
    /// Gives the scheme of <paramref name="uri"/> (RFC 3986, 3.1), null for a relative one. A single letter is a drive's, not a
    /// scheme's: Windows producers write <c>C:\pieces\a.pdf</c> as an address.
    /// </summary>
    private static string? Scheme(string uri)
    {
        var colon = uri.IndexOf(':', StringComparison.Ordinal);

        if (colon < 2 || !char.IsAsciiLetter(uri[0]))
        {
            return null;
        }

        foreach (var letter in uri.AsSpan(1, colon - 1))
        {
            if (!char.IsAsciiLetterOrDigit(letter) && letter is not ('+' or '-' or '.'))
            {
                return null;
            }
        }

        return uri[..colon];
    }

    /// <summary>Gives <paramref name="name"/> without the folder a portfolio's key starts with, its number between angle brackets (ISO 32000-2, 12.3.5).</summary>
    private static string Unfoldered(string name) =>
        name.StartsWith('<') && name.IndexOf('>', StringComparison.Ordinal) is > 0 and var end
        && int.TryParse(name.AsSpan(1, end - 1), NumberStyles.None, CultureInfo.InvariantCulture, out _)
            ? name[(end + 1)..]
            : name;

    private static bool IsPdf(string path) => path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase);

    /// <summary>Gives <paramref name="text"/> composed (NFC); as it is where it holds half a character or U+FFFE, which .NET composes nothing with, or more marks in a row than <see cref="MaxMarks"/>, whose order costs the square of their number.</summary>
    private static string Composed(string text)
    {
        if (Ascii.IsValid(text))
        {
            return text;
        }

        var marks = 0;

        foreach (var rune in text.EnumerateRunes())
        {
            marks = Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark ? marks + 1 : 0;

            if (rune == Rune.ReplacementChar || rune.Value == 0xFFFE || marks > MaxMarks)
            {
                return text;
            }
        }

        return text.Normalize(NormalizationForm.FormC);
    }
}
