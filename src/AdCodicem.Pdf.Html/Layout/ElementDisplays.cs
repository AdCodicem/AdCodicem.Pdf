using AngleSharp.Dom;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>Gives each element its <see cref="ElementDisplay"/>.</summary>
internal static class ElementDisplays
{
    /// <summary>Gives how an element takes part in the layout, as the HTML Standard suggests it (15, Rendering).</summary>
    public static ElementDisplay Of(IElement element) => element.HasAttribute("hidden") ? ElementDisplay.None : element.LocalName switch
    {
        "area" or "base" or "datalist" or "head" or "link" or "meta" or "noembed" or "noframes" or "param" or "rp" or "script" or "style" or "template" or "title"
            or "audio" or "iframe" or "math" or "svg" or "video" => ElementDisplay.None,
        "address" or "article" or "aside" or "blockquote" or "body" or "caption" or "center" or "dd" or "details" or "dialog" or "dir" or "div" or "dl" or "dt"
            or "fieldset" or "figcaption" or "figure" or "footer" or "form" or "h1" or "h2" or "h3" or "h4" or "h5" or "h6" or "header" or "hgroup" or "hr" or "html"
            or "legend" or "li" or "listing" or "main" or "menu" or "nav" or "ol" or "optgroup" or "option" or "p" or "plaintext" or "pre" or "search" or "section"
            or "summary" or "table" or "tbody" or "td" or "tfoot" or "th" or "thead" or "tr" or "ul" or "xmp" => ElementDisplay.Block,
        _ => ElementDisplay.Inline,
    };
}
