namespace AdCodicem.Pdf.Html.Text;

/// <summary>
/// Finds where the lines of a text may end: the rules of Unicode (UAX #14, LB1 to LB31), with what CSS Text 3 changes of them (section 5), and never within a cluster
/// (UAX #29).
/// </summary>
/// <remarks>
/// <para>The text is read once, from its start to its end, a few characters being known at a time: a text of any kind costs what its length does, and nothing is allocated.</para>
/// <para>
/// A <c>wbr</c> is a U+200B in the text, and a box among the words a U+FFFC. Where CSS Text leaves the engine free, it does as browsers do, which the specification lists:
/// no line ends between a slash, a bar or an exclamation mark and the letter after it, and one may after a hyphen that joins a letter or a digit to a digit. Those are letters of an alphabet: an
/// ideograph, a Hangul syllable or a full-width digit is none, and under <c>word-break: break-all</c>, which takes every letter for an ideograph, there is none.
/// </para>
/// </remarks>
internal static class LineBreaks
{
    private const int Hyphen = 0x2010;
    private const int EnDash = 0x2013;
    private const int NoBreakSpace = 0xA0;
    private const int SoftHyphen = 0xAD;
    private const int ZeroWidthJoiner = 0x200D;

    /// <summary>Finds what a line may do after each character.</summary>
    /// <param name="text">The text, in the order it is read.</param>
    /// <param name="runs">The styles of its parts, in order, the last to the end of the text; none for the initial values of CSS. Between two parts, the first's is asked.</param>
    /// <param name="breaks">Where to write it, for each UTF-16 unit: as long as the text. The end of the text is <see cref="LineBreakKind.Forced"/>.</param>
    public static void Find(ReadOnlySpan<char> text, ReadOnlySpan<LineBreakRun> runs, Span<LineBreakKind> breaks)
    {
        if (text.IsEmpty)
        {
            return;
        }

        breaks = breaks[..text.Length];
        breaks.Clear();

        var reader = new LineBreakReader(text, runs, breaks);
        var window = new Window { Before = LineBreakUnit.Edge, Last = reader.Read(), Next = reader.Read(), Second = reader.Read(), Third = reader.Read() };
        window.Enter(LineBreakUnit.Edge);

        while (!window.Next.IsEdge)
        {
            ref var found = ref breaks[window.Last.End - 1];

            if (window.Last.IsNewline)
            {
                // LB4, LB5; CR LF is one cluster.
                found = found == LineBreakKind.None ? found : LineBreakKind.Forced;
            }
            else if (found != LineBreakKind.None)
            {
                found = window.Last.Style.Strictness == LineStrictness.Anywhere && !window.Next.IsNewline ? LineBreakKind.Opportunity
                    : !window.MayEnd() ? LineBreakKind.Emergency
                    : window.Last is { CodePoint: SoftHyphen, Class: LineBreakClass.BA } ? LineBreakKind.Hyphen
                    : LineBreakKind.Opportunity;
            }

            window.Before = window.Last;
            window.Last = window.Next;
            window.Next = window.Second;
            window.Second = window.Third;
            window.Third = reader.Read();
            window.Enter(window.Before);
        }

        breaks[^1] = LineBreakKind.Forced; // LB3
    }

    /// <summary>The characters around the end of a line, and what the rules remember of those before.</summary>
    private ref struct Window
    {
        /// <summary>The character before <see cref="Last"/>.</summary>
        public LineBreakUnit Before;

        /// <summary>The last character of the line.</summary>
        public LineBreakUnit Last;

        /// <summary>The first of the next line, and the two after it.</summary>
        public LineBreakUnit Next;
        public LineBreakUnit Second;
        public LineBreakUnit Third;

        /// <summary>The class of the last character that is no space.</summary>
        private LineBreakClass _shown;

        /// <summary>Whether that one is a quotation mark that opens: LB15a.</summary>
        private bool _isOpeningQuote;

        /// <summary>Whether the line ends in a number, with what goes in one, and then with what may close it: LB25.</summary>
        private bool _isInNumber;
        private bool _isPastNumber;

        /// <summary>Whether it ends in a regional indicator that the next one makes a flag with: LB30a.</summary>
        private bool _isHalfFlag;

        /// <summary>Takes in <see cref="Last"/>.</summary>
        /// <param name="before">What is before it.</param>
        public void Enter(in LineBreakUnit before)
        {
            var kind = Last.Class;
            _isPastNumber = _isInNumber && kind is LineBreakClass.CL or LineBreakClass.CP;
            _isInNumber = kind == LineBreakClass.NU || (_isInNumber && kind is LineBreakClass.SY or LineBreakClass.IS);
            _isHalfFlag = kind == LineBreakClass.RI && !_isHalfFlag;

            if (kind != LineBreakClass.SP)
            {
                _shown = kind;
                _isOpeningQuote = kind == LineBreakClass.QU && Last.Traits.HasFlag(LineBreakTraits.Initial)
                    && (before.IsNewline || before.Class is LineBreakClass.OP or LineBreakClass.QU or LineBreakClass.GL or LineBreakClass.SP or LineBreakClass.ZW);
            }
        }

        /// <summary>Gives whether the line may end between <see cref="Last"/>, which is no newline, and <see cref="Next"/>.</summary>
        public readonly bool MayEnd()
        {
            var (last, next) = (Last.Class, Next.Class);

            if (Next.IsNewline || next is LineBreakClass.SP or LineBreakClass.ZW)
            {
                return false; // LB6, LB7
            }

            if (_shown == LineBreakClass.ZW)
            {
                return true; // LB8
            }

            if (Last.LastCodePoint == ZeroWidthJoiner || (Last.StacksNext && Next.IsSoutheastAsian))
            {
                return false; // LB8a; and the letter a virama puts under another is not parted from it.
            }

            // Letters one after the other are most of most texts, and no rule before LB28 is of two. Those of a script whose words no dictionary is here to
            // find may be parted anywhere (CSS Text 3, 5.5).
            return last == LineBreakClass.AL && next == LineBreakClass.AL
                ? Last.IsSoutheastAsian && Next.IsSoutheastAsian
                : MayEndByRules(last, next) && !(Last.Style.Word == WordBreak.KeepAll && Last.IsKept && Next.IsKept);
        }

        /// <summary>Asks the rules from LB11 on, in their order: the first that is of the two characters answers.</summary>
        private readonly bool MayEndByRules(LineBreakClass last, LineBreakClass next)
        {
            // LB20, as CSS has it (5.5): a line may end on each side of a box, whatever is there but a character that keeps lines from ending and is no U+00A0.
            if (last == LineBreakClass.CB || next == LineBreakClass.CB)
            {
                ref readonly var other = ref next == LineBreakClass.CB ? ref Last : ref Next;
                return other.Class != LineBreakClass.WJ && (other.Class != LineBreakClass.GL || other.CodePoint == NoBreakSpace);
            }

            if (next == LineBreakClass.WJ || last is LineBreakClass.WJ or LineBreakClass.GL)
            {
                return false; // LB11, LB12
            }

            switch (next)
            {
                case LineBreakClass.GL when last is not (LineBreakClass.SP or LineBreakClass.BA or LineBreakClass.HY): // LB12a
                case LineBreakClass.CL or LineBreakClass.CP or LineBreakClass.EX or LineBreakClass.SY: // LB13
                    return false;
            }

            if (_shown == LineBreakClass.OP || _isOpeningQuote)
            {
                return false; // LB14, LB15a
            }

            switch (next)
            {
                case LineBreakClass.QU when Next.Traits.HasFlag(LineBreakTraits.Final) && IsEndOfQuote(Second): // LB15b
                    return false;

                case LineBreakClass.IS: // LB15c, LB15d
                    return last == LineBreakClass.SP && Second.Given == LineBreakClass.NU;

                case LineBreakClass.NS when _shown is LineBreakClass.CL or LineBreakClass.CP: // LB16
                case LineBreakClass.B2 when _shown == LineBreakClass.B2: // LB17
                    return false;
            }

            if (last == LineBreakClass.SP)
            {
                return true; // LB18
            }

            // LB19, LB19a.
            if (next == LineBreakClass.QU && (!Next.Traits.HasFlag(LineBreakTraits.Initial) || !Last.IsEastAsian || !Second.IsEastAsian))
            {
                return false;
            }

            if (last == LineBreakClass.QU && (!Last.Traits.HasFlag(LineBreakTraits.Final) || !Next.IsEastAsian || !Before.IsEastAsian))
            {
                return false;
            }

            return last switch
            {
                // LB20a.
                LineBreakClass.HY or LineBreakClass.BA when next == LineBreakClass.AL && (last == LineBreakClass.HY || Last.CodePoint == Hyphen)
                    && (Before.IsNewline || Before.Class is LineBreakClass.SP or LineBreakClass.ZW or LineBreakClass.CB or LineBreakClass.GL) => false,

                // LB21a.
                LineBreakClass.HY or LineBreakClass.BA when Before.Class == LineBreakClass.HL && next != LineBreakClass.HL && (last == LineBreakClass.HY || !Last.IsEastAsian) => false,

                // The looser rules let a line end before a suffix and after a prefix, not on the other side of either (CSS Text 3, 5.2): a prefix is then as an ideograph is.
                not LineBreakClass.BB when next == LineBreakClass.PO && Next.IsLooseAffix => true,
                LineBreakClass.PR when Last.IsLooseAffix => !IsKeptBefore(LineBreakClass.ID, next),

                _ => !IsKeptBefore(last, next) && !IsKeptAfter(last, next),
            };
        }

        /// <summary>Gives whether what follows a quotation mark says that it closes: LB15b.</summary>
        private static bool IsEndOfQuote(in LineBreakUnit unit) =>
            unit.IsNewline || unit.Class is LineBreakClass.SP or LineBreakClass.GL or LineBreakClass.WJ or LineBreakClass.CL or LineBreakClass.QU or LineBreakClass.CP
                or LineBreakClass.EX or LineBreakClass.IS or LineBreakClass.SY or LineBreakClass.ZW;

        /// <summary>Gives whether the next character is one that stays with the last: the rules from LB21 on, by the class of the next.</summary>
        private readonly bool IsKeptBefore(LineBreakClass last, LineBreakClass next) => next switch
        {
            // LB21; the looser rules let a hyphen start a line after an ideograph (CSS Text 3, 5.2).
            LineBreakClass.BA => !(Last.IsIdeograph && Next.CodePoint is Hyphen or EnDash && Last.Style.Strictness == LineStrictness.Loose),
            LineBreakClass.HY or LineBreakClass.NS => true,

            // LB22; the looser rules part two of them.
            LineBreakClass.IN => last != LineBreakClass.IN || Last.Style.Strictness != LineStrictness.Loose,

            LineBreakClass.NU => last is LineBreakClass.AL or LineBreakClass.HL // LB23
                or LineBreakClass.PO or LineBreakClass.PR or LineBreakClass.IS || _isInNumber // LB25
                || (last == LineBreakClass.HY && !Before.IsAlphanumeric) // LB25, as CSS Text 3 has it (5.2)
                || (last == LineBreakClass.CP && !Last.IsEastAsian), // LB30

            LineBreakClass.PO => Last.IsIdeograph || last is LineBreakClass.EB or LineBreakClass.EM // LB23a
                or LineBreakClass.AL or LineBreakClass.HL // LB24
                or LineBreakClass.JL or LineBreakClass.JV or LineBreakClass.JT or LineBreakClass.H2 or LineBreakClass.H3 // LB27
                || _isInNumber || _isPastNumber, // LB25

            LineBreakClass.PR => last is LineBreakClass.AL or LineBreakClass.HL || _isInNumber || _isPastNumber, // LB24, LB25

            LineBreakClass.AL or LineBreakClass.HL => last is LineBreakClass.NU // LB23
                or LineBreakClass.PR or LineBreakClass.PO // LB24
                or LineBreakClass.AL or LineBreakClass.HL // LB28
                or LineBreakClass.IS // LB29
                || (next == LineBreakClass.HL && last == LineBreakClass.SY) // LB21b
                || (last == LineBreakClass.CP && !Last.IsEastAsian), // LB30

            LineBreakClass.ID => last == LineBreakClass.PR, // LB23a
            LineBreakClass.EB => last == LineBreakClass.PR, // LB23a
            LineBreakClass.EM => last is LineBreakClass.PR or LineBreakClass.EB || Last.Traits.HasFlag(LineBreakTraits.FuturePictograph), // LB23a, LB30b

            // LB26, LB27.
            LineBreakClass.JL or LineBreakClass.H2 or LineBreakClass.H3 => last is LineBreakClass.JL or LineBreakClass.PR,
            LineBreakClass.JV => last is LineBreakClass.JL or LineBreakClass.JV or LineBreakClass.H2 or LineBreakClass.PR,
            LineBreakClass.JT => last is LineBreakClass.JV or LineBreakClass.JT or LineBreakClass.H2 or LineBreakClass.H3 or LineBreakClass.PR,

            LineBreakClass.OP => (last is LineBreakClass.AL or LineBreakClass.HL or LineBreakClass.NU && !Next.IsEastAsian) // LB30
                || (last is LineBreakClass.PO or LineBreakClass.PR // LB25
                    && (Second.Class == LineBreakClass.NU || (Second.Class == LineBreakClass.IS && Third.Class == LineBreakClass.NU))),

            LineBreakClass.RI => last == LineBreakClass.RI && _isHalfFlag, // LB30a
            LineBreakClass.VF or LineBreakClass.VI => Last.IsSyllableBase, // LB28a
            _ => false,
        };

        /// <summary>Gives whether the last character is one that stays with the next, whatever the class of the next: the rest of the rules from LB21 on.</summary>
        private readonly bool IsKeptAfter(LineBreakClass last, LineBreakClass next) => last switch
        {
            LineBreakClass.BB => true, // LB21

            // CSS Text 3, 5.2.
            LineBreakClass.SY or LineBreakClass.EX or LineBreakClass.BA when Last.CodePoint is '/' or '!' or '|' => Next.IsAlphanumeric,

            // LB28a.
            LineBreakClass.AP => Next.IsSyllableBase,
            LineBreakClass.VI => Before.IsSyllableBase && Next.IsSyllableBase && next != LineBreakClass.AS,
            _ => Last.IsSyllableBase && Next.IsSyllableBase && Second.Class == LineBreakClass.VF,
        };
    }
}
