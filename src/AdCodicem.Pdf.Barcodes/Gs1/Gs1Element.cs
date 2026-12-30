namespace AdCodicem.Pdf.Barcodes;

/// <summary>A value and its Application Identifier, read from a text.</summary>
/// <param name="Identifier">What the dictionary says of the AI.</param>
/// <param name="Code">Its digits.</param>
/// <param name="Value">The value.</param>
/// <param name="TextIndex">Which of the texts read together it is in.</param>
/// <param name="Position">Where the AI is in the text, its parenthesis included.</param>
internal readonly record struct Gs1Element(Gs1Identifier Identifier, string Code, string Value, int TextIndex, int Position)
{
    /// <summary>Gets what the AI is called in a message: its title, then its digits.</summary>
    public string Name => Gs1Identifier.Name(Identifier.Title, Code);

    /// <summary>Gets the place of the element among all those read together, to compare.</summary>
    public (int TextIndex, int Position) Place => (TextIndex, Position);
}
