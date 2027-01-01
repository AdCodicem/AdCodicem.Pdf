using System.Diagnostics;
using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>Reads the value of a property whose variables, if it had any, are known: into one value for each longhand it sets.</summary>
/// <param name="isQuirky">Whether the document is in quirks mode.</param>
internal sealed class PropertyReader(bool isQuirky = false)
{
    /// <summary>What a value of <c>all</c> is received for, which <c>all</c> itself does not set.</summary>
    internal const PropertyId AllStandsFor = PropertyId.Direction;

    private readonly ValueReader _reader = new();
    private ShorthandReader? _shorthands;
    private readonly List<(PropertyId Property, StyleValue Value)> _values = [];

    /// <summary>Reads a value.</summary>
    /// <param name="property">The property.</param>
    /// <param name="value">Its component values.</param>
    /// <param name="source">The name of the source it is written in.</param>
    /// <param name="into">Receives each longhand, or property that stands for one, with its value.</param>
    /// <returns>Whether the property takes the value; nothing is received where it does not.</returns>
    internal bool TryRead(PropertyDefinition property, CssComponentValues value, string source, List<(PropertyId Property, DeclaredValue Value)> into)
    {
        _reader.Start(value, source, isQuirky ? Quirks.Of(property.Name) : Quirk.None);

        if (WideValue.Of(_reader.Keyword) is { } wide)
        {
            _reader.Pass();

            if (!_reader.IsAtEnd)
            {
                return false;
            }

            AddAll(property, wide, into);

            return true;
        }

        switch (property)
        {
            case LonghandProperty longhand:
                return TryRead(longhand.Id, into);
            case LogicalProperty logical:
                return TryRead(logical.Id, into);
            case ParsedProperty parsed:
                return _reader.ReadWhole(parsed.Grammar) is not null;
            case ShorthandProperty shorthand:
                _values.Clear();

                if (!(_shorthands ??= new ShorthandReader(_reader)).TryRead(shorthand, _values) || !_reader.IsAtEnd)
                {
                    return false;
                }

                foreach (var (id, read) in _values)
                {
                    into.Add((id, ValueForms.Of(PropertyTable.GrammarOf(id).Id, read)));
                }

                return true;
            default:
                throw new UnreachableException();
        }
    }

    /// <summary>Gives every property that a declaration sets the same value.</summary>
    /// <param name="property">What is declared.</param>
    /// <param name="value">The value.</param>
    /// <param name="into">Receives each.</param>
    internal static void AddAll(PropertyDefinition property, DeclaredValue value, List<(PropertyId Property, DeclaredValue Value)> into)
    {
        switch (property)
        {
            case LonghandProperty longhand:
                into.Add((longhand.Id, value));
                break;
            case LogicalProperty logical:
                into.Add((logical.Id, value));
                break;
            case ShorthandProperty { Expansion: ShorthandExpansion.All }:
                into.Add((AllStandsFor, value));
                break;
            case ShorthandProperty shorthand:
                foreach (var id in shorthand.Longhands)
                {
                    into.Add((id, value));
                }

                foreach (var id in shorthand.Resets)
                {
                    into.Add((id, value));
                }

                break;
            case ParsedProperty:
                break;
        }
    }

    private bool TryRead(PropertyId id, List<(PropertyId Property, DeclaredValue Value)> into)
    {
        var longhand = PropertyTable.GrammarOf(id);

        if (_reader.ReadWhole(longhand.Grammar) is not { } value
            || (longhand.Id == PropertyId.GridTemplateAreas && value is not KeywordValue && !GridAreas.AreValid(value is ListValue rows ? rows.Items : [value])))
        {
            return false;
        }

        into.Add((id, ValueForms.Of(longhand.Id, value)));

        return true;
    }
}
