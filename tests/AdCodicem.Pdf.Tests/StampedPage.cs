using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>A page a save added marks to, read back: what we put before its content and after it, and what is between.</summary>
/// <param name="Prefix">Our first stream, decoded; empty where the page had no content.</param>
/// <param name="Between">The values of its <c>/Contents</c> between ours, as they are.</param>
/// <param name="Suffix">Our last stream, decoded.</param>
/// <param name="Resources">Its own resource dictionary.</param>
internal sealed record StampedPage(string Prefix, IReadOnlyList<PdfObject> Between, string Suffix, PdfDictionary Resources)
{
    /// <summary>What the prefix is where the content leaves nothing open and no mark is under it.</summary>
    public const string PlainPrefix = "q\n";

    /// <summary>Reads page <paramref name="index"/>.</summary>
    public static StampedPage Of(PdfDocument document, int index = 0)
    {
        var page = document.Pages[(PdfPageIndex)index].Dictionary;
        var contents = page.GetRaw(PdfName.Contents).Should().BeOfType<PdfArray>().Subject;
        var resources = page.GetRaw(PdfName.Resources).Should().BeAssignableTo<PdfDictionary>("a page marked has resources of its own").Subject;
        var suffix = TextOf(contents[^1]);

        return contents.Count == 1
            ? new StampedPage("", [], suffix, resources)
            : new StampedPage(TextOf(contents[0]), [.. contents.Skip(1).Take(contents.Count - 2)], suffix, resources);
    }

    /// <summary>Gives the operators of a content stream, in order, one of ours reading back whole.</summary>
    public static string OperatorsOf(string content)
    {
        var operators = new List<string>();
        var diagnostics = new PdfDiagnostics();
        using var reader = new PdfContentReader(Encoding.Latin1.GetBytes(content), diagnostics);

        while (reader.Read())
        {
            operators.Add(Encoding.Latin1.GetString(reader.Operator));
        }

        diagnostics.Should().BeEmpty();
        return string.Join(' ', operators);
    }

    private static string TextOf(PdfObject stream) =>
        Encoding.Latin1.GetString(stream.Should().BeOfType<PdfReference>().Subject.Resolve().Should().BeOfType<PdfStream>().Subject.Decode().Span);
}
