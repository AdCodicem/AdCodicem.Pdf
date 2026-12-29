using System.Runtime.CompilerServices;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Builds a <see cref="PdfStampOptions"/> a call at a time, from its defaults (<see cref="PdfStampOptions.CreateBuilder"/>) or from an
/// instance (<see cref="PdfStampOptions.ToBuilder"/>).
/// </summary>
/// <remarks>A builder is not safe to share between threads; what <see cref="Build"/> gives is.</remarks>
public sealed class PdfStampOptionsBuilder
{
    private PdfStampOptions _options;

    internal PdfStampOptionsBuilder(PdfStampOptions options) => _options = options;

    /// <summary>Sets <see cref="PdfStampOptions.Conformance"/> to <see cref="PdfConformancePolicy.RefuseConformanceLoss"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfStampOptionsBuilder RefuseConformanceLoss()
    {
        _options = _options with { Conformance = PdfConformancePolicy.RefuseConformanceLoss };
        return this;
    }

    /// <summary>Sets <see cref="PdfStampOptions.Conformance"/> to <see cref="PdfConformancePolicy.RemoveBrokenClaims"/>.</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfStampOptionsBuilder RemoveBrokenClaims()
    {
        _options = _options with { Conformance = PdfConformancePolicy.RemoveBrokenClaims };
        return this;
    }

    /// <summary>Has a mark take the place of the one a page has under its identifier, the default (<see cref="PdfStampOptions.ReplacesMarks"/>).</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfStampOptionsBuilder ReplaceMarks()
    {
        _options = _options with { ReplacesMarks = true };
        return this;
    }

    /// <summary>Refuses a mark where a page has one under its identifier (<see cref="PdfStampOptions.ReplacesMarks"/>).</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfStampOptionsBuilder RefuseReplacement()
    {
        _options = _options with { ReplacesMarks = false };
        return this;
    }

    /// <summary>Gives the options as this builder holds them; a later call on the builder changes nothing in them.</summary>
    /// <returns>The immutable record.</returns>
    public PdfStampOptions Build() => _options;

    /// <summary>Gives what <paramref name="configure"/> makes of <paramref name="options"/>.</summary>
    /// <param name="options">The options it starts from.</param>
    /// <param name="configure">Sets the options.</param>
    /// <param name="name">What the caller names <paramref name="configure"/>, for its refusal.</param>
    internal static PdfStampOptions Apply(PdfStampOptions options, Action<PdfStampOptionsBuilder> configure, [CallerArgumentExpression(nameof(configure))] string? name = null)
    {
        ArgumentNullException.ThrowIfNull(configure, name);
        var builder = new PdfStampOptionsBuilder(options);
        configure(builder);
        return builder.Build();
    }
}
