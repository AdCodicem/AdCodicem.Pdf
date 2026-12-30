namespace AdCodicem.Pdf.Barcodes;

/// <summary>What the dictionary says of an Application Identifier, or of several in a row that hold the same.</summary>
/// <param name="First">The digits of the first.</param>
/// <param name="Last">Those of the last, as many; the same where there is one.</param>
/// <param name="Title">What it is called; empty where the dictionary gives no title.</param>
/// <param name="IsPredefined">Whether every reader knows its length, so that no separator follows it.</param>
/// <param name="Components">What its value is made of, in order.</param>
/// <param name="Required">What must be beside it: one of the choices of each list, a choice being AIs joined by a plus sign.</param>
/// <param name="Excluded">The AIs that cannot be with it. Here and above, an <c>n</c> stands for any digit.</param>
internal sealed record Gs1Identifier(string First, string Last, string Title, bool IsPredefined, Gs1Component[] Components, string[][] Required, string[] Excluded)
{
    /// <summary>Gets the least characters its value has.</summary>
    public int Minimum { get; } = Components.Sum(component => component.IsOptional ? 0 : component.Minimum);

    /// <summary>Gets the most characters its value has.</summary>
    public int Maximum { get; } = Components.Sum(component => component.Maximum);

    /// <summary>Names an AI in a message.</summary>
    public static string Name(string title, string code) => title.Length == 0 ? $"({code})" : $"{title} ({code})";
}

/// <summary>A part of a value.</summary>
/// <param name="Characters">What it is made of.</param>
/// <param name="Minimum">The least characters it has.</param>
/// <param name="Maximum">The most.</param>
/// <param name="IsOptional">Whether a value may end before it.</param>
/// <param name="Linters">What else is checked of it.</param>
internal sealed record Gs1Component(Gs1CharacterSet Characters, int Minimum, int Maximum, bool IsOptional, Gs1Linter[] Linters);
