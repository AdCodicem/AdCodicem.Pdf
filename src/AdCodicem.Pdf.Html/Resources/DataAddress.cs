namespace AdCodicem.Pdf.Html.Resources;

/// <summary>A <c>data:</c> address, which holds its resource: a case of <see cref="ResourceAddress"/>.</summary>
/// <param name="Text">The address.</param>
internal sealed record DataAddress(string Text) : ResourceAddress(Text);
