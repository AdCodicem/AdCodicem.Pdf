using System.Globalization;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Whose pages an operation takes, as a refusal says it: by what the caller gave, in words that need no index, the tool's user
/// counting from 1 and never having named a part.
/// </summary>
internal closed record PagesTaken
{
    /// <summary>Gets the pages of the only document the operation reads.</summary>
    public static PagesTaken OfTheDocument { get; } = new Only();

    /// <summary>Gets the pages inserted into a document, which come from another.</summary>
    public static PagesTaken ToInsert { get; } = new Inserted();

    /// <summary>Gives the pages of part <paramref name="index"/>, counted from 0, of an assembly; of the document where it is the only one.</summary>
    public static PagesTaken OfPart(int index, bool several) => several ? new Given(index) : OfTheDocument;

    /// <summary>Says whose they are: <c>the pages of the 2nd document given</c>.</summary>
    public string Describe() => this switch
    {
        Only => "the pages of the document",
        Inserted => "the pages to insert",
        Given given => $"the pages of the {Ordinal(given.Index + 1)} document given",
    };

    private static string Ordinal(int number)
    {
        var suffix = (number % 100) is >= 11 and <= 13 ? "th" : (number % 10) switch
        {
            1 => "st",
            2 => "nd",
            3 => "rd",
            _ => "th",
        };
        return string.Create(CultureInfo.InvariantCulture, $"{number}{suffix}");
    }

    /// <summary>The pages of the only document.</summary>
    internal sealed record Only : PagesTaken;

    /// <summary>The pages inserted.</summary>
    internal sealed record Inserted : PagesTaken;

    /// <summary>The pages of one of the documents given.</summary>
    /// <param name="Index">Its place among them, from 0.</param>
    internal sealed record Given(int Index) : PagesTaken;
}
