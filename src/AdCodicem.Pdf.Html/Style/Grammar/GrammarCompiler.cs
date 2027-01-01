using System.Collections.Concurrent;
using System.Globalization;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>Reads the grammars <c>properties.json</c> writes: ours alone, never a document's.</summary>
internal ref struct GrammarCompiler
{
    private static readonly ConcurrentDictionary<string, GrammarNode> Compiled = new(StringComparer.Ordinal);

    private readonly string _text;
    private int _position;

    private GrammarCompiler(string text) => _text = text;

    private readonly char Current => _position < _text.Length ? _text[_position] : '\0';

    /// <summary>Makes what reads a grammar.</summary>
    /// <param name="grammar">The grammar.</param>
    /// <returns>The node.</returns>
    /// <exception cref="InvalidOperationException">The grammar is written wrong.</exception>
    internal static GrammarNode Compile(string grammar)
    {
        var compiler = new GrammarCompiler(grammar);
        var node = compiler.ReadChoice();

        return compiler._position == grammar.Length ? node : throw compiler.Fault("nothing");
    }

    private readonly InvalidOperationException Fault(string expected) => new($"The grammar {_text} has something else than {expected} at {_position}.");

    private GrammarNode ReadChoice()
    {
        List<GrammarNode> nodes = [ReadSome()];

        while (TryPass("|"))
        {
            nodes.Add(ReadSome());
        }

        if (nodes.Count == 1)
        {
            return nodes[0];
        }

        // Keywords that are next to each other are one test.
        List<GrammarNode> merged = [];

        foreach (var node in nodes)
        {
            if (node is KeywordNode keywords && merged is [.., KeywordNode before])
            {
                merged[^1] = new KeywordNode(Enumerable.Range(0, Keywords.Count).Select(index => (Keyword)index).Where(keyword => keywords.Has(keyword) || before.Has(keyword)));
            }
            else
            {
                merged.Add(node);
            }
        }

        return merged.Count == 1 ? merged[0] : new ChoiceNode([.. merged]);
    }

    private GrammarNode ReadSome()
    {
        List<GrammarNode> nodes = [ReadAll()];

        while (TryPass("||"))
        {
            nodes.Add(ReadAll());
        }

        return nodes.Count == 1 ? nodes[0] : new AnyOrderNode([.. nodes], needsAll: false);
    }

    private GrammarNode ReadAll()
    {
        List<GrammarNode> nodes = [ReadSequence()];

        while (TryPass("&&"))
        {
            nodes.Add(ReadSequence());
        }

        return nodes.Count == 1 ? nodes[0] : new AnyOrderNode([.. nodes], needsAll: true);
    }

    private GrammarNode ReadSequence()
    {
        List<GrammarNode> nodes = [];

        for (PassSpaces(); Current is not ('\0' or ']' or ')' or '|' or '&'); PassSpaces())
        {
            nodes.Add(ReadMultiplied());
        }

        // A function may take nothing.
        return nodes.Count == 1 ? nodes[0] : new SequenceNode([.. nodes]);
    }

    private GrammarNode ReadMultiplied()
    {
        var node = ReadOne();

        while (true)
        {
            switch (Current)
            {
                case '*':
                    _position++;
                    node = new RepeatNode(node, 0, int.MaxValue, hasCommas: false);
                    break;
                case '+':
                    _position++;
                    node = new RepeatNode(node, 1, int.MaxValue, hasCommas: false);
                    break;
                case '?':
                    _position++;
                    node = new RepeatNode(node, 0, 1, hasCommas: false);
                    break;
                case '#':
                    _position++;
                    node = new RepeatNode(node, 1, int.MaxValue, hasCommas: true);
                    break;
                case '{':
                    var counts = ReadTo('}')[1..].Split(',');
                    node = new RepeatNode(node, int.Parse(counts[0], CultureInfo.InvariantCulture), int.Parse(counts[^1], CultureInfo.InvariantCulture), hasCommas: false);
                    break;
                default:
                    return node;
            }
        }
    }

    private GrammarNode ReadOne()
    {
        switch (Current)
        {
            case '[':
                _position++;
                var group = ReadChoice();

                return Pass(']', group);
            case ',':
                _position++;
                return new SeparatorNode(ListSeparator.Comma);
            case '/':
                _position++;
                return new SeparatorNode(ListSeparator.Slash);
            case '<':
                return ReadType(ReadTo('>')[1..]);
            default:
                return ReadWord();
        }
    }

    private GrammarNode ReadWord()
    {
        var start = _position;

        while (char.IsAsciiLetterOrDigit(Current) || Current == '-')
        {
            _position++;
        }

        if (!Keywords.TryFind(_text.AsSpan(start, _position - start), out var keyword))
        {
            throw Fault("a keyword");
        }

        if (Current != '(')
        {
            return new KeywordNode([keyword]);
        }

        _position++;
        var arguments = ReadChoice();

        return Pass(')', new FunctionNode(keyword, arguments));
    }

    private static GrammarNode ReadType(string type)
    {
        if (type[0] == '\'')
        {
            return new PropertyNode(type.Trim('\''));
        }

        var words = type.Split(' ');
        var (min, max) = (double.NegativeInfinity, double.PositiveInfinity);

        if (words is [_, ['[', .. var range, ']']])
        {
            var bounds = range.Split(',');
            (min, max) = (ReadBound(bounds[0]), ReadBound(bounds[1]));
        }

        if (Enum.TryParse<ValueType>(words[0].Replace("-", string.Empty, StringComparison.Ordinal), ignoreCase: true, out var primitive))
        {
            return new TypeNode(primitive, min, max, words is [_, "except", .. var excluded] ? excluded : []);
        }

        return Compiled.GetOrAdd(
            words[0],
            name =>
            {
                var node = Compile(PropertyTable.TypeOf(name));

                // What is a whole in the lists it is in.
                return name switch
                {
                    "position" or "bg-position" => new GroupNode(node, Positions.Normalize),
                    "ratio" => new GroupNode(node, ratio => ratio is ListValue ? ratio : new ListValue(ListSeparator.Slash, ratio, new NumberValue(1))),
                    _ => node,
                };
            });
    }

    private static double ReadBound(string bound) => bound switch
    {
        "∞" => double.PositiveInfinity,
        "-∞" => double.NegativeInfinity,
        _ => double.Parse(bound.TrimEnd('d', 'e', 'g', 's'), CultureInfo.InvariantCulture),
    };

    private string ReadTo(char end)
    {
        var start = _position;
        _position = _text.IndexOf(end, start) + 1;

        return _position == 0 ? throw Fault($"what {end} ends") : _text[start..(_position - 1)];
    }

    private GrammarNode Pass(char expected, GrammarNode node)
    {
        PassSpaces();

        if (Current != expected)
        {
            throw Fault($"{expected}");
        }

        _position++;

        return node;
    }

    private bool TryPass(string expected)
    {
        PassSpaces();

        if (!_text.AsSpan(_position).StartsWith(expected, StringComparison.Ordinal) || (expected == "|" && _text.AsSpan(_position).StartsWith("||", StringComparison.Ordinal)))
        {
            return false;
        }

        _position += expected.Length;

        return true;
    }

    private void PassSpaces()
    {
        while (Current == ' ')
        {
            _position++;
        }
    }
}
