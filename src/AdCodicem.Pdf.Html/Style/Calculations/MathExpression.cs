using System.Buffers;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;

namespace AdCodicem.Pdf.Html.Style;

/// <summary>
/// A calculation that is made: its steps, in the order they are done, so that it is worked out, compared and written without recursion, however deep a
/// document nests its parentheses. Immutable, and compared by its steps.
/// </summary>
internal sealed class MathExpression : IEquatable<MathExpression>
{
    /// <summary>
    /// How many steps a calculation may have that waits for its element or for the page: each box works it out again, several times, so that the longest a
    /// stylesheet may write would take a minute for some thousand boxes. Nothing written by hand or by a tool comes near.
    /// </summary>
    internal const int MostWaiting = 1_024;

    private readonly MathStep[] _steps;
    private readonly int _depth;

    private MathExpression(MathStep[] steps, int depth)
    {
        _steps = steps;
        _depth = depth;
        HasRelativeUnit = Array.Exists(steps, step => step.Unit >= MathUnit.FirstRelative);
    }

    /// <summary>Gets whether it depends on a font or on the page.</summary>
    internal bool HasRelativeUnit { get; }

    /// <summary>Gets how many steps it has.</summary>
    internal int Count => _steps.Length;

    /// <summary>Gives what the expression needs of the font.</summary>
    /// <param name="isRoot">Whether the element is the root.</param>
    /// <returns>What it needs.</returns>
    internal FontStep Needs(bool isRoot)
    {
        var most = FontStep.Nothing;

        foreach (var step in _steps)
        {
            if (step.Unit >= MathUnit.FirstRelative)
            {
                most = (FontStep)Math.Max((int)most, (int)FontSteps.Of((LengthUnit)(step.Unit - MathUnit.FirstRelative), isRoot));
            }
        }

        return most;
    }

    /// <summary>Makes the steps of a calculation.</summary>
    /// <param name="root">The calculation.</param>
    /// <returns>The expression.</returns>
    internal static MathExpression Of(MathNode root)
    {
        List<MathStep> steps = [];
        Stack<(MathNode Node, bool IsReady)> pending = new([(root, false)]);

        while (pending.TryPop(out var next))
        {
            if (next.Node.Operation == MathOperation.Value)
            {
                for (var index = 0; index < next.Node.Terms.Length; index++)
                {
                    var (unit, number) = next.Node.Terms[index];
                    steps.Add(new MathStep(MathOperation.Value, unit, 0, number));

                    if (index > 0)
                    {
                        steps.Add(new MathStep(MathOperation.Add, MathUnit.Number, 2, 0));
                    }
                }
            }
            else if (next.IsReady)
            {
                steps.Add(new MathStep(next.Node.Operation, MathUnit.Number, next.Node.Values.Length, 0));
            }
            else
            {
                pending.Push((next.Node, true));

                for (var index = next.Node.Values.Length - 1; index >= 0; index--)
                {
                    pending.Push((next.Node.Values[index], false));
                }
            }
        }

        var (depth, deepest) = (0, 0);

        foreach (var step in steps)
        {
            depth += 1 - step.Count;
            deepest = Math.Max(deepest, depth);
        }

        return new MathExpression([.. steps], deepest);
    }

    /// <summary>Brings a length to a multiple of 1/64 of a pixel, the unit of the layout.</summary>
    /// <param name="pixels">The length, in CSS pixels.</param>
    /// <returns>The nearest multiple.</returns>
    internal static double RoundPixels(double pixels) => Math.Floor((pixels * 64) + 0.5) / 64;

    /// <summary>Works out an expression that depends on no font nor on the page.</summary>
    /// <param name="whole">What a share is of, in the unit of the result.</param>
    /// <returns>Its result, zero where it is not a number.</returns>
    internal double Evaluate(double whole)
    {
        var rented = _depth > 32 ? ArrayPool<double>.Shared.Rent(_depth) : null;
        var stack = rented ?? stackalloc double[32];
        var count = 0;

        foreach (ref readonly var step in _steps.AsSpan())
        {
            if (step.Operation == MathOperation.Value)
            {
                stack[count++] = step.Unit == MathUnit.Percent ? step.Number * whole / 100 : step.Number;
            }
            else
            {
                count -= step.Count;
                stack[count] = MathStep.Compute(step.Operation, stack.Slice(count, step.Count));
                count++;
            }
        }

        var result = stack[0];

        if (rented is not null)
        {
            ArrayPool<double>.Shared.Return(rented);
        }

        return double.IsNaN(result) ? 0 : result;
    }

    /// <summary>Gives the expression with its relative units in pixels, simplified again.</summary>
    /// <param name="lengths">The fonts and the page.</param>
    /// <returns>The expression.</returns>
    internal MathExpression Resolve(LengthContext lengths) => Of(ToNode(lengths));

    /// <summary>Gives how far from an edge what is so far from the opposite one is: <c>100% - offset</c>.</summary>
    /// <param name="offset">A length, a share, or an expression of both.</param>
    /// <returns>The value.</returns>
    internal static StyleValue FromEnd(StyleValue offset)
    {
        if (offset is LengthValue { Pixels: 0 } or PercentageValue { Percent: 0 })
        {
            return new PercentageValue(100);
        }

        var node = offset switch
        {
            LengthValue length => MathNode.Of(length.Pixels, MathUnit.Pixels),
            PercentageValue share => MathNode.Of(share.Percent, MathUnit.Percent),
            RelativeLengthValue length => MathNode.Of(length.Number, (MathUnit)((int)MathUnit.FirstRelative + (int)length.Unit)),
            MathValue math => math.Expression.ToNode(lengths: null),
            _ => throw new UnreachableException("An offset is a length or a share."),
        };

        return Of(MathNode.Add(MathNode.Of(100, MathUnit.Percent), node, -1)!).ToValue(NumericKind.LengthPercentage, double.NegativeInfinity, double.PositiveInfinity);
    }

    private MathNode ToNode(LengthContext? lengths)
    {
        List<MathNode> stack = [];

        foreach (var step in _steps)
        {
            if (step.Operation == MathOperation.Value)
            {
                stack.Add(
                    lengths is not null && step.Unit >= MathUnit.FirstRelative
                        ? MathNode.Of(step.Number * lengths.PixelsOf((LengthUnit)(step.Unit - MathUnit.FirstRelative)), MathUnit.Pixels)
                        : MathNode.Of(step.Number, step.Unit));
            }
            else
            {
                var start = stack.Count - step.Count;
                var node = MathNode.Again(step.Operation, CollectionsMarshal.AsSpan(stack)[start..]);
                stack.RemoveRange(start, step.Count);
                stack.Add(node);
            }
        }

        return stack[0];
    }

    /// <summary>Gives the value the expression is, a plain one as soon as nothing is left to wait for.</summary>
    /// <param name="kind">What the grammar asked for.</param>
    /// <param name="min">The least the property takes.</param>
    /// <param name="max">The most the property takes.</param>
    /// <returns>The value.</returns>
    internal StyleValue ToValue(NumericKind kind, double min, double max)
    {
        if (_steps is [{ Unit: >= MathUnit.FirstRelative } length])
        {
            // A relative unit is never below zero, so that the number tells on which side of it the length is.
            return new RelativeLengthValue(min == 0 ? Math.Max(0, Finite(length.Number)) : Finite(length.Number), (LengthUnit)(length.Unit - MathUnit.FirstRelative));
        }

        if (kind == NumericKind.LengthPercentage && _steps is [{ Unit: MathUnit.Percent } share])
        {
            return new PercentageValue(Math.Clamp(Finite(share.Number), min, max));
        }

        if (HasRelativeUnit || (kind == NumericKind.LengthPercentage && Array.Exists(_steps, step => step.Unit == MathUnit.Percent)))
        {
            return new MathValue(this, kind, min, max);
        }

        var result = Math.Clamp(Evaluate(100), min, max);

        return kind switch
        {
            NumericKind.Number => new NumberValue(Finite(result)),
            NumericKind.Integer => new NumberValue(Math.Clamp(Math.Floor(result + 0.5), int.MinValue, int.MaxValue)),
            NumericKind.Percentage => new PercentageValue(Finite(result)),
            NumericKind.Length or NumericKind.LengthPercentage => LengthValue.Of(RoundPixels(result)),
            NumericKind.Angle => new AngleValue(Finite(result)),
            NumericKind.Time => new TimeValue(Finite(result)),
            NumericKind.Resolution => new ResolutionValue(Finite(result)),
            _ => new FlexibleValue(Finite(result)),
        };
    }

    /// <inheritdoc/>
    public bool Equals(MathExpression? other) => other is not null && _steps.AsSpan().SequenceEqual(other._steps);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as MathExpression);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = default(HashCode);

        foreach (ref readonly var step in _steps.AsSpan())
        {
            var bits = BitConverter.DoubleToInt64Bits(step.Number);
            hash.Add(((int)step.Operation << 8) | (int)step.Unit);
            hash.Add(step.Count);
            hash.Add((int)bits);
            hash.Add((int)(bits >> 32));
        }

        return hash.ToHashCode();
    }

    /// <summary>Writes the expression as CSS.</summary>
    /// <param name="text">Where it is written.</param>
    internal void WriteTo(StringBuilder text)
    {
        // Where the steps of each step's first value start: what it takes is then found from its last value to its first.
        var starts = new int[_steps.Length];
        Stack<int> open = [];

        for (var index = 0; index < _steps.Length; index++)
        {
            starts[index] = index;

            for (var taken = 0; taken < _steps[index].Count; taken++)
            {
                starts[index] = open.Pop();
            }

            open.Push(starts[index]);
        }

        Stack<(int Step, string Text)> pending = new([(_steps.Length - 1, string.Empty)]);

        // A function stands by itself, and an operation brings its own parentheses.
        if (_steps.Length == 1)
        {
            pending = new([(-1, ")"), (0, string.Empty), (-1, "calc(")]);
        }
        else if (NameOf(_steps[^1].Operation) == "(")
        {
            text.Append("calc");
        }

        while (pending.TryPop(out var next))
        {
            if (next.Step < 0)
            {
                text.Append(next.Text);
                continue;
            }

            var step = _steps[next.Step];

            if (step.Operation == MathOperation.Value)
            {
                Write(text, step);
                continue;
            }

            var separator = step.Operation switch { MathOperation.Add => " + ", MathOperation.Multiply => " * ", MathOperation.Divide => " / ", _ => ", " };
            pending.Push((-1, ")"));
            var value = next.Step - 1;

            for (var taken = 0; taken < step.Count; taken++)
            {
                if (taken > 0)
                {
                    pending.Push((-1, separator));
                }

                pending.Push((value, string.Empty));
                value = starts[value] - 1;
            }

            pending.Push((-1, NameOf(step.Operation)));
        }
    }

    private static void Write(StringBuilder text, MathStep step)
    {
        var unit = step.Unit switch
        {
            MathUnit.Number => string.Empty,
            MathUnit.Pixels => "px",
            MathUnit.Degrees => "deg",
            MathUnit.Seconds => "s",
            MathUnit.Dots => "dppx",
            MathUnit.Percent => "%",
            _ => LengthContext.NameOf((LengthUnit)(step.Unit - MathUnit.FirstRelative)),
        };

        if (double.IsFinite(step.Number))
        {
            text.Append(CultureInfo.InvariantCulture, $"{step.Number}{unit}");
            return;
        }

        var name = double.IsNaN(step.Number) ? "NaN" : step.Number < 0 ? "-infinity" : "infinity";
        text.Append(CultureInfo.InvariantCulture, $"({name} * 1{unit})");
    }

    /// <summary>What an operation starts with: a parenthesis, or the name of its function with its own.</summary>
    private static string NameOf(MathOperation operation) => operation switch
    {
        MathOperation.Value or MathOperation.Add or MathOperation.Multiply or MathOperation.Divide => "(",
        MathOperation.Min => "min(",
        MathOperation.Max => "max(",
        MathOperation.Clamp => "clamp(",
        MathOperation.RoundNearest => "round(",
        MathOperation.RoundUp => "round(up, ",
        MathOperation.RoundDown => "round(down, ",
        MathOperation.RoundToZero => "round(to-zero, ",
        MathOperation.Mod => "mod(",
        MathOperation.Rem => "rem(",
        MathOperation.Abs => "abs(",
        MathOperation.Sign => "sign(",
        MathOperation.Sin or MathOperation.SinOfAngle => "sin(",
        MathOperation.Cos or MathOperation.CosOfAngle => "cos(",
        MathOperation.Tan or MathOperation.TanOfAngle => "tan(",
        MathOperation.Asin => "asin(",
        MathOperation.Acos => "acos(",
        MathOperation.Atan => "atan(",
        MathOperation.Atan2 => "atan2(",
        MathOperation.Pow => "pow(",
        MathOperation.Sqrt => "sqrt(",
        MathOperation.Hypot => "hypot(",
        MathOperation.Log => "log(",
        _ => "exp(",
    };

    /// <summary>Brings a number that is none, or is too large, to one a layout can do with.</summary>
    /// <param name="number">The number.</param>
    /// <returns>A finite one, zero for what is no number.</returns>
    internal static double Finite(double number) => double.IsNaN(number) ? 0 : Math.Clamp(number, -float.MaxValue, float.MaxValue);
}
