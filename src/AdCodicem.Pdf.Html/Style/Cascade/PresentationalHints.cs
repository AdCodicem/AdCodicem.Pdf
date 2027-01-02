using System.Globalization;
using AdCodicem.Pdf.Html.Css;
using AdCodicem.Pdf.IO;
using AngleSharp.Dom;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>
/// What the attributes of HTML that say how an element looks declare for it (HTML, section 15.3), those a selector can read aside, which the stylesheet of hints
/// has. Documents laid out with tables, as those sent by mail are, have hardly anything else.
/// </summary>
/// <param name="tree">The document.</param>
/// <param name="source">Its name, which the addresses in its attributes are relative to.</param>
internal sealed class PresentationalHints(ElementTree tree, string source)
{
    private static readonly PropertyId[] BorderColors = [PropertyId.BorderTopColor, PropertyId.BorderRightColor, PropertyId.BorderBottomColor, PropertyId.BorderLeftColor];

    private readonly PropertyReader _reader = new();
    private readonly List<(PropertyId Property, DeclaredValue Value)> _values = [];
    private readonly List<StyleDeclaration> _declarations = [];
    private readonly Dictionary<Key, DeclarationBlock> _blocks = [];
    private readonly List<string?> _asked = [];
    private readonly Dictionary<int, CellGrid> _grids = new(SeededComparer.Instance);
    private readonly DeclarationBlock _link = LinkOf(tree);

    /// <summary>Gives what the attributes of an element declare.</summary>
    /// <param name="index">The element's index.</param>
    /// <returns>The declarations, the same block for elements whose attributes are the same.</returns>
    internal DeclarationBlock Of(int index)
    {
        ref readonly var element = ref tree[index];

        if (element is { IsHtml: true, AttributeCount: > 0, Source.LocalName: "a" or "area" })
        {
            return element.Source.HasAttribute("href") ? _link : DeclarationBlock.Empty;
        }

        if (!element.IsHtml || AttributesOf(element.Source.LocalName) is not { Length: > 0 } names)
        {
            return DeclarationBlock.Empty;
        }

        _asked.Clear();
        var isAsked = false;

        foreach (var name in names)
        {
            var value = element.AttributeCount == 0 ? null : element.Source.GetAttribute(name);
            _asked.Add(value);
            isAsked |= value is not null;
        }

        var grid = element.Source.LocalName is "td" or "th" ? GridOf(index) : CellGrid.None;

        if (!isAsked && grid == CellGrid.None)
        {
            return DeclarationBlock.Empty;
        }

        var key = new Key(element.Source.LocalName, [.. _asked], grid);

        if (_blocks.TryGetValue(key, out var block))
        {
            return block;
        }

        if (_blocks.Count == StyleInterner.MostKept)
        {
            _blocks.Clear();
        }

        _declarations.Clear();
        Read(key);
        block = DeclarationBlock.Of(_declarations);
        _blocks.Add(key, block);

        return block;
    }

    /// <summary>Gives the attributes of an element that are read here; the order is the one <see cref="Read(Key)"/> takes them in.</summary>
    private static string[] AttributesOf(string name) => name switch
    {
        "body" => Attributes.Body,
        "font" => Attributes.Font,
        "li" => Attributes.Item,
        "ol" => Attributes.List,
        "table" => Attributes.Table,
        "td" or "th" or "tr" or "thead" or "tbody" or "tfoot" or "col" or "colgroup" => Attributes.Cell,
        "hr" => Attributes.Rule,
        "marquee" => Attributes.Marquee,
        "img" or "embed" or "object" or "iframe" or "video" or "canvas" or "input" => Attributes.Image,
        _ => [],
    };

    private void Read(Key key)
    {
        var (name, values) = (key.Name, key.Values);

        switch (name)
        {
            case "body":
                AddMargin(values[0] ?? values[1], PropertyId.MarginTop, PropertyId.MarginBottom);
                AddMargin(values[2] ?? values[3], PropertyId.MarginLeft, PropertyId.MarginRight);
                AddImage(values[4]);
                AddColor(PropertyId.BackgroundColor, values[5]);
                AddColor(PropertyId.Color, values[6]);
                break;
            case "font":
                AddColor(PropertyId.Color, values[0]);
                AddText(PropertyId.FontFamily, values[1]);

                if (values[2] is { } size && LegacyValues.ReadFontSize(size) is { } keyword)
                {
                    Add(PropertyId.FontSize, Keywords.ValueOf(keyword));
                }

                break;
            case "li":
                AddCounter(PropertyId.CounterSet, values[0], change: 0);
                break;
            case "ol":
                AddCounter(PropertyId.CounterReset, values[0], change: -1);
                break;
            case "table":
                ReadTable(values);
                break;
            case "hr":
                ReadRule(values);
                break;
            case "marquee":
                AddColor(PropertyId.BackgroundColor, values[0]);
                Add(PropertyId.Width, values[1], LegacyValues.ReadDimension);
                Add(PropertyId.Height, values[2], LegacyValues.ReadDimension);
                AddSpace(values[3], values[4]);
                break;
            case "col" or "colgroup":
                // Browsers take the width of a group for that of its columns, as spreadsheets write it. What is a part of what is left, as in HTML 4, is no length.
                Add(PropertyId.Width, values[2], static text => text.Contains('*') ? null : LegacyValues.ReadDimension(text));
                break;
            case "td" or "th" or "tr" or "thead" or "tbody" or "tfoot":
                ReadCell(name, values, key.Grid);
                break;
            default:
                ReadImage(name, values);
                break;
        }
    }

    private void ReadTable(string?[] values)
    {
        if (values[0] is { } spacing && LegacyValues.ReadCount(spacing) is { } pixels)
        {
            AddText(PropertyId.BorderSpacing, string.Create(CultureInfo.InvariantCulture, $"{pixels}px"));
        }

        Add(PropertyId.Width, values[1], LegacyValues.ReadNonzeroDimension);
        Add(PropertyId.Height, values[2], LegacyValues.ReadDimension);
        AddImage(values[3]);
        AddColor(PropertyId.BackgroundColor, values[4]);

        foreach (var color in BorderColors)
        {
            AddColor(color, values[5]);
        }

        if (values[6] is { } border)
        {
            AddBorder(LegacyValues.ReadCount(border) ?? 1, values[5] is null ? Keyword.Outset : Keyword.Solid, isStyled: HasBorder(border));
        }
    }

    private void ReadCell(string name, string?[] values, CellGrid grid)
    {
        var isCell = name is "td" or "th";
        AddColor(PropertyId.BackgroundColor, values[0]);
        AddImage(values[1]);
        Add(PropertyId.Width, isCell ? values[2] : null, LegacyValues.ReadNonzeroDimension);
        Add(PropertyId.Height, values[3], isCell ? LegacyValues.ReadNonzeroDimension : LegacyValues.ReadDimension);

        if (grid.Padding is { } pixels)
        {
            foreach (var side in (ReadOnlySpan<PropertyId>)[PropertyId.PaddingTop, PropertyId.PaddingRight, PropertyId.PaddingBottom, PropertyId.PaddingLeft])
            {
                Add(side, LengthValue.Of(pixels));
            }
        }

        if (grid.HasBorder)
        {
            AddBorder(1, grid.HasColor ? Keyword.Solid : Keyword.Inset, isStyled: true);

            // The grid of a table has the color of its border, and is flat where the table says which, as browsers have it: the standard leaves it in that of
            // the text, and in relief.
            foreach (var side in BorderColors)
            {
                _declarations.Add(new PropertyDeclaration(side, WideValue.Inherit, IsImportant: false));
            }
        }
    }

    private void ReadRule(string?[] values)
    {
        var size = values[0] is { } text ? LegacyValues.ReadCount(text) : null;

        if (values[1] is not null || values[2] is not null)
        {
            if (size is { } solid)
            {
                AddBorder(solid / 2d, Keyword.Solid, isStyled: false);
            }
        }
        else if (size == 1)
        {
            Add(PropertyId.BorderBottomWidth, LengthValue.Zero);
        }
        else if (size > 1)
        {
            Add(PropertyId.Height, LengthValue.Of(size.Value - 2));
        }

        AddColor(PropertyId.Color, values[1]);
        Add(PropertyId.Width, values[3], LegacyValues.ReadDimension);
    }

    private void ReadImage(string name, string?[] values)
    {
        if (name == "input" && !string.Equals(values[6], "image", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var (width, height) = (values[0], values[1]);

        if (name != "canvas")
        {
            Add(PropertyId.Width, width, LegacyValues.ReadDimension);
            Add(PropertyId.Height, height, LegacyValues.ReadDimension);
        }

        if (name is "img" or "video" or "canvas" or "input"
            && width is not null && LegacyValues.ReadDimension(width) is LengthValue { Pixels: var across }
            && height is not null && LegacyValues.ReadDimension(height) is LengthValue { Pixels: var down })
        {
            AddText(PropertyId.AspectRatio, string.Create(CultureInfo.InvariantCulture, $"auto {across} / {down}"));
        }

        if (name is "img" or "embed" or "object" or "input")
        {
            AddSpace(values[2], values[3]);
        }

        if (name is "img" or "object" or "input" && values[4] is { } border && LegacyValues.ReadCount(border) is > 0 and var thickness)
        {
            AddBorder(thickness, Keyword.Solid, isStyled: true);
        }

        if (name == "iframe" && values[5] is { } frame && LegacyValues.ReadInteger(frame) is null or 0)
        {
            AddBorder(0, Keyword.None, isStyled: false);
        }
    }

    private void AddSpace(string? across, string? down)
    {
        Add(PropertyId.MarginLeft, across, LegacyValues.ReadDimension);
        Add(PropertyId.MarginRight, across, LegacyValues.ReadDimension);
        Add(PropertyId.MarginTop, down, LegacyValues.ReadDimension);
        Add(PropertyId.MarginBottom, down, LegacyValues.ReadDimension);
    }

    /// <summary>Gives whether a <c>border</c> attribute is there and is not zero: one that is no number is a border (HTML, section 15.3.8).</summary>
    private static bool HasBorder(string? border) => border is not null && LegacyValues.ReadCount(border) != 0;

    private void AddBorder(double width, Keyword style, bool isStyled)
    {
        foreach (var side in (ReadOnlySpan<PropertyId>)[PropertyId.BorderTopWidth, PropertyId.BorderRightWidth, PropertyId.BorderBottomWidth, PropertyId.BorderLeftWidth])
        {
            Add(side, LengthValue.Of(width));
        }

        foreach (var side in (ReadOnlySpan<PropertyId>)[PropertyId.BorderTopStyle, PropertyId.BorderRightStyle, PropertyId.BorderBottomStyle, PropertyId.BorderLeftStyle])
        {
            if (isStyled)
            {
                Add(side, Keywords.ValueOf(style));
            }
        }
    }

    private void AddMargin(string? text, PropertyId first, PropertyId second)
    {
        if (text is not null && LegacyValues.ReadCount(text) is { } pixels)
        {
            Add(first, LengthValue.Of(pixels));
            Add(second, LengthValue.Of(pixels));
        }
    }

    private void AddCounter(PropertyId property, string? text, int change)
    {
        if (text is not null && LegacyValues.ReadInteger(text) is { } number)
        {
            AddText(property, string.Create(CultureInfo.InvariantCulture, $"list-item {Math.Max((long)number + change, int.MinValue)}"));
        }
    }

    private void AddImage(string? address)
    {
        if (!string.IsNullOrEmpty(address))
        {
            Add(PropertyId.BackgroundImage, new UrlValue(address, source));
        }
    }

    private void AddColor(PropertyId property, string? text)
    {
        if (text is not null && LegacyValues.ReadColor(text) is { } color)
        {
            Add(property, color);
        }
    }

    private void Add(PropertyId property, string? text, Func<ReadOnlySpan<char>, StyleValue?> read)
    {
        if (text is not null && read(text) is { } value)
        {
            Add(property, value);
        }
    }

    private void Add(PropertyId property, StyleValue value) => _declarations.Add(new PropertyDeclaration(property, value, IsImportant: false));

    /// <summary>Adds what a property reads a text as, as its declaration would be.</summary>
    private void AddText(PropertyId property, string? text)
    {
        if (text is null)
        {
            return;
        }

        using var tokens = CssTokenList.Read(text);
        _values.Clear();

        if (_reader.TryRead(PropertyTable.Get(property), new CssComponentValues(tokens, 0, tokens.Count), source, _values))
        {
            _declarations.Add(new PropertyDeclaration(property, _values[0].Value, IsImportant: false));
        }
    }

    /// <summary>Gives what the table a cell is in says of it, through its row, and its row's group where there is one; read once for each table.</summary>
    private CellGrid GridOf(int cell)
    {
        var row = ParentOf(cell, "tr");
        var group = row < 0 ? -1 : tree[row].Parent;
        var table = group >= 0 && tree[group].Source.LocalName is "thead" or "tbody" or "tfoot" ? tree[group].Parent : group;

        if (table < 0 || tree[table] is not { IsHtml: true, AttributeCount: > 0, Source: { LocalName: "table" } found })
        {
            return CellGrid.None;
        }

        if (!_grids.TryGetValue(table, out var grid))
        {
            var padding = found.GetAttribute("cellpadding");
            grid = new CellGrid(padding is null ? null : LegacyValues.ReadCount(padding), HasBorder(found.GetAttribute("border")), found.HasAttribute("bordercolor"));
            _grids.Add(table, grid);
        }

        return grid;
    }

    private int ParentOf(int index, string name) => tree[index].Parent is >= 0 and var parent && tree[parent].Source.LocalName == name ? parent : -1;

    /// <summary>Gives what the <c>link</c> attribute of the body declares for every link.</summary>
    private static DeclarationBlock LinkOf(ElementTree tree) => BodyOf(tree)?.GetAttribute("link") is { } text && LegacyValues.ReadColor(text) is { } color
        ? DeclarationBlock.Of([new PropertyDeclaration(PropertyId.Color, color, IsImportant: false)])
        : DeclarationBlock.Empty;

    private static IElement? BodyOf(ElementTree tree)
    {
        // The body is the first of its name among the children of the root.
        for (var index = tree.Count > 1 ? 1 : -1; index >= 0; index = tree[index].Next)
        {
            if (tree[index] is { IsHtml: true, Source: { LocalName: "body" } body })
            {
                return body;
            }
        }

        return null;
    }

    private static class Attributes
    {
        internal static readonly string[] Body = ["marginheight", "topmargin", "marginwidth", "leftmargin", "background", "bgcolor", "text"];
        internal static readonly string[] Font = ["color", "face", "size"];
        internal static readonly string[] Item = ["value"];
        internal static readonly string[] List = ["start"];
        internal static readonly string[] Table = ["cellspacing", "width", "height", "background", "bgcolor", "bordercolor", "border"];
        internal static readonly string[] Cell = ["bgcolor", "background", "width", "height"];
        internal static readonly string[] Rule = ["size", "color", "noshade", "width"];
        internal static readonly string[] Marquee = ["bgcolor", "width", "height", "hspace", "vspace"];
        internal static readonly string[] Image = ["width", "height", "hspace", "vspace", "border", "frameborder", "type"];
    }

    /// <summary>What a table says of its cells.</summary>
    /// <param name="Padding">Their padding, in pixels; null where it does not say.</param>
    /// <param name="HasBorder">Whether they have a border.</param>
    /// <param name="HasColor">Whether that has a color of its own.</param>
    private readonly record struct CellGrid(int? Padding, bool HasBorder, bool HasColor)
    {
        internal static CellGrid None => default;
    }

    /// <summary>The attributes a block was read from.</summary>
    private sealed class Key(string name, string?[] values, CellGrid grid) : IEquatable<Key>
    {
        internal string Name { get; } = name;

        internal string?[] Values { get; } = values;

        internal CellGrid Grid { get; } = grid;

        /// <inheritdoc/>
        public bool Equals(Key? other) => other is not null && Name == other.Name && Grid == other.Grid && Values.AsSpan().SequenceEqual(other.Values);

        /// <inheritdoc/>
        public override bool Equals(object? obj) => Equals(obj as Key);

        /// <inheritdoc/>
        public override int GetHashCode()
        {
            var hash = default(HashCode);
            hash.Add(Name);
            hash.Add(Grid);

            foreach (var value in Values)
            {
                hash.Add(value);
            }

            return hash.ToHashCode();
        }
    }
}
