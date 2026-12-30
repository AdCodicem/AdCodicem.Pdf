namespace AdCodicem.Pdf.Barcodes;

/// <summary>What is wrong with a value, or a part of one.</summary>
/// <param name="Place">The place of the character that is wrong, from the start of what was checked.</param>
/// <param name="Message">What is wrong, as the end of a sentence that names the value.</param>
internal readonly record struct Gs1Flaw(int Place, string Message);

/// <summary>Checks a part of a value, whose characters and whose length its component already allows; null where nothing is wrong.</summary>
/// <param name="part">The part, of one character at least.</param>
internal delegate Gs1Flaw? Gs1Linter(ReadOnlySpan<char> part);
