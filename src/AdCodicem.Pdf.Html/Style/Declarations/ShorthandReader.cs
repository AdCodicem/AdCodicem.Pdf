using System.Runtime.InteropServices;
namespace AdCodicem.Pdf.Html.Style;

/// <summary>Shares out the value of a shorthand among its longhands, each read by its own grammar.</summary>
/// <param name="reader">Where the value is read.</param>
internal sealed class ShorthandReader(ValueReader reader)
{
    private static readonly GrammarNode FontVariantCaps = GrammarCompiler.Compile("small-caps");
    private static readonly GrammarNode FontWidth = GrammarCompiler.Compile("ultra-condensed | extra-condensed | condensed | semi-condensed | semi-expanded | expanded | extra-expanded | ultra-expanded");
    private static readonly GrammarNode Radius = GrammarCompiler.Compile("<length-percentage [0,∞]>");
    private static readonly GrammarNode LayerImage = GrammarCompiler.Compile("<image> | none");
    private static readonly GrammarNode LayerPosition = GrammarCompiler.Compile("<bg-position>");
    private static readonly GrammarNode LayerSize = GrammarCompiler.Compile("<bg-size>");
    private static readonly GrammarNode LayerRepeat = GrammarCompiler.Compile("<repeat-style>");
    private static readonly GrammarNode LayerAttachment = GrammarCompiler.Compile("scroll | fixed | local");
    private static readonly GrammarNode LayerBox = GrammarCompiler.Compile("<visual-box>");
    private static readonly GrammarNode LineNames = GrammarCompiler.Compile("<line-names>");
    private static readonly GrammarNode TrackSize = GrammarCompiler.Compile("<track-size>");
    private static readonly GrammarNode ExplicitTracks = GrammarCompiler.Compile("<explicit-track-list>");
    private static readonly GrammarNode AreaRow = GrammarCompiler.Compile("<string>");

    /// <summary>Reads a value.</summary>
    /// <param name="property">The shorthand.</param>
    /// <param name="into">Receives each longhand with its value.</param>
    /// <returns>Whether what was read is right, which something may still follow.</returns>
    internal bool TryRead(ShorthandProperty property, List<(PropertyId Property, StyleValue Value)> into)
    {
        var isRead = property.Expansion switch
        {
            ShorthandExpansion.Sides or ShorthandExpansion.Pair => ReadSides(property, into),
            ShorthandExpansion.Corners => ReadCorners(property, into),
            ShorthandExpansion.Repeated => ReadRepeated(property, into),
            ShorthandExpansion.Parts => ReadParts(property.Longhands, into),
            ShorthandExpansion.Flex => ReadFlex(into),
            ShorthandExpansion.Font => ReadFont(into),
            ShorthandExpansion.FontVariant => ReadFontVariant(property, into),
            ShorthandExpansion.FontSynthesis => ReadFontSynthesis(property, into),
            ShorthandExpansion.ListStyle => ReadListStyle(into),
            ShorthandExpansion.WhiteSpace => ReadWhiteSpace(property, into),
            ShorthandExpansion.Background => ReadBackground(into),
            ShorthandExpansion.Grid => ReadGrid(property, into),
            ShorthandExpansion.GridLines => ReadGridLines(property, into),
            ShorthandExpansion.PageBreak => ReadPageBreak(property, into),
            _ => false,
        };

        if (isRead)
        {
            foreach (var reset in property.Resets)
            {
                if (!IsSet(reset, into))
                {
                    into.Add((reset, InitialValues.Of(reset)));
                }
            }
        }

        return isRead;
    }

    private static bool IsSet(PropertyId property, List<(PropertyId Property, StyleValue Value)> values)
    {
        foreach (var (set, _) in values)
        {
            if (set == property)
            {
                return true;
            }
        }

        return false;
    }

    private StyleValue? Read(PropertyId property) => reader.Read(PropertyTable.GrammarOf(property).Grammar);

    private static KeywordValue Value(Keyword keyword) => Keywords.ValueOf(keyword);

    /// <summary>Reads one to four values: the left one is the right one's where it is not there, and so is the bottom one the top one's.</summary>
    private bool ReadSides(ShorthandProperty property, List<(PropertyId Property, StyleValue Value)> into)
    {
        var sides = new StyleValue?[property.Longhands.Length];

        for (var index = 0; index < sides.Length && !reader.IsAtEnd; index++)
        {
            if ((sides[index] = Read(property.Longhands[index])) is null)
            {
                return false;
            }
        }

        for (var index = 0; index < sides.Length; index++)
        {
            if ((sides[index] ??= sides[Math.Max(0, index - 2)]) is not { } side)
            {
                return false;
            }

            if (property.Longhands[index] == PropertyId.JustifyContent && (side is KeywordValue { Keyword: Keyword.Baseline } or ListValue { Items: [_, KeywordValue { Keyword: Keyword.Baseline }] }))
            {
                // place-content: baseline aligns no column (CSS Box Alignment 3, section 5.3).
                side = Value(Keyword.Start);
            }

            into.Add((property.Longhands[index], side));
        }

        return true;
    }

    private bool ReadCorners(ShorthandProperty property, List<(PropertyId Property, StyleValue Value)> into)
    {
        List<(PropertyId Property, StyleValue Value)> horizontal = [];
        var start = into.Count;

        if (!ReadRadii(property, horizontal))
        {
            return false;
        }

        if (!reader.ReadSeparator(ListSeparator.Slash))
        {
            into.AddRange(horizontal);
            return true;
        }

        if (!ReadRadii(property, into))
        {
            return false;
        }

        for (var index = 0; index < horizontal.Count; index++)
        {
            into[start + index] = (into[start + index].Property, new ListValue(ListSeparator.Space, horizontal[index].Value, into[start + index].Value));
        }

        return true;
    }

    private bool ReadRadii(ShorthandProperty property, List<(PropertyId Property, StyleValue Value)> into)
    {
        var radii = new StyleValue?[4];
        var count = 0;

        while (count < 4 && reader.Read(Radius) is { } radius)
        {
            radii[count++] = radius;
        }

        for (var index = 0; index < 4; index++)
        {
            if ((radii[index] ??= radii[Math.Max(0, index - 2)]) is not { } radius)
            {
                return false;
            }

            into.Add((property.Longhands[index], radius));
        }

        return true;
    }

    /// <summary>Reads a value for each of the first properties, and gives the same to the others.</summary>
    private bool ReadRepeated(ShorthandProperty property, List<(PropertyId Property, StyleValue Value)> into)
    {
        var longhands = property.Longhands.AsSpan();
        var round = 1;

        while (round < longhands.Length && PropertyTable.GrammarOf(longhands[round]).GrammarText != PropertyTable.GrammarOf(longhands[0]).GrammarText)
        {
            round++;
        }

        var start = into.Count;

        if (!ReadParts(longhands[..round], into))
        {
            return false;
        }

        for (var index = round; index < longhands.Length; index++)
        {
            into.Add((longhands[index], into[start + (index % round)].Value));
        }

        return true;
    }

    /// <summary>Reads a value for each property, in any order, at least one.</summary>
    private bool ReadParts(ReadOnlySpan<PropertyId> longhands, List<(PropertyId Property, StyleValue Value)> into)
    {
        var start = reader.Mark();
        var parts = new StyleValue?[longhands.Length];

        if (!ReadParts(longhands, parts, step: 1))
        {
            // A value that two of them take may be for the last rather than for the first.
            reader.Return(start);
            Array.Clear(parts);

            if (!ReadParts(longhands, parts, step: -1))
            {
                return false;
            }
        }

        for (var index = 0; index < parts.Length; index++)
        {
            into.Add((longhands[index], parts[index] ?? InitialValues.Of(longhands[index])));
        }

        return true;
    }

    private bool ReadParts(ReadOnlySpan<PropertyId> longhands, StyleValue?[] parts, int step)
    {
        do
        {
            var hasRead = false;

            for (var index = step > 0 ? 0 : parts.Length - 1; index >= 0 && index < parts.Length && !hasRead; index += step)
            {
                hasRead = parts[index] is null && (parts[index] = Read(longhands[index])) is not null;
            }

            if (!hasRead)
            {
                return false;
            }
        }
        while (!reader.IsAtEnd);

        return true;
    }

    /// <summary>Reads <c>flex</c> (CSS Flexbox 1, section 7.1.1). The basis it leaves out is 0%, as browsers have it.</summary>
    private bool ReadFlex(List<(PropertyId Property, StyleValue Value)> into)
    {
        if (reader.Keyword == Keyword.None)
        {
            reader.Pass();
            into.AddRange([(PropertyId.FlexGrow, new NumberValue(0)), (PropertyId.FlexShrink, new NumberValue(0)), (PropertyId.FlexBasis, Value(Keyword.Auto))]);

            return true;
        }

        StyleValue? grow = null;
        StyleValue? shrink = null;
        StyleValue? basis = null;

        while (!reader.IsAtEnd)
        {
            if (grow is null && (grow = Read(PropertyId.FlexGrow)) is not null)
            {
                shrink = Read(PropertyId.FlexShrink);
            }
            else if (basis is not null || (basis = Read(PropertyId.FlexBasis)) is null)
            {
                return false;
            }
        }

        into.Add((PropertyId.FlexGrow, grow ?? new NumberValue(1)));
        into.Add((PropertyId.FlexShrink, shrink ?? new NumberValue(1)));
        into.Add((PropertyId.FlexBasis, basis ?? new PercentageValue(0)));

        return true;
    }

    /// <summary>Reads <c>font</c> (CSS Fonts 4, section 2.7).</summary>
    private bool ReadFont(List<(PropertyId Property, StyleValue Value)> into)
    {
        StyleValue? style = null;
        StyleValue? caps = null;
        StyleValue? weight = null;
        StyleValue? width = null;

        if (reader.Keyword is Keyword.Caption or Keyword.Icon or Keyword.Menu or Keyword.MessageBox or Keyword.SmallCaption or Keyword.StatusBar)
        {
            // The fonts of an operating system, which a document on paper has none of: the size browsers give them, in the system's family.
            reader.Pass();
            Add(LengthValue.Of(40.0 / 3), Value(Keyword.Normal), Value(Keyword.SystemUi));

            return true;
        }

        for (var count = 0; count < 4; count++)
        {
            if (reader.Keyword == Keyword.Normal)
            {
                reader.Pass();
            }
            else if (!((style is null && (style = Read(PropertyId.FontStyle)) is not null)
                || (caps is null && (caps = reader.Read(FontVariantCaps)) is not null)
                || (weight is null && (weight = Read(PropertyId.FontWeight)) is not null)
                || (width is null && (width = reader.Read(FontWidth)) is not null)))
            {
                break;
            }
        }

        if (Read(PropertyId.FontSize) is not { } size)
        {
            return false;
        }

        StyleValue? lineHeight = null;

        if (reader.ReadSeparator(ListSeparator.Slash) && (lineHeight = Read(PropertyId.LineHeight)) is null)
        {
            return false;
        }

        if (Read(PropertyId.FontFamily) is not { } family)
        {
            return false;
        }

        Add(size, lineHeight ?? Value(Keyword.Normal), family);

        return true;

        void Add(StyleValue size, StyleValue lineHeight, StyleValue family)
        {
            into.Add((PropertyId.FontStyle, style ?? Value(Keyword.Normal)));
            into.Add((PropertyId.FontVariantCaps, caps ?? Value(Keyword.Normal)));
            into.Add((PropertyId.FontWeight, weight ?? Value(Keyword.Normal)));
            into.Add((PropertyId.FontWidth, width ?? Value(Keyword.Normal)));
            into.Add((PropertyId.FontSize, size));
            into.Add((PropertyId.LineHeight, lineHeight));
            into.Add((PropertyId.FontFamily, family));
        }
    }

    /// <summary>Reads <c>font-variant</c>: keywords in any order, each of which one of the longhands has.</summary>
    private bool ReadFontVariant(ShorthandProperty property, List<(PropertyId Property, StyleValue Value)> into)
    {
        if (reader.Read(property.Grammar) is not { } value)
        {
            return false;
        }

        var isNone = value is KeywordValue { Keyword: Keyword.None };
        ReadOnlySpan<StyleValue> words = value switch
        {
            KeywordValue { Keyword: Keyword.None or Keyword.Normal } => [],
            ListValue list => list.Items,
            _ => [value],
        };

        foreach (var longhand in property.Longhands)
        {
            List<StyleValue> own = [];

            foreach (var word in words)
            {
                if (LonghandOf(((KeywordValue)word).Keyword) == longhand)
                {
                    own.Add(word);
                }
            }

            into.Add((longhand, own switch
            {
                [] => Value(isNone && longhand == PropertyId.FontVariantLigatures ? Keyword.None : Keyword.Normal),
                [var only] => only,
                _ => new ListValue(ListSeparator.Space, [.. own]),
            }));
        }

        return true;

        static PropertyId LonghandOf(Keyword keyword) => keyword switch
        {
            Keyword.SmallCaps or Keyword.AllSmallCaps or Keyword.PetiteCaps or Keyword.AllPetiteCaps or Keyword.Unicase or Keyword.TitlingCaps => PropertyId.FontVariantCaps,
            Keyword.LiningNums or Keyword.OldstyleNums or Keyword.ProportionalNums or Keyword.TabularNums or Keyword.DiagonalFractions or Keyword.StackedFractions
                or Keyword.Ordinal or Keyword.SlashedZero => PropertyId.FontVariantNumeric,
            Keyword.Jis78 or Keyword.Jis83 or Keyword.Jis90 or Keyword.Jis04 or Keyword.Simplified or Keyword.Traditional or Keyword.FullWidth or Keyword.ProportionalWidth
                or Keyword.Ruby => PropertyId.FontVariantEastAsian,
            Keyword.Sub or Keyword.Super => PropertyId.FontVariantPosition,
            _ => PropertyId.FontVariantLigatures,
        };
    }

    /// <summary>Reads <c>font-synthesis</c>, which names what may be synthesized.</summary>
    private bool ReadFontSynthesis(ShorthandProperty property, List<(PropertyId Property, StyleValue Value)> into)
    {
        if (reader.Read(property.Grammar) is not { } value)
        {
            return false;
        }

        ReadOnlySpan<StyleValue> words = value is ListValue list ? list.Items : [value];
        ReadOnlySpan<Keyword> names = [Keyword.Weight, Keyword.Style, Keyword.SmallCaps, Keyword.Position];

        for (var index = 0; index < names.Length; index++)
        {
            into.Add((property.Longhands[index], Value(words.Contains(Value(names[index])) ? Keyword.Auto : Keyword.None)));
        }

        return true;
    }

    /// <summary>Reads <c>list-style</c> (CSS Lists 3, section 3.5), whose <c>none</c> is for whichever of the image and the type is not there.</summary>
    private bool ReadListStyle(List<(PropertyId Property, StyleValue Value)> into)
    {
        StyleValue? position = null;
        StyleValue? image = null;
        StyleValue? type = null;
        var nones = 0;

        while (!reader.IsAtEnd)
        {
            if (reader.Keyword == Keyword.None)
            {
                reader.Pass();
                nones++;
            }
            else if (!((position is null && (position = Read(PropertyId.ListStylePosition)) is not null)
                || (image is null && (image = Read(PropertyId.ListStyleImage)) is not null)
                || (type is null && (type = Read(PropertyId.ListStyleType)) is not null)))
            {
                return false;
            }
        }

        if (nones > (image is null ? 1 : 0) + (type is null ? 1 : 0))
        {
            return false;
        }

        into.Add((PropertyId.ListStylePosition, position ?? InitialValues.Of(PropertyId.ListStylePosition)));
        into.Add((PropertyId.ListStyleImage, image ?? Value(Keyword.None)));
        into.Add((PropertyId.ListStyleType, type ?? (nones > 0 ? Value(Keyword.None) : InitialValues.Of(PropertyId.ListStyleType))));

        return true;
    }

    /// <summary>Reads <c>white-space</c> (CSS Text 4, section 4.1).</summary>
    private bool ReadWhiteSpace(ShorthandProperty property, List<(PropertyId Property, StyleValue Value)> into)
    {
        (Keyword Collapse, Keyword Wrap)? named = reader.Keyword switch
        {
            Keyword.Normal => (Keyword.Collapse, Keyword.Wrap),
            Keyword.Pre => (Keyword.Preserve, Keyword.Nowrap),
            Keyword.PreWrap => (Keyword.Preserve, Keyword.Wrap),
            Keyword.PreLine => (Keyword.PreserveBreaks, Keyword.Wrap),
            _ => null,
        };

        if (named is not { } both)
        {
            return ReadParts(property.Longhands, into);
        }

        reader.Pass();
        into.Add((PropertyId.WhiteSpaceCollapse, Value(both.Collapse)));
        into.Add((PropertyId.TextWrapMode, Value(both.Wrap)));

        return true;
    }

    /// <summary>Reads <c>background</c> (CSS Backgrounds 3, section 3.10): layers, the last of which alone has the color.</summary>
    private bool ReadBackground(List<(PropertyId Property, StyleValue Value)> into)
    {
        ReadOnlySpan<PropertyId> properties =
        [
            PropertyId.BackgroundImage, PropertyId.BackgroundPosition, PropertyId.BackgroundSize, PropertyId.BackgroundRepeat, PropertyId.BackgroundAttachment,
            PropertyId.BackgroundOrigin, PropertyId.BackgroundClip,
        ];
        var layers = new List<StyleValue>[properties.Length];

        for (var index = 0; index < layers.Length; index++)
        {
            layers[index] = [];
        }

        StyleValue? color = null;

        do
        {
            var layer = new StyleValue?[properties.Length];

            if (!ReadLayer(layer, ref color) || (color is not null && !reader.IsAtEnd))
            {
                return false;
            }

            layer[6] ??= layer[5];

            for (var index = 0; index < layers.Length; index++)
            {
                layers[index].Add(layer[index] ?? InitialValues.Of(properties[index]));
            }
        }
        while (reader.ReadSeparator(ListSeparator.Comma));

        for (var index = 0; index < layers.Length; index++)
        {
            into.Add((properties[index], layers[index] is [var only] ? only : new ListValue(ListSeparator.Comma, [.. layers[index]])));
        }

        into.Add((PropertyId.BackgroundColor, color ?? InitialValues.Of(PropertyId.BackgroundColor)));

        return true;
    }

    private bool ReadLayer(StyleValue?[] layer, ref StyleValue? color)
    {
        for (var count = 0; ; count++)
        {
            if (layer[0] is null && (layer[0] = reader.Read(LayerImage)) is not null)
            {
                continue;
            }

            if (layer[1] is null && (layer[1] = reader.Read(LayerPosition)) is not null)
            {
                if (reader.ReadSeparator(ListSeparator.Slash) && (layer[2] = reader.Read(LayerSize)) is null)
                {
                    return false;
                }

                continue;
            }

            if ((layer[3] is null && (layer[3] = reader.Read(LayerRepeat)) is not null)
                || (layer[4] is null && (layer[4] = reader.Read(LayerAttachment)) is not null)
                || (layer[5] is null && (layer[5] = reader.Read(LayerBox)) is not null)
                || (layer[6] is null && (layer[6] = reader.Read(LayerBox)) is not null)
                || (color is null && (color = Read(PropertyId.BackgroundColor)) is not null))
            {
                continue;
            }

            return count > 0;
        }
    }

    /// <summary>Reads <c>grid-template</c> and <c>grid</c> (CSS Grid 1, sections 7.4 and 7.8).</summary>
    private bool ReadGrid(ShorthandProperty property, List<(PropertyId Property, StyleValue Value)> into)
    {
        var isWhole = property.Resets.Length > 0;
        var start = reader.Mark();

        if (isWhole && ReadAutoFlow(out var flow))
        {
            // auto-flow ... / columns: the rows are made as they are needed.
            var sizes = Read(PropertyId.GridAutoRows);

            if (!reader.ReadSeparator(ListSeparator.Slash) || Read(PropertyId.GridTemplateColumns) is not { } columns)
            {
                return false;
            }

            AddTemplate(into, Value(Keyword.None), columns, Value(Keyword.None));
            into.Add((PropertyId.GridAutoFlow, flow is null ? Value(Keyword.Row) : new ListValue(ListSeparator.Space, Value(Keyword.Row), flow)));
            into.Add((PropertyId.GridAutoRows, sizes ?? Value(Keyword.Auto)));

            return true;
        }

        if (Read(PropertyId.GridTemplateRows) is { } rows)
        {
            if (rows is KeywordValue { Keyword: Keyword.None } && reader.IsAtEnd)
            {
                AddTemplate(into, rows, rows, rows);
                return true;
            }

            if (reader.ReadSeparator(ListSeparator.Slash))
            {
                if (isWhole && ReadAutoFlow(out flow))
                {
                    AddTemplate(into, rows, Value(Keyword.None), Value(Keyword.None));
                    into.Add((PropertyId.GridAutoFlow, flow is null ? Value(Keyword.Column) : new ListValue(ListSeparator.Space, Value(Keyword.Column), flow)));
                    into.Add((PropertyId.GridAutoColumns, Read(PropertyId.GridAutoColumns) ?? Value(Keyword.Auto)));

                    return true;
                }

                if (Read(PropertyId.GridTemplateColumns) is not { } columns)
                {
                    return false;
                }

                AddTemplate(into, rows, columns, Value(Keyword.None));

                return true;
            }

            reader.Return(start);
        }

        return ReadAreas(into);
    }

    private bool ReadAutoFlow(out StyleValue? dense)
    {
        dense = null;
        var start = reader.Mark();

        if (reader.Keyword == Keyword.Dense)
        {
            dense = Value(Keyword.Dense);
            reader.Pass();
        }

        if (reader.Keyword != Keyword.AutoFlow)
        {
            reader.Return(start);
            return false;
        }

        reader.Pass();

        if (dense is null && reader.Keyword == Keyword.Dense)
        {
            dense = Value(Keyword.Dense);
            reader.Pass();
        }

        return true;
    }

    /// <summary>Reads rows written as the names of their areas, each with its height after.</summary>
    private bool ReadAreas(List<(PropertyId Property, StyleValue Value)> into)
    {
        List<StyleValue> rows = [];
        List<StyleValue> areas = [];

        while (true)
        {
            var before = reader.Read(LineNames);

            if (reader.Read(AreaRow) is not { } area)
            {
                if (before is not null || areas.Count == 0)
                {
                    return false;
                }

                break;
            }

            AddNames(rows, before);
            areas.Add(area);
            rows.Add(reader.Read(TrackSize) ?? Value(Keyword.Auto));
            AddNames(rows, reader.Read(LineNames));
        }

        StyleValue? columns = null;

        if (!GridAreas.AreValid(CollectionsMarshal.AsSpan(areas)))
        {
            return false;
        }

        if (reader.ReadSeparator(ListSeparator.Slash) && (columns = reader.Read(ExplicitTracks)) is null)
        {
            return false;
        }

        AddTemplate(
            into,
            rows is [var row] ? row : new ListValue(ListSeparator.Space, [.. rows]),
            columns ?? Value(Keyword.None),
            areas is [var only] ? only : new ListValue(ListSeparator.Space, [.. areas]));

        return true;

        // The names after a row and those before the next are of the same line.
        static void AddNames(List<StyleValue> rows, StyleValue? names)
        {
            if (names is LineNamesValue added && rows is [.., LineNamesValue last])
            {
                rows[^1] = new LineNamesValue([.. last.Names, .. added.Names]);
            }
            else if (names is not null)
            {
                rows.Add(names);
            }
        }
    }

    private static void AddTemplate(List<(PropertyId Property, StyleValue Value)> into, StyleValue rows, StyleValue columns, StyleValue areas)
    {
        into.Add((PropertyId.GridTemplateRows, rows));
        into.Add((PropertyId.GridTemplateColumns, columns));
        into.Add((PropertyId.GridTemplateAreas, areas));
    }

    /// <summary>Reads the lines of an item (CSS Grid 1, section 8.4): one that is not there has the name of its opposite, or is <c>auto</c>.</summary>
    private bool ReadGridLines(ShorthandProperty property, List<(PropertyId Property, StyleValue Value)> into)
    {
        var lines = new StyleValue?[property.Longhands.Length];

        for (var index = 0; index < lines.Length && (index == 0 || reader.ReadSeparator(ListSeparator.Slash)); index++)
        {
            if ((lines[index] = Read(property.Longhands[index])) is null)
            {
                return false;
            }
        }

        for (var index = 0; index < lines.Length; index++)
        {
            into.Add((property.Longhands[index], lines[index] ??= lines[Math.Max(0, index - 2)] is IdentValue name ? name : Value(Keyword.Auto)));
        }

        return true;
    }

    private bool ReadPageBreak(ShorthandProperty property, List<(PropertyId Property, StyleValue Value)> into)
    {
        if (reader.Read(property.Grammar) is not { } value)
        {
            return false;
        }

        into.Add((property.Longhands[0], value is KeywordValue { Keyword: Keyword.Always } ? Value(Keyword.Page) : value));

        return true;
    }
}
