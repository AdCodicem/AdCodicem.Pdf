namespace AdCodicem.Pdf.Html.Text;

/// <summary>A way to draw <c>font-variant-caps</c>, for a face that has it.</summary>
/// <param name="Features">The features it takes, with the others of the style.</param>
/// <param name="ChangesLowercase">Whether a face that has it draws lowercase letters otherwise.</param>
/// <param name="ChangesUppercase">Whether it does capitals.</param>
/// <param name="Otherwise">The way to take with a face that lacks this one; null where capitals drawn smaller imitate it.</param>
internal sealed record CapitalForm(FontFeatures Features, bool ChangesLowercase, bool ChangesUppercase, CapitalForm? Otherwise = null);
