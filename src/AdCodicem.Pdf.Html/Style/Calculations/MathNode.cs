namespace AdCodicem.Pdf.Html.Style;

/// <summary>
/// A calculation while it is made, simplified as CSS Values 4 says (section 10.10.1): a sum with one term for each unit, or an operation on others
/// that waits for what its units are worth.
/// </summary>
internal sealed class MathNode
{
    private static readonly MathNode[] None = [];

    private readonly (MathUnit Unit, double Number)[] _terms;
    private readonly MathNode[] _values;

    private MathNode(MathType type, (MathUnit Unit, double Number)[] terms, MathOperation operation, MathNode[] values)
    {
        Type = type;
        _terms = terms;
        Operation = operation;
        _values = values;
    }

    /// <summary>Gets its type.</summary>
    internal MathType Type { get; }

    /// <summary>Gets what it does; <see cref="MathOperation.Value"/> for a sum.</summary>
    internal MathOperation Operation { get; }

    /// <summary>Gets the terms of a sum, in the order of their units, each unit once.</summary>
    internal ReadOnlySpan<(MathUnit Unit, double Number)> Terms => _terms;

    /// <summary>Gets what an operation is on.</summary>
    internal ReadOnlySpan<MathNode> Values => _values;

    /// <summary>Gets whether it is worth one number, whatever the fonts, the page and what a share is of.</summary>
    private bool IsConstant => _terms is [( < MathUnit.FirstRelative and not MathUnit.Percent, _)];

    private double Constant => _terms[0].Number;

    /// <summary>Makes a number with its unit.</summary>
    /// <param name="number">The number.</param>
    /// <param name="unit">The unit.</param>
    /// <returns>The calculation.</returns>
    internal static MathNode Of(double number, MathUnit unit) => new(MathType.Of(unit), [(unit, number)], MathOperation.Value, None);

    /// <summary>Adds.</summary>
    /// <param name="left">What is added to.</param>
    /// <param name="right">What is added.</param>
    /// <param name="sign">1, or -1 to subtract.</param>
    /// <returns>The calculation; null where the two measure different things.</returns>
    internal static MathNode? Add(MathNode left, MathNode right, int sign)
    {
        if (left.Type.Plus(right.Type) is not { } type)
        {
            return null;
        }

        if (left.Operation == MathOperation.Value && right.Operation == MathOperation.Value)
        {
            return new MathNode(type, Merge(left._terms, right._terms, sign), MathOperation.Value, None);
        }

        return new MathNode(type, [], MathOperation.Add, [left, sign < 0 ? Multiply(right, Of(-1, MathUnit.Number)) : right]);
    }

    /// <summary>Multiplies.</summary>
    /// <param name="left">A factor.</param>
    /// <param name="right">The other.</param>
    /// <returns>The calculation.</returns>
    internal static MathNode Multiply(MathNode left, MathNode right)
    {
        if (left.IsConstant && left.Type.IsNumber)
        {
            (left, right) = (right, left);
        }

        var type = left.Type.Times(right.Type);

        if (right.IsConstant && left.Operation == MathOperation.Value && right.Type.IsNumber)
        {
            return new MathNode(type, Array.ConvertAll(left._terms, term => (term.Unit, term.Number * right.Constant)), MathOperation.Value, None);
        }

        return Fold(type, MathOperation.Multiply, [left, right]);
    }

    /// <summary>Divides.</summary>
    /// <param name="left">What is divided.</param>
    /// <param name="right">The divisor.</param>
    /// <returns>The calculation.</returns>
    internal static MathNode Divide(MathNode left, MathNode right)
    {
        var type = left.Type.Over(right.Type);

        if (right.IsConstant && left.Operation == MathOperation.Value && right.Type.IsNumber)
        {
            return new MathNode(type, Array.ConvertAll(left._terms, term => (term.Unit, term.Number / right.Constant)), MathOperation.Value, None);
        }

        return Fold(type, MathOperation.Divide, [left, right]);
    }

    /// <summary>Makes an operation of a function.</summary>
    /// <param name="operation">Which; of the trigonometric functions, those of radians, which an angle turns into the others.</param>
    /// <param name="values">What it is on.</param>
    /// <returns>The calculation; null where the function takes no such values.</returns>
    internal static MathNode? Apply(MathOperation operation, ReadOnlySpan<MathNode> values)
    {
        if (!Takes(operation, values.Length))
        {
            return null;
        }

        var type = values[0].Type;

        foreach (var value in values[1..])
        {
            if (type.Plus(value.Type) is not { } common)
            {
                return null;
            }

            type = common;
        }

        switch (operation)
        {
            case MathOperation.Min or MathOperation.Max when values.Length == 1:
                return values[0];
            case MathOperation.Sin or MathOperation.Cos or MathOperation.Tan when type == MathType.OfAngle:
                operation += MathOperation.SinOfAngle - MathOperation.Sin;
                type = MathType.Number;
                break;
            case MathOperation.Sign:
                type = MathType.Number;
                break;
            case MathOperation.Atan2:
                type = MathType.OfAngle;
                break;
            case MathOperation.Asin or MathOperation.Acos or MathOperation.Atan:
                if (!type.IsNumber)
                {
                    return null;
                }

                type = MathType.OfAngle;
                break;
            case MathOperation.Sin or MathOperation.Cos or MathOperation.Tan or MathOperation.Pow or MathOperation.Sqrt or MathOperation.Log or MathOperation.Exp when !type.IsNumber:
                return null;
            default:
                break;
        }

        return Fold(type, operation, values);
    }

    /// <summary>Makes the same operation as another on values of the same types.</summary>
    /// <param name="operation">The operation, as <see cref="Operation"/> gives it.</param>
    /// <param name="values">What it is on.</param>
    /// <returns>The calculation.</returns>
    internal static MathNode Again(MathOperation operation, ReadOnlySpan<MathNode> values) => operation switch
    {
        MathOperation.Add => Add(values[0], values[1], 1),
        MathOperation.Multiply => Multiply(values[0], values[1]),
        MathOperation.Divide => Divide(values[0], values[1]),
        MathOperation.SinOfAngle or MathOperation.CosOfAngle or MathOperation.TanOfAngle => Apply(operation - (MathOperation.SinOfAngle - MathOperation.Sin), values),
        _ => Apply(operation, values),
    } ?? throw new InvalidOperationException("A calculation that had a type has none.");

    /// <summary>Works an operation out where every value is a number already, and its result one CSS has a unit for.</summary>
    private static MathNode Fold(MathType type, MathOperation operation, ReadOnlySpan<MathNode> values)
    {
        foreach (var value in values)
        {
            if (!value.IsConstant)
            {
                return new MathNode(type, [], operation, values.ToArray());
            }
        }

        if (type.Unit is not { } unit)
        {
            return new MathNode(type, [], operation, values.ToArray());
        }

        var numbers = values.Length <= 16 ? stackalloc double[16] : new double[values.Length];

        for (var index = 0; index < values.Length; index++)
        {
            numbers[index] = values[index].Constant;
        }

        return new MathNode(type, [(unit, MathStep.Compute(operation, numbers[..values.Length]))], MathOperation.Value, None);
    }

    /// <summary>Gives whether a function takes this many values.</summary>
    private static bool Takes(MathOperation operation, int count) => operation switch
    {
        MathOperation.Min or MathOperation.Max or MathOperation.Hypot => count >= 1,
        MathOperation.Clamp => count == 3,
        MathOperation.RoundNearest or MathOperation.RoundUp or MathOperation.RoundDown or MathOperation.RoundToZero or MathOperation.Mod or MathOperation.Rem
            or MathOperation.Atan2 or MathOperation.Pow => count == 2,
        MathOperation.Log => count is 1 or 2,
        _ => count == 1,
    };

    private static (MathUnit Unit, double Number)[] Merge(ReadOnlySpan<(MathUnit Unit, double Number)> left, ReadOnlySpan<(MathUnit Unit, double Number)> right, int sign)
    {
        // A term for each unit at most: 6 that are canonical or a share, and 16 that are relative.
        Span<(MathUnit Unit, double Number)> merged = stackalloc (MathUnit, double)[left.Length + right.Length];
        var (count, l, r) = (0, 0, 0);

        while (l < left.Length || r < right.Length)
        {
            var order = l == left.Length ? 1 : r == right.Length ? -1 : left[l].Unit.CompareTo(right[r].Unit);
            merged[count++] = order switch
            {
                < 0 => left[l++],
                > 0 => (right[r].Unit, sign * right[r++].Number),
                _ => (left[l].Unit, left[l++].Number + (sign * right[r++].Number)),
            };
        }

        return merged[..count].ToArray();
    }
}
