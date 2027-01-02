namespace AdCodicem.Pdf.Html.Style;

/// <summary>
/// A part of what a property takes, in the value definition syntax of CSS Values 4 (section 2): it reads as much as it can from where the reader is,
/// and does not go back on it. The properties' grammars are written for that, and nest no deeper than they are written, whatever a document has.
/// </summary>
internal closed class GrammarNode
{
    /// <summary>Reads what the node takes.</summary>
    /// <param name="reader">The value, left where it was where the node does not take what comes.</param>
    /// <returns>Whether it takes what comes, which may be nothing.</returns>
    internal abstract bool Read(ValueReader reader);
}

/// <summary>One of several keywords.</summary>
internal sealed class KeywordNode : GrammarNode
{
    private readonly ulong[] _keywords;

    /// <summary>Makes the node.</summary>
    /// <param name="keywords">The keywords.</param>
    internal KeywordNode(IEnumerable<Keyword> keywords)
    {
        _keywords = new ulong[(Keywords.Count + 63) / 64];

        foreach (var keyword in keywords)
        {
            _keywords[(int)keyword / 64] |= 1UL << ((int)keyword % 64);
        }
    }

    /// <summary>Gives whether a keyword is one of them.</summary>
    /// <param name="keyword">The keyword.</param>
    /// <returns>Whether it is.</returns>
    internal bool Has(Keyword keyword) => (_keywords[(int)keyword / 64] & (1UL << ((int)keyword % 64))) != 0;

    /// <inheritdoc/>
    internal override bool Read(ValueReader reader)
    {
        if (reader.Keyword is not { } keyword || !Has(keyword))
        {
            return false;
        }

        reader.Add(Keywords.ValueOf(keyword));
        reader.Pass();

        return true;
    }
}

/// <summary>A name a document chose, whose case counts.</summary>
/// <param name="name">The name.</param>
internal sealed class NameNode(string name) : GrammarNode
{
    /// <inheritdoc/>
    internal override bool Read(ValueReader reader) => reader.ReadName(name);
}

/// <summary>A comma or a slash.</summary>
/// <param name="separator">Which.</param>
internal sealed class SeparatorNode(ListSeparator separator) : GrammarNode
{
    /// <inheritdoc/>
    internal override bool Read(ValueReader reader) => reader.ReadSeparator(separator);
}

/// <summary>A value of a type that is no grammar of its own.</summary>
/// <param name="type">The type.</param>
/// <param name="min">The least it may be, for a number.</param>
/// <param name="max">The most it may be, for a number.</param>
/// <param name="excluded">The names it may not be.</param>
internal sealed class TypeNode(ValueType type, double min, double max, string[] excluded) : GrammarNode
{
    /// <inheritdoc/>
    internal override bool Read(ValueReader reader) => type switch
    {
        ValueType.Number => reader.ReadNumeric(NumericKind.Number, min, max),
        ValueType.Integer => reader.ReadNumeric(NumericKind.Integer, min, max),
        ValueType.Percentage => reader.ReadNumeric(NumericKind.Percentage, min, max),
        ValueType.Length => reader.ReadNumeric(NumericKind.Length, min, max),
        ValueType.LengthPercentage => reader.ReadNumeric(NumericKind.LengthPercentage, min, max),
        ValueType.Angle => reader.ReadNumeric(NumericKind.Angle, min, max),
        ValueType.Time => reader.ReadNumeric(NumericKind.Time, min, max),
        ValueType.Resolution => reader.ReadNumeric(NumericKind.Resolution, min, max),
        ValueType.Flex => reader.ReadNumeric(NumericKind.Flex, min, max),
        ValueType.Zero => reader.ReadZeroAngle(),
        ValueType.String => reader.ReadString(),
        ValueType.OpentypeTag => reader.ReadTag(),
        ValueType.PathData => reader.ReadPathData(),
        ValueType.Url => reader.ReadUrl(),
        ValueType.Color => reader.ReadColor(),
        ValueType.CustomIdent => reader.ReadIdent(excluded),
        ValueType.AnyIdent => reader.ReadAnyIdent(),
        ValueType.FamilyName => reader.ReadFamilyName(),
        _ => reader.ReadLineNames(),
    };
}

/// <summary>Several, in order.</summary>
/// <param name="nodes">What they are.</param>
internal sealed class SequenceNode(GrammarNode[] nodes) : GrammarNode
{
    /// <inheritdoc/>
    internal override bool Read(ValueReader reader)
    {
        var start = reader.Mark();

        foreach (var node in nodes)
        {
            if (!node.Read(reader))
            {
                reader.Return(start);
                return false;
            }
        }

        return true;
    }
}

/// <summary>One of several: the one that reads the most, and of those that read as much, the first.</summary>
/// <param name="nodes">What they are.</param>
internal sealed class ChoiceNode(GrammarNode[] nodes) : GrammarNode
{
    /// <inheritdoc/>
    internal override bool Read(ValueReader reader)
    {
        var start = reader.Mark();
        ReaderMark? best = null;

        foreach (var node in nodes)
        {
            // What the best read stays where it is, and what the next one reads comes after.
            reader.MoveTo(start);
            var before = reader.Mark();

            if (!node.Read(reader))
            {
                continue;
            }

            if (best is not { } last)
            {
                best = reader.Mark();
            }
            else if (reader.Mark().Position > last.Position)
            {
                reader.Remove(start.Values, before.Values);
                best = reader.Mark();
            }
            else
            {
                reader.Return(before);
            }

            if (reader.IsAtEnd)
            {
                break;
            }
        }

        reader.MoveTo(best ?? start);

        return best is not null;
    }
}

/// <summary>Several in any order, which are given in the order they are written in: each of them, or at least one.</summary>
/// <param name="nodes">What they are.</param>
/// <param name="needsAll">Whether each must be there.</param>
internal sealed class AnyOrderNode(GrammarNode[] nodes, bool needsAll) : GrammarNode
{
    /// <summary>The most parts a grammar has in any order. <c>font-variant</c> has the most.</summary>
    internal const int MaxNodes = 16;

    /// <inheritdoc/>
    internal override bool Read(ValueReader reader)
    {
        var start = reader.Mark();

        if (Read(reader, isReversed: false) || (needsAll && Read(reader, isReversed: true)))
        {
            return true;
        }

        reader.Return(start);

        return false;
    }

    /// <summary>
    /// Reads each where it comes, the first that takes what comes first. In <c>center left</c>, <c>center</c> may be either: taking the parts from the last
    /// gives it to the other.
    /// </summary>
    private bool Read(ValueReader reader, bool isReversed)
    {
        var start = reader.Mark();
        Span<Range> parts = stackalloc Range[MaxNodes];
        Span<bool> isRead = stackalloc bool[MaxNodes];
        isRead.Clear();
        var (isInOrder, last, hasRead) = (true, -1, true);

        while (hasRead && !reader.IsAtEnd)
        {
            hasRead = false;

            for (var turn = 0; turn < nodes.Length && !hasRead; turn++)
            {
                var index = isReversed ? nodes.Length - 1 - turn : turn;
                var before = reader.Mark();

                if (isRead[index] || !nodes[index].Read(reader) || reader.Mark().Position == before.Position)
                {
                    continue;
                }

                (isRead[index], hasRead) = (true, true);
                parts[index] = before.Values..reader.Mark().Values;
                isInOrder &= index > last;
                last = index;
            }
        }

        if (needsAll)
        {
            // What is left must take nothing.
            for (var index = 0; index < nodes.Length; index++)
            {
                if (!isRead[index] && !nodes[index].Read(reader))
                {
                    reader.Return(start);
                    return false;
                }
            }
        }
        else if (last < 0)
        {
            return false;
        }

        if (!isInOrder)
        {
            reader.Arrange(start.Values, parts[..nodes.Length], isRead);
        }

        return true;
    }
}

/// <summary>One thing several times, one after the other or with commas between.</summary>
/// <param name="node">What it is.</param>
/// <param name="min">The fewest times.</param>
/// <param name="max">The most times.</param>
/// <param name="hasCommas">Whether there are commas between.</param>
internal sealed class RepeatNode(GrammarNode node, int min, int max, bool hasCommas) : GrammarNode
{
    /// <inheritdoc/>
    internal override bool Read(ValueReader reader)
    {
        var start = reader.Mark();
        var count = 0;

        while (count < max && !reader.IsAtEnd)
        {
            var before = reader.Mark();

            if ((hasCommas && count > 0 && !reader.ReadSeparator(ListSeparator.Comma)) || !node.Read(reader) || reader.Mark().Position == before.Position)
            {
                reader.Return(before);
                break;
            }

            count++;
        }

        if (count < min)
        {
            reader.Return(start);
            return false;
        }

        return true;
    }
}

/// <summary>A function.</summary>
/// <param name="name">Its name.</param>
/// <param name="arguments">What it takes.</param>
internal sealed class FunctionNode(Keyword name, GrammarNode arguments) : GrammarNode
{
    /// <inheritdoc/>
    internal override bool Read(ValueReader reader)
    {
        var start = reader.Mark();

        if (!reader.Enter(name, out var outerEnd))
        {
            return false;
        }

        if (!arguments.Read(reader) || !reader.IsAtEnd)
        {
            reader.Leave(outerEnd);
            reader.Return(start);
            return false;
        }

        reader.Leave(outerEnd);
        reader.Add(new FunctionValue(name, reader.Take(start.Values)));

        return true;
    }
}

/// <summary>What is one value in the list it is in, though it has several.</summary>
/// <param name="node">What it is.</param>
/// <param name="normalize">Gives the one form of what can be written in several.</param>
internal sealed class GroupNode(GrammarNode node, Func<StyleValue, StyleValue> normalize) : GrammarNode
{
    /// <inheritdoc/>
    internal override bool Read(ValueReader reader)
    {
        var start = reader.Mark();

        if (!node.Read(reader))
        {
            return false;
        }

        reader.Add(normalize(reader.Take(start.Values)));

        return true;
    }
}

/// <summary>What another property takes.</summary>
/// <param name="name">The property's name.</param>
internal sealed class PropertyNode(string name) : GrammarNode
{
    /// <inheritdoc/>
    internal override bool Read(ValueReader reader) => PropertyTable.Find(name) switch
    {
        LonghandProperty longhand => longhand.Grammar.Read(reader),
        ShorthandProperty shorthand => shorthand.Grammar.Read(reader),
        _ => throw new InvalidOperationException($"A grammar names {name}, which has none."),
    };
}
