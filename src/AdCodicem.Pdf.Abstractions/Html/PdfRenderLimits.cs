namespace AdCodicem.Pdf.Html;

/// <summary>
/// The engine's guards: bounds on what a document may make it do, set against hostile input, which a sound document can nonetheless exceed. Immutable, and
/// safe to share.
/// </summary>
/// <remarks>
/// Every guard is active by default. Reaching one keeps what fits within it and is reported as a warning under a <c>limit.*</c> code of
/// <see cref="Diagnostics.PdfDiagnosticCode"/>, whose message names the property that lifts it; with <see cref="PdfRenderOptions.ThrowOnLimit"/> it throws
/// <see cref="Diagnostics.PdfLimitExceededException"/> instead.
/// </remarks>
public sealed record PdfRenderLimits
{
    /// <summary>Gets the guards in force when none are given.</summary>
    public static PdfRenderLimits Default { get; } = new();

    /// <summary>Gets every guard at the most the engine can count. For documents the application trusts.</summary>
    public static PdfRenderLimits Unbounded { get; } = new() { MaxPages = int.MaxValue };

    /// <summary>
    /// Gets how many pages a document may have; 100,000 by default. What comes after the last is left out, and
    /// <see cref="Diagnostics.PdfDiagnosticCode.LimitPages"/> reported.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxPages
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, nameof(MaxPages));
            field = value;
        }
    } = 100_000;

    /// <summary>Gives a builder that starts from <see cref="Default"/>.</summary>
    /// <returns>The builder.</returns>
    public static PdfRenderLimitsBuilder CreateBuilder() => new(Default);

    /// <summary>Gives a builder that starts from these limits, which stay as they are.</summary>
    /// <returns>The builder.</returns>
    public PdfRenderLimitsBuilder ToBuilder() => new(this);
}
