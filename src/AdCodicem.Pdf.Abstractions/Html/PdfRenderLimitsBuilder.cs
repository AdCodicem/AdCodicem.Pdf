namespace AdCodicem.Pdf.Html;

/// <summary>
/// Builds a <see cref="PdfRenderLimits"/> a call at a time, from its defaults (<see cref="PdfRenderLimits.CreateBuilder"/>) or from an instance
/// (<see cref="PdfRenderLimits.ToBuilder"/>).
/// </summary>
/// <remarks>
/// A value the record refuses is refused by the call that gives it, with the record's own exception. A builder is not safe to share between threads; what
/// <see cref="Build"/> gives is.
/// </remarks>
public sealed class PdfRenderLimitsBuilder
{
    private PdfRenderLimits _options;

    internal PdfRenderLimitsBuilder(PdfRenderLimits options) => _options = options;

    /// <summary>Sets <see cref="PdfRenderLimits.MaxDocumentLength"/>.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="PdfRenderLimits.MaxDocumentLength"/> refuses the value.</exception>
    public PdfRenderLimitsBuilder CapDocumentLength(int limit)
    {
        _options = _options with { MaxDocumentLength = limit };
        return this;
    }

    /// <summary>Sets <see cref="PdfRenderLimits.MaxNodes"/>.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="PdfRenderLimits.MaxNodes"/> refuses the value.</exception>
    public PdfRenderLimitsBuilder CapNodes(int limit)
    {
        _options = _options with { MaxNodes = limit };
        return this;
    }

    /// <summary>Sets <see cref="PdfRenderLimits.MaxBoxDepth"/>.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="PdfRenderLimits.MaxBoxDepth"/> refuses the value.</exception>
    public PdfRenderLimitsBuilder CapBoxDepth(int limit)
    {
        _options = _options with { MaxBoxDepth = limit };
        return this;
    }

    /// <summary>Sets <see cref="PdfRenderLimits.MaxPages"/>.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="PdfRenderLimits.MaxPages"/> refuses the value.</exception>
    public PdfRenderLimitsBuilder CapPages(int limit)
    {
        _options = _options with { MaxPages = limit };
        return this;
    }

    /// <summary>Sets <see cref="PdfRenderLimits.MaxLayoutPasses"/>.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="PdfRenderLimits.MaxLayoutPasses"/> refuses the value.</exception>
    public PdfRenderLimitsBuilder CapLayoutPasses(int limit)
    {
        _options = _options with { MaxLayoutPasses = limit };

        return this;
    }

    /// <summary>Sets <see cref="PdfRenderLimits.MaxTableColumns"/>.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="PdfRenderLimits.MaxTableColumns"/> refuses the value.</exception>
    public PdfRenderLimitsBuilder CapTableColumns(int limit)
    {
        _options = _options with { MaxTableColumns = limit };
        return this;
    }

    /// <summary>Sets <see cref="PdfRenderLimits.MaxSelectorMatchingSteps"/>.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="PdfRenderLimits.MaxSelectorMatchingSteps"/> refuses the value.</exception>
    public PdfRenderLimitsBuilder CapSelectorMatchingSteps(int limit)
    {
        _options = _options with { MaxSelectorMatchingSteps = limit };
        return this;
    }

    /// <summary>Sets <see cref="PdfRenderLimits.MaxShapingStepsPerCharacter"/>.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="PdfRenderLimits.MaxShapingStepsPerCharacter"/> refuses the value.</exception>
    public PdfRenderLimitsBuilder CapShapingStepsPerCharacter(int limit)
    {
        _options = _options with { MaxShapingStepsPerCharacter = limit };
        return this;
    }

    /// <summary>Sets <see cref="PdfRenderLimits.MaxCustomPropertyExpansion"/>.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="PdfRenderLimits.MaxCustomPropertyExpansion"/> refuses the value.</exception>
    public PdfRenderLimitsBuilder CapCustomPropertyExpansion(int limit)
    {
        _options = _options with { MaxCustomPropertyExpansion = limit };
        return this;
    }

    /// <summary>Sets <see cref="PdfRenderLimits.MaxResourceCount"/>.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="PdfRenderLimits.MaxResourceCount"/> refuses the value.</exception>
    public PdfRenderLimitsBuilder CapResourceCount(int limit)
    {
        _options = _options with { MaxResourceCount = limit };
        return this;
    }

    /// <summary>Sets <see cref="PdfRenderLimits.MaxResourceLength"/>.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="PdfRenderLimits.MaxResourceLength"/> refuses the value.</exception>
    public PdfRenderLimitsBuilder CapResourceLength(int limit)
    {
        _options = _options with { MaxResourceLength = limit };
        return this;
    }

    /// <summary>Sets <see cref="PdfRenderLimits.MaxTotalResourceLength"/>.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="PdfRenderLimits.MaxTotalResourceLength"/> refuses the value.</exception>
    public PdfRenderLimitsBuilder CapTotalResourceLength(int limit)
    {
        _options = _options with { MaxTotalResourceLength = limit };
        return this;
    }

    /// <summary>Sets <see cref="PdfRenderLimits.MaxTotalStylesheetLength"/>.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="PdfRenderLimits.MaxTotalStylesheetLength"/> refuses the value.</exception>
    public PdfRenderLimitsBuilder CapTotalStylesheetLength(int limit)
    {
        _options = _options with { MaxTotalStylesheetLength = limit };
        return this;
    }

    /// <summary>Sets <see cref="PdfRenderLimits.MaxImportDepth"/>.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="PdfRenderLimits.MaxImportDepth"/> refuses the value.</exception>
    public PdfRenderLimitsBuilder CapImportDepth(int limit)
    {
        _options = _options with { MaxImportDepth = limit };
        return this;
    }

    /// <summary>Sets <see cref="PdfRenderLimits.MaxSelectorDepth"/>.</summary>
    /// <param name="depth">The depth, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="PdfRenderLimits.MaxSelectorDepth"/> refuses the value.</exception>
    public PdfRenderLimitsBuilder CapSelectorDepth(int depth)
    {
        _options = _options with { MaxSelectorDepth = depth };
        return this;
    }

    /// <summary>Gives the limits as this builder holds them; a later call on the builder changes nothing in them.</summary>
    /// <returns>The immutable record.</returns>
    public PdfRenderLimits Build() => _options;

    /// <summary>Gives what <paramref name="configure"/> makes of <paramref name="options"/>.</summary>
    internal static PdfRenderLimits Apply(PdfRenderLimits options, Action<PdfRenderLimitsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = new PdfRenderLimitsBuilder(options);
        configure(builder);
        return builder.Build();
    }
}
