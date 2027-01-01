namespace AdCodicem.Pdf.Html.Text;

/// <summary>How much a font may have HarfBuzz do for a text, and the limits on its tables that follow from it: a font that is valid can go past either.</summary>
/// <param name="StepsPerCharacter">What each character may ask for (<see cref="PdfRenderLimits.MaxShapingStepsPerCharacter"/>); at <see cref="int.MaxValue"/>, nothing is counted.</param>
internal readonly record struct ShapingLimit(int StepsPerCharacter)
{
    /// <summary>How many glyphs compared, as <see cref="LookupWork"/> counts them, a step is.</summary>
    private const double Step = 1000;

    /// <summary>Gets the limit in force when none is given.</summary>
    public static ShapingLimit Default { get; } = new(PdfRenderLimits.Default.MaxShapingStepsPerCharacter);

    /// <summary>Gets a value indicating whether there is none.</summary>
    public bool IsNone => StepsPerCharacter == int.MaxValue;

    /// <summary>Gives what a text may ask for.</summary>
    /// <param name="length">How long it is.</param>
    /// <returns>As many glyphs compared.</returns>
    public double OfText(int length) => Step * StepsPerCharacter * length;

    /// <summary>Gives a limit on a font's tables, or on a call of HarfBuzz: as much greater as this is than by default, and never less.</summary>
    /// <param name="limit">What it is by default.</param>
    /// <returns>The limit.</returns>
    public long Of(long limit) => IsNone ? long.MaxValue : Math.Max(limit, (long)((double)limit * StepsPerCharacter / Default.StepsPerCharacter));
}
