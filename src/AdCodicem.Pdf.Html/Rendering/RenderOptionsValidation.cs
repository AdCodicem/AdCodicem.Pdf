using Microsoft.Extensions.Options;

namespace AdCodicem.Pdf.Html.Rendering;

/// <summary>Says of the options of a renderer what each of them alone does not: whether they go together.</summary>
internal sealed class RenderOptionsValidation : IValidateOptions<PdfRenderOptions>
{
    /// <summary>Says what is wrong with options.</summary>
    /// <param name="options">The options.</param>
    /// <returns>The fault, in English; null where there is none.</returns>
    public static string? FaultOf(PdfRenderOptions options)
    {
        var (size, margins) = (options.PageSize, options.Margins);
        return size.Width > margins.Left + margins.Right && size.Height > margins.Top + margins.Bottom
            ? null
            : $"The margins leave no room on a page of {size} points.";
    }

    /// <inheritdoc/>
    public ValidateOptionsResult Validate(string? name, PdfRenderOptions options) =>
        FaultOf(options) is { } fault ? ValidateOptionsResult.Fail(fault) : ValidateOptionsResult.Success;
}
