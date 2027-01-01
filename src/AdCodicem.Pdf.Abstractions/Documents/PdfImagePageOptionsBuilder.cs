using System.Runtime.CompilerServices;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Builds a <see cref="PdfImagePageOptions"/> a call at a time, from its defaults
/// (<see cref="PdfImagePageOptions.CreateBuilder"/>) or from an instance (<see cref="PdfImagePageOptions.ToBuilder"/>).
/// </summary>
/// <remarks>
/// A value the record refuses is refused by the call that gives it, with the record's own exception. A builder is not safe
/// to share between threads; what <see cref="Build"/> gives is.
/// </remarks>
public sealed class PdfImagePageOptionsBuilder
{
    private PdfImagePageOptions _options;

    internal PdfImagePageOptionsBuilder(PdfImagePageOptions options) => _options = options;

    /// <summary>Sets <see cref="PdfImagePageOptions.PageSize"/> to <see cref="PdfImagePageSize.TrueSizeUpToA4"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfImagePageOptionsBuilder LimitToA4()
    {
        _options = _options with { PageSize = PdfImagePageSize.TrueSizeUpToA4 };
        return this;
    }

    /// <summary>Sets <see cref="PdfImagePageOptions.PageSize"/> to <see cref="PdfImagePageSize.TrueSize"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfImagePageOptionsBuilder KeepTrueSize()
    {
        _options = _options with { PageSize = PdfImagePageSize.TrueSize };
        return this;
    }

    /// <summary>Sets <see cref="PdfImagePageOptions.PageSize"/> to a box the image fits in (<see cref="PdfImagePageSize.Fit"/>).</summary>
    /// <param name="box">The page's size, such as <see cref="PdfRectangle.A4"/>.</param>
    /// <param name="margin">The margin kept on each side, in points.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentException"><see cref="PdfImagePageSize.Fit"/> refuses the box.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><see cref="PdfImagePageSize.Fit"/> refuses the margin.</exception>
    public PdfImagePageOptionsBuilder FitTo(PdfRectangle box, double margin = 0)
    {
        _options = _options with { PageSize = PdfImagePageSize.Fit(box, margin) };
        return this;
    }

    /// <summary>Sets <see cref="PdfImagePageOptions.Orientation"/> to <see cref="PdfImageOrientation.Exif"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfImagePageOptionsBuilder FollowExif()
    {
        _options = _options with { Orientation = PdfImageOrientation.Exif };
        return this;
    }

    /// <summary>Sets <see cref="PdfImagePageOptions.Orientation"/> to <see cref="PdfImageOrientation.AsStored"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfImagePageOptionsBuilder IgnoreExif()
    {
        _options = _options with { Orientation = PdfImageOrientation.AsStored };
        return this;
    }

    /// <summary>Sets <see cref="PdfImagePageOptions.FallbackResolution"/>: a file that states a resolution keeps its own.</summary>
    /// <param name="resolution">The resolution, from 10 to 20,000 points per inch, <c>(PdfResolution)300</c>.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <see cref="PdfImagePageOptions.FallbackResolution"/> refuses the value.
    /// </exception>
    public PdfImagePageOptionsBuilder AssumeResolution(PdfResolution resolution)
    {
        _options = _options with { FallbackResolution = resolution };
        return this;
    }

    /// <summary>Sets <see cref="PdfImagePageOptions.AllowLosslessRewrites"/> to true.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfImagePageOptionsBuilder AllowLosslessRewrites()
    {
        _options = _options with { AllowLosslessRewrites = true };
        return this;
    }

    /// <summary>Sets <see cref="PdfImagePageOptions.AllowLosslessRewrites"/> to false.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfImagePageOptionsBuilder RefuseRewrites()
    {
        _options = _options with { AllowLosslessRewrites = false };
        return this;
    }

    /// <summary>Sets <see cref="PdfImagePageOptions.Metadata"/> to <see cref="PdfImageMetadataPolicy.Keep"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfImagePageOptionsBuilder KeepMetadata()
    {
        _options = _options with { Metadata = PdfImageMetadataPolicy.Keep };
        return this;
    }

    /// <summary>Sets <see cref="PdfImagePageOptions.Metadata"/> to <see cref="PdfImageMetadataPolicy.Strip"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfImagePageOptionsBuilder StripMetadata()
    {
        _options = _options with { Metadata = PdfImageMetadataPolicy.Strip };
        return this;
    }

    /// <summary>Gives the options as this builder holds them; a later call on the builder changes nothing in them.</summary>
    /// <returns>The immutable record.</returns>
    public PdfImagePageOptions Build() => _options;

    /// <summary>Gives what <paramref name="configure"/> makes of <paramref name="options"/>.</summary>
    /// <param name="options">The options it starts from.</param>
    /// <param name="configure">Sets the options.</param>
    /// <param name="name">What the caller names <paramref name="configure"/>, for its refusal.</param>
    internal static PdfImagePageOptions Apply(
        PdfImagePageOptions options, Action<PdfImagePageOptionsBuilder> configure, [CallerArgumentExpression(nameof(configure))] string? name = null)
    {
        ArgumentNullException.ThrowIfNull(configure, name);
        var builder = new PdfImagePageOptionsBuilder(options);
        configure(builder);
        return builder.Build();
    }
}
