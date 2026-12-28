using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.TestSupport;

/// <summary>A font program a document of the corpus embeds.</summary>
/// <param name="Name">The document's name and the number of the object the program is.</param>
/// <param name="File">The document.</param>
/// <param name="Bytes">The program, decoded.</param>
public sealed record EmbeddedFont(string Name, string File, byte[] Bytes);

/// <summary>The font programs the documents of the corpus embed (<c>docs/milestones/M08.md</c>, acceptance).</summary>
public static class EmbeddedFonts
{
    /// <summary>Gives the programs the font descriptors of <paramref name="file"/> name under <paramref name="key"/>, each once, in the order of their numbers.</summary>
    /// <param name="file">The document.</param>
    /// <param name="key"><c>FontFile2</c> for TrueType, <c>FontFile3</c> for CFF and OpenType.</param>
    public static IEnumerable<EmbeddedFont> Of(string file, string key)
    {
        using var document = new PdfReader(new PdfReaderOptions { ThrowOnEncrypted = false }).Open(Corpus.PathOf(file));
        var programs = new SortedSet<int>();

        foreach (var number in document.ObjectNumbers)
        {
            if (document.GetObject(number) is PdfDictionary descriptor && descriptor.GetRaw(PdfName.Get(key)) is PdfReference program)
            {
                _ = programs.Add(program.Id.Number);
            }
        }

        foreach (var number in programs)
        {
            if (document.GetObject(number) is PdfStream stream)
            {
                yield return new EmbeddedFont($"{Path.GetFileNameWithoutExtension(file)}-{number}", file, stream.Decode().ToArray());
            }
        }
    }
}
