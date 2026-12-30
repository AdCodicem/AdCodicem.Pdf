namespace AdCodicem.Pdf.Barcodes;

/// <summary>
/// The information of the payment part or of the receipt (3.5.4, 3.6.2), broken into lines at a size: what is to be paid to whom, under which reference, and by
/// whom.
/// </summary>
/// <param name="Blocks">The headings, each with its lines.</param>
/// <param name="HeadingSize">The size of a heading.</param>
/// <param name="ValueSize">The size of a value.</param>
/// <param name="Gap">What is left between two blocks, in points.</param>
internal sealed record SwissQrSlipSection(IReadOnlyList<SwissQrSlipSection.Block> Blocks, double HeadingSize, double ValueSize, double Gap)
{
    /// <summary>The part of a line that is left between two blocks at least where another try could leave more.</summary>
    private const double RoomyGap = 0.8;

    /// <summary>The distance between two lines, in points.</summary>
    public double LineHeight => LineHeightOf(ValueSize);

    /// <summary>Gives the first of several tries whose blocks stand apart, or, of the last ones, the first that is no higher than its room.</summary>
    /// <param name="fonts">The faces it is written in.</param>
    /// <param name="area">The room.</param>
    /// <param name="tries">The tries, those the guidelines prefer first.</param>
    /// <param name="roomy">How many tries, from the first, are passed over for want of space between their blocks.</param>
    /// <param name="name">What the caller names the bill, for its refusal.</param>
    /// <exception cref="ArgumentException">None fits.</exception>
    public static SwissQrSlipSection Fit(SwissQrSlipFonts fonts, SwissQrSlipArea area, IReadOnlyList<Try> tries, int roomy, string name)
    {
        for (var index = 0; index < tries.Count; index++)
        {
            var (headingSize, valueSize, contents) = tries[index];
            Block[] blocks =
            [
                .. contents.Select(content => content switch
                {
                    Lines lines => lines with { Values = [.. lines.Values.SelectMany(line => fonts.Break(line, valueSize, area.Width))] },
                    Blank => content,
                }),
            ];
            var line = LineHeightOf(valueSize);
            var room = area.Height;

            foreach (var block in blocks)
            {
                room -= line + block switch
                {
                    Lines lines => lines.Values.Count * line,
                    Blank => area.BlankHeight,
                };
            }

            var gap = room / (blocks.Length - 1 + (area.EndsWithGap ? 1 : 0));

            if (gap >= (index < roomy ? RoomyGap * line : 0))
            {
                return new(blocks, headingSize, valueSize, double.Min(gap, line));
            }
        }

        throw new ArgumentException("The names, the addresses and the texts of the bill do not fit in its slip in the font registered, at the smallest size the guidelines permit (3.4).", name);
    }

    private static double LineHeightOf(double size) => size + 1;

    /// <summary>A heading, and what is under it.</summary>
    public closed record Block(string Heading);

    /// <summary>Lines of text under a heading.</summary>
    public sealed record Lines(string Heading, IReadOnlyList<string> Values) : Block(Heading);

    /// <summary>A box to fill in by hand under a heading.</summary>
    public sealed record Blank(string Heading) : Block(Heading);

    /// <summary>What a try writes, and at what sizes.</summary>
    public readonly record struct Try(double HeadingSize, double ValueSize, IReadOnlyList<Block> Contents);
}
