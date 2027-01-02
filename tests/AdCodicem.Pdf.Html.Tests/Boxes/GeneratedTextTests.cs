using System.Text;
using AdCodicem.Pdf.Html.Boxes;
using AdCodicem.Pdf.Html.Tests.Layout;

namespace AdCodicem.Pdf.Html.Tests.Boxes;

/// <summary>Holds the text of documents, what their stylesheets add included, to that of the page each is compared with in web-platform-tests.</summary>
/// <remarks>
/// White space is left aside: a reference has it where its author wrote it. Not in the repository, for lack of what they ask for: <c>reversed</c> lists, whose
/// numbers need those after them; the longhand styles of Japanese, Korean and Chinese past 9999, which the specification leaves to the engine; the symbols of
/// disclosures in text that goes up or from the right; <c>quotes: match-parent</c>; descriptors that depend on a font. And one is for what Chromium and Firefox
/// do otherwise: a counter that would go past the highest number stays at it, as the specification says, and not at what it was.
/// </remarks>
public class GeneratedTextTests
{
    [Fact]
    public void Documents_say_what_their_references_do()
    {
        var pairs = WebPlatformTests.Pairs().ToList();

        pairs.Should().HaveCountGreaterThan(300);
        pairs.Select(pair => $"{pair.Name}: {TextOf(pair.Html)}").Should().Equal(pairs.Select(pair => $"{pair.Name}: {TextOf(pair.Reference)}"));

        static string TextOf(string html) => GeneratedTextTests.TextOf(new LayoutBench().Build(LayoutBench.Parse(html))!);
    }

    /// <summary>Gives the text of boxes, without its white space.</summary>
    internal static string TextOf(Box root)
    {
        var text = new StringBuilder();
        Gather(root);

        return string.Concat(text.ToString().Where(letter => !char.IsWhiteSpace(letter) && letter != '\u200B'));

        void Gather(Box box)
        {
            if (box is not BlockBox block)
            {
                return;
            }

            if (block.Marker is { } marker)
            {
                Gather(marker);
            }

            switch (block.Content)
            {
                case InlineContent content:
                    foreach (var item in content.Items)
                    {
                        switch (item)
                        {
                            case InlineText part:
                                text.Append(content.Text, part.Start, part.Length);
                                break;
                            case InlineAtomic atomic:
                                Gather(atomic.Box);
                                break;
                            case InlineAside aside:
                                Gather(aside.Box);
                                break;
                        }
                    }

                    break;

                case BlockChildren children:
                    foreach (var child in children)
                    {
                        Gather(child);
                    }

                    break;

                case null:
                    break;
            }
        }
    }
}
