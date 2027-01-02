namespace AdCodicem.Pdf.Html.Style;

/// <summary>
/// The computed value of every property of an element, in groups that elements share where they are equal. Immutable. Lengths are in CSS pixels; what
/// is left to the layout is what a share is of, <c>auto</c>, and <c>currentcolor</c>.
/// </summary>
internal sealed partial class ComputedStyle
{
    private readonly StyleGroup[] _groups;

    /// <summary>Makes a style.</summary>
    /// <param name="groups">Its groups, in the order of <see cref="StyleGroupId"/>, which are the style's from then on.</param>
    /// <param name="customProperties">Its custom properties.</param>
    /// <param name="fontSizeOrigin">Where its font size comes from.</param>
    /// <param name="parent">The style of its parent; null for the root.</param>
    internal ComputedStyle(StyleGroup[] groups, CustomPropertyMap customProperties, FontSizeOrigin fontSizeOrigin, ComputedStyle? parent)
    {
        FontSizeOrigin = fontSizeOrigin;
        _groups = groups;
        CustomProperties = customProperties;
        Root = parent?.Root ?? this;
        HasBlockChildren = Box.Display is Keyword.Flex or Keyword.InlineFlex or Keyword.Grid or Keyword.InlineGrid
            || (Box.Display == Keyword.Contents && parent?.HasBlockChildren == true);
    }

    private ComputedStyle(ComputedStyle other, StyleGroup[] groups)
    {
        (_groups, CustomProperties, FontSizeOrigin, Root) = (groups, other.CustomProperties, other.FontSizeOrigin, other.Root);
        HasBlockChildren = other.HasBlockChildren;
    }

    /// <summary>Gets the custom properties.</summary>
    internal CustomPropertyMap CustomProperties { get; }

    /// <summary>Gets where the font size comes from.</summary>
    internal FontSizeOrigin FontSizeOrigin { get; }

    /// <summary>Gets the style of the root element, its own for that element.</summary>
    internal ComputedStyle Root { get; }

    /// <summary>Gets whether the text goes from right to left.</summary>
    internal bool IsRightToLeft => Text.Direction == Keyword.Rtl;

    /// <summary>Gets whether its box would be in a line, were it not out of the flow, which makes a block of it (CSS Display 3, section 2.7).</summary>
    internal bool WouldBeInLine { get; init; }

    /// <summary>
    /// Gets whether its children are the items of a flexible box or of a grid, which are blocks whatever they ask for: those of an element without a box
    /// are in the box its parent's are in (CSS Flexible Box Layout 1, section 4).
    /// </summary>
    internal bool HasBlockChildren { get; }

    /// <summary>Gets a group.</summary>
    /// <param name="group">Which.</param>
    /// <returns>The group.</returns>
    internal StyleGroup this[StyleGroupId group] => _groups[(int)group];

    /// <summary>Gets the computed value of a property.</summary>
    /// <param name="property">The property, a longhand.</param>
    /// <returns>The value.</returns>
    internal StyleValue this[PropertyId property]
    {
        get
        {
            var longhand = PropertyTable.GetLonghand(property);

            return _groups[(int)longhand.Group][longhand.Slot];
        }
    }

    /// <summary>Gives the style of a box that has a part of what its element asks for: this one, with other values in a group.</summary>
    /// <param name="values">The values, each of a longhand of one group.</param>
    /// <returns>The style.</returns>
    internal ComputedStyle With(params ReadOnlySpan<(PropertyId Property, StyleValue Value)> values)
    {
        var group = PropertyTable.GetLonghand(values[0].Property).Group;
        var groups = (StyleGroup[])_groups.Clone();
        groups[(int)group] = groups[(int)group].With(values);

        return new ComputedStyle(this, groups);
    }

    /// <summary>Gives the color a property of this style has.</summary>
    /// <param name="color">Its value: a color, or <c>currentcolor</c>.</param>
    /// <returns>The color.</returns>
    internal ColorValue ColorOf(StyleValue color) => color as ColorValue ?? (ColorValue)Text.Color;
}
