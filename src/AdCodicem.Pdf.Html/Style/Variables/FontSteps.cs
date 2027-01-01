namespace AdCodicem.Pdf.Html.Style;

/// <summary>Gives what values need of the font.</summary>
internal static class FontSteps
{
    /// <summary>Gives what a value needs.</summary>
    /// <param name="value">The value.</param>
    /// <param name="isRoot">Whether the element is the root, whose own font is then the root's.</param>
    /// <returns>What it needs.</returns>
    internal static FontStep Of(StyleValue value, bool isRoot)
    {
        switch (value)
        {
            case RelativeLengthValue length:
                return Of(length.Unit, isRoot);
            case MathValue math:
                return math.Expression.Needs(isRoot);
            case FunctionValue function:
                return Of(function.Arguments, isRoot);
            case ListValue list:
                var most = FontStep.Nothing;

                foreach (var item in list.Items)
                {
                    most = (FontStep)Math.Max((int)most, (int)Of(item, isRoot));
                }

                return most;
            default:
                return FontStep.Nothing;
        }
    }

    /// <summary>Gives what a unit needs.</summary>
    /// <param name="unit">The unit.</param>
    /// <param name="isRoot">Whether the element is the root.</param>
    /// <returns>What it needs.</returns>
    internal static FontStep Of(LengthUnit unit, bool isRoot) => unit switch
    {
        LengthUnit.Em => FontStep.Size,
        LengthUnit.Ex or LengthUnit.Ch or LengthUnit.Cap or LengthUnit.Ic => FontStep.Face,
        LengthUnit.Lh => FontStep.LineHeight,
        LengthUnit.Rem when isRoot => FontStep.Size,
        LengthUnit.Rex or LengthUnit.Rch or LengthUnit.Rcap or LengthUnit.Ric when isRoot => FontStep.Face,
        LengthUnit.Rlh when isRoot => FontStep.LineHeight,
        _ => FontStep.Nothing,
    };
}
