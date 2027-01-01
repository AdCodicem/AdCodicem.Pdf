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
    public static PdfRenderLimits Unbounded { get; } = new()
    {
        MaxDocumentLength = int.MaxValue,
        MaxNodes = int.MaxValue,
        MaxBoxDepth = int.MaxValue,
        MaxPages = int.MaxValue,
    };

    /// <summary>
    /// Gets how long a document may be, or each of its sections where it is given in sections: in characters for a text, in bytes for a file or a stream;
    /// 32 Mi (33,554,432) by default. What comes after is not read, and <see cref="Diagnostics.PdfDiagnosticCode.LimitDocumentLength"/> reported.
    /// </summary>
    /// <remarks>A document is held whole while it is laid out, and weighs many times its text then.</remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxDocumentLength
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, nameof(MaxDocumentLength));
            field = value;
        }
    } = 32 * 1024 * 1024;

    /// <summary>
    /// Gets how many elements and attributes a document may have, or each of its sections where it is given in sections; 1,000,000 by default. What comes
    /// after is not read, and <see cref="Diagnostics.PdfDiagnosticCode.LimitNodes"/> reported.
    /// </summary>
    /// <remarks>
    /// Those HTML adds count too: where <c>&lt;b&gt;</c> is not closed, each paragraph after it has one of its own. So a short document can ask for millions.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxNodes
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, nameof(MaxNodes));
            field = value;
        }
    } = 1_000_000;

    /// <summary>
    /// Gets how deep the elements of a document may be nested, its <c>html</c> element being the first; 512 by default. Those deeper are laid out side by side
    /// under the last allowed, and <see cref="Diagnostics.PdfDiagnosticCode.LimitBoxDepth"/> reported.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or less.</exception>
    public int MaxBoxDepth
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, nameof(MaxBoxDepth));
            field = value;
        }
    } = 512;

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
