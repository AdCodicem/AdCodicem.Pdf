namespace AdCodicem.Pdf.Html.Style;

/// <summary>A math function of CSS Values 4.</summary>
/// <param name="Operation">What it does; <see cref="MathOperation.Value"/> for <c>calc()</c> and a parenthesis, which do nothing of their own.</param>
internal sealed record MathFunction(MathOperation Operation)
{
    /// <summary><c>calc()</c>, and a parenthesis in any of them.</summary>
    internal static readonly MathFunction Group = new(MathOperation.Value);

    private static readonly Dictionary<Keyword, MathFunction> Functions = new()
    {
        [Keyword.Calc] = Group,
        [Keyword.Min] = new(MathOperation.Min),
        [Keyword.Max] = new(MathOperation.Max),
        [Keyword.Clamp] = new(MathOperation.Clamp),
        [Keyword.Round] = new(MathOperation.RoundNearest),
        [Keyword.Mod] = new(MathOperation.Mod),
        [Keyword.Rem] = new(MathOperation.Rem),
        [Keyword.Abs] = new(MathOperation.Abs),
        [Keyword.Sign] = new(MathOperation.Sign),
        [Keyword.Sin] = new(MathOperation.Sin),
        [Keyword.Cos] = new(MathOperation.Cos),
        [Keyword.Tan] = new(MathOperation.Tan),
        [Keyword.Asin] = new(MathOperation.Asin),
        [Keyword.Acos] = new(MathOperation.Acos),
        [Keyword.Atan] = new(MathOperation.Atan),
        [Keyword.Atan2] = new(MathOperation.Atan2),
        [Keyword.Pow] = new(MathOperation.Pow),
        [Keyword.Sqrt] = new(MathOperation.Sqrt),
        [Keyword.Hypot] = new(MathOperation.Hypot),
        [Keyword.Log] = new(MathOperation.Log),
        [Keyword.Exp] = new(MathOperation.Exp),
    };

    /// <summary>Gives the math function of a name.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The function; null where it is of no math function.</returns>
    internal static MathFunction? Find(Keyword name) => Functions.GetValueOrDefault(name);
}
