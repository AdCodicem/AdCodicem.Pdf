using System.Globalization;
using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Tests.Style;

/// <summary>
/// Writes values that a grammar of the property table takes, from the grammar's own text: it shares nothing with what compiles grammars and reads values,
/// so that the two are held to each other.
/// </summary>
/// <param name="random">What it chooses by.</param>
/// <param name="hasFontUnits">Whether lengths may be in units that the font measures.</param>
internal sealed class GrammarSampler(Random random, bool hasFontUnits = true)
{
    private readonly Dictionary<string, string[]> _tokens = new(StringComparer.Ordinal);
    private int _depth;

    /// <summary>Writes a value.</summary>
    internal string Sample(string grammar)
    {
        if (!_tokens.TryGetValue(grammar, out var tokens))
        {
            _tokens[grammar] = tokens = [.. Tokens(grammar)];
        }

        var position = 0;
        _depth++;
        var sample = Choice(tokens, ref position, isWritten: true);
        _depth--;

        return string.Join(' ', sample.Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    private static IEnumerable<string> Tokens(string grammar)
    {
        for (var index = 0; index < grammar.Length;)
        {
            var start = index++;

            switch (grammar[start])
            {
                case ' ':
                    continue;
                case '<':
                    index = grammar.IndexOf('>', start) + 1;
                    break;
                case '{':
                    index = grammar.IndexOf('}', start) + 1;
                    break;
                case '|' or '&' when index < grammar.Length && grammar[index] == grammar[start]:
                    index++;
                    break;
                case var letter when char.IsLetterOrDigit(letter) || letter == '-':
                    while (index < grammar.Length && (char.IsLetterOrDigit(grammar[index]) || grammar[index] == '-'))
                    {
                        index++;
                    }

                    index += index < grammar.Length && grammar[index] == '(' ? 1 : 0;
                    break;
                default:
                    break;
            }

            yield return grammar[start..index];
        }
    }

    private static string At(string[] tokens, int position) => position < tokens.Length ? tokens[position] : string.Empty;

    /// <summary>Every alternative is read, and one written; the shortest ones past some depth, for grammars that nest.</summary>
    private string Choice(string[] tokens, ref int position, bool isWritten)
    {
        var start = position;
        var count = 1;
        Any(tokens, ref position, isWritten: false);

        while (At(tokens, position) == "|")
        {
            position++;
            Any(tokens, ref position, isWritten: false);
            count++;
        }

        if (!isWritten)
        {
            return string.Empty;
        }

        var end = position;
        var chosen = _depth > 12 ? 0 : random.Next(count);
        position = start;

        for (var index = 0; index < chosen; index++)
        {
            Any(tokens, ref position, isWritten: false);
            position++;
        }

        var sample = Any(tokens, ref position, isWritten: true);
        position = end;

        return sample;
    }

    private string Any(string[] tokens, ref int position, bool isWritten)
    {
        List<string> parts = [All(tokens, ref position, isWritten)];

        while (At(tokens, position) == "||")
        {
            position++;
            parts.Add(All(tokens, ref position, isWritten));
        }

        var kept = parts.Count == 1 ? 1 : random.Next(1, parts.Count + 1);

        return string.Join(' ', Shuffled(parts).Take(kept));
    }

    private string All(string[] tokens, ref int position, bool isWritten)
    {
        List<string> parts = [Sequence(tokens, ref position, isWritten)];

        while (At(tokens, position) == "&&")
        {
            position++;
            parts.Add(Sequence(tokens, ref position, isWritten));
        }

        return string.Join(' ', Shuffled(parts));
    }

    private string[] Shuffled(List<string> parts)
    {
        string[] shuffled = [.. parts];
        random.Shuffle(shuffled);

        return shuffled;
    }

    private string Sequence(string[] tokens, ref int position, bool isWritten)
    {
        var sample = string.Empty;

        while (At(tokens, position) is not ("" or "|" or "||" or "&&" or "]" or ")"))
        {
            sample += " " + Repeated(tokens, ref position, isWritten);
        }

        return sample;
    }

    private string Repeated(string[] tokens, ref int position, bool isWritten)
    {
        var start = position;
        One(tokens, ref position, isWritten: false);
        var (least, most, separator) = (1, 1, " ");

        while (At(tokens, position) is "*" or "+" or "?" or "#" or ['{', ..])
        {
            var multiplier = tokens[position++];
            (least, most, separator) = multiplier switch
            {
                "*" => (0, 3, " "),
                "+" => (1, 3, " "),
                "?" => (0, most, separator),
                "#" => (1, 3, " , "),
                _ => (int.Parse(multiplier[1..^1].Split(',')[0], CultureInfo.InvariantCulture), int.Parse(multiplier[1..^1].Split(',')[^1], CultureInfo.InvariantCulture), separator),
            };
        }

        if (!isWritten)
        {
            return string.Empty;
        }

        var end = position;
        List<string> samples = [];

        for (var count = _depth > 12 ? least : random.Next(least, most + 1); count > 0; count--)
        {
            position = start;
            samples.Add(One(tokens, ref position, isWritten: true));
        }

        position = end;

        return string.Join(separator, samples);
    }

    private string One(string[] tokens, ref int position, bool isWritten)
    {
        var token = tokens[position++];

        switch (token)
        {
            case "[":
                var group = Choice(tokens, ref position, isWritten);
                position++;

                return group;
            case [.., '(']:
                var arguments = Choice(tokens, ref position, isWritten);
                position++;

                return $"{token}{arguments})";
            case ['<', ..]:
                return isWritten ? Type(token[1..^1]) : string.Empty;
            default:
                return token;
        }
    }

    private string Type(string type)
    {
        if (type[0] == '\'')
        {
            var name = type.Trim('\'');
            var property = PropertyTable.Find(name) ?? PropertyTable.Get(Enum.Parse<PropertyId>(name));

            return Sample(property is LogicalProperty logical ? PropertyTable.GrammarOf(logical.Id).GrammarText : property.GrammarTextOf());
        }

        var (word, rest) = type.Split(' ', 2) is [var first, var second] ? (first, second) : (type, string.Empty);

        var (least, most) = (-9.0, 9.0);

        if (rest is ['[', ..])
        {
            var bounds = rest[1..^1].Split(',').Select(bound => bound.TrimEnd('d', 'e', 'g', 's')).ToArray();
            least = bounds[0] == "-∞" ? -9 : double.Parse(bounds[0], CultureInfo.InvariantCulture);
            most = bounds[1] == "∞" ? Math.Max(9, least * 2) : double.Parse(bounds[1], CultureInfo.InvariantCulture);
        }

        return word switch
        {
            "number" => Number(string.Empty),
            "integer" => Worked(random.Next((int)least, (int)most + 1).ToString(CultureInfo.InvariantCulture)),
            "percentage" => Number("%"),
            "length" => Length(),
            "length-percentage" => random.Next(3) == 0 ? Number("%") : Length(),
            "angle" => Number(least == -9 ? Pick("deg", "grad", "rad", "turn") : "deg"),
            "time" => Number(Pick("s", "ms")),
            "resolution" => Number(Pick("dpi", "dpcm", "dppx", "x")),
            "flex" => Number("fr"),
            "zero" => "0",
            "string" => Pick("\"a b\"", "'\\\"'", "\"\""),
            "path-data" => Pick("\"M0 0L1 1Z\"", "'m.5-1 2,3'"),
            "opentype-tag" => Pick("\"liga\"", "'ss 1'"),
            "url" => Pick("url(a.png)", "url(\"b c.png\")"),
            "color" => Pick("red", "#123", "#12345678", "rgb(1, 2, 3)", "rgb(1 2 3 / 40%)", "hsl(120deg, 50%, 50%)", "transparent", "currentcolor", "RebeccaPurple"),
            "custom-ident" => Pick("zeta", "éa", "--dashed"),
            "any-ident" => Pick("zeta", "inherit", "auto"),
            "family-name" => Pick("Zeta", "Zeta Sans", "\"Zeta 2\""),
            "line-names" => Pick("[ zeta ]", "[ zeta eta ]", "[ ]"),
            _ => Sample(PropertyTable.TypeOf(word)),
        };

        string Length() => random.Next(8) == 0 ? "0" : Number(hasFontUnits && random.Next(4) == 0
            ? Pick("ex", "ch", "cap", "ic", "lh", "rex", "rch", "rcap", "ric", "rlh")
            : Pick("px", "em", "rem", "mm", "cm", "in", "pt", "pc", "q", "vw", "vh", "vmin", "vmax"));

        string Number(string unit)
        {
            var number = (Math.Round(least + (random.NextDouble() * (most - least)), 2) + 0.0).ToString(CultureInfo.InvariantCulture) + unit;

            // A share of what is left is no length, and takes part in no calculation (CSS Grid 1, section 7.2.4).
            return unit == "fr" ? number : Worked(number);
        }

        // What depends on the font is known once the style is computed alone, whatever it measures.
        string Worked(string number) => random.Next(8) switch
        {
            0 => $"calc({number})",
            1 when hasFontUnits => $"calc({number} * sign(1em))",
            _ => number,
        };
    }

    private string Pick(params ReadOnlySpan<string> samples) => samples[random.Next(samples.Length)];
}

/// <summary>Reads the grammar of any property.</summary>
internal static class Grammars
{
    internal static string GrammarTextOf(this PropertyDefinition property) => property switch
    {
        LonghandProperty longhand => longhand.GrammarText,
        LogicalProperty logical => PropertyTable.GrammarOf(logical.Id).GrammarText,
        ShorthandProperty shorthand => shorthand.GrammarText,
        ParsedProperty parsed => parsed.GrammarText,
    };
}
