namespace AdCodicem.Pdf.Barcodes;

/// <summary>Why a text is no GS1 data, and where: its first fault.</summary>
public sealed record Gs1Fault
{
    internal Gs1Fault(int textIndex, int position, string message)
    {
        TextIndex = textIndex;
        Position = position;
        Message = message;
    }

    /// <summary>Gets which text is wrong, from 0, where several were given (<see cref="Gs1Data.ParseLabel"/>); 0 where there was one.</summary>
    public int TextIndex { get; }

    /// <summary>
    /// Gets the place in the text, from 0, of what is wrong: a character, the start of a part of a value, or the start of an AI that does not go with
    /// the others; the text's length where something is missing at its end.
    /// </summary>
    public int Position { get; }

    /// <summary>Gets what is wrong, as a sentence that names the Application Identifier where there is one.</summary>
    public string Message { get; }
}
