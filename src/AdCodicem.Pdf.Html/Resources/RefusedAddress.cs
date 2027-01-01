namespace AdCodicem.Pdf.Html.Resources;

/// <summary>An address no place is asked for: a case of <see cref="ResourceAddress"/>.</summary>
/// <param name="Text">The address, as it was written.</param>
/// <param name="Reason">The rule it breaks, in a sentence.</param>
internal sealed record RefusedAddress(string Text, string Reason) : ResourceAddress(Text);
