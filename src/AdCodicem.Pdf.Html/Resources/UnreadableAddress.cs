namespace AdCodicem.Pdf.Html.Resources;

/// <summary>A text that reads as no address. What it names is refused; a <c>base</c> that has it is as none.</summary>
/// <param name="Text">The text, as it is written.</param>
internal sealed record UnreadableAddress(string Text) : ResourceAddress(Text);
