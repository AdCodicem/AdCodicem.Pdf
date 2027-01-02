using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Boxes;

/// <summary>What an element gives to the margins of the pages, from the one it comes to on (CSS GCPM 3, section 1).</summary>
/// <param name="Name">The name the margins ask for it by.</param>
internal closed record PageAssignment(string Name);

/// <summary>An element that is in the margins and not in the flow (section 1.2).</summary>
/// <param name="Name">The name of <c>running()</c>.</param>
/// <param name="Box">The element.</param>
/// <param name="Length">How much there is in it, which each page it is on has again: characters, and one for each node.</param>
/// <param name="HasPageCounters">Whether a counter of the pages is in it, so that it is another on each.</param>
internal sealed record RunningElement(string Name, Box Box, long Length, bool HasPageCounters) : PageAssignment(Name);

/// <summary>A text set by <c>string-set</c> (section 1.1).</summary>
/// <param name="Name">Its name.</param>
internal sealed record NamedString(string Name) : PageAssignment(Name)
{
    /// <summary>Gets or sets the text, known once all there is in the element is read.</summary>
    internal IReadOnlyList<StringPart> Parts { get; set; } = [];
}

/// <summary>A part of a text: letters, or a function whose value is known later.</summary>
internal union StringPart(string, FunctionValue);
