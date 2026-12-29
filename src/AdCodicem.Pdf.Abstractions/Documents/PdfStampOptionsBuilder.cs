using System.Runtime.CompilerServices;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Builds a <see cref="PdfStampOptions"/> a call at a time, from its defaults (<see cref="PdfStampOptions.CreateBuilder"/>) or from an
/// instance (<see cref="PdfStampOptions.ToBuilder"/>).
/// </summary>
/// <remarks>A builder is not safe to share between threads; what <see cref="Build"/> gives is.</remarks>
public sealed class PdfStampOptionsBuilder
{
    private readonly PdfStampOptions _options;

    internal PdfStampOptionsBuilder(PdfStampOptions options) => _options = options;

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
