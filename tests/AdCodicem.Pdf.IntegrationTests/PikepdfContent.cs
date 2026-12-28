namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>What pikepdf reads a page's content as (<see cref="PikepdfReferee.ContentAsync"/>).</summary>
/// <param name="Refused">Why pikepdf's parser cannot read it, or null where it can.</param>
/// <param name="Operations">How many operations it holds.</param>
/// <param name="Digest">The digest of the operations, as <see cref="ContentLines.Digest"/> gives it.</param>
/// <param name="Balance">
/// What a walk of them leaves open: the <c>Q</c> nothing answers, the <c>q</c> open, 1 where it ends in a text object, the <c>EMC</c>
/// nothing answers, the marked contents open, and 1 where a <c>cm</c> outside every <c>q</c> transforms what follows.
/// </param>
public sealed record PikepdfContent(string? Refused, int Operations, string? Digest, IReadOnlyList<int> Balance);
