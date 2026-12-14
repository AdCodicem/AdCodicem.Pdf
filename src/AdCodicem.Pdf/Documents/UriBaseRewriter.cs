using System.Globalization;
using System.Text;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Makes each relative URI action of a part absolute against the base its document gives (<c>/URI /Base</c>; ISO 32000-1,
/// 12.6.4.7 and Table 206), as the part is copied: once the part is in a document whose base is another, or none, the base
/// its links were written against is gone (M06, *Catalog structures*). Given no base, it counts the part's relative URI
/// actions, which then read against the output's.
/// </summary>
/// <remarks>
/// <para>
/// A URI action is a dictionary whose <c>/S</c> is <c>/URI</c>, written direct or as an object of its own; one whose <c>/URI</c> has no scheme is relative (RFC 3986,
/// appendix B) and resolved as RFC 3986 resolves it (<see cref="UriReference"/>), written as a string of its own in place of
/// the one, or the reference to it, it held. The action may lie anywhere in a value the copier writes — a link's
/// <c>/A</c>, an outline item's, an entry of <c>/AA</c>, a <c>/Next</c> —, which is walked over its direct containers,
/// each entered once however often the value holds it. An empty <c>/URI</c>, which leads nowhere, and one that begins with
/// a byte order mark, which is text, are carried as written. An <c>/S</c> or a <c>/URI</c> written as an object of its own
/// is read and judged once for the part, however many actions name it.
/// </para>
/// <para>
/// Each resolution reads and writes the base again: the resolutions of a part, each counted at the most it may write — the
/// base's length and the reference's, and two —, take no more than one object may (<see cref="PdfReaderLimits.MaxObjectLength"/>)
/// in all, so that a short file of many relative actions and a long base costs no more than that. The first resolution
/// that would take them past it is reported under <c>limit.object</c> on the part's document, and it and the part's
/// relative actions the copy reaches after it are carried as written.
/// </para>
/// </remarks>
internal sealed class UriBaseRewriter : ICopyRewriter
{
    private static readonly PdfName S = PdfName.Get("S");
    private static readonly PdfName Uri = PdfName.Get("URI");
    private static readonly PdfName Base = PdfName.Get("Base");

    private readonly string? _base;
    private readonly PdfLimitGuard _guard;
    /// <summary>What a counting rewriter keeps of a relative <c>/URI</c> written as an object of its own: the verdict, not the string.</summary>
    private static readonly PdfString Counted = new(Array.Empty<byte>());

    private readonly Dictionary<PdfObjectId, PdfString?> _indirect = [];
    private readonly Dictionary<PdfObjectId, bool> _types = [];
    private readonly ContainerWalk _walk = new();
    private long _spent;

    /// <summary>
    /// Initializes a rewriter that resolves against <paramref name="baseUri"/>, which has a scheme and no fragment, under
    /// <paramref name="guard"/>, the part's document's; or, given no base, counts.
    /// </summary>
    public UriBaseRewriter(string? baseUri, PdfLimitGuard guard)
    {
        _base = baseUri;
        _guard = guard;
    }

    /// <summary>Gets whether the rewriter resolves, rather than counts.</summary>
    public bool Resolves => _base is not null;

    /// <summary>Gets how many relative URI actions were made absolute, or, given no base, counted.</summary>
    public int Relative { get; private set; }

    /// <summary>Gets whether the resolutions reached <see cref="PdfReaderLimits.MaxObjectLength"/>, the rest carried as written.</summary>
    public bool Bounded { get; private set; }

    /// <summary>Gives the base <paramref name="uri"/>, a document's <c>/URI</c> dictionary, holds as a string, one that resolves a reference or not; null where it holds none.</summary>
    public static PdfString? BaseString(PdfObject? uri) => (uri?.Resolve() as PdfDictionary).Get(Base) as PdfString;

    /// <summary>
    /// Gives the base <paramref name="uri"/>, a document's <c>/URI</c> dictionary, holds: its <c>/Base</c>, a string that
    /// begins with a scheme as RFC 3986 writes one (3.1) of two characters or more, and holds no control byte and no
    /// backslash, its fragment left out; null where it gives none that resolves a reference. A one-letter scheme or a
    /// backslash is a Windows path's, which no URI resolution reads as one. A byte past ASCII, or a space, is kept as it is,
    /// as a viewer reads it from the base.
    /// </summary>
    public static string? BaseOf(PdfObject? uri)
    {
        if (BaseString(uri) is not { } written)
        {
            return null;
        }

        var bytes = written.Bytes.Span;

        if (!BeginsWithScheme(bytes) || bytes.ContainsAnyInRange((byte)0, (byte)0x1F) || bytes.Contains((byte)0x7F)
            || bytes.Contains((byte)'\\'))
        {
            return null;
        }

        var fragment = bytes.IndexOf((byte)'#');
        return Encoding.Latin1.GetString(fragment < 0 ? bytes : bytes[..fragment]);
    }

    /// <inheritdoc/>
    public PdfObject Rewrite(PdfObject value)
    {
        if (value is not (PdfDictionary or PdfArray) || Bounded)
        {
            return value;
        }

        if (_base is null)
        {
            _ = Walk(value, null);
            return value;
        }

        if (!Walk(value, null))
        {
            return value;
        }

        PdfObject copy = value is PdfDictionary dictionary ? dictionary.Clone() : ((PdfArray)value).Clone();
        _ = Walk(copy, _base);
        return copy;
    }

    private static ReadOnlySpan<byte> Utf16Mark => [0xFE, 0xFF];

    private static ReadOnlySpan<byte> Utf8Mark => [0xEF, 0xBB, 0xBF];

    /// <summary>Gets whether <paramref name="text"/> begins with a scheme of two characters or more and its colon (RFC 3986, 3.1).</summary>
    private static bool BeginsWithScheme(ReadOnlySpan<byte> text)
    {
        var colon = text.IndexOf((byte)':');

        if (colon < 2 || !char.IsAsciiLetter((char)text[0]))
        {
            return false;
        }

        foreach (var character in text[1..colon])
        {
            if (!char.IsAsciiLetterOrDigit((char)character) && character is not ((byte)'+' or (byte)'-' or (byte)'.'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Gets whether <paramref name="text"/> begins with a byte order mark: a text string, not a URI.</summary>
    private static bool IsText(ReadOnlySpan<byte> text) => text.StartsWith(Utf16Mark) || text.StartsWith(Utf8Mark);

    /// <summary>Gets whether <paramref name="reference"/>, a URI action's <c>/URI</c>, is relative: not empty, no scheme, no text.</summary>
    private static bool IsRelative(ReadOnlySpan<byte> reference) =>
        !reference.IsEmpty && !UriReference.HasScheme(reference) && !IsText(reference);

    /// <summary>
    /// Walks <paramref name="value"/>'s direct containers for a relative URI action. Given <paramref name="baseUri"/>, it
    /// resolves each in place, <paramref name="value"/> being a copy of the caller's own, within the bound; given none, it
    /// tells whether one is there, or, where the rewriter only counts, counts each.
    /// </summary>
    private bool Walk(PdfObject value, string? baseUri)
    {
        try
        {
            return WalkFrom(value, baseUri);
        }
        finally
        {
            _walk.End();
        }
    }

    /// <summary>The walk <see cref="Walk"/> makes, its memory empty when it starts.</summary>
    private bool WalkFrom(PdfObject value, string? baseUri)
    {
        var found = false;
        _walk.Push(value);

        while (_walk.TryPop(out var container))
        {
            switch (container)
            {
                case PdfDictionary dictionary:
                    if (IsUriAction(dictionary) && RelativeOf(dictionary) is { } written)
                    {
                        if (baseUri is not null)
                        {
                            if (!Resolve(dictionary, written, baseUri))
                            {
                                return true;
                            }
                        }
                        else if (Resolves)
                        {
                            return true;
                        }
                        else
                        {
                            Relative++;
                        }

                        found = true;
                    }

                    foreach (var (_, entry) in dictionary)
                    {
                        _walk.Push(entry);
                    }

                    break;
                case PdfArray array:
                    for (var i = 0; i < array.Count; i++)
                    {
                        _walk.Push(array[i]);
                    }

                    break;
            }
        }

        return found;
    }

    /// <summary>
    /// Writes <paramref name="written"/>, <paramref name="action"/>'s relative <c>/URI</c>, resolved against
    /// <paramref name="baseUri"/>; or, where that could take what the resolutions wrote past the bound, reports it and
    /// gives false, the action and the rest carried as written.
    /// </summary>
    /// <exception cref="Diagnostics.PdfLimitExceededException">The bound was reached and the part's document opened to throw on one.</exception>
    private bool Resolve(PdfDictionary action, PdfString written, string baseUri)
    {
        var reference = written.Bytes.Span;
        var bound = _guard.Bound(PdfLimit.Object);
        var most = UriReference.MostResolved(baseUri.Length, reference.Length);

        if (_spent + most > bound)
        {
            Bounded = true;
            _guard.Reach(
                PdfLimit.Object,
                null,
                string.Create(CultureInfo.InvariantCulture, $"The relative URI actions made absolute against the part's base URI may write, with the next one, more than the {bound} bytes one object may take: it and the part's relative URI actions after it are carried as written."),
                -1);
            return false;
        }

        // What a resolution reads and makes follows the base's length and the reference's, however short its result.
        _spent += most;
        action.Set(Uri, new PdfString(Encoding.Latin1.GetBytes(UriReference.Resolve(baseUri, Encoding.Latin1.GetString(reference)))));
        Relative++;
        return true;
    }

    /// <summary>Gets whether <paramref name="dictionary"/>'s <c>/S</c> is <c>/URI</c>: one written as an object of its own judged once.</summary>
    private bool IsUriAction(PdfDictionary dictionary)
    {
        switch (dictionary.GetRaw(S))
        {
            case PdfName type:
                return type == Uri;
            case PdfReference reference:
                if (!_types.TryGetValue(reference.Id, out var known))
                {
                    known = reference.Resolve() is PdfName held && held == Uri;
                    _types.Add(reference.Id, known);
                }

                return known;
            default:
                return false;
        }
    }

    /// <summary>
    /// Gives <paramref name="action"/>'s <c>/URI</c> where it is relative, or null: one written as an object of its own read
    /// and judged once, the judgment looked up before anything is read again, and kept only where it is resolved.
    /// </summary>
    private PdfString? RelativeOf(PdfDictionary action)
    {
        switch (action.GetRaw(Uri))
        {
            case PdfString written:
                return IsRelative(written.Bytes.Span) ? written : null;
            case PdfReference reference:
                if (!_indirect.TryGetValue(reference.Id, out var known))
                {
                    known = reference.Resolve() is PdfString held && IsRelative(held.Bytes.Span) ? Resolves ? held : Counted : null;
                    _indirect.Add(reference.Id, known);
                }

                return known;
            default:
                return null;
        }
    }
}
