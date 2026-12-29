namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Builds a <see cref="PdfReaderLimits"/> a call at a time, from its defaults (<see cref="PdfReaderLimits.CreateBuilder"/>)
/// or from an instance (<see cref="PdfReaderLimits.ToBuilder"/>).
/// </summary>
/// <remarks>
/// A value the record refuses is refused by the call that gives it, with the record's own exception. A builder is not safe
/// to share between threads; what <see cref="Build"/> gives is.
/// </remarks>
public sealed class PdfReaderLimitsBuilder
{
    private PdfReaderLimits _options;

    internal PdfReaderLimitsBuilder(PdfReaderLimits options) => _options = options;

    /// <summary>Sets <see cref="PdfReaderLimits.MaxDecodedStreamLength"/>.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <see cref="PdfReaderLimits.MaxDecodedStreamLength"/> refuses the value.
    /// </exception>
    public PdfReaderLimitsBuilder CapDecodedStreamLength(int limit)
    {
        _options = _options with { MaxDecodedStreamLength = limit };
        return this;
    }

    /// <summary>Sets <see cref="PdfReaderLimits.MaxStreamLength"/>.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <see cref="PdfReaderLimits.MaxStreamLength"/> refuses the value.
    /// </exception>
    public PdfReaderLimitsBuilder CapStreamLength(int limit)
    {
        _options = _options with { MaxStreamLength = limit };
        return this;
    }

    /// <summary>Sets <see cref="PdfReaderLimits.MaxObjectLength"/>.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <see cref="PdfReaderLimits.MaxObjectLength"/> refuses the value.
    /// </exception>
    public PdfReaderLimitsBuilder CapObjectLength(int limit)
    {
        _options = _options with { MaxObjectLength = limit };
        return this;
    }

    /// <summary>Sets <see cref="PdfReaderLimits.MaxXRefSectionLength"/>.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <see cref="PdfReaderLimits.MaxXRefSectionLength"/> refuses the value.
    /// </exception>
    public PdfReaderLimitsBuilder CapXRefSectionLength(int limit)
    {
        _options = _options with { MaxXRefSectionLength = limit };
        return this;
    }

    /// <summary>Sets <see cref="PdfReaderLimits.MaxXRefSectionCount"/>.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <see cref="PdfReaderLimits.MaxXRefSectionCount"/> refuses the value.
    /// </exception>
    public PdfReaderLimitsBuilder CapXRefSectionCount(int limit)
    {
        _options = _options with { MaxXRefSectionCount = limit };
        return this;
    }

    /// <summary>Sets <see cref="PdfReaderLimits.MaxTrailerLength"/>.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <see cref="PdfReaderLimits.MaxTrailerLength"/> refuses the value.
    /// </exception>
    public PdfReaderLimitsBuilder CapTrailerLength(int limit)
    {
        _options = _options with { MaxTrailerLength = limit };
        return this;
    }

    /// <summary>Sets <see cref="PdfReaderLimits.MaxIndexEntries"/>.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <see cref="PdfReaderLimits.MaxIndexEntries"/> refuses the value.
    /// </exception>
    public PdfReaderLimitsBuilder CapIndexEntries(int limit)
    {
        _options = _options with { MaxIndexEntries = limit };
        return this;
    }

    /// <summary>Sets <see cref="PdfReaderLimits.MaxFilterChainLength"/>.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <see cref="PdfReaderLimits.MaxFilterChainLength"/> refuses the value.
    /// </exception>
    public PdfReaderLimitsBuilder CapFilterChainLength(int limit)
    {
        _options = _options with { MaxFilterChainLength = limit };
        return this;
    }

    /// <summary>Sets <see cref="PdfReaderLimits.MaxRebuildReadPasses"/>.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <see cref="PdfReaderLimits.MaxRebuildReadPasses"/> refuses the value.
    /// </exception>
    public PdfReaderLimitsBuilder CapRebuildReadPasses(int limit)
    {
        _options = _options with { MaxRebuildReadPasses = limit };
        return this;
    }

    /// <summary>Sets <see cref="PdfReaderLimits.MaxObjectStreamDecodePasses"/>.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <see cref="PdfReaderLimits.MaxObjectStreamDecodePasses"/> refuses the value.
    /// </exception>
    public PdfReaderLimitsBuilder CapObjectStreamDecodePasses(int limit)
    {
        _options = _options with { MaxObjectStreamDecodePasses = limit };
        return this;
    }

    /// <summary>Sets <see cref="PdfReaderLimits.MaxNestingDepth"/>.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <see cref="PdfReaderLimits.MaxNestingDepth"/> refuses the value.
    /// </exception>
    public PdfReaderLimitsBuilder CapNestingDepth(int limit)
    {
        _options = _options with { MaxNestingDepth = limit };
        return this;
    }

    /// <summary>Sets <see cref="PdfReaderLimits.MaxNestedLoads"/>.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <see cref="PdfReaderLimits.MaxNestedLoads"/> refuses the value.
    /// </exception>
    public PdfReaderLimitsBuilder CapNestedLoads(int limit)
    {
        _options = _options with { MaxNestedLoads = limit };
        return this;
    }

    /// <summary>Sets <see cref="PdfReaderLimits.MaxContentCheckLength"/>.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <see cref="PdfReaderLimits.MaxContentCheckLength"/> refuses the value.
    /// </exception>
    public PdfReaderLimitsBuilder CapContentCheckLength(int limit)
    {
        _options = _options with { MaxContentCheckLength = limit };
        return this;
    }

    /// <summary>Sets <see cref="PdfReaderLimits.MaxSignatureClassifications"/>.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <see cref="PdfReaderLimits.MaxSignatureClassifications"/> refuses the value.
    /// </exception>
    public PdfReaderLimitsBuilder CapSignatureClassifications(int limit)
    {
        _options = _options with { MaxSignatureClassifications = limit };
        return this;
    }

    /// <summary>Sets <see cref="PdfReaderLimits.MaxPageLabelLength"/>.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <see cref="PdfReaderLimits.MaxPageLabelLength"/> refuses the value.
    /// </exception>
    public PdfReaderLimitsBuilder CapPageLabelLength(int limit)
    {
        _options = _options with { MaxPageLabelLength = limit };
        return this;
    }

    /// <summary>Sets <see cref="PdfReaderLimits.MaxProfileDecodeLength"/>.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <see cref="PdfReaderLimits.MaxProfileDecodeLength"/> refuses the value.
    /// </exception>
    public PdfReaderLimitsBuilder CapProfileDecodeLength(int limit)
    {
        _options = _options with { MaxProfileDecodeLength = limit };
        return this;
    }

    /// <summary>Sets <see cref="PdfReaderLimits.MaxOutlineLength"/>.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <see cref="PdfReaderLimits.MaxOutlineLength"/> refuses the value.
    /// </exception>
    public PdfReaderLimitsBuilder CapOutlineLength(int limit)
    {
        _options = _options with { MaxOutlineLength = limit };
        return this;
    }

    /// <summary>Sets <see cref="PdfReaderLimits.MaxPortfolioLength"/>.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <see cref="PdfReaderLimits.MaxPortfolioLength"/> refuses the value.
    /// </exception>
    public PdfReaderLimitsBuilder CapPortfolioLength(int limit)
    {
        _options = _options with { MaxPortfolioLength = limit };
        return this;
    }

    /// <summary>Sets <see cref="PdfReaderLimits.MaxImagePieces"/>.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <see cref="PdfReaderLimits.MaxImagePieces"/> refuses the value.
    /// </exception>
    public PdfReaderLimitsBuilder CapImagePieces(int limit)
    {
        _options = _options with { MaxImagePieces = limit };
        return this;
    }

    /// <summary>Sets <see cref="PdfReaderLimits.MaxSplitCatalogEntries"/>.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <see cref="PdfReaderLimits.MaxSplitCatalogEntries"/> refuses the value.
    /// </exception>
    public PdfReaderLimitsBuilder CapSplitCatalogEntries(int limit)
    {
        _options = _options with { MaxSplitCatalogEntries = limit };
        return this;
    }

    /// <summary>Sets <see cref="PdfReaderLimits.MaxGeometryCopies"/>.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="PdfReaderLimits.MaxGeometryCopies"/> refuses the value.</exception>
    public PdfReaderLimitsBuilder CapGeometryCopies(int limit)
    {
        _options = _options with { MaxGeometryCopies = limit };
        return this;
    }

    /// <summary>Sets <see cref="PdfReaderLimits.MaxResourceSearchMemory"/>.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <see cref="PdfReaderLimits.MaxResourceSearchMemory"/> refuses the value.
    /// </exception>
    public PdfReaderLimitsBuilder CapResourceSearchMemory(int limit)
    {
        _options = _options with { MaxResourceSearchMemory = limit };
        return this;
    }

    /// <summary>Sets <see cref="PdfReaderLimits.MaxFontLength"/>.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="PdfReaderLimits.MaxFontLength"/> refuses the value.</exception>
    public PdfReaderLimitsBuilder CapFontLength(int limit)
    {
        _options = _options with { MaxFontLength = limit };
        return this;
    }

    /// <summary>Sets <see cref="PdfReaderLimits.MaxCharstringOperations"/>.</summary>
    /// <param name="limit">The limit, above zero.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="PdfReaderLimits.MaxCharstringOperations"/> refuses the value.</exception>
    public PdfReaderLimitsBuilder CapCharstringOperations(int limit)
    {
        _options = _options with { MaxCharstringOperations = limit };
        return this;
    }

    /// <summary>Gives the limits as this builder holds them; a later call on the builder changes nothing in them.</summary>
    /// <returns>The immutable record.</returns>
    public PdfReaderLimits Build() => _options;

    /// <summary>Gives what <paramref name="configure"/> makes of <paramref name="options"/>.</summary>
    internal static PdfReaderLimits Apply(PdfReaderLimits options, Action<PdfReaderLimitsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = new PdfReaderLimitsBuilder(options);
        configure(builder);
        return builder.Build();
    }
}
