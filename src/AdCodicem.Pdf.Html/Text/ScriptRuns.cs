using System.Globalization;
using AdCodicem.Pdf.Unicode;

namespace AdCodicem.Pdf.Html.Text;

/// <summary>Finds the script each character of a text is shaped by: its own, or, for what several share, that of the writing it is in (UAX #24, 5).</summary>
internal static class ScriptRuns
{
    /// <summary>How many brackets may be open at once: what is opened past them is no pair's.</summary>
    internal const int MostOpen = 64;

    /// <summary>The scripts whose letters join, and take their form from those beside them, in another run too.</summary>
    private static readonly bool[] Joined = NumbersOf("Adlm Arab Chrs Mand Mani Mong Nkoo Ougr Phag Phlp Rohg Sogd Syrc");

    private static readonly int Latin = UnicodeScript.Of('a');

    /// <summary>Gets the script a text of no script at all is shaped by.</summary>
    public static byte Common { get; } = (byte)UnicodeScript.Common;

    /// <summary>Gets whether the letters of a script join.</summary>
    /// <param name="script">The script, by its number.</param>
    /// <returns>Whether they do.</returns>
    public static bool Joins(byte script) => Joined[script];

    /// <summary>Finds the scripts of a text.</summary>
    /// <param name="text">The text, in the order it is read.</param>
    /// <param name="scripts">Where to write the script of each UTF-16 unit, by its number (<see cref="UnicodeScript"/>): as long as the text.</param>
    public static void Find(ReadOnlySpan<char> text, Span<byte> scripts)
    {
        var run = new Run(text, scripts, stackalloc Bracket[MostOpen]);
        var current = -1;

        // Where what goes with the writing after it starts: the start of the text, or a sign the writing before it does not use.
        var waiting = 0;

        for (var at = 0; at < text.Length;)
        {
            var codePoint = UnicodeText.CodePointAt(text, at, out var length);
            var own = OwnOf(codePoint);

            if (own >= 0 && !(current >= 0 && waiting == at && IsMark(codePoint)))
            {
                run.Settle(waiting, at, own, current);
                run.Write(at, length, own);
                current = own;
                waiting = at + length;
            }
            else if (current >= 0 && waiting == at && GoesWith(codePoint, current))
            {
                // What follows a closing bracket goes on with what was before the opening one.
                current = run.Place(codePoint, at, length, current);
                waiting = at + length;
            }

            at += length;
        }

        run.Settle(waiting, text.Length, -1, current);
    }

    /// <summary>Gives the script of a character that has one to itself, or else -1.</summary>
    private static int OwnOf(int codePoint)
    {
        if (codePoint < 0x80)
        {
            return char.IsAsciiLetter((char)codePoint) ? Latin : -1;
        }

        var script = UnicodeScript.Of(codePoint);

        return script == UnicodeScript.Common || script == UnicodeScript.Inherited || script == UnicodeScript.Unknown ? -1 : script;
    }

    private static bool IsMark(int codePoint) =>
        CharUnicodeInfo.GetUnicodeCategory(codePoint) is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark;

    /// <summary>Gives whether a character several scripts share is of one of them.</summary>
    private static bool GoesWith(int codePoint, int script)
    {
        if (codePoint < 0x80 || IsMark(codePoint))
        {
            return true;
        }

        var shared = UnicodeScript.SharedBy(codePoint);

        return shared.IsEmpty || shared.Contains((byte)script);
    }

    private static bool[] NumbersOf(string codes)
    {
        var numbers = new bool[UnicodeScript.Count];

        foreach (var code in codes.Split(' '))
        {
            numbers[UnicodeScript.NumberOf(code)] = true;
        }

        return numbers;
    }

    /// <summary>A bracket whose other is to come.</summary>
    /// <param name="Pair">Its pair.</param>
    /// <param name="Script">The script it is of.</param>
    private readonly record struct Bracket(int Pair, byte Script);

    /// <summary>What is written of a text, and the brackets open there.</summary>
    private ref struct Run(ReadOnlySpan<char> text, Span<byte> scripts, Span<Bracket> open)
    {
        private readonly ReadOnlySpan<char> _text = text;
        private readonly Span<byte> _scripts = scripts;
        private readonly Span<Bracket> _open = open;
        private int _depth;

        /// <summary>Writes the script of a character.</summary>
        public readonly void Write(int at, int length, int script) => _scripts.Slice(at, length).Fill((byte)script);

        /// <summary>Gives what waited its script: that of the writing after it, or before it, which uses it, or else the first that does; a mark has that of what it is on.</summary>
        public void Settle(int start, int end, int next, int previous)
        {
            for (var at = start; at < end;)
            {
                var codePoint = UnicodeText.CodePointAt(_text, at, out var length);
                var script = at > start && IsMark(codePoint) ? _scripts[at - 1]
                    : next >= 0 && GoesWith(codePoint, next) ? next
                    : previous >= 0 && GoesWith(codePoint, previous) ? previous
                    : UnicodeScript.SharedBy(codePoint) is [var first, ..] ? first
                    : Common;
                Place(codePoint, at, length, script);
                at += length;
            }
        }

        /// <summary>Writes the script of a character several share; a closing bracket is of the one its opening one is, whatever is between them.</summary>
        /// <returns>The script written.</returns>
        public int Place(int codePoint, int at, int length, int script)
        {
            var pair = BidiPairs.PairOf(codePoint);

            if (pair > 0 && _depth < MostOpen)
            {
                _open[_depth++] = new Bracket(pair, (byte)script);
            }
            else if (pair < 0)
            {
                for (var place = _depth - 1; place >= 0; place--)
                {
                    if (_open[place].Pair == -pair)
                    {
                        script = _open[place].Script;
                        _depth = place;
                        break;
                    }
                }
            }

            Write(at, length, script);

            return script;
        }
    }
}
