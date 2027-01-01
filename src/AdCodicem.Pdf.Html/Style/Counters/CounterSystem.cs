using System.Text;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>How a counter style makes a text of a number (CSS Counter Styles 3, sections 3.1 and 7). Immutable.</summary>
internal closed class CounterSystem
{
    /// <summary>
    /// The longest text made of several symbols, in UTF-16 code units: its length follows the number, which a document chooses. A longer one is left to the style
    /// a style falls back to, which section 2 of the specification allows past 60 characters.
    /// </summary>
    internal const int MostLength = 120;

    /// <summary>Gets whether a number below zero is written as the one above with a sign, which is then what <see cref="Write"/> is given.</summary>
    internal virtual bool UsesSign => true;

    /// <summary>Gets the numbers it writes where the style says none.</summary>
    internal virtual CounterRange Range => CounterRange.All;

    /// <summary>Writes a number.</summary>
    /// <param name="value">The number.</param>
    /// <returns>The text; null where the system has none for it.</returns>
    internal abstract string? Write(long value);
}

/// <summary>The symbols one after the other, then again from the first.</summary>
/// <param name="symbols">The symbols, one at least.</param>
internal sealed class CyclicSystem(string[] symbols) : CounterSystem
{
    /// <inheritdoc/>
    internal override bool UsesSign => false;

    /// <inheritdoc/>
    internal override string Write(long value)
    {
        var index = (value - 1) % symbols.Length;

        return symbols[index < 0 ? index + symbols.Length : index];
    }
}

/// <summary>The symbols one after the other, and no more.</summary>
/// <param name="first">The number the first is of.</param>
/// <param name="symbols">The symbols, one at least.</param>
internal sealed class FixedSystem(int first, string[] symbols) : CounterSystem
{
    /// <inheritdoc/>
    internal override bool UsesSign => false;

    /// <inheritdoc/>
    internal override string? Write(long value) => value - first is var index and >= 0 && index < symbols.Length ? symbols[index] : null;
}

/// <summary>The symbols one after the other, then each twice, and so on.</summary>
/// <param name="symbols">The symbols, one at least.</param>
internal sealed class SymbolicSystem(string[] symbols) : CounterSystem
{
    /// <inheritdoc/>
    internal override CounterRange Range => CounterRange.Positive;

    /// <inheritdoc/>
    internal override string? Write(long value)
    {
        if (value < 1)
        {
            return null;
        }

        var (passes, index) = Math.DivRem(value - 1, symbols.Length);
        var symbol = symbols[index];

        if (passes == 0 || symbol.Length == 0)
        {
            return symbol;
        }

        return symbol.Length * (passes + 1) > MostLength ? null : new StringBuilder().Insert(0, symbol, (int)passes + 1).ToString();
    }
}

/// <summary>The symbols as letters, as the columns of a spreadsheet are named.</summary>
/// <param name="symbols">The symbols, two at least.</param>
internal sealed class AlphabeticSystem(string[] symbols) : CounterSystem
{
    /// <inheritdoc/>
    internal override CounterRange Range => CounterRange.Positive;

    /// <inheritdoc/>
    internal override string? Write(long value)
    {
        var text = new CounterText();

        for (; value > 0; value /= symbols.Length)
        {
            value--;
            text.Prepend(symbols[value % symbols.Length]);
        }

        return text.Finish();
    }
}

/// <summary>The symbols as digits, the first being zero.</summary>
/// <param name="symbols">The symbols, two at least.</param>
internal sealed class NumericSystem(string[] symbols) : CounterSystem
{
    /// <inheritdoc/>
    internal override string? Write(long value)
    {
        var text = new CounterText();

        do
        {
            text.Prepend(symbols[value % symbols.Length]);
            value /= symbols.Length;
        }
        while (value > 0);

        return text.Finish();
    }
}

/// <summary>Symbols whose weights are added, as Roman numerals are.</summary>
/// <param name="symbols">The symbols with their weights, one at least, from the heaviest.</param>
internal sealed class AdditiveSystem(WeightedSymbol[] symbols) : CounterSystem
{
    /// <inheritdoc/>
    internal override CounterRange Range => CounterRange.NotNegative;

    /// <inheritdoc/>
    internal override string? Write(long value)
    {
        if (value == 0)
        {
            return symbols[^1] is { Weight: 0 } zero ? zero.Symbol : null;
        }

        var text = new CounterText();

        // What is left is at most half of what it was each time, and the next symbol is found at once: a style has as many as it likes.
        while (value > 0)
        {
            var (weight, symbol) = Heaviest(value);

            if (weight == 0)
            {
                return null;
            }

            var (times, left) = Math.DivRem(value, weight);

            if (times * symbol.Length > MostLength)
            {
                return null;
            }

            for (var time = symbol.Length == 0 ? 1 : times; time > 0; time--)
            {
                text.Append(symbol);
            }

            value = left;
        }

        return text.Finish();
    }

    /// <summary>Gives the heaviest symbol that is no heavier than a number; one of no weight where there is none.</summary>
    private WeightedSymbol Heaviest(long value)
    {
        var (low, high) = (0, symbols.Length);

        while (low < high)
        {
            var middle = (low + high) / 2;
            (low, high) = symbols[middle].Weight > value ? (middle + 1, high) : (low, middle);
        }

        return low < symbols.Length ? symbols[low] : default;
    }
}

/// <summary>The numbers of Chinese written in full (section 7.1.3), up to 9999: each digit with what it counts.</summary>
/// <param name="digits">The ten digits, from zero.</param>
/// <param name="ranks">What counts tens, hundreds and thousands.</param>
/// <param name="isInformal">Whether ten is said without its one.</param>
internal sealed class ChineseSystem(string digits, string ranks, bool isInformal) : CounterSystem
{
    /// <summary>The highest number it writes.</summary>
    internal const int Most = 9999;

    /// <inheritdoc/>
    internal override CounterRange Range => new(-Most, Most);

    /// <inheritdoc/>
    internal override string? Write(long value)
    {
        if (value is 0 or > Most)
        {
            return value == 0 ? digits[..1] : null;
        }

        var text = new StringBuilder();
        var isShort = isInformal && value is >= 10 and < 20;

        for (var (rank, power) = (ranks.Length, 1000); rank >= 0; rank--, power /= 10)
        {
            var digit = (int)(value / power % 10);

            if (digit != 0)
            {
                text.Append(isShort && rank == 1 ? "" : digits.AsSpan(digit, 1)).Append(rank > 0 ? ranks.AsSpan(rank - 1, 1) : "");
            }
            else if (text.Length > 0 && value % power != 0 && text[^1] != digits[0])
            {
                text.Append(digits[0]);
            }
        }

        return text.ToString();
    }
}

/// <summary>The numbers of Ethiopic (section 7.2).</summary>
internal sealed class EthiopicSystem : CounterSystem
{
    private const char One = '\u1369';
    private const char Ten = '\u1372';
    private const char Hundred = '\u137B';
    private const char TenThousand = '\u137C';

    /// <inheritdoc/>
    internal override CounterRange Range => CounterRange.Positive;

    /// <inheritdoc/>
    internal override string? Write(long value)
    {
        if (value <= 1)
        {
            return value == 1 ? One.ToString() : null;
        }

        var text = new CounterText();

        for (var index = 0; value > 0; index++, value /= 100)
        {
            var (tens, ones) = Math.DivRem((int)(value % 100), 10);

            if (index % 2 != 0 ? (tens, ones) != (0, 0) : index > 0)
            {
                text.Prepend((index % 2 != 0 ? Hundred : TenThousand).ToString());
            }

            // The one of a hundred is not said, nor is that the number starts with.
            if ((tens, ones) == (0, 1) && (index % 2 != 0 || value == 1))
            {
                continue;
            }

            if (ones > 0)
            {
                text.Prepend(((char)(One + ones - 1)).ToString());
            }

            if (tens > 0)
            {
                text.Prepend(((char)(Ten + tens - 1)).ToString());
            }
        }

        return text.Finish();
    }
}

/// <summary>A symbol, and what it adds.</summary>
/// <param name="Weight">What it adds, zero or more.</param>
/// <param name="Symbol">The symbol.</param>
internal readonly record struct WeightedSymbol(int Weight, string Symbol);

/// <summary>The text of a number under way, none where it is longer than <see cref="CounterSystem.MostLength"/>.</summary>
internal struct CounterText()
{
    private readonly List<string> _parts = [];
    private long _length;
    private bool _isReversed;

    /// <summary>Adds a symbol after the others.</summary>
    /// <param name="symbol">The symbol.</param>
    internal void Append(string symbol)
    {
        _length += symbol.Length;
        _parts.Add(symbol);
    }

    /// <summary>Adds a symbol before the others, each of them having been.</summary>
    /// <param name="symbol">The symbol.</param>
    internal void Prepend(string symbol)
    {
        Append(symbol);
        _isReversed = true;
    }

    /// <summary>Gives the text.</summary>
    /// <returns>The text; null where it is too long, or nothing was added.</returns>
    internal readonly string? Finish()
    {
        if (_parts.Count == 0 || _length > CounterSystem.MostLength)
        {
            return null;
        }

        if (_isReversed)
        {
            _parts.Reverse();
        }

        return string.Concat(_parts);
    }
}
