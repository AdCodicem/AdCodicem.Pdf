using System.Buffers;
using System.Collections.Frozen;
using AngleSharp.Dom;

namespace AdCodicem.Pdf.Html.Parsing;

/// <summary>Finds what a browser would run in a document, which the engine does not, to report it.</summary>
internal static class ScriptFinder
{
    /// <summary>
    /// The attributes of an event that any element has: those of the HTML Standard (the list of event handler content attributes, and <c>onabort</c>, 8.1.8.2), of Pointer
    /// Events, of CSS Animations and Transitions, of Touch Events and of the Selection API.
    /// </summary>
    private static readonly FrozenSet<string> Events = FrozenSet.Create(
        StringComparer.Ordinal,
        "onabort", "onanimationcancel", "onanimationend", "onanimationiteration", "onanimationstart", "onauxclick", "onbeforeinput", "onbeforematch", "onbeforetoggle", "onblur",
        "oncancel", "oncanplay", "oncanplaythrough", "onchange", "onclick", "onclose", "oncommand", "oncontextlost", "oncontextmenu", "oncontextrestored", "oncopy", "oncuechange",
        "oncut", "ondblclick", "ondrag", "ondragend", "ondragenter", "ondragleave", "ondragover", "ondragstart", "ondrop", "ondurationchange", "onemptied", "onended", "onerror",
        "onfocus", "onformdata", "ongotpointercapture", "oninput", "oninvalid", "onkeydown", "onkeypress", "onkeyup", "onload", "onloadeddata", "onloadedmetadata", "onloadstart",
        "onlostpointercapture", "onmousedown", "onmouseenter", "onmouseleave", "onmousemove", "onmouseout", "onmouseover", "onmouseup", "onpaste", "onpause", "onplay",
        "onplaying", "onpointercancel", "onpointerdown", "onpointerenter", "onpointerleave", "onpointermove", "onpointerout", "onpointerover", "onpointerrawupdate", "onpointerup",
        "onprogress", "onratechange", "onreset", "onresize", "onscroll", "onscrollend", "onsecuritypolicyviolation", "onseeked", "onseeking", "onselect", "onselectionchange",
        "onselectstart", "onslotchange", "onstalled", "onsubmit", "onsuspend", "ontimeupdate", "ontoggle", "ontouchcancel", "ontouchend", "ontouchmove", "ontouchstart",
        "ontransitioncancel", "ontransitionend", "ontransitionrun", "ontransitionstart", "onvolumechange", "onwaiting", "onwebkitanimationend", "onwebkitanimationiteration",
        "onwebkitanimationstart", "onwebkittransitionend", "onwheel");

    /// <summary>Those of the window, which the body alone has, or the frames in its place.</summary>
    private static readonly FrozenSet<string> WindowEvents = FrozenSet.Create(
        StringComparer.Ordinal,
        "onafterprint", "onbeforeprint", "onbeforeunload", "onhashchange", "onlanguagechange", "onmessage", "onmessageerror", "onoffline", "ononline", "onpagehide",
        "onpagereveal", "onpageshow", "onpageswap", "onpopstate", "onrejectionhandled", "onstorage", "onunhandledrejection", "onunload");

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

            if (IsEvent(element, attribute.Name))
            {
                return "The script of an event's attribute, such as \"onclick\", is not run.";
            }

            if (IsFollowed(element, attribute.Name) && IsScript(attribute.Value))
            {
                return "The script of a \"javascript:\" address is not run.";
            }
        }

        return null;
    }

    /// <summary>Tells an attribute whose script runs at an event; SVG has three more, of its animations.</summary>
    private static bool IsEvent(IElement element, string name) =>
        Events.Contains(name)
        || (element.LocalName is "body" or "frameset" && WindowEvents.Contains(name))
        || (name is "onbegin" or "onend" or "onrepeat" && element.NamespaceUri == NamespaceNames.SvgUri);

    /// <summary>Tells an attribute whose address a browser goes to, and runs where it is a script.</summary>
    private static bool IsFollowed(IElement element, string name) => (element.LocalName, name) is
        ("a" or "area", "href") or ("iframe" or "frame" or "embed", "src") or ("object", "data") or ("form", "action") or ("button" or "input", "formaction")
        || (element.LocalName is "a" && name is "xlink:href" && element.NamespaceUri == NamespaceNames.SvgUri);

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
