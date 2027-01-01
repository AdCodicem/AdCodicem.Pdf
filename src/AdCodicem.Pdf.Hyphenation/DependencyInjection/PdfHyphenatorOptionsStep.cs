namespace AdCodicem.Pdf.Hyphenation.DependencyInjection;

/// <summary>A change to the options of the hyphenator registered, applied after those registered before it.</summary>
/// <param name="Apply">Gives the options changed.</param>
internal sealed record PdfHyphenatorOptionsStep(Func<PdfHyphenatorOptions, PdfHyphenatorOptions> Apply);
