using AngleSharp.Dom;

namespace AdCodicem.Pdf.Html.Parsing;

/// <summary>Lets go of the elements of a document that are on the pages written: each holds the one it is in, and so all that is in that one, for as long as a box of one of them is kept.</summary>
/// <remarks>What is taken out goes on for whoever holds it: its attributes, and the document it was read from, are as they were.</remarks>
internal static class ReadElements
{
    /// <summary>How many nodes the one they are in has at most for those read to be taken out: each has all those after it moved, a tenth of a second for so many.</summary>
    internal const int MostBeside = 1 << 14;

    /// <summary>How many of the elements around are looked at: those farther have nothing to take out but where many start there at once, and a document may nest as many as it likes.</summary>
    internal const int MostAround = 256;

    /// <summary>Takes out of the document what is before an element.</summary>
    /// <param name="element">The element, which stays where it is, with all it is in.</param>
    internal static void LetGoBefore(IElement element)
    {
        INode inside = element;

        for (var level = 0; level < MostAround && inside.Parent is { } around; level++)
        {
            while (around.FirstChild is { } first && first != inside && around.ChildNodes.Length <= MostBeside)
            {
                around.RemoveChild(first);
            }

            inside = around;
        }
    }
}
