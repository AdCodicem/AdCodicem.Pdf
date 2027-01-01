using AngleSharp.Dom;

namespace AdCodicem.Pdf.Html.Css;

/// <summary>
/// What selectors ask of an element, in numbers: its name, its classes and its place among the elements, each an index in its
/// <see cref="ElementTree"/> or a number of its <see cref="CssNames"/>.
/// </summary>
internal struct CssElement
{
    /// <summary>The element itself, whose attributes are asked of it.</summary>
    internal IElement Source;

    /// <summary>The index of its parent, or -1 for the root.</summary>
    internal int Parent;

    /// <summary>The index of the element before it, of the same parent, or -1.</summary>
    internal int Previous;

    /// <summary>The index of the element after it, of the same parent, or -1.</summary>
    internal int Next;

    /// <summary>The index past the last of its descendants, which follow it: its first child, where it has one, is the next.</summary>
    internal int End;

    /// <summary>Its place among the elements of its parent, from 1.</summary>
    internal int Place;

    /// <summary>How many elements it is the parent of.</summary>
    internal int ChildCount;

    /// <summary>Its local name.</summary>
    internal int Name;

    /// <summary>Its namespace.</summary>
    internal int Namespace;

    /// <summary>Its id, or <see cref="CssNames.None"/>.</summary>
    internal int Id;

    /// <summary>The marks of the names of its ancestors.</summary>
    internal CssAncestors Ancestors;

    /// <summary>The marks of its own names and of those of its ancestors: what it leaves to the elements in it.</summary>
    internal CssAncestors Marks;

    /// <summary>The index of its first attribute in <see cref="ElementTree.AttributesOf"/>.</summary>
    internal int AttributeStart;

    /// <summary>How many attributes it has.</summary>
    internal int AttributeCount;

    /// <summary>The index of its first class in <see cref="ElementTree.ClassesOf"/>.</summary>
    internal int ClassStart;

    /// <summary>How many classes it has.</summary>
    internal int ClassCount;

    /// <summary>The language its text is in, as its nearest <c>lang</c> says, or <see cref="CssNames.None"/> where nothing does.</summary>
    internal int Language;

    /// <summary>Whether it is an element of HTML, whose names are compared in lowercase.</summary>
    internal bool IsHtml;

    /// <summary>Whether it has an element or a text of a character or more in it.</summary>
    internal bool HasContent;
}
