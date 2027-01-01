using AdCodicem.Pdf.Diagnostics;

namespace AdCodicem.Pdf.Html.Rendering;

/// <summary>Says that a limit was reached: by a finding, or by an exception where the caller asked for one.</summary>
/// <param name="options">The limits, and which of the two.</param>
/// <param name="findings">Where findings go.</param>
internal sealed class LimitGuard(PdfRenderOptions options, RenderFindings findings)
{
    /// <summary>Gets the limits.</summary>
    public PdfRenderLimits Limits => options.Limits;

    /// <summary>Reports a limit reached.</summary>
    /// <param name="code">The limit's code.</param>
    /// <param name="name">The property of <see cref="PdfRenderLimits"/> that sets it.</param>
    /// <param name="limit">Its value.</param>
    /// <param name="reached">What reached it, and what becomes of the rest, in a sentence that the name of the property follows.</param>
    /// <param name="location">Where; null where it relates to no place.</param>
    /// <exception cref="PdfLimitExceededException">The options ask for an exception (<see cref="PdfRenderOptions.ThrowOnLimit"/>).</exception>
    public void Report(PdfDiagnosticCode code, string name, int limit, string reached, HtmlLocation? location)
    {
        var message = $"{reached} {nameof(PdfRenderLimits)}.{name} sets the limit.";

        if (options.ThrowOnLimit)
        {
            throw new PdfLimitExceededException(code, name, limit, location is null ? message : $"{location}: {message}");
        }

        findings.Record(PdfDiagnosticSeverity.Warning, code, message, location);
    }
}
