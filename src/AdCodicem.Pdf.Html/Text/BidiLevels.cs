using System.Buffers;
using AdCodicem.Pdf.Unicode;

namespace AdCodicem.Pdf.Html.Text;

/// <summary>
/// Finds the level of each character of a paragraph, even where it is read from left to right and odd where from right to left: the rules of Unicode up to L1 (UAX #9, P1 to I2).
/// </summary>
/// <remarks>
/// <para>
/// What a style asks is written in the text: <c>unicode-bidi</c> puts the characters that embed, isolate or override around the text of its box (CSS Writing Modes 4, 2.4), and a box among the
/// words is a U+FFFC.
/// </para>
/// <para>
/// A text of any kind costs what its length does: no rule looks back or ahead past what it then settles. The characters of one isolating run sequence are chained, each to the next, so that what is
/// between is not read again; the stacks have the sizes Unicode sets, but for that of the isolates left open, which takes the place of the chain before there is one. The buffers are rented, six bytes
/// for each UTF-16 unit: one where nothing is to be read from right to left, and none where no character is past U+0590.
/// </para>
/// </remarks>
internal static class BidiLevels
{
    /// <summary>The deepest level that an embedding reaches: max_depth, BD2.</summary>
    private const int MaxDepth = 125;

    /// <summary>How many brackets may be open at once in a sequence: BD16.</summary>
    private const int MaxOpenBrackets = 63;

    /// <summary>The first character of the blocks of the scripts written from right to left. Before it, none is of a class that gives an odd level, or that changes one.</summary>
    private const char FirstRightToLeft = '\u0590';

    /// <summary>The second half of a surrogate pair, which has the level of the first: it is no class of Unicode's.</summary>
    private const BidiClass LowSurrogate = (BidiClass)23;

    /// <summary>What a bracket is once its pair is known, until the pairs before it are settled.</summary>
    private const BidiClass SettledBracket = (BidiClass)24;
    private const BidiClass OpeningBracket = (BidiClass)25;
    private const BidiClass ClosingBracket = (BidiClass)26;

    /// <summary>The bit of what a character is taken for that says a sequence starts with it.</summary>
    private const BidiClass SequenceStart = (BidiClass)0x80;

    /// <summary>What ends a chain.</summary>
    private const int End = -1;

    private static readonly SearchValues<char> Separators = SearchValues.Create("\n\r\u001C\u001D\u001E\u0085\u2029");

    private static readonly uint Turning = Bit(BidiClass.R) | Bit(BidiClass.AL) | Bit(BidiClass.AN) | Explicit | Bit(BidiClass.LRI) | Bit(BidiClass.RLI) | Bit(BidiClass.FSI);

    private static uint Explicit => Bit(BidiClass.LRE) | Bit(BidiClass.RLE) | Bit(BidiClass.LRO) | Bit(BidiClass.RLO);

    /// <summary>Finds the levels of the first paragraph of a text, its trailing white space aside: that is for each line (<see cref="BidiLine"/>).</summary>
    /// <param name="text">The text, in the order it is read.</param>
    /// <param name="direction">The direction of the paragraph.</param>
    /// <param name="levels">Where to write the level of each UTF-16 unit: as long as the text. A character the rules leave out, such as a joiner, has that of the one before it.</param>
    /// <param name="paragraphLevel">The level of the paragraph, 0 or 1.</param>
    /// <returns>How long the paragraph is, with what ends it (P1).</returns>
    public static int Resolve(ReadOnlySpan<char> text, BidiDirection direction, Span<byte> levels, out byte paragraphLevel)
    {
        var length = LengthOfParagraph(text, out var isEnded);
        length += isEnded && text[length - 1] == '\r' && length < text.Length && text[length] == '\n' ? 1 : 0;
        text = text[..length];
        levels = levels[..length];
        levels.Clear();
        paragraphLevel = direction == BidiDirection.RightToLeft ? (byte)1 : (byte)0;

        if (direction != BidiDirection.RightToLeft && !MayTurn(text))
        {
            return length;
        }

        var classes = ArrayPool<BidiClass>.Shared.Rent(length);

        try
        {
            var found = Classify(text, classes);

            if (direction == BidiDirection.RightToLeft || (found & Turning) != 0)
            {
                var types = ArrayPool<BidiClass>.Shared.Rent(length);
                var chain = ArrayPool<int>.Shared.Rent(length);

                try
                {
                    var paragraph = new Paragraph(text, classes.AsSpan(0, length), types.AsSpan(0, length), levels, chain.AsSpan(0, length));
                    paragraphLevel = paragraph.Resolve(direction, found);
                }
                finally
                {
                    ArrayPool<BidiClass>.Shared.Return(types);
                    ArrayPool<int>.Shared.Return(chain);
                }
            }
        }
        finally
        {
            ArrayPool<BidiClass>.Shared.Return(classes);
        }

        return length;
    }

    /// <summary>Writes the class of each character; gives those there are, a bit each.</summary>
    private static uint Classify(ReadOnlySpan<char> text, Span<BidiClass> classes)
    {
        var found = 0u;

        for (var i = 0; i < text.Length; i++)
        {
            var codePoint = UnicodeText.CodePointAt(text, i, out var length);
            classes[i] = UnicodeBidi.ClassOf(codePoint);
            found |= Bit(classes[i]);

            if (length == 2)
            {
                classes[++i] = LowSurrogate;
            }
        }

        return found;
    }

    /// <summary>Gives how long the first paragraph of a text is, with the character that ends it.</summary>
    /// <param name="text">The text.</param>
    /// <param name="isEnded">Whether one does.</param>
    /// <returns>Its length.</returns>
    public static int LengthOfParagraph(ReadOnlySpan<char> text, out bool isEnded)
    {
        var end = text.IndexOfAny(Separators);
        isEnded = end >= 0;

        return isEnded ? end + 1 : text.Length;
    }

    /// <summary>Gives whether a text has a character that may have a part of it read from right to left: with none, a text that starts on the left is all read from there.</summary>
    /// <param name="text">The text.</param>
    /// <returns>Whether it has.</returns>
    public static bool MayTurn(ReadOnlySpan<char> text) => text.ContainsAnyExceptInRange('\0', (char)(FirstRightToLeft - 1));

    private static uint Bit(BidiClass kind) => 1u << (int)kind;

    private static BidiClass DirectionOf(int level) => (level & 1) == 0 ? BidiClass.L : BidiClass.R;

    /// <summary>A paragraph as its rules are asked.</summary>
    private readonly ref struct Paragraph(ReadOnlySpan<char> text, Span<BidiClass> classes, Span<BidiClass> types, Span<byte> levels, Span<int> chain)
    {
        private readonly ReadOnlySpan<char> _text = text;

        /// <summary>The class Unicode gives each character, but that an FSI is the isolate its text makes it.</summary>
        private readonly Span<BidiClass> _classes = classes;

        /// <summary>What each character is taken for as the rules go; <see cref="BidiClass.BN"/> for those X9 leaves out.</summary>
        private readonly Span<BidiClass> _types = types;
        private readonly Span<byte> _levels = levels;

        /// <summary>The next character of the sequence of each.</summary>
        private readonly Span<int> _chain = chain;

        public byte Resolve(BidiDirection direction, uint found)
        {
            byte level = direction == BidiDirection.RightToLeft ? (byte)1 : (byte)0;

            if (direction == BidiDirection.FromText || (found & Bit(BidiClass.FSI)) != 0)
            {
                var first = ReadFirstLetters();
                level = direction == BidiDirection.FromText ? first : level;
            }

            Embed(level);
            ResolveSequences(level, hasBrackets: (found & Bit(BidiClass.ON)) != 0);
            Settle(level);
            return level;
        }

        /// <summary>P2, P3 and X5c: gives the level of the first letter that is in no isolate, and makes each FSI the isolate of its own first letter.</summary>
        private byte ReadFirstLetters()
        {
            var (level, isFound) = ((byte)0, false);

            // The isolates left open, the innermost last: there are never more than characters read.
            var open = _chain;
            var count = 0;

            for (var i = 0; i < _classes.Length; i++)
            {
                switch (_classes[i])
                {
                    case BidiClass.LRI or BidiClass.RLI or BidiClass.FSI:
                        open[count++] = i;
                        break;

                    case BidiClass.PDI when count > 0:
                        count--;
                        break;

                    case BidiClass.L or BidiClass.R or BidiClass.AL when count > 0:
                        ref var isolate = ref _classes[open[count - 1]];
                        isolate = isolate != BidiClass.FSI ? isolate : _classes[i] == BidiClass.L ? BidiClass.LRI : BidiClass.RLI;
                        break;

                    case BidiClass.L or BidiClass.R or BidiClass.AL when !isFound:
                        (level, isFound) = (_classes[i] == BidiClass.L ? (byte)0 : (byte)1, true);
                        break;
                }
            }

            return level;
        }

        /// <summary>X1 to X9: writes the level each character is embedded at, and what it is taken for where an override says.</summary>
        private void Embed(byte paragraphLevel)
        {
            Span<Embedding> stack = stackalloc Embedding[MaxDepth + 2];
            stack[0] = new Embedding(paragraphLevel, BidiClass.ON, false);
            var last = 0;
            var (tooManyIsolates, tooManyEmbeddings, isolates) = (0, 0, 0);

            for (var i = 0; i < _classes.Length; i++)
            {
                var kind = _classes[i];
                var isRemoved = false;

                switch (kind)
                {
                    case BidiClass.RLE or BidiClass.LRE or BidiClass.RLO or BidiClass.LRO:
                        {
                            // X2 to X5.
                            var level = LevelAfter(stack[last].Level, kind is BidiClass.RLE or BidiClass.RLO);

                            if (level <= MaxDepth && tooManyIsolates == 0 && tooManyEmbeddings == 0)
                            {
                                stack[++last] = new Embedding((byte)level, kind == BidiClass.RLO ? BidiClass.R : kind == BidiClass.LRO ? BidiClass.L : BidiClass.ON, false);
                            }
                            else if (tooManyIsolates == 0)
                            {
                                tooManyEmbeddings++;
                            }

                            isRemoved = true;
                            break;
                        }

                    case BidiClass.RLI or BidiClass.LRI or BidiClass.FSI:
                        {
                            // X5a to X5c: it is at the level around it.
                            Write(i, stack[last]);
                            var level = LevelAfter(stack[last].Level, kind == BidiClass.RLI);

                            if (level <= MaxDepth && tooManyIsolates == 0 && tooManyEmbeddings == 0)
                            {
                                isolates++;
                                stack[++last] = new Embedding((byte)level, BidiClass.ON, true);
                            }
                            else
                            {
                                tooManyIsolates++;
                            }

                            break;
                        }

                    case BidiClass.PDI:
                        // X6a.
                        if (tooManyIsolates > 0)
                        {
                            tooManyIsolates--;
                        }
                        else if (isolates > 0)
                        {
                            tooManyEmbeddings = 0;

                            while (!stack[last].IsIsolate)
                            {
                                last--;
                            }

                            last--;
                            isolates--;
                        }

                        Write(i, stack[last]);
                        break;

                    case BidiClass.PDF:
                        // X7.
                        if (tooManyIsolates == 0)
                        {
                            if (tooManyEmbeddings > 0)
                            {
                                tooManyEmbeddings--;
                            }
                            else if (!stack[last].IsIsolate && last > 0)
                            {
                                last--;
                            }
                        }

                        isRemoved = true;
                        break;

                    case BidiClass.B:
                        (_types[i], _levels[i]) = (kind, paragraphLevel); // X8
                        break;

                    case BidiClass.BN or LowSurrogate:
                        isRemoved = true;
                        break;

                    default:
                        Write(i, stack[last]); // X6
                        break;
                }

                if (isRemoved)
                {
                    (_types[i], _levels[i]) = (BidiClass.BN, i > 0 ? _levels[i - 1] : paragraphLevel); // X9
                }
            }
        }

        private void Write(int index, Embedding embedding)
        {
            _types[index] = embedding.Override == BidiClass.ON ? _classes[index] : embedding.Override;
            _levels[index] = embedding.Level;
        }

        private static int LevelAfter(int level, bool isRightToLeft) => isRightToLeft ? (level + 1) | 1 : (level + 2) & ~1;

        /// <summary>X10: chains the characters of each isolating run sequence, then resolves each (W1 to N2).</summary>
        private void ResolveSequences(byte paragraphLevel, bool hasBrackets)
        {
            // The isolates whose run has ended and whose PDI is to come. Each has an entry of the stack of X1, so that there is room for them, and for one past its depth that ends the paragraph.
            Span<int> isolates = stackalloc int[MaxDepth + 3];
            var count = 0;
            var last = End;

            for (var i = 0; i < _types.Length; i++)
            {
                if (_types[i] == BidiClass.BN)
                {
                    continue;
                }

                _chain[i] = End;

                if (last != End && _levels[last] == _levels[i])
                {
                    _chain[last] = i;
                }
                else
                {
                    if (last != End && IsIsolateInitiator(_classes[last]))
                    {
                        isolates[count++] = last;
                    }

                    if (_classes[i] == BidiClass.PDI && count > 0)
                    {
                        _chain[isolates[--count]] = i;
                    }
                    else
                    {
                        _types[i] |= SequenceStart;
                    }
                }

                last = i;
            }

            for (var i = 0; i < _types.Length; i++)
            {
                if ((_types[i] & SequenceStart) != 0)
                {
                    _types[i] &= ~SequenceStart;
                    ResolveSequence(i, paragraphLevel, hasBrackets);
                }
            }
        }

        private void ResolveSequence(int start, byte paragraphLevel, bool hasBrackets)
        {
            var level = _levels[start];
            var before = DirectionOf(Math.Max(level, start > 0 ? _levels[start - 1] : paragraphLevel));
            var last = ResolveMarks(start, before);
            var next = last + 1;

            while (next < _types.Length && _types[next] == BidiClass.BN)
            {
                next++;
            }

            var after = DirectionOf(Math.Max(level, next < _types.Length && !IsIsolateInitiator(_classes[last]) ? _levels[next] : paragraphLevel));
            ResolveNumbers(start, before);

            if (hasBrackets && PairBrackets(start, DirectionOf(level)))
            {
                ResolveBrackets(start, before, DirectionOf(level));
            }

            ResolveNeutrals(start, before, after, DirectionOf(level));
        }

        /// <summary>W1 to W3: a mark is as what it is on, a number after an Arabic letter is Arabic, and an Arabic letter is from right to left. Gives the last character of the sequence.</summary>
        private int ResolveMarks(int start, BidiClass before)
        {
            var (previous, letter, last) = (before, before, start);

            for (var i = start; i != End; i = _chain[i])
            {
                var type = _types[i];

                switch (type)
                {
                    case BidiClass.NSM:
                        type = IsIsolateInitiator(previous) || previous == BidiClass.PDI ? BidiClass.ON : previous;
                        break;

                    case BidiClass.EN when letter == BidiClass.AL:
                        type = BidiClass.AN;
                        break;

                    case BidiClass.L or BidiClass.R or BidiClass.AL:
                        letter = type;
                        type = type == BidiClass.AL ? BidiClass.R : type;
                        break;
                }

                _types[i] = previous = type;
                last = i;
            }

            return last;
        }

        /// <summary>W4 to W7: what is in a number, or beside it, is of it, and a number after a letter from left to right is as the letter.</summary>
        private void ResolveNumbers(int start, BidiClass before)
        {
            // What is before, for W5 and for W4, to which a sign that W5 makes a part of a number is still a sign.
            var (previous, number, letter) = (BidiClass.ON, BidiClass.ON, before);

            for (var i = start; i != End; i = _chain[i])
            {
                var type = _types[i];
                var isSign = type == BidiClass.ET;

                switch (type)
                {
                    case BidiClass.ES or BidiClass.CS:
                        var isBetween = _chain[i] != End && _types[_chain[i]] == number && (number == BidiClass.EN || (number == BidiClass.AN && type == BidiClass.CS));
                        type = isBetween ? number : BidiClass.ON;
                        break;

                    case BidiClass.ET when previous == BidiClass.EN:
                        type = BidiClass.EN;
                        break;

                    case BidiClass.ET:
                        // All those that follow one another are settled at once by what ends them.
                        var end = _chain[i];

                        while (end != End && _types[end] == BidiClass.ET)
                        {
                            end = _chain[end];
                        }

                        type = end != End && _types[end] == BidiClass.EN ? BidiClass.EN : BidiClass.ON;
                        Fill(i, end, type);
                        break;

                    case BidiClass.L or BidiClass.R:
                        letter = type;
                        break;
                }

                previous = type;
                number = isSign ? BidiClass.ET : type;
                _types[i] = type == BidiClass.EN && letter == BidiClass.L ? BidiClass.L : type;
            }
        }

        /// <summary>
        /// BD16, and the part of N0 that asks nothing of what is before a pair: finds the pairs of brackets that hold a letter or a number, and marks them by whether one is of the direction
        /// around. Gives whether there is any: none where more are open than Unicode allows.
        /// </summary>
        private bool PairBrackets(int start, BidiClass around)
        {
            Span<OpenBracket> open = stackalloc OpenBracket[MaxOpenBrackets];
            var count = 0;
            var isAny = false;

            for (var i = start; i != End; i = _chain[i])
            {
                if (_types[i] is BidiClass.L or BidiClass.R or BidiClass.EN or BidiClass.AN)
                {
                    if (count > 0)
                    {
                        ref var inner = ref open[count - 1];
                        inner = (_types[i] == BidiClass.L) == (around == BidiClass.L) ? inner with { HoldsAround = true } : inner with { HoldsOpposite = true };
                    }

                    continue;
                }

                if (_types[i] != BidiClass.ON || BidiPairs.PairOf(UnicodeText.CodePointAt(_text, i, out _)) is not (not 0 and var pair))
                {
                    continue;
                }

                if (pair > 0)
                {
                    if (count == MaxOpenBrackets)
                    {
                        // What the pairs before it were marked as has no direction, as ON has none (N1).
                        return false;
                    }

                    open[count++] = new OpenBracket(pair, i, false, false);
                    continue;
                }

                var (holdsAround, holdsOpposite) = (false, false);

                for (var place = count - 1; place >= 0; place--)
                {
                    holdsAround |= open[place].HoldsAround;
                    holdsOpposite |= open[place].HoldsOpposite;

                    if (open[place].Pair != -pair)
                    {
                        continue;
                    }

                    if (holdsAround || holdsOpposite)
                    {
                        _types[open[place].Index] = holdsAround ? SettledBracket : OpeningBracket;
                        _types[i] = holdsAround ? SettledBracket : ClosingBracket;
                        isAny = true;
                    }

                    // What the pair holds, the bracket around it holds; those open in it have no pair.
                    count = place;

                    if (count > 0)
                    {
                        open[count - 1] = open[count - 1] with { HoldsAround = open[count - 1].HoldsAround || holdsAround, HoldsOpposite = open[count - 1].HoldsOpposite || holdsOpposite };
                    }

                    break;
                }
            }

            return isAny;
        }

        /// <summary>N0: gives each pair the direction around it where it holds some of it, and that of what is before it otherwise; the marks on a bracket are as it is.</summary>
        private void ResolveBrackets(int start, BidiClass before, BidiClass around)
        {
            // The pairs are one within another or apart, and those open at once no more than those BD16 allows.
            Span<BidiClass> open = stackalloc BidiClass[MaxOpenBrackets];
            var (count, letter) = (0, before);

            for (var i = start; i != End; i = _chain[i])
            {
                switch (_types[i])
                {
                    case BidiClass.L:
                        letter = BidiClass.L;
                        continue;

                    case BidiClass.R or BidiClass.EN or BidiClass.AN:
                        letter = BidiClass.R;
                        continue;

                    case SettledBracket:
                        letter = around;
                        break;

                    case OpeningBracket:
                        open[count++] = letter;
                        break;

                    case ClosingBracket:
                        letter = open[--count];
                        break;

                    default:
                        continue;
                }

                _types[i] = letter;

                // N0 asks the original class of a mark: an override before it changes nothing here.
                for (var mark = _chain[i]; mark != End && _classes[mark] == BidiClass.NSM; mark = _chain[mark])
                {
                    _types[mark] = letter;
                }
            }
        }

        /// <summary>N1 and N2: what has no direction takes that of both its sides, or the one around where they differ.</summary>
        private void ResolveNeutrals(int start, BidiClass before, BidiClass after, BidiClass around)
        {
            var previous = before;

            for (var i = start; i != End;)
            {
                if (_types[i] is BidiClass.L or BidiClass.R or BidiClass.EN or BidiClass.AN)
                {
                    previous = SideOf(_types[i]);
                    i = _chain[i];
                    continue;
                }

                var end = _chain[i];

                while (end != End && _types[end] is not (BidiClass.L or BidiClass.R or BidiClass.EN or BidiClass.AN))
                {
                    end = _chain[end];
                }

                Fill(i, end, previous == (end == End ? after : SideOf(_types[end])) ? previous : around);
                i = end;
            }
        }

        /// <summary>Gives the direction a number has for what is beside it: it is as from right to left.</summary>
        private static BidiClass SideOf(BidiClass type) => type == BidiClass.L ? BidiClass.L : BidiClass.R;

        private void Fill(int start, int end, BidiClass type)
        {
            for (var i = start; i != end; i = _chain[i])
            {
                _types[i] = type;
            }
        }

        /// <summary>I1, I2, and the part of L1 that no line changes: what comes before a tab or the end of the paragraph is at the level of the paragraph.</summary>
        private void Settle(byte paragraphLevel)
        {
            // Where the white space being read starts.
            var start = 0;

            for (var i = 0; i < _types.Length; i++)
            {
                _levels[i] = _types[i] switch
                {
                    BidiClass.BN => i > 0 ? _levels[i - 1] : paragraphLevel,
                    BidiClass.L => (byte)((_levels[i] + 1) & ~1),
                    BidiClass.R => (byte)(_levels[i] | 1),
                    _ => (byte)((_levels[i] + 2) & ~1),
                };

                switch (_classes[i])
                {
                    case BidiClass.S or BidiClass.B:
                        _levels[start..(i + 1)].Fill(paragraphLevel);
                        start = i + 1;
                        break;

                    case LowSurrogate when start < i:
                    case var kind when BidiLine.IsSpace(kind):
                        break;

                    default:
                        start = i + 1;
                        break;
                }
            }
        }

        private static bool IsIsolateInitiator(BidiClass kind) => kind is BidiClass.LRI or BidiClass.RLI or BidiClass.FSI;
    }

    /// <summary>An entry of the directional status stack (X1).</summary>
    private readonly record struct Embedding(byte Level, BidiClass Override, bool IsIsolate);

    /// <summary>A bracket whose other is to come (BD16), and whether what follows it is of the direction around it, or of the other.</summary>
    private readonly record struct OpenBracket(int Pair, int Index, bool HoldsAround, bool HoldsOpposite);
}
