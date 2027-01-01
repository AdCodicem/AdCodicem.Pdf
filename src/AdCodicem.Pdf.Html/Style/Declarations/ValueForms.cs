namespace AdCodicem.Pdf.Html.Style;

/// <summary>Gives the one form of values that can be written in several, so that what reads a style meets no other.</summary>
internal static class ValueForms
{
    /// <summary>Gives the one form of a value.</summary>
    /// <param name="property">The longhand it is for.</param>
    /// <param name="value">The value, as its grammar reads it.</param>
    /// <returns>The value.</returns>
    internal static StyleValue Of(PropertyId property, StyleValue value) => property switch
    {
        PropertyId.Display => Keywords.ValueOf(DisplayOf(value)),
        PropertyId.TransformOrigin => Positions.NormalizeOrigin(value),
        PropertyId.BorderTopLeftRadius or PropertyId.BorderTopRightRadius or PropertyId.BorderBottomRightRadius or PropertyId.BorderBottomLeftRadius or PropertyId.BorderSpacing => Pair(value),
        PropertyId.BackgroundSize or PropertyId.BackgroundRepeat => EachLayer(value),
        PropertyId.HyphenateLimitChars => value switch
        {
            ListValue { Items: [var word, var before] } => new ListValue(ListSeparator.Space, word, before, before),
            ListValue => value,
            _ => new ListValue(ListSeparator.Space, value, Keywords.ValueOf(Keyword.Auto), Keywords.ValueOf(Keyword.Auto)),
        },
        PropertyId.OverflowX or PropertyId.OverflowY when value is KeywordValue { Keyword: Keyword.Overlay } => Keywords.ValueOf(Keyword.Auto),
        PropertyId.TextAlign when value is KeywordValue { Keyword: Keyword.WebkitMatchParent } => Keywords.ValueOf(Keyword.MatchParent),
        PropertyId.Content => Targets(value),
        PropertyId.Opacity or PropertyId.FillOpacity or PropertyId.StrokeOpacity or PropertyId.StopOpacity => value switch
        {
            NumberValue number => new NumberValue(Math.Clamp(number.Number, 0, 1)),
            PercentageValue share => new NumberValue(Math.Clamp(share.Percent / 100, 0, 1)),
            _ => value,
        },
        PropertyId.StrokeWidth or PropertyId.StrokeDashoffset or PropertyId.X or PropertyId.Y or PropertyId.Cx or PropertyId.Cy
            or PropertyId.R or PropertyId.Rx or PropertyId.Ry => InPixels(value),
        PropertyId.StrokeDasharray => Dashes(value),
        PropertyId.LetterSpacing or PropertyId.WordSpacing when value is KeywordValue => LengthValue.Zero,
        PropertyId.CounterIncrement => Counters(value, 1),
        PropertyId.CounterReset or PropertyId.CounterSet => Counters(value, 0),
        PropertyId.FontFeatureSettings => Features(value),
        PropertyId.BoxShadow => Shadows(value, 4),
        PropertyId.TextShadow => Shadows(value, 3),
        PropertyId.GridAutoFlow when value is ListValue { Items: [KeywordValue { Keyword: Keyword.Row }, var dense] } => dense,
        PropertyId.GridRowStart or PropertyId.GridRowEnd or PropertyId.GridColumnStart or PropertyId.GridColumnEnd
            when value is ListValue { Items: [var span, NumberValue { Number: 1 }, IdentValue name] } => new ListValue(ListSeparator.Space, span, name),
        PropertyId.AlignContent or PropertyId.AlignItems or PropertyId.AlignSelf or PropertyId.JustifyItems or PropertyId.JustifySelf
            when value is ListValue { Items: [KeywordValue { Keyword: Keyword.First }, var baseline] } => baseline,
        PropertyId.Clip when value is FunctionValue { Arguments: ListValue { Separator: ListSeparator.Space } sides } function =>
            function with { Arguments = new ListValue(ListSeparator.Comma, sides.Items.ToArray()) },
        _ => value,
    };

    /// <summary>Gives the attributes that hold the address of a target without the type that says they do: one always does.</summary>
    private static StyleValue Targets(StyleValue value)
    {
        if (value is ListValue list)
        {
            var items = list.Items.ToArray();

            for (var index = 0; index < items.Length; index++)
            {
                items[index] = Targets(items[index]);
            }

            return new ListValue(list.Separator, items);
        }

        return value is FunctionValue { Name: Keyword.TargetCounter or Keyword.TargetCounters or Keyword.TargetText } target
            ? target with
            {
                Arguments = target.Arguments is ListValue { Separator: ListSeparator.Comma } arguments
                    ? new ListValue(ListSeparator.Comma, [Untyped(arguments.Items[0]), .. arguments.Items[1..]])
                    : Untyped(target.Arguments),
            }
            : value;

        static StyleValue Untyped(StyleValue target) => target is FunctionValue { Name: Keyword.Attr } attribute
            ? attribute with
            {
                Arguments = attribute.Arguments switch
                {
                    ListValue { Separator: ListSeparator.Space } typed => typed.Items[0],
                    ListValue { Items: [ListValue { Separator: ListSeparator.Space } typed, .. var fallback] } => new ListValue(ListSeparator.Comma, [typed.Items[0], .. fallback]),
                    var name => name,
                },
            }
            : target;
    }

    /// <summary>Gives the dashes in one list, whether commas or spaces are between them.</summary>
    private static StyleValue Dashes(StyleValue value)
    {
        if (value is KeywordValue)
        {
            return value;
        }

        List<StyleValue> dashes = [];

        foreach (var group in value is ListValue list ? list.Items : [value])
        {
            foreach (var dash in group is ListValue inner ? inner.Items : [group])
            {
                dashes.Add(InPixels(dash));
            }
        }

        return new ListValue(ListSeparator.Comma, [.. dashes]);
    }

    /// <summary>Gives each counter its number, where it has none the one the property gives it.</summary>
    private static StyleValue Counters(StyleValue value, int number)
    {
        if (value is KeywordValue)
        {
            return value;
        }

        List<StyleValue> counters = [];

        foreach (var item in value is ListValue list ? list.Items : [value])
        {
            if (item is IdentValue && counters is [.., IdentValue])
            {
                counters.Add(new NumberValue(number));
            }

            counters.Add(item);
        }

        if (counters is [.., IdentValue])
        {
            counters.Add(new NumberValue(number));
        }

        return new ListValue(ListSeparator.Space, [.. counters]);
    }

    /// <summary>Gives each feature of a font its number: 1 where it is only named, or on.</summary>
    private static StyleValue Features(StyleValue value)
    {
        if (value is KeywordValue)
        {
            return value;
        }

        ReadOnlySpan<StyleValue> features = value is ListValue { Separator: ListSeparator.Comma } list ? list.Items : [value];
        var forms = new StyleValue[features.Length];

        for (var index = 0; index < forms.Length; index++)
        {
            forms[index] = features[index] switch
            {
                ListValue { Items: [_, NumberValue] } => features[index],
                ListValue { Items: [var tag, var state] } => new ListValue(ListSeparator.Space, tag, new NumberValue(state is KeywordValue { Keyword: Keyword.Off } ? 0 : 1)),
                var tag => new ListValue(ListSeparator.Space, tag, new NumberValue(1)),
            };
        }

        return forms.Length == 1 ? forms[0] : new ListValue(ListSeparator.Comma, forms);
    }

    /// <summary>Gives each shadow its color and all its lengths, those left out being zero.</summary>
    private static StyleValue Shadows(StyleValue value, int count)
    {
        if (value is KeywordValue)
        {
            return value;
        }

        ReadOnlySpan<StyleValue> shadows = value is ListValue { Separator: ListSeparator.Comma } list ? list.Items : [value];
        var forms = new StyleValue[shadows.Length];

        for (var index = 0; index < forms.Length; index++)
        {
            List<StyleValue> lengths = [];
            StyleValue color = Keywords.ValueOf(Keyword.Currentcolor);
            StyleValue? inset = null;

            foreach (var part in ((ListValue)shadows[index]).Items)
            {
                switch (part)
                {
                    case KeywordValue { Keyword: Keyword.Inset }:
                        inset = part;
                        break;
                    case ColorValue or KeywordValue:
                        color = part;
                        break;
                    default:
                        lengths.Add(part);
                        break;
                }
            }

            while (lengths.Count < count)
            {
                lengths.Add(LengthValue.Zero);
            }

            forms[index] = new ListValue(ListSeparator.Space, inset is null ? [color, .. lengths] : [color, .. lengths, inset]);
        }

        return forms.Length == 1 ? forms[0] : new ListValue(ListSeparator.Comma, forms);
    }

    /// <summary>Gives the keyword of a display that is written with two or three (CSS Display 3, section 2.8).</summary>
    private static Keyword DisplayOf(StyleValue value)
    {
        if (value is KeywordValue { Keyword: var alone })
        {
            return alone switch
            {
                Keyword.Flow => Keyword.Block,
                Keyword.WebkitFlex => Keyword.Flex,
                Keyword.WebkitInlineFlex => Keyword.InlineFlex,
                _ => alone,
            };
        }

        var (isInline, inside) = (false, Keyword.Flow);

        foreach (var part in ((ListValue)value).Items)
        {
            switch (((KeywordValue)part).Keyword)
            {
                case Keyword.ListItem:
                    return Keyword.ListItem;
                case Keyword.RunIn:
                    return Keyword.RunIn;
                case Keyword.Inline:
                    isInline = true;
                    break;
                case Keyword.Block:
                    break;
                case var other:
                    inside = other;
                    break;
            }
        }

        return (isInline, inside) switch
        {
            (true, Keyword.Flow) => Keyword.Inline,
            (true, Keyword.FlowRoot) => Keyword.InlineBlock,
            (true, Keyword.Table) => Keyword.InlineTable,
            (true, Keyword.Flex) => Keyword.InlineFlex,
            (true, _) => Keyword.InlineGrid,
            (false, Keyword.Flow) => Keyword.Block,
            (false, _) => inside,
        };
    }

    private static StyleValue EachLayer(StyleValue value)
    {
        if (value is not ListValue { Separator: ListSeparator.Comma } layers)
        {
            return Layer(value);
        }

        var forms = new StyleValue[layers.Items.Length];

        for (var index = 0; index < forms.Length; index++)
        {
            forms[index] = Layer(layers.Items[index]);
        }

        return new ListValue(ListSeparator.Comma, forms);

        static StyleValue Layer(StyleValue value) => value switch
        {
            KeywordValue { Keyword: Keyword.Cover or Keyword.Contain } => value,
            KeywordValue { Keyword: Keyword.RepeatX } => new ListValue(ListSeparator.Space, Keywords.ValueOf(Keyword.Repeat), Keywords.ValueOf(Keyword.NoRepeat)),
            KeywordValue { Keyword: Keyword.RepeatY } => new ListValue(ListSeparator.Space, Keywords.ValueOf(Keyword.NoRepeat), Keywords.ValueOf(Keyword.Repeat)),

            // The second size is auto where there is but one.
            not ListValue and not KeywordValue => new ListValue(ListSeparator.Space, value, Keywords.ValueOf(Keyword.Auto)),
            _ => Pair(value),
        };
    }

    private static StyleValue Pair(StyleValue value) => value is ListValue ? value : new ListValue(ListSeparator.Space, value, value);

    /// <summary>A number of a shape is in the units of its drawing, which a CSS pixel is one of.</summary>
    private static StyleValue InPixels(StyleValue value)
    {
        if (value is not ListValue list)
        {
            return value is NumberValue number ? LengthValue.Of(number.Number) : value;
        }

        var items = list.Items.ToArray();

        for (var index = 0; index < items.Length; index++)
        {
            items[index] = InPixels(items[index]);
        }

        return new ListValue(list.Separator, items);
    }
}
