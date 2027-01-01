namespace AdCodicem.Pdf.Html.Style;

/// <summary>A declaration, as the cascade takes it: shorthands are already shared out.</summary>
/// <param name="IsImportant">Whether it is <c>!important</c>.</param>
internal closed record StyleDeclaration(bool IsImportant);

/// <summary>A declaration of a longhand, or of a property that stands for one.</summary>
/// <param name="Property">The property.</param>
/// <param name="Value">Its value.</param>
/// <param name="IsImportant">Whether it is <c>!important</c>.</param>
internal sealed record PropertyDeclaration(PropertyId Property, DeclaredValue Value, bool IsImportant) : StyleDeclaration(IsImportant);

/// <summary>A declaration of <c>all</c>: every property but <c>direction</c>, <c>unicode-bidi</c> and the custom ones (CSS Cascade 5, section 3.2).</summary>
/// <param name="Value">A keyword every property takes, or what variables make one.</param>
/// <param name="IsImportant">Whether it is <c>!important</c>.</param>
internal sealed record AllDeclaration(DeclaredValue Value, bool IsImportant) : StyleDeclaration(IsImportant);

/// <summary>A declaration of a custom property.</summary>
/// <param name="Name">Its name, hyphens included.</param>
/// <param name="Value">Its value.</param>
/// <param name="Place">Where it is.</param>
/// <param name="IsImportant">Whether it is <c>!important</c>.</param>
internal sealed record CustomDeclaration(CustomPropertyName Name, CustomValue Value, CssPlace Place, bool IsImportant) : StyleDeclaration(IsImportant);

/// <summary>What a declaration gives a custom property: a text, or a keyword every property takes.</summary>
internal union CustomValue(TokenTemplate, WideValue);
