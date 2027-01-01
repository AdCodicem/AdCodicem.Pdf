namespace AdCodicem.Pdf.Html.Style;

/// <summary>The type of a calculation (CSS Values 4, section 10.9): the power of each thing it measures. <c>1px * 1px</c> is a length to the power of two.</summary>
/// <param name="Length">The power of a length.</param>
/// <param name="Percent">The power of a share.</param>
/// <param name="Angle">The power of an angle.</param>
/// <param name="Time">The power of a duration.</param>
/// <param name="Resolution">The power of a resolution.</param>
/// <param name="SharesLength">Whether its shares were added to lengths, and so are shares of a length.</param>
internal readonly record struct MathType(int Length, int Percent, int Angle, int Time, int Resolution, bool SharesLength = false)
{
    /// <summary>The type of a number.</summary>
    internal static readonly MathType Number;

    /// <summary>The type of an angle.</summary>
    internal static readonly MathType OfAngle = new(0, 0, 1, 0, 0);

    /// <summary>Gets whether it is a number, which no share went into.</summary>
    internal bool IsNumber => this == Number;

    /// <summary>Gets the unit a result of this type is in; null where it is a product no value of CSS has.</summary>
    internal MathUnit? Unit => (Length, Percent, Angle, Time, Resolution) switch
    {
        (0, 0, 0, 0, 0) => MathUnit.Number,
        (1, 0, 0, 0, 0) => MathUnit.Pixels,
        (0, 1, 0, 0, 0) => MathUnit.Percent,
        (0, 0, 1, 0, 0) => MathUnit.Degrees,
        (0, 0, 0, 1, 0) => MathUnit.Seconds,
        (0, 0, 0, 0, 1) => MathUnit.Dots,
        _ => null,
    };

    /// <summary>Gives the type of what has a unit.</summary>
    /// <param name="unit">The unit.</param>
    /// <returns>The type.</returns>
    internal static MathType Of(MathUnit unit) => unit switch
    {
        MathUnit.Number => Number,
        MathUnit.Percent => new MathType(0, 1, 0, 0, 0),
        MathUnit.Degrees => OfAngle,
        MathUnit.Seconds => new MathType(0, 0, 0, 1, 0),
        MathUnit.Dots => new MathType(0, 0, 0, 0, 1),
        _ => new MathType(1, 0, 0, 0, 0),
    };

    /// <summary>Gives the type two values that are added, or compared, have together.</summary>
    /// <param name="other">The other's type.</param>
    /// <returns>The type; null where they cannot be.</returns>
    internal MathType? Plus(MathType other)
    {
        if (this with { SharesLength = false } == other with { SharesLength = false })
        {
            return this with { SharesLength = SharesLength || other.SharesLength };
        }

        var (left, right) = (InLengths(), other.InLengths());

        return left == right ? left : null;
    }

    /// <summary>Gives the type of a product.</summary>
    /// <param name="other">The other factor's type.</param>
    /// <returns>The type.</returns>
    internal MathType Times(MathType other)
    {
        if (SharesLength || other.SharesLength)
        {
            return InLengths().Sum(other.InLengths(), 1);
        }

        return Sum(other, 1);
    }

    /// <summary>Gives the type of a quotient.</summary>
    /// <param name="other">The divisor's type.</param>
    /// <returns>The type.</returns>
    internal MathType Over(MathType other)
    {
        if (SharesLength || other.SharesLength)
        {
            return InLengths().Sum(other.InLengths(), -1);
        }

        return Sum(other, -1);
    }

    /// <summary>Gives whether a value of this type is one a grammar asks for.</summary>
    /// <param name="kind">What the grammar asks for.</param>
    /// <returns>Whether it is.</returns>
    internal bool Is(NumericKind kind) => kind switch
    {
        NumericKind.Number or NumericKind.Integer => IsNumber,
        NumericKind.Percentage => this == Of(MathUnit.Percent),
        NumericKind.Length => this == Of(MathUnit.Pixels),
        NumericKind.LengthPercentage => InLengths() == new MathType(1, 0, 0, 0, 0, SharesLength: true),
        NumericKind.Angle => this == OfAngle,
        NumericKind.Time => this == Of(MathUnit.Seconds),
        NumericKind.Resolution => this == Of(MathUnit.Dots),
        _ => false,
    };

    private MathType InLengths() => new(Length + Percent, 0, Angle, Time, Resolution, SharesLength: true);

    private MathType Sum(MathType other, int sign) => new(
        Length + (sign * other.Length),
        Percent + (sign * other.Percent),
        Angle + (sign * other.Angle),
        Time + (sign * other.Time),
        Resolution + (sign * other.Resolution),
        SharesLength || other.SharesLength);
}
