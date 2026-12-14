using System.Buffers;
using System.Text;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Resolves a URI reference against a base URI as RFC 3986 does it (5.2): the reference's parts parsed by the expression of
/// its appendix B, the paths merged and their dot segments removed, nothing else normalized — no case, no escape, no
/// default port —, so that a viewer reads the URI written as it read the reference against the base.
/// </summary>
/// <remarks>
/// Text is a URI's bytes, a character each: ISO 32000 writes a URI as an ASCII string, and a byte past ASCII is kept as it
/// is. Each step reads its text once, forward, or takes back from what it wrote no more than it wrote: a reference of any
/// length is resolved in time and memory that follow its length and the base's.
/// </remarks>
internal static class UriReference
{
    private static readonly SearchValues<char> SchemeEnds = SearchValues.Create(":/?#");
    private static readonly SearchValues<byte> SchemeEndBytes = SearchValues.Create(":/?#"u8);

    /// <summary>
    /// Gets whether <paramref name="text"/> begins with a scheme, as RFC 3986's appendix B reads one: a colon before any
    /// <c>/</c>, <c>?</c> or <c>#</c>, after at least one character. Such a reference is resolved by no base.
    /// </summary>
    public static bool HasScheme(ReadOnlySpan<char> text)
    {
        var end = text.IndexOfAny(SchemeEnds);
        return end > 0 && text[end] == ':';
    }

    /// <summary>Gets whether <paramref name="text"/>, a URI's bytes, begins with a scheme, as <see cref="HasScheme(ReadOnlySpan{char})"/> tells.</summary>
    public static bool HasScheme(ReadOnlySpan<byte> text)
    {
        var end = text.IndexOfAny(SchemeEndBytes);
        return end > 0 && text[end] == (byte)':';
    }

    /// <summary>
    /// Gives the most characters <see cref="Resolve"/> writes for <paramref name="reference"/> against
    /// <paramref name="baseUri"/>: both lengths, and the two it may add — a slash where an authority has no path, or the
    /// <c>/.</c> it puts before a path that would read as an authority.
    /// </summary>
    public static long MostResolved(int baseUri, int reference) => (long)baseUri + reference + 2;

    /// <summary>Gives <paramref name="reference"/>, which has no scheme, resolved against <paramref name="baseUri"/>, which has one.</summary>
    public static string Resolve(string baseUri, string reference)
    {
        var b = Parts.Of(baseUri);
        var r = Parts.Of(reference);
        var result = new StringBuilder((int)Math.Min(MostResolved(baseUri.Length, reference.Length), int.MaxValue));
        _ = result.Append(baseUri.AsSpan(0, b.SchemeEnd)).Append(':');

        if (r.HasAuthority)
        {
            Authority(result, reference, r);
            RemoveDotSegments(result, r.Path(reference));
            Query(result, reference, r);
        }
        else
        {
            Authority(result, baseUri, b);
            var start = result.Length;

            if (r.PathLength == 0)
            {
                _ = result.Append(b.Path(baseUri));
                Query(result, r.HasQuery ? reference : baseUri, r.HasQuery ? r : b);
            }
            else
            {
                var path = r.Path(reference);

                if (path[0] == '/')
                {
                    RemoveDotSegments(result, path);
                }
                else
                {
                    // RFC 3986, 5.2.3: the base's path up to its last slash, or a slash where an authority has no path.
                    var basePath = b.Path(baseUri);
                    var merged = b.HasAuthority && basePath.IsEmpty
                        ? string.Concat("/", path)
                        : string.Concat(basePath[..(basePath.LastIndexOf('/') + 1)], path);
                    RemoveDotSegments(result, merged);
                }

                Query(result, reference, r);
            }

            // Where no authority is, a path that begins with two slashes would read back as one: "/." before it reads back as
            // the same path, as the WHATWG URL standard writes such a path.
            if (!b.HasAuthority && result.Length - start > 1 && result[start] == '/' && result[start + 1] == '/')
            {
                _ = result.Insert(start, "/.");
            }
        }

        if (r.HasFragment)
        {
            _ = result.Append('#').Append(reference.AsSpan(r.FragmentStart));
        }

        return result.ToString();
    }

    private static void Authority(StringBuilder result, string text, Parts parts)
    {
        if (parts.HasAuthority)
        {
            _ = result.Append("//").Append(text.AsSpan(parts.AuthorityStart, parts.PathStart - parts.AuthorityStart));
        }
    }

    private static void Query(StringBuilder result, string text, Parts parts)
    {
        if (parts.HasQuery)
        {
            _ = result.Append('?').Append(text.AsSpan(parts.QueryStart, parts.QueryEnd - parts.QueryStart));
        }
    }

    /// <summary>
    /// Appends <paramref name="path"/> to <paramref name="output"/> with its dot segments removed (RFC 3986, 5.2.4), the
    /// output's text before it untouched: each step consumes input, and one that takes a segment back from the output takes
    /// no more than an earlier step gave it.
    /// </summary>
    private static void RemoveDotSegments(StringBuilder output, ReadOnlySpan<char> path)
    {
        var floor = output.Length;
        var input = path;

        while (!input.IsEmpty)
        {
            if (input.StartsWith("../", StringComparison.Ordinal))
            {
                input = input[3..];
            }
            else if (input.StartsWith("./", StringComparison.Ordinal))
            {
                input = input[2..];
            }
            else if (input.StartsWith("/./", StringComparison.Ordinal))
            {
                input = input[2..];
            }
            else if (input.SequenceEqual("/."))
            {
                input = "/";
            }
            else if (input.StartsWith("/../", StringComparison.Ordinal) || input.SequenceEqual("/.."))
            {
                input = input.Length == 3 ? "/" : input[3..];
                var last = output.Length - 1;

                while (last >= floor && output[last] != '/')
                {
                    last--;
                }

                output.Length = Math.Max(last, floor);
            }
            else if (input.SequenceEqual(".") || input.SequenceEqual(".."))
            {
                input = [];
            }
            else
            {
                var next = input[1..].IndexOf('/');
                var segment = next < 0 ? input.Length : next + 1;
                _ = output.Append(input[..segment]);
                input = input[segment..];
            }
        }
    }

    /// <summary>Where the parts of a URI reference lie, as RFC 3986's appendix B parses one.</summary>
    private readonly record struct Parts(
        int SchemeEnd, int AuthorityStart, int PathStart, int PathEnd, int QueryStart, int QueryEnd, int FragmentStart)
    {
        public bool HasAuthority => AuthorityStart >= 0;

        public bool HasQuery => QueryStart >= 0;

        public bool HasFragment => FragmentStart >= 0;

        public int PathLength => PathEnd - PathStart;

        public ReadOnlySpan<char> Path(string text) => text.AsSpan(PathStart, PathLength);

        public static Parts Of(string text)
        {
            var span = text.AsSpan();
            var fragment = span.IndexOf('#');
            var end = fragment < 0 ? span.Length : fragment;
            var at = HasScheme(span[..end]) ? span.IndexOf(':') : -1;
            var schemeEnd = at;
            at++;
            var authority = -1;

            if (span[at..end].StartsWith("//", StringComparison.Ordinal))
            {
                authority = at + 2;
                var close = span[authority..end].IndexOfAny('/', '?');
                at = close < 0 ? end : authority + close;
            }

            var question = span[at..end].IndexOf('?');
            var pathEnd = question < 0 ? end : at + question;
            return new Parts(
                schemeEnd,
                authority,
                at,
                pathEnd,
                question < 0 ? -1 : pathEnd + 1,
                end,
                fragment < 0 ? -1 : fragment + 1);
        }
    }
}
