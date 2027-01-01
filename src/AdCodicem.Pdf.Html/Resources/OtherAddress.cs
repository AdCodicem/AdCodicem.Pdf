namespace AdCodicem.Pdf.Html.Resources;

/// <summary>An absolute address of another scheme, which only a resolver of the application's own answers for: a case of <see cref="ResourceAddress"/>.</summary>
/// <param name="Uri">The address.</param>
internal sealed record OtherAddress(Uri Uri) : ResourceAddress(Uri.AbsoluteUri);
