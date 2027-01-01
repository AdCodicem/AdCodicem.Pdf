namespace AdCodicem.Pdf.Html.Style;

/// <summary>What a step of a calculation does (CSS Values 4, sections 10.1 to 10.7).</summary>
internal enum MathOperation : byte
{
    /// <summary>Puts a number.</summary>
    Value,

    /// <summary><c>a + b</c>, a subtraction being the addition of the opposite.</summary>
    Add,

    /// <summary><c>a * b</c>.</summary>
    Multiply,

    /// <summary><c>a / b</c>.</summary>
    Divide,

    /// <summary><c>min()</c>.</summary>
    Min,

    /// <summary><c>max()</c>.</summary>
    Max,

    /// <summary><c>clamp()</c>, of its least, its value and its most.</summary>
    Clamp,

    /// <summary><c>round()</c> to the nearest multiple, the upper of two as near.</summary>
    RoundNearest,

    /// <summary><c>round(up)</c>.</summary>
    RoundUp,

    /// <summary><c>round(down)</c>.</summary>
    RoundDown,

    /// <summary><c>round(to-zero)</c>.</summary>
    RoundToZero,

    /// <summary><c>mod()</c>, of the sign of its divisor.</summary>
    Mod,

    /// <summary><c>rem()</c>, of the sign of what is divided.</summary>
    Rem,

    /// <summary><c>abs()</c>.</summary>
    Abs,

    /// <summary><c>sign()</c>.</summary>
    Sign,

    /// <summary><c>sin()</c> of radians.</summary>
    Sin,

    /// <summary><c>cos()</c> of radians.</summary>
    Cos,

    /// <summary><c>tan()</c> of radians.</summary>
    Tan,

    /// <summary><c>sin()</c> of an angle.</summary>
    SinOfAngle,

    /// <summary><c>cos()</c> of an angle.</summary>
    CosOfAngle,

    /// <summary><c>tan()</c> of an angle.</summary>
    TanOfAngle,

    /// <summary><c>asin()</c>, in degrees.</summary>
    Asin,

    /// <summary><c>acos()</c>, in degrees.</summary>
    Acos,

    /// <summary><c>atan()</c>, in degrees.</summary>
    Atan,

    /// <summary><c>atan2()</c>, in degrees.</summary>
    Atan2,

    /// <summary><c>pow()</c>.</summary>
    Pow,

    /// <summary><c>sqrt()</c>.</summary>
    Sqrt,

    /// <summary><c>hypot()</c>.</summary>
    Hypot,

    /// <summary><c>log()</c>, natural, or of the base that is its second value.</summary>
    Log,

    /// <summary><c>exp()</c>.</summary>
    Exp,
}
