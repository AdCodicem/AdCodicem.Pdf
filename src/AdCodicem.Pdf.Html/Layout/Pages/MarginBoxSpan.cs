using AdCodicem.Pdf.Html.Style;

namespace AdCodicem.Pdf.Html.Layout;

/// <summary>A box of the margins of a page along one direction (CSS Paged Media 3, section 5.3).</summary>
/// <param name="style">The style of the box.</param>
/// <param name="whole">What a share is of.</param>
/// <param name="edges">What its border and its padding take.</param>
/// <param name="start">Its margin on the left, or above.</param>
/// <param name="end">Its margin on the right, or below.</param>
internal sealed class MarginBoxSpan(ComputedStyle style, double whole, double edges, StyleValue start, StyleValue end)
{
    /// <summary>What its content takes with every break taken, and with none.</summary>
    private double _least;
    private double _most;

    /// <summary>The size asked for, which the least and the most of it may come to stand for; null where it is <c>auto</c>.</summary>
    private double? _asked;

    private double _min;
    private double _max = double.PositiveInfinity;

    /// <summary>Gets the size of its content, once it is known.</summary>
    internal double Content { get; private set; }

    /// <summary>Gets the margin on the left, or above: null where it is <c>auto</c> and not settled.</summary>
    internal double? Start { get; private set; } = StyledLength.Of(start, whole);

    /// <summary>Gets the margin on the right, or below.</summary>
    internal double? End { get; private set; } = StyledLength.Of(end, whole);

    /// <summary>Gets what the box takes, its margins included.</summary>
    internal double Outer => Content + Around;

    private double Around => edges + (Start ?? 0) + (End ?? 0);

    private double OuterLeast => (_asked ?? _least) + Around;

    private double OuterMost => (_asked ?? _most) + Around;

    private double Inner => _asked ?? _most;

    private bool IsOver => Content > _max;

    private bool IsUnder => Content < _min;

    /// <summary>Reads the sizes the style asks for.</summary>
    /// <param name="size">Its <c>width</c>, or its <c>height</c>.</param>
    /// <param name="min">The least of it.</param>
    /// <param name="max">The most.</param>
    /// <param name="least">What its content takes with every break taken.</param>
    /// <param name="most">What it takes with none.</param>
    internal void Read(StyleValue size, StyleValue min, StyleValue max, double least, double most)
    {
        (_least, _most) = (least, most);
        _asked = SizeOf(size);
        _min = SizeOf(min) ?? 0;
        _max = SizeOf(max) ?? double.PositiveInfinity;
    }

    /// <summary>Shares the side of a page between the three boxes along it, or those it has (section 5.3.2).</summary>
    /// <param name="available">The side, from border to border.</param>
    /// <param name="first">The box at its start; null where the page has none there, as of the two others.</param>
    /// <param name="middle">The box in the middle.</param>
    /// <param name="last">The box at its end.</param>
    internal static void Share(double available, MarginBoxSpan? first, MarginBoxSpan? middle, MarginBoxSpan? last)
    {
        // Each turn but the last settles the size of one box at least, of the three. What is less than the least is settled last, so that it wins: a box may then pass
        // its most, which is not looked at again, as the specification has it.
        do
        {
            ShareOnce(available, first, middle, last);
        }
        while (Settle(first, isMost: true) | Settle(middle, isMost: true) | Settle(last, isMost: true));

        while (Settle(first, isMost: false) | Settle(middle, isMost: false) | Settle(last, isMost: false))
        {
            ShareOnce(available, first, middle, last);
        }

        foreach (var box in (ReadOnlySpan<MarginBoxSpan?>)[first, middle, last])
        {
            if (box is not null)
            {
                (box.Start, box.End) = (box.Start ?? 0, box.End ?? 0);
            }
        }
    }

    /// <summary>Puts the box in a margin of the page, across it (section 5.3.3).</summary>
    /// <param name="margin">The size of the margin.</param>
    /// <param name="isStartOutside">Whether the left, or the top, of the box is on the outside of the page: it is then its margin that gives way.</param>
    internal void Fill(double margin, bool isStartOutside)
    {
        var (start, end) = (Start, End);
        FillOnce(margin, isStartOutside);

        if (IsOver)
        {
            (_asked, Start, End) = (_max, start, end);
            FillOnce(margin, isStartOutside);
        }

        if (IsUnder)
        {
            (_asked, Start, End) = (_min, start, end);
            FillOnce(margin, isStartOutside);
        }
    }

    private static bool Settle(MarginBoxSpan? box, bool isMost)
    {
        if (box is null || !(isMost ? box.IsOver : box.IsUnder))
        {
            return false;
        }

        box._asked = box.Content = isMost ? box._max : box._min;

        return true;
    }

    private static void ShareOnce(double available, MarginBoxSpan? first, MarginBoxSpan? middle, MarginBoxSpan? last)
    {
        if (middle is null)
        {
            switch (first, last)
            {
                case ({ _asked: null }, { _asked: null }):
                    var taken = Fit(available, first.OuterLeast, first.OuterMost, first.Inner, last.OuterLeast, last.OuterMost, last.Inner);
                    first.Take(taken);
                    last.Take(available - taken);
                    break;
                default:
                    first?.Take(available - (last?.OuterMost ?? 0));
                    last?.Take(available - (first?.OuterMost ?? 0));
                    break;
            }

            return;
        }

        if (first is null && last is null)
        {
            middle.Take(available);

            return;
        }

        // The box in the middle stays there: what is beside it is as if both sides were as wide as the widest. Sides that margins hang out of the page take nothing of
        // it, rather than giving the middle more than there is.
        middle.Take(Fit(
            available,
            middle.OuterLeast,
            middle.OuterMost,
            middle.Inner,
            2 * Math.Max(0, Math.Max(first?.OuterLeast ?? 0, last?.OuterLeast ?? 0)),
            2 * Math.Max(0, Math.Max(first?.OuterMost ?? 0, last?.OuterMost ?? 0)),
            2 * Math.Max(first?.Inner ?? 0, last?.Inner ?? 0)));
        var side = (available - middle.Outer) / 2;
        first?.Take(side);
        last?.Take(side);
    }

    /// <summary>Gives what the first of two boxes takes of what there is for both: more than it may fill, or less than it needs, by what each holds.</summary>
    private static double Fit(double available, double least, double most, double inner, double otherLeast, double otherMost, double otherInner)
    {
        var (from, factor, other) = (least, least, otherLeast);

        if (most + otherMost < available)
        {
            (from, factor, other) = (most, most, otherMost);
        }
        else if (least + otherLeast < available)
        {
            (factor, other) = (most - least, otherMost - otherLeast);
        }

        // Margins less than nothing may make a box take less than nothing, and be no measure of what it holds: it is then left as it is, for the other to share.
        // Where that leaves neither, the boxes share by what they hold between their margins.
        (factor, other) = (Math.Max(0, factor), Math.Max(0, other));

        if (factor + other == 0)
        {
            (factor, other) = (inner, otherInner);
        }

        var space = available - (most + otherMost < available ? most + otherMost : least + otherLeast);

        return from + (space * (factor + other == 0 ? 0.5 : factor / (factor + other)));
    }

    /// <summary>Gives the box what it is to take in all, unless its size is asked for: less than nothing is then less than its least, and settled as such.</summary>
    private void Take(double outer) => Content = _asked ?? (outer - Around);

    private void FillOnce(double margin, bool isStartOutside)
    {
        var left = margin - Around - (_asked ?? 0);

        if (_asked is not { } size)
        {
            (Start, End) = (Start ?? 0, End ?? 0);
            Content = left;
            return;
        }

        Content = size;

        switch (Start, End)
        {
            // There is no room to share: the box goes past the outside of the page.
            case var (start, end) when left < 0 || (start is not null && end is not null):
                (Start, End) = (start ?? 0, end ?? 0);

                if (isStartOutside)
                {
                    Start += left;
                }
                else
                {
                    End += left;
                }

                break;
            case (null, null):
                (Start, End) = (left / 2, left / 2);
                break;
            case (null, _):
                Start = left;
                break;
            default:
                End = left;
                break;
        }
    }

    /// <summary>Gives the size of the content that a value asks for; null where it is <c>auto</c> or <c>none</c>.</summary>
    private double? SizeOf(StyleValue value) => value switch
    {
        KeywordValue { Keyword: Keyword.MinContent } => _least,
        KeywordValue { Keyword: Keyword.MaxContent } => _most,
        KeywordValue { Keyword: Keyword.FitContent } => FitIn(whole - Around),
        FunctionValue { Name: Keyword.FitContent } given when StyledLength.Of(given.Arguments, whole) is { } room => FitIn(room),
        _ => StyledLength.ContentOf(style, value, whole, edges),
    };

    private double FitIn(double room) => Math.Max(_least, Math.Min(_most, room));
}
