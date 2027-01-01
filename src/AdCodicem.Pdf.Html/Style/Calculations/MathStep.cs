namespace AdCodicem.Pdf.Html.Style;

/// <summary>A step of a calculation: it puts a number on a stack, or takes the last ones and puts what it makes of them.</summary>
/// <param name="Operation">What it does.</param>
/// <param name="Unit">What the number counts.</param>
/// <param name="Count">How many it takes.</param>
/// <param name="Number">The number.</param>
internal readonly record struct MathStep(MathOperation Operation, MathUnit Unit, int Count, double Number)
{
    /// <summary>Works out a step.</summary>
    /// <param name="operation">What it does, other than <see cref="MathOperation.Value"/>.</param>
    /// <param name="values">What it takes, in canonical units.</param>
    /// <returns>Its result, infinite or not a number as IEEE 754 has it.</returns>
    internal static double Compute(MathOperation operation, ReadOnlySpan<double> values) => operation switch
    {
        MathOperation.Value => values[0],
        MathOperation.Add => values[0] + values[1],
        MathOperation.Multiply => values[0] * values[1],
        MathOperation.Divide => values[0] / values[1],
        MathOperation.Min => Least(values),
        MathOperation.Max => Greatest(values),
        MathOperation.Clamp => Math.Max(values[0], Math.Min(values[1], values[2])),
        MathOperation.RoundNearest or MathOperation.RoundUp or MathOperation.RoundDown or MathOperation.RoundToZero => Round(operation, values[0], values[1]),
        MathOperation.Mod => Mod(values[0], values[1]),
        MathOperation.Rem => values[0] % values[1],
        MathOperation.Abs => Math.Abs(values[0]),
        MathOperation.Sign => double.IsNaN(values[0]) ? double.NaN : values[0] > 0 ? 1 : values[0] < 0 ? -1 : values[0],
        MathOperation.Sin => Math.Sin(values[0]),
        MathOperation.Cos => Math.Cos(values[0]),
        MathOperation.Tan => Math.Tan(values[0]),
        MathOperation.SinOfAngle => double.SinPi(values[0] / 180),
        MathOperation.CosOfAngle => double.CosPi(values[0] / 180),
        MathOperation.TanOfAngle => double.TanPi(values[0] / 180),
        MathOperation.Asin => double.AsinPi(values[0]) * 180,
        MathOperation.Acos => double.AcosPi(values[0]) * 180,
        MathOperation.Atan => double.AtanPi(values[0]) * 180,
        MathOperation.Atan2 => double.Atan2Pi(values[0], values[1]) * 180,
        MathOperation.Pow => Math.Pow(values[0], values[1]),
        MathOperation.Sqrt => Math.Sqrt(values[0]),
        MathOperation.Hypot => Hypotenuse(values),
        MathOperation.Log => values.Length == 1 ? Math.Log(values[0]) : Math.Log(values[0]) / Math.Log(values[1]),
        _ => Math.Exp(values[0]),
    };

    /// <summary>The least value, and not a number where one is not.</summary>
    private static double Least(ReadOnlySpan<double> values)
    {
        var least = values[0];

        foreach (var value in values[1..])
        {
            least = Math.Min(least, value);
        }

        return least;
    }

    private static double Greatest(ReadOnlySpan<double> values)
    {
        var greatest = values[0];

        foreach (var value in values[1..])
        {
            greatest = Math.Max(greatest, value);
        }

        return greatest;
    }

    private static double Hypotenuse(ReadOnlySpan<double> values)
    {
        var length = Math.Abs(values[0]);

        foreach (var value in values[1..])
        {
            length = double.Hypot(length, value);
        }

        return length;
    }

    /// <summary>Rounds to a multiple, infinities included (section 10.3).</summary>
    private static double Round(MathOperation strategy, double value, double step)
    {
        if (step == 0 || double.IsNaN(value) || double.IsNaN(step) || (double.IsInfinity(value) && double.IsInfinity(step)))
        {
            return double.NaN;
        }

        if (double.IsInfinity(value))
        {
            return value;
        }

        if (double.IsInfinity(step))
        {
            return strategy switch
            {
                MathOperation.RoundUp when value > 0 => double.PositiveInfinity,
                MathOperation.RoundDown when value < 0 => double.NegativeInfinity,
                _ => 0,
            };
        }

        step = Math.Abs(step);
        var (lower, upper) = (Math.Floor(value / step) * step, Math.Ceiling(value / step) * step);

        return strategy switch
        {
            MathOperation.RoundUp => upper,
            MathOperation.RoundDown => lower,
            MathOperation.RoundToZero => value < 0 ? upper : lower,
            _ => value - lower < upper - value ? lower : upper,
        };
    }

    /// <summary>The remainder of the sign of the divisor, infinities included (section 10.3).</summary>
    private static double Mod(double value, double step)
    {
        if (double.IsInfinity(step))
        {
            return double.IsInfinity(value) || (value != 0 && double.IsNegative(value) != double.IsNegative(step)) ? double.NaN : value;
        }

        var remainder = value % step;

        return remainder != 0 && double.IsNegative(remainder) != double.IsNegative(step) ? remainder + step : remainder;
    }
}
