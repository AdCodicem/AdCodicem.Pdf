using System.Buffers;
using AngleSharp.Dom;

namespace AdCodicem.Pdf.Html.Parsing;

/// <summary>Finds what a browser would run in a document, which the engine does not, to report it.</summary>
internal static class ScriptFinder
{
    /// <summary>The attributes whose value a browser follows as an address.</summary>
    private static readonly string[] Addresses = ["href", "src", "action", "formaction", "data", "xlink:href"];

    /// <summary>The types of a script that runs (WHATWG MIME Sniffing, 4.6), and that of a module; any other holds data.</summary>
    private static readonly HashSet<string> ScriptTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "module",
        "application/ecmascript", "application/javascript", "application/x-ecmascript", "application/x-javascript",
        "text/ecmascript", "text/javascript", "text/javascript1.0", "text/javascript1.1", "text/javascript1.2", "text/javascript1.3",
        "text/javascript1.4", "text/javascript1.5", "text/jscript", "text/livescript", "text/x-ecmascript", "text/x-javascript",
    };

    /// <summary>The characters an address is stripped of at its start, before its scheme is read: C0 controls and the space.</summary>
    private static readonly SearchValues<char> Leading = SearchValues.Create([.. Enumerable.Range(0, 0x21).Select(static code => (char)code)]);

    /// <summary>Finds the script of an element, its content excepted.</summary>
    /// <param name="element">The element.</param>
    /// <returns>What to report; null for an element with none.</returns>
    public static string? Find(IElement element)
    {
        if (element.LocalName is "script")
        {
            return Runs(element) ? "The script is not run: what it would have drawn is missing." : null;
        }

        // The indexer allocates no enumerator, and an element has as many attributes as whoever wrote it wishes: the loop is theirs, and linear.
        for (var index = 0; index < element.Attributes.Length; index++)
        {
            if (element.Attributes[index] is not { } attribute)
            {
                continue;
            }

            if (attribute.Name.Length > 2 && attribute.Name.StartsWith("on", StringComparison.Ordinal))
            {
                return "The script of an attribute whose name starts with \"on\" is not run.";
            }

            if (Addresses.Contains(attribute.Name, StringComparer.Ordinal) && IsScript(attribute.Value))
            {
                return "The script of a \"javascript:\" address is not run.";
            }
        }

        return null;
    }

    private static bool Runs(IElement script) =>
        script.GetAttribute("type") is not { } type || string.IsNullOrEmpty(type) || ScriptTypes.Contains(type.Trim(' ', '\t', '\n', '\f', '\r'));

    /// <summary>Tells an address whose scheme is <c>javascript</c>, read as the URL Standard has it: tabs and line breaks are no part of it.</summary>
    private static bool IsScript(string address)
    {
        const string Scheme = "javascript:";
        var start = address.AsSpan().IndexOfAnyExcept(Leading);
        var matched = 0;

        for (var index = Math.Max(start, 0); index < address.Length && matched < Scheme.Length; index++)
        {
            if (address[index] is '\t' or '\n' or '\r')
            {
                continue;
            }

            if (char.ToLowerInvariant(address[index]) != Scheme[matched])
            {
                return false;
            }

            matched++;
        }

        return matched == Scheme.Length;
    }
}
