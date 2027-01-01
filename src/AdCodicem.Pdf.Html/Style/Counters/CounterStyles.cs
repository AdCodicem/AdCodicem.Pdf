using System.Diagnostics.CodeAnalysis;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Html.Css;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>The counter styles of a document: those its stylesheets define, over those every document has (CSS Counter Styles 3).</summary>
/// <param name="rules">What the stylesheets define: of two of a name, the last is the one.</param>
internal sealed class CounterStyles(IEnumerable<CounterStyleRule> rules)
{
    /// <summary>The name of the style that writes any number, and that no stylesheet changes.</summary>
    internal const string Decimal = "decimal";

    private const string Undefined = "An @counter-style was dropped: its name is missing or may not be given, its system is not valid, or it has not the symbols that takes.";

    private readonly Dictionary<string, CounterStyleRule> _rules = ByName(rules);
    private readonly Dictionary<string, CounterStyle> _styles = new(StringComparer.Ordinal);

    /// <summary>The style each value asks for, by the value it is: a declaration has one for all its elements, and a name may be as long as a stylesheet.</summary>
    private readonly Dictionary<StyleValue, CounterStyle> _asked = new(ReferenceEqualityComparer.Instance);

    /// <summary>The style each falls back to, where it was asked for.</summary>
    private readonly Dictionary<CounterStyle, CounterStyle> _fallbacks = [];

    /// <summary>Reads the <c>@counter-style</c> rules of stylesheets, in the order the cascade has them (CSS Cascade 5, section 6.4).</summary>
    /// <param name="sheets">The stylesheets, their layers ranked.</param>
    /// <param name="known">How many of the rules with descriptors were read before, what is wrong with them reported then.</param>
    /// <param name="report">Receives the rules that define nothing.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>What they define, from the weakest.</returns>
    internal static IReadOnlyList<CounterStyleRule> Read(CssRuleSet sheets, int known, ICssReport report, CancellationToken cancellationToken)
    {
        List<(CounterStyleRule Rule, int Rank)> read = [];

        for (var index = 0; index < sheets.Descriptors.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (sheet, node, layer) = sheets.Descriptors[index];

            if (!sheet.Tokens.ValueIsKeyword(sheet.NameOf(sheet[node]), "counter-style"))
            {
                continue;
            }

            if (CounterStyleRule.Read(sheet, node) is { } rule)
            {
                read.Add((rule, layer.Rank));
            }
            else if (index >= known)
            {
                var (line, column) = sheet.PositionOf(sheet[node]);
                report.Report(PdfDiagnosticSeverity.Warning, PdfDiagnosticCode.CssAtRuleUnsupported, Undefined, sheet.Source, line, column);
            }
        }

        return [.. read.OrderBy(one => one.Rank).Select(one => one.Rule)];
    }

    /// <summary>Gives the style that a value asks for.</summary>
    /// <param name="value">A name, or <c>symbols()</c>.</param>
    /// <returns>The style: that of decimal numbers for a name that is no style's.</returns>
    internal CounterStyle Of(StyleValue value)
    {
        if (!_asked.TryGetValue(value, out var style))
        {
            _asked.Add(value, style = value is FunctionValue function ? CounterStyle.Of(function) : Of(((IdentValue)value).Name));
        }

        return style;
    }

    /// <summary>Gives the style of a name.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The style: that of decimal numbers where the name is no style's.</returns>
    internal CounterStyle Of(string name)
    {
        name = PredefinedCounterStyles.NameOf(name);

        return TryFind(name, out var style) ? style : Resolve(name);
    }

    /// <summary>Writes a number, by the style or by those it falls back to (section 2).</summary>
    /// <param name="style">The style.</param>
    /// <param name="value">The number.</param>
    /// <param name="tried">How many styles were asked: a document can have each fall back to the next, and ask for as many numbers as it has elements.</param>
    /// <returns>The text.</returns>
    internal string Write(CounterStyle style, int value, out int tried)
    {
        tried = 1;

        if (style.Write(value) is { } text)
        {
            return text;
        }

        HashSet<CounterStyle> asked = [style];

        for (style = FallbackOf(style); asked.Add(style); style = FallbackOf(style))
        {
            tried++;

            if (style.Write(value) is { } other)
            {
                return other;
            }
        }

        tried++;

        return Of(Decimal).Write(value)!;
    }

    private CounterStyle FallbackOf(CounterStyle style)
    {
        if (!_fallbacks.TryGetValue(style, out var fallback))
        {
            _fallbacks.Add(style, fallback = Of(style.Fallback));
        }

        return fallback;
    }

    private static Dictionary<string, CounterStyleRule> ByName(IEnumerable<CounterStyleRule> rules)
    {
        Dictionary<string, CounterStyleRule> named = new(StringComparer.Ordinal);

        foreach (var rule in rules)
        {
            named[rule.Name] = rule;
        }

        return named;
    }

    private bool TryFind(string name, [NotNullWhen(true)] out CounterStyle? style) => _styles.TryGetValue(name, out style);

    private CounterStyleRule? RuleOf(string name) => _rules.GetValueOrDefault(name) ?? PredefinedCounterStyles.Find(name);

    /// <summary>Makes a style, and those it extends, from the last of them: a stylesheet can have as many in a row as it has rules.</summary>
    private CounterStyle Resolve(string name)
    {
        // What a name no style has stands for, and what the styles that extend each other in a circle are taken to extend.
        if (RuleOf(name) is not { } rule)
        {
            return Of(Decimal);
        }

        List<ExtendingCounterStyle> path = [];
        Dictionary<string, int> places = new(StringComparer.Ordinal);
        CounterStyle? style = null;

        while (style is null)
        {
            switch (rule)
            {
                case OwnCounterStyle own:
                    _styles.Add(own.Name, style = new CounterStyle(own.System, own.Details));
                    break;

                case ExtendingCounterStyle extending:
                    places.Add(extending.Name, path.Count);
                    path.Add(extending);

                    if (places.TryGetValue(extending.Extended, out var start))
                    {
                        foreach (var one in path[start..])
                        {
                            style = Extend(one, Of(Decimal));
                        }

                        path.RemoveRange(start, path.Count - start);
                        style = path.Count == 0 ? style : Of(extending.Extended);
                    }
                    else if (!TryFind(extending.Extended, out style))
                    {
                        if (RuleOf(extending.Extended) is { } next)
                        {
                            rule = next;
                        }
                        else
                        {
                            style = Of(Decimal);
                        }
                    }

                    break;
            }
        }

        for (var index = path.Count - 1; index >= 0; index--)
        {
            style = Extend(path[index], style);
        }

        return Of(name);
    }

    private CounterStyle Extend(ExtendingCounterStyle rule, CounterStyle extended)
    {
        var style = new CounterStyle(extended.System, rule.Details.Over(extended.Details));
        _styles.Add(rule.Name, style);

        return style;
    }
}
