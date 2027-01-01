using System.Text;
using AdCodicem.Pdf.Html.Text;

namespace AdCodicem.Pdf.Html.Tests.Text;

/// <summary>Writes where the lines of a text may end.</summary>
internal static class Breaks
{
    public static LineBreakKind[] Find(string text, LineBreakStyle style = default) => Find(text, [new LineBreakRun(text.Length, style)]);

    public static LineBreakKind[] Find(string text, params ReadOnlySpan<LineBreakRun> runs)
    {
        var breaks = new LineBreakKind[text.Length];
        LineBreaks.Find(text, runs, breaks);
        return breaks;
    }

    /// <summary>Gives a text with a middle dot where a line may end, a hyphen bullet where it then has one, a pilcrow where it ends, but for the end of the text.</summary>
    public static string Show(string text, LineBreakStyle style = default) => Show(text, [new LineBreakRun(text.Length, style)]);

    public static string Show(string text, params ReadOnlySpan<LineBreakRun> runs)
    {
        var breaks = Find(text, runs);
        var shown = new StringBuilder();

        for (var i = 0; i < text.Length; i++)
        {
            shown.Append(text[i]);

            if (i < text.Length - 1)
            {
                shown.Append(breaks[i] switch
                {
                    LineBreakKind.Opportunity => "·",
                    LineBreakKind.Hyphen => "⁃",
                    LineBreakKind.Forced => "¶",
                    _ => string.Empty,
                });
            }
        }

        return shown.ToString();
    }
}
