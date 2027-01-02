using System.Globalization;
using AdCodicem.Pdf.Html.Layout;

namespace AdCodicem.Pdf.Html.Tests.Layout;

/// <summary>Documents with tables, one a line of <c>chromium-tables.txt</c>, and where Chromium has each element of theirs: some written for it, and some drawn at random.</summary>
internal static class MeasuredTables
{
    private static readonly string[] s_leftOut = ["thead", "tbody", "tfoot", "tr", "colgroup", "col", "br"];

    /// <summary>Gives each body, and the boxes in it, in the order of the document.</summary>
    internal static IEnumerable<(string Body, List<Place> Places)> Read()
    {
        using var stream = typeof(MeasuredTables).Assembly.GetManifestResourceStream("AdCodicem.Pdf.Html.Tests.Fixtures.chromium-tables.txt")!;
        using var lines = new StreamReader(stream);

        while (lines.ReadLine() is { } line)
        {
            var parts = line.Split('\t');

            yield return (parts[0], [.. parts[1].Split(", ").Select(Place.Parse)]);
        }
    }

    /// <summary>Gives where the engine has the elements that are compared.</summary>
    internal static List<Place> PlacesIn(string html, IInlineLayout lines) =>
        [.. new LayoutBench().PlacesIn(html, lines).Select(static place => new Place(place.Name, [place.Left, place.Top, place.Width, place.Height])).Where(IsCompared)];

    internal static bool IsCompared(Place place) => !s_leftOut.Contains(place.Name);

    internal static bool AreSame(IReadOnlyList<Place> ours, IReadOnlyList<Place> theirs) =>
        ours.Count == theirs.Count && ours.Zip(theirs).All(static pair => pair.First.Name == pair.Second.Name && pair.First.Box.Zip(pair.Second.Box).All(static sides => Math.Abs(sides.First - sides.Second) <= 0.5));

    /// <summary>An element, and the left, the top, the width and the height of its border, in CSS pixels.</summary>
    internal sealed record Place(string Name, double[] Box)
    {
        internal static Place Parse(string text)
        {
            var parts = text.Split(' ');

            return new Place(parts[0], [.. parts[1..].Select(static number => double.Parse(number, CultureInfo.InvariantCulture))]);
        }

        public override string ToString() => string.Join(' ', [Name, .. Box.Select(static number => number.ToString("0.##", CultureInfo.InvariantCulture))]);
    }
}
