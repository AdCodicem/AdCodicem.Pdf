namespace AdCodicem.Pdf.Html.Tests.Css;

/// <summary>Names that are almost one of a table, which a table read by its lengths and its letters must tell from it.</summary>
internal static class Misspelled
{
    /// <summary>Gives a name with each of its characters replaced in turn, by one that comes before most and by one that comes after, and with one more.</summary>
    /// <param name="name">The name.</param>
    /// <param name="names">The table's, one of which a name misspelled may be.</param>
    internal static IEnumerable<string> Of(string name, string[] names) =>
        "-_q".SelectMany(letter => Enumerable.Range(0, name.Length).Select(index => $"{name[..index]}{letter}{name[(index + 1)..]}").Append(name + letter)).Except(names);
}
