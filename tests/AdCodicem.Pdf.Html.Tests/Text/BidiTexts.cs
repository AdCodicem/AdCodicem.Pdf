using AdCodicem.Pdf.Html.Text;

namespace AdCodicem.Pdf.Html.Tests.Text;

/// <summary>Reads a text of two directions as a line of it is drawn.</summary>
internal static class BidiTexts
{
    /// <summary>Gives the level of each UTF-16 unit, as the one line the text is has it (L1), and the order they are drawn in.</summary>
    public static (byte Paragraph, byte[] Levels, int[] Order) Read(string text, BidiDirection direction = BidiDirection.LeftToRight)
    {
        var levels = new byte[text.Length];
        BidiLevels.Resolve(text, direction, levels, out var paragraph).Should().Be(text.Length);
        using var line = new BidiLine();
        var order = new List<int>();

        foreach (var run in line.Order(text, levels, paragraph))
        {
            levels.AsSpan(run.Start, run.Length).Fill(run.Level);
            var places = Enumerable.Range(run.Start, run.Length);
            order.AddRange(run.IsRightToLeft ? places.Reverse() : places);
        }

        return (paragraph, levels, [.. order]);
    }

    /// <summary>Reverses what is at each level or above, from the highest to the lowest odd one, as L2 is written.</summary>
    public static int[] Reverse(ReadOnlySpan<byte> levels)
    {
        var order = Enumerable.Range(0, levels.Length).ToArray();
        var depths = levels.ToArray();

        for (var level = depths.Append((byte)0).Max(); level > 0; level--)
        {
            for (var start = 0; start < order.Length; start++)
            {
                var end = start;

                while (end < order.Length && depths[end] >= level)
                {
                    end++;
                }

                order.AsSpan(start..end).Reverse();
                depths.AsSpan(start..end).Reverse();
                start = end;
            }
        }

        return order;
    }
}
