using System.Globalization;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Html.Tests;

/// <summary>A report as long as it is asked to be, made of the sections of <c>report-fr.html</c>: each part has them all, under names and a number of its own, and starts a page.</summary>
internal sealed class LongReport
{
    private readonly string _part;

    private LongReport(string head, string part) => (Head, _part) = (head, part);

    /// <summary>Gets what each part has the styles of.</summary>
    public string Head { get; }

    /// <summary>Reads the report it is made of.</summary>
    public static LongReport Read()
    {
        var html = File.ReadAllText(Path.Combine(Corpus.Root, "sources", "report-fr.html"));

        return new LongReport(Between("<head>", "</head>"), Between("</nav>", "</body>"));

        string Between(string start, string end)
        {
            var from = html.IndexOf(start, StringComparison.Ordinal) + start.Length;
            return html[from..html.IndexOf(end, from, StringComparison.Ordinal)];
        }
    }

    /// <summary>Gives the parts, each made when it is asked for.</summary>
    /// <param name="count">How many they are.</param>
    public IEnumerable<string> Parts(int count) => Enumerable.Range(1, count).Select(number => string.Create(
        CultureInfo.InvariantCulture,
        $"<h1 class=pagebreak>Audit n° {number}</h1>{_part.Replace("id=\"", $"id=\"p{number}-", StringComparison.Ordinal)}"));

    /// <summary>Gives it as one text.</summary>
    /// <param name="count">How many parts it has.</param>
    public string Whole(int count) => $"<!doctype html><html lang=fr><head>{Head}</head><body>{string.Concat(Parts(count))}</body></html>";
}
