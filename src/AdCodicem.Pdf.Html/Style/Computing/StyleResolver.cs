using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>
/// Computes the style of elements from the declarations that apply to them (CSS Cascade 5, section 4): variables, the keywords every property takes, the
/// font, then everything that depends on it. One for a document, used for one element at a time.
/// </summary>
internal sealed class StyleResolver
{
    private const string Invalid = "A declaration has no effect: once its variables are known, its property does not take its value.";
    private const string TooLong = "A declaration has no effect: its variables make it longer than the limit.";

    /// <summary>What a declaration costs, and a property that one sets, in the units of <see cref="CssSteps"/>; its value, as many times as it is made of others.</summary>
    private const int Declared = CssSteps.Trial;

    /// <summary>What a custom property costs, which is found by its name, and again where its element's are like no other's: each is then made, and looked for.</summary>
    private const int Custom = 2 * Declared;
    private const int MadeCustom = 2 * CssSteps.Step;

    /// <summary>What a declaration costs that <c>revert</c> or <c>revert-layer</c> passes over.</summary>
    private const int PassedOver = 2 * Declared;

    /// <summary>How many declarations the maps kept may have been made from, in all: some megabytes of references.</summary>
    internal const int MostMapped = 262_144;

    private readonly StyleEnvironment _environment;
    private readonly LengthContext _lengths;
    private readonly CustomPropertyScope _scope;
    private readonly PropertyReader _reader;
    private readonly StyleInterner _interner = new();
    private readonly Dictionary<(VariableValue Variable, object With), List<(PropertyId Property, DeclaredValue Value)>> _expanded = new(new SameReferences());
    private readonly Dictionary<CustomKey, CustomPropertyMap> _maps = [];
    private int _mapped;
    private readonly Dictionary<CustomPropertyName, (int Index, Rollback? Rollback)> _customIndexes = [];
    private readonly List<(CustomDeclaration Declaration, WideKeyword? Wide)> _customs = [];

    /// <summary>What gives the element's font, and waits for it.</summary>
    private readonly List<VariableValue> _cyclic = [];

    /// <summary>The index of the declaration each property has its value from; -1 where it has none.</summary>
    private readonly int[] _winners = new int[PropertyTable.LonghandCount];

    /// <summary>Which properties have a declaration of their own, beside <c>all</c>.</summary>
    private readonly bool[] _hasOwn = new bool[PropertyTable.LonghandCount];

    /// <summary>What <c>all</c> gives the properties that have none, and the custom properties it was found with.</summary>
    private (WideKeyword Keyword, CustomPropertyMap Properties)? _all;

    private readonly StyleValue[] _values = new StyleValue[PropertyTable.LonghandCount];
    private bool _isRightToLeft;
    private bool _wouldBeInLine;
    private FontSizeOrigin _sizeOrigin = KeywordOrigin.Medium;

    /// <summary>Makes a resolver.</summary>
    /// <param name="environment">What the styles are computed with, where custom properties are already registered.</param>
    /// <param name="fonts">Gives the measures of fonts.</param>
    /// <param name="pageWidth">The width of the first page's area, in CSS pixels, which <c>vw</c> is a hundredth of.</param>
    /// <param name="pageHeight">Its height, in CSS pixels.</param>
    /// <param name="isQuirky">Whether the document is in quirks mode.</param>
    internal StyleResolver(StyleEnvironment environment, IFontMeasures fonts, double pageWidth, double pageHeight, bool isQuirky = false)
    {
        _reader = new PropertyReader(isQuirky);
        _environment = environment;
        _lengths = new LengthContext(fonts, environment.Steps, pageWidth, pageHeight);
        _scope = new CustomPropertyScope(environment);
        Initial = CreateInitial();
    }

    /// <summary>Gets a style with the initial value of every property.</summary>
    internal ComputedStyle Initial { get; }

    /// <summary>Computes a style.</summary>
    /// <param name="declarations">
    /// The declarations that apply, from the weakest to the strongest: the last one of a property wins. Those that lose are there for what goes back to them,
    /// and because a logical property and the one it stands for take part in one order.
    /// </param>
    /// <param name="parent">The style of the parent, or for a pseudo-element, of its element; null for the root.</param>
    /// <param name="isMarker">Whether it is that of the marker of a list item, which has only what applies to one (<see cref="PropertyTable.NotOfMarkers"/>).</param>
    /// <returns>The style.</returns>
    /// <exception cref="PdfLimitExceededException">A limit is reached, and the options ask for an exception.</exception>
    internal ComputedStyle Resolve(ReadOnlySpan<CascadedDeclaration> declarations, ComputedStyle? parent, bool isMarker = false)
    {
        var from = parent ?? Initial;
        _lengths.Root = parent?.Root;
        _lengths.Font = from[StyleGroupId.Font];
        _lengths.FontSize = from.Font.FontSize;
        _lengths.LineFont = from[StyleGroupId.Font];

        _cyclic.Clear();
        _all = null;
        _environment.Steps.TrySpendOwn((long)declarations.Length * Declared);
        var properties = ResolveCustom(declarations, from);
        FindWinners(declarations, from, properties);

        foreach (var property in isMarker ? PropertyTable.NotOfMarkers : [])
        {
            _winners[(int)property] = -1;
        }

        _sizeOrigin = from.FontSizeOrigin;
        var groups = new StyleGroup[ComputedStyle.GroupCount];
        groups[(int)StyleGroupId.Font] = ResolveFont(declarations, from, ref properties);

        for (var index = (int)StyleGroupId.Font + 1; index < groups.Length; index++)
        {
            groups[index] = ResolveGroup((StyleGroupId)index, declarations, from, properties, isRoot: parent is null);
        }

        return new ComputedStyle(groups, properties, _sizeOrigin, parent) { WouldBeInLine = _wouldBeInLine };
    }

    private ComputedStyle CreateInitial()
    {
        // What the initial font is depends on nothing: there is no font before it.
        var groups = new StyleGroup[ComputedStyle.GroupCount];

        for (var index = 0; index < groups.Length; index++)
        {
            var group = (StyleGroupId)index;

            foreach (var property in PropertyTable.MembersOf(group))
            {
                _values[(int)property] = Compute(property, InitialValues.Of(property), from: null);
            }

            groups[index] = Finish(group, from: null, isRoot: false);
        }

        return new ComputedStyle(groups, _environment.InitialProperties, KeywordOrigin.Medium, parent: null);
    }

    /// <summary>Gives the custom properties of an element, those that depend on its font having no value yet.</summary>
    private CustomPropertyMap ResolveCustom(ReadOnlySpan<CascadedDeclaration> declarations, ComputedStyle from)
    {
        FindCustom(declarations);
        _scope.Start(from.CustomProperties);

        if (_customs.Count == 0 && _environment.NotInherited.IsEmpty)
        {
            return from.CustomProperties;
        }

        _environment.Steps.TrySpendOwn((long)_customs.Count * Custom);
        var key = new CustomKey(from.CustomProperties, [.. _customs]);

        if (_maps.TryGetValue(key, out var map))
        {
            return map;
        }

        _environment.Steps.TrySpendOwn((long)_customs.Count * MadeCustom);

        foreach (var (declaration, wide) in _customs)
        {
            _scope.Add(declaration, wide);
        }

        _scope.Evaluate(FontStep.Nothing, _lengths);
        map = _scope.ToMap();

        if (!_scope.IsWaiting && !_scope.DependsOnElement)
        {
            _mapped += _customs.Count;

            if (_maps.Count == StyleInterner.MostKept || _mapped > MostMapped)
            {
                _maps.Clear();
                _mapped = _customs.Count;
            }

            _maps.Add(key, map);
        }

        return map;
    }

    /// <summary>Finds the strongest declaration of each custom property, past those that go back in the cascade.</summary>
    private void FindCustom(ReadOnlySpan<CascadedDeclaration> declarations)
    {
        _customs.Clear();
        _customIndexes.Empty();

        for (var index = declarations.Length - 1; index >= 0; index--)
        {
            if (declarations[index].Declaration is not CustomDeclaration declaration)
            {
                continue;
            }

            var level = declarations[index].Level;
            ref var found = ref CollectionsMarshal.GetValueRefOrAddDefault(_customIndexes, declaration.Name, out var isFound);

            if (isFound && found.Rollback?.Keeps(level) != true)
            {
                continue;
            }

            if (!isFound)
            {
                found.Index = _customs.Count;
                _customs.Add(default);
            }

            WideKeyword? wide = declaration.Value is WideValue { Keyword: var keyword } ? keyword : null;

            if (wide is { } back && Rollback.Is(back, level))
            {
                // Until something weaker is found, it is as if nothing declared it.
                (found.Rollback ??= new Rollback()).GoBack(back, level);
                wide = WideKeyword.Unset;
            }
            else
            {
                found.Rollback = null;
            }

            _customs[found.Index] = (declaration, wide);
        }
    }

    /// <summary>Finds the strongest declaration of each property, those of logical properties among those of what they stand for.</summary>
    private void FindWinners(ReadOnlySpan<CascadedDeclaration> declarations, ComputedStyle from, CustomPropertyMap properties)
    {
        var winners = _winners.AsSpan();
        winners.Fill(-1);
        _hasOwn.AsSpan().Clear();

        for (var index = declarations.Length - 1; index >= 0; index--)
        {
            if (declarations[index].Declaration is PropertyDeclaration { Property: PropertyId.Direction })
            {
                winners[(int)PropertyId.Direction] = index;
                _hasOwn[(int)PropertyId.Direction] = true;
                break;
            }
        }

        // What logical properties stand for depends on the element's own direction.
        _isRightToLeft = Specify(PropertyId.Direction, declarations, from, properties, out _) is KeywordValue { Keyword: Keyword.Rtl };
        _wouldBeInLine = false;
        var all = -1;

        for (var index = declarations.Length - 1; index >= 0; index--)
        {
            switch (declarations[index].Declaration)
            {
                case PropertyDeclaration declaration:
                    var property = PropertyTable.ToPhysical(declaration.Property, _isRightToLeft);
                    _hasOwn[(int)property] = true;

                    if (winners[(int)property] < 0 && (all < 0 || !PropertyTable.IsInAll(property)))
                    {
                        winners[(int)property] = index;
                    }

                    break;
                case AllDeclaration:
                    all = Math.Max(all, index);
                    break;
                case CustomDeclaration:
                    break;
            }
        }

        for (var property = 0; property < winners.Length && all >= 0; property++)
        {
            if (winners[property] < 0 && PropertyTable.IsInAll((PropertyId)property))
            {
                winners[property] = all;
            }
        }
    }

    /// <summary>Gives the value a property is specified: what its strongest declaration says, once its variables are known and what it goes back to is found.</summary>
    /// <returns>The value; the parent's own, which is computed already, where it is inherited.</returns>
    private StyleValue Specify(PropertyId property, ReadOnlySpan<CascadedDeclaration> declarations, ComputedStyle from, CustomPropertyMap properties, out bool isInherited)
    {
        var winner = _winners[(int)property];
        WideKeyword keyword;

        if (winner >= 0 && !_hasOwn[(int)property])
        {
            keyword = ReadAll(winner, declarations, properties);
        }
        else if (GoBack(winner, property, declarations, properties, out keyword) is { } value)
        {
            isInherited = false;
            return value;
        }

        isInherited = keyword == WideKeyword.Inherit || (keyword != WideKeyword.Initial && PropertyTable.GetLonghand(property).IsInherited);

        return isInherited ? from[property] : InitialValues.Of(property);
    }

    /// <summary>Gives what <c>all</c> says of every property that has no declaration of its own, found once for them all: it may go back far.</summary>
    private WideKeyword ReadAll(int winner, ReadOnlySpan<CascadedDeclaration> declarations, CustomPropertyMap properties)
    {
        if (_all is not { } all || all.Properties != properties)
        {
            // Any of them may be asked about.
            GoBack(winner, PropertyReader.AllStandsFor, declarations, properties, out var keyword, isAllAlone: true);
            _all = all = (keyword, properties);
        }

        return all.Keyword;
    }

    /// <summary>Finds the declaration a property has its value from, past those that go back in the cascade.</summary>
    /// <param name="winner">The index of the strongest one; -1 where there is none.</param>
    /// <param name="property">The property.</param>
    /// <param name="declarations">The declarations, from the weakest to the strongest.</param>
    /// <param name="properties">The custom properties.</param>
    /// <param name="keyword">What it says where it is no value: <c>unset</c> too where there is nothing to go back to, or no step left to look for it.</param>
    /// <param name="isAllAlone">Whether <c>all</c> alone is looked at.</param>
    /// <returns>The value; null where it is a keyword.</returns>
    private StyleValue? GoBack(
        int winner, PropertyId property, ReadOnlySpan<CascadedDeclaration> declarations, CustomPropertyMap properties, out WideKeyword keyword, bool isAllAlone = false)
    {
        Rollback? rollback = null;
        keyword = WideKeyword.Unset;

        for (var index = winner; index >= 0; index--)
        {
            var (declaration, level) = declarations[index];

            if (rollback is not null)
            {
                // A stylesheet chooses how many there are to pass over, for each property of each element.
                if (!_environment.Steps.TrySpendOwn(PassedOver))
                {
                    return null;
                }

                if (!rollback.Keeps(level) || !(isAllAlone ? declaration is AllDeclaration : Sets(declaration, property)))
                {
                    continue;
                }
            }

            var declared = declaration switch
            {
                PropertyDeclaration one => Expand(one.Value, one.Property, properties),
                AllDeclaration all => Expand(all.Value, PropertyReader.AllStandsFor, properties),
                CustomDeclaration => throw new InvalidOperationException("A custom property is no longhand."),
            };

            if (declared is StyleValue value)
            {
                return value;
            }

            keyword = declared is WideValue wide ? wide.Keyword : WideKeyword.Unset;

            if (!Rollback.Is(keyword, level))
            {
                return null;
            }

            (rollback ??= new Rollback()).GoBack(keyword, level);
            keyword = WideKeyword.Unset;
        }

        return null;
    }

    private bool Sets(StyleDeclaration declaration, PropertyId property) => declaration switch
    {
        PropertyDeclaration one => PropertyTable.ToPhysical(one.Property, _isRightToLeft) == property,
        AllDeclaration => PropertyTable.IsInAll(property),
        CustomDeclaration => false,
    };

    /// <summary>Gives what a declaration says once its variables are known.</summary>
    /// <returns>The value, or a keyword every property takes: <c>unset</c> where it is not valid then (CSS Custom Properties 1, section 3.1).</returns>
    private DeclaredValue Expand(DeclaredValue declared, PropertyId property, CustomPropertyMap properties)
    {
        if (declared is not VariableValue variable)
        {
            return declared;
        }

        if (_cyclic.Contains(variable))
        {
            return WideValue.Unset;
        }

        // What a variable alone stands for is the same whatever the other custom properties are.
        var key = (variable, (object?)variable.Template.FindAlone(properties) ?? properties);

        if (!_expanded.TryGetValue(key, out var values))
        {
            if (_expanded.Count == StyleInterner.MostKept)
            {
                _expanded.Clear();
            }

            _expanded.Add(key, values = Read(variable, properties));
        }

        foreach (var (id, value) in CollectionsMarshal.AsSpan(values))
        {
            if (id == property)
            {
                return value;
            }
        }

        return WideValue.Unset;
    }

    /// <summary>Reads a declaration once its variables are known.</summary>
    /// <returns>What it sets; nothing where it is not valid.</returns>
    private List<(PropertyId Property, DeclaredValue Value)> Read(VariableValue variable, CustomPropertyMap properties)
    {
        List<(PropertyId Property, DeclaredValue Value)> values = [];

        if (_environment.Expand(variable.Template, properties, TooLong, variable.Place) is { } text
            && (!variable.Template.IsReference || _environment.TrySpend(text.Weight, StyleEnvironment.TooManyValues, variable.Place)))
        {
            _environment.Steps.TrySpendOwn((long)(StyleEnvironment.ReadTokens + text.Weight) * StyleEnvironment.ReadSteps * CssSteps.Step);
            using var tokens = CssTokenList.Read(text.Text);

            if (_reader.TryRead(variable.Property, new CssComponentValues(tokens, 0, tokens.Count), text.Base ?? variable.Place.Source.Name, values))
            {
                return values;
            }
        }

        ReportInvalid(variable);

        return values;
    }

    /// <summary>Computes the font, its size first, each part with what the ones before it are; and the custom properties that wait for them.</summary>
    private StyleGroup ResolveFont(ReadOnlySpan<CascadedDeclaration> declarations, ComputedStyle from, ref CustomPropertyMap properties)
    {
        var members = PropertyTable.MembersOf(StyleGroupId.Font);

        if (!HasWinner(members) && !_scope.IsWaiting)
        {
            return from[StyleGroupId.Font];
        }

        foreach (var property in members)
        {
            _values[(int)property] = from[property];
        }

        Set(PropertyId.FontFamily, declarations, from, properties);
        _sizeOrigin = SetSize(declarations, from, properties);
        _lengths.FontSize = ((LengthValue)_values[(int)PropertyId.FontSize]).Pixels;
        properties = Await(FontStep.Size, properties);

        foreach (var property in members)
        {
            if (property is not (PropertyId.FontFamily or PropertyId.FontSize or PropertyId.LineHeight or PropertyId.LetterSpacing or PropertyId.WordSpacing))
            {
                Set(property, declarations, from, properties);
            }
        }

        _lengths.Font = Gather(StyleGroupId.Font);
        properties = Await(FontStep.Face, properties);
        Set(PropertyId.LineHeight, declarations, from, properties);
        _lengths.LineFont = Gather(StyleGroupId.Font);
        properties = Await(FontStep.LineHeight, properties);
        Set(PropertyId.LetterSpacing, declarations, from, properties);
        Set(PropertyId.WordSpacing, declarations, from, properties);

        return _interner.Intern(StyleGroupId.Font, Gather(StyleGroupId.Font));
    }

    /// <summary>Computes the size of the font, smaller where it is that of code and no length.</summary>
    /// <returns>Where it comes from.</returns>
    private FontSizeOrigin SetSize(ReadOnlySpan<CascadedDeclaration> declarations, ComputedStyle from, CustomPropertyMap properties)
    {
        Set(PropertyId.FontSize, declarations, from, properties, out var specified);
        var isCode = FontValues.IsCode(_values[(int)PropertyId.FontFamily]);
        var wasCode = FontValues.IsCode(from[PropertyId.FontFamily]);
        var origin = specified is null ? from.FontSizeOrigin : FontValues.OriginOf(specified, from.FontSizeOrigin);

        switch (origin)
        {
            case KeywordOrigin { Size: var size }:
                _values[(int)PropertyId.FontSize] = LengthValue.Of(FontValues.SizeOf(size, isCode));
                break;
            case ShareOrigin when isCode != wasCode:
                var computed = ((LengthValue)_values[(int)PropertyId.FontSize]).Pixels;
                _values[(int)PropertyId.FontSize] = LengthValue.Of(isCode ? computed * FontValues.CodeScale : computed / FontValues.CodeScale);
                break;
            case ShareOrigin or LengthOrigin:
                break;
        }

        if (((LengthValue)_values[(int)PropertyId.FontSize]).Pixels > FontValues.LargestSize)
        {
            _values[(int)PropertyId.FontSize] = LengthValue.Of(FontValues.LargestSize);
        }

        return origin;
    }

    private CustomPropertyMap Await(FontStep step, CustomPropertyMap properties)
    {
        if (!_scope.IsWaiting)
        {
            return properties;
        }

        _scope.Evaluate(step, _lengths);

        return _scope.ToMap();
    }

    private void Set(PropertyId property, ReadOnlySpan<CascadedDeclaration> declarations, ComputedStyle from, CustomPropertyMap properties) =>
        Set(property, declarations, from, properties, out _);

    /// <summary>Gives a property its value where a declaration does, and that value before it is computed, null where it is the parent's.</summary>
    private void Set(PropertyId property, ReadOnlySpan<CascadedDeclaration> declarations, ComputedStyle from, CustomPropertyMap properties, out StyleValue? specified)
    {
        specified = null;

        if (_winners[(int)property] is >= 0 and var winner)
        {
            if (_scope.IsWaiting && ValueOf(declarations[winner].Declaration) is VariableValue variable && _scope.DropCycle(variable.Template))
            {
                _cyclic.Add(variable);
                ReportInvalid(variable);
            }

            var value = Specify(property, declarations, from, properties, out var isInherited);
            specified = isInherited ? null : value;
            _values[(int)property] = Compute(property, value, from);
        }
    }

    private static DeclaredValue ValueOf(StyleDeclaration declaration) => declaration switch
    {
        PropertyDeclaration one => one.Value,
        AllDeclaration all => all.Value,
        CustomDeclaration => throw new InvalidOperationException("A custom property is no longhand."),
    };

    private void ReportInvalid(VariableValue variable) =>
        _environment.Report(PdfDiagnosticSeverity.Information, PdfDiagnosticCode.CssInvalidAtComputedValueTime, Invalid, variable.Place);

    private StyleGroup ResolveGroup(StyleGroupId group, ReadOnlySpan<CascadedDeclaration> declarations, ComputedStyle from, CustomPropertyMap properties, bool isRoot)
    {
        var members = PropertyTable.MembersOf(group);
        var isInherited = PropertyTable.GetLonghand(members[0]).IsInherited;

        // A box that says nothing may still be made a block by what it is in, and have its parent's legacy alignment.
        if (!HasWinner(members)
            && !(group == StyleGroupId.Box && (isRoot || from.HasBlockChildren))
            && !(group == StyleGroupId.Flex && LegacyOf(from) is not null))
        {
            return isInherited ? from[group] : Initial[group];
        }

        foreach (var property in members)
        {
            _values[(int)property] = Compute(property, _winners[(int)property] >= 0 || !isInherited ? Specify(property, declarations, from, properties, out _) : from[property], from);
        }

        return Finish(group, from, isRoot);
    }

    private bool HasWinner(ReadOnlySpan<PropertyId> members)
    {
        foreach (var property in members)
        {
            if (_winners[(int)property] >= 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Computes a value, the parent's computed ones being left as they are.</summary>
    /// <param name="property">Its property.</param>
    /// <param name="value">The value.</param>
    /// <param name="from">The parent's style; null for the initial one.</param>
    private StyleValue Compute(PropertyId property, StyleValue value, ComputedStyle? from)
    {
        if (from is not null)
        {
            _environment.Steps.TrySpendOwn(value.IsComputed ? Declared : (long)value.Weight * Declared);
        }

        // A long list in units of the font is another one for every size there is.
        if (!value.IsComputed && !_environment.TrySpend(value.Weight, StyleEnvironment.TooManyValues, place: null))
        {
            value = InitialValues.Of(property);
        }

        return ComputeForm(property, value, from);
    }

    private StyleValue ComputeForm(PropertyId property, StyleValue value, ComputedStyle? from) => property switch
    {
        PropertyId.FontSize => FontValues.SizeOf(value, _lengths),
        PropertyId.FontWeight => FontValues.WeightOf(value.Compute(_lengths), from),
        PropertyId.FontWidth => FontValues.WidthOf(value.Compute(_lengths)),
        PropertyId.LineHeight => FontValues.LineHeightOf(value.Compute(_lengths), _lengths.FontSize),
        PropertyId.Color when value is KeywordValue => from?.Text.Color ?? new ColorValue(0, 0, 0),
        PropertyId.TextAlign or PropertyId.TextAlignLast when value is KeywordValue { Keyword: Keyword.MatchParent } => MatchParent(property, from),
        PropertyId.JustifyItems when value is KeywordValue { Keyword: Keyword.Legacy } =>
            LegacyOf(from) ?? (StyleValue)Keywords.ValueOf(Keyword.Normal),
        PropertyId.BorderTopWidth or PropertyId.BorderRightWidth or PropertyId.BorderBottomWidth or PropertyId.BorderLeftWidth or PropertyId.OutlineWidth
            or PropertyId.ColumnRuleWidth => LineWidthOf(value),
        PropertyId.Opacity or PropertyId.FillOpacity or PropertyId.StrokeOpacity or PropertyId.StopOpacity => ValueForms.Of(property, value.Compute(_lengths)),
        _ => value.Compute(_lengths),
    };

    /// <summary>Gives the alignment <c>justify-items</c> hands down, where it is one that does (CSS Box Alignment 3, section 7.1).</summary>
    private static ListValue? LegacyOf(ComputedStyle? style) =>
        style?.Flex.JustifyItems is ListValue { Items: [KeywordValue { Keyword: Keyword.Legacy }, _] } legacy ? legacy : null;

    private static KeywordValue MatchParent(PropertyId property, ComputedStyle? from)
    {
        var aligned = from is null ? Keyword.Start : property == PropertyId.TextAlign ? from.Text.TextAlign : from.Text.TextAlignLast;
        var isRightToLeft = from?.IsRightToLeft == true;

        return Keywords.ValueOf(aligned switch
        {
            Keyword.Start => isRightToLeft ? Keyword.Right : Keyword.Left,
            Keyword.End => isRightToLeft ? Keyword.Left : Keyword.Right,
            _ => aligned,
        });
    }

    private StyleValue LineWidthOf(StyleValue value) => value is KeywordValue { Keyword: var width }
        ? LengthValue.Of(width switch { Keyword.Thin => 1, Keyword.Thick => 5, _ => 3 })
        : value.Compute(_lengths);

    /// <summary>Gives a group its last form, where the value of a property depends on that of another.</summary>
    private StyleGroup Finish(StyleGroupId group, ComputedStyle? from, bool isRoot)
    {
        switch (group)
        {
            case StyleGroupId.Box:
                FinishBox(isRoot, from?.HasBlockChildren == true);
                break;
            case StyleGroupId.Border:
                ClearWidth(PropertyId.BorderTopWidth, PropertyId.BorderTopStyle);
                ClearWidth(PropertyId.BorderRightWidth, PropertyId.BorderRightStyle);
                ClearWidth(PropertyId.BorderBottomWidth, PropertyId.BorderBottomStyle);
                ClearWidth(PropertyId.BorderLeftWidth, PropertyId.BorderLeftStyle);
                break;
            default:
                break;
        }

        return _interner.Intern(group, Gather(group));
    }

    private void ClearWidth(PropertyId width, PropertyId style)
    {
        if (_values[(int)style] is KeywordValue { Keyword: Keyword.None or Keyword.Hidden })
        {
            _values[(int)width] = LengthValue.Zero;
        }
    }

    /// <summary>Settles what a box is by how it is placed (CSS Display 3, section 2.7; CSS 2, section 9.7), and how it overflows (CSS Overflow 3, section 3.1).</summary>
    private void FinishBox(bool isRoot, bool isItem)
    {
        var isBlock = isRoot || isItem;

        // The root has a box whatever it asks for (CSS Display 3, section 2.8).
        if (isRoot && _values[(int)PropertyId.Display] is KeywordValue { Keyword: Keyword.Contents })
        {
            _values[(int)PropertyId.Display] = Keywords.ValueOf(Keyword.Block);
        }

        if (_values[(int)PropertyId.Position] is KeywordValue { Keyword: Keyword.Absolute or Keyword.Fixed })
        {
            _values[(int)PropertyId.Float] = Keywords.ValueOf(Keyword.None);
            isBlock = true;
        }

        if (isBlock || _values[(int)PropertyId.Float] is not KeywordValue { Keyword: Keyword.None or Keyword.Footnote })
        {
            var display = ((KeywordValue)_values[(int)PropertyId.Display]).Keyword;
            _wouldBeInLine = BlockOf(display) != display;
            _values[(int)PropertyId.Display] = Keywords.ValueOf(BlockOf(display));
        }

        var (x, y) = (((KeywordValue)_values[(int)PropertyId.OverflowX]).Keyword, ((KeywordValue)_values[(int)PropertyId.OverflowY]).Keyword);

        if (Scrolls(x) != Scrolls(y))
        {
            _values[(int)PropertyId.OverflowX] = Keywords.ValueOf(Scrolling(x));
            _values[(int)PropertyId.OverflowY] = Keywords.ValueOf(Scrolling(y));
        }

        static bool Scrolls(Keyword overflow) => overflow is not (Keyword.Visible or Keyword.Clip);

        static Keyword Scrolling(Keyword overflow) => overflow switch { Keyword.Visible => Keyword.Auto, Keyword.Clip => Keyword.Hidden, _ => overflow };
    }

    private static Keyword BlockOf(Keyword display) => display switch
    {
        Keyword.InlineTable => Keyword.Table,
        Keyword.InlineFlex => Keyword.Flex,
        Keyword.InlineGrid => Keyword.Grid,
        Keyword.Inline or Keyword.InlineBlock or Keyword.RunIn or Keyword.TableRowGroup or Keyword.TableHeaderGroup or Keyword.TableFooterGroup or Keyword.TableRow
            or Keyword.TableCell or Keyword.TableColumnGroup or Keyword.TableColumn or Keyword.TableCaption => Keyword.Block,
        _ => display,
    };

    private StyleGroup Gather(StyleGroupId group)
    {
        var members = PropertyTable.MembersOf(group);
        var values = new StyleValue[members.Length];

        for (var index = 0; index < values.Length; index++)
        {
            values[index] = _values[(int)members[index]];
        }

        return new StyleGroup(values);
    }

    /// <summary>Compares what a declaration is expanded with by what it is, and not by the text it holds, which may be long.</summary>
    private sealed class SameReferences : IEqualityComparer<(VariableValue Variable, object With)>
    {
        /// <inheritdoc/>
        public bool Equals((VariableValue Variable, object With) x, (VariableValue Variable, object With) y) => x.Variable == y.Variable && ReferenceEquals(x.With, y.With);

        /// <inheritdoc/>
        public int GetHashCode((VariableValue Variable, object With) obj) =>
            HashCode.Combine(RuntimeHelpers.GetHashCode(obj.Variable), RuntimeHelpers.GetHashCode(obj.With));
    }

    /// <summary>The declarations custom properties come from: the same over the same parent's give the same.</summary>
    private sealed class CustomKey(CustomPropertyMap parent, (CustomDeclaration Declaration, WideKeyword? Wide)[] customs) : IEquatable<CustomKey>
    {
        private readonly CustomPropertyMap _parent = parent;
        private readonly (CustomDeclaration Declaration, WideKeyword? Wide)[] _customs = customs;

        /// <inheritdoc/>
        public bool Equals(CustomKey? other)
        {
            if (other is null || _parent != other._parent || _customs.Length != other._customs.Length)
            {
                return false;
            }

            for (var index = 0; index < _customs.Length; index++)
            {
                if (!ReferenceEquals(_customs[index].Declaration, other._customs[index].Declaration) || _customs[index].Wide != other._customs[index].Wide)
                {
                    return false;
                }
            }

            return true;
        }

        /// <inheritdoc/>
        public override bool Equals(object? obj) => Equals(obj as CustomKey);

        /// <inheritdoc/>
        public override int GetHashCode()
        {
            var hash = default(HashCode);
            hash.Add(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(_parent));

            foreach (var (declaration, _) in _customs)
            {
                hash.Add(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(declaration));
            }

            return hash.ToHashCode();
        }
    }
}
