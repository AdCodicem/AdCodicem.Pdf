using System.Text;

namespace AdCodicem.Pdf.Html.Tests.Text.Lines;

/// <summary>Reads what Chromium was asked, as the scripts of <c>tests/corpus/build</c> wrote it: a <c>-- </c> and what was asked, then its answer on the lines after.</summary>
internal static class ChromiumLines
{
    internal static List<(string Asked, List<string> Answer)> Read(string name, string? part = null)
    {
        using var reader = new StreamReader(typeof(ChromiumLines).Assembly.GetManifestResourceStream("AdCodicem.Pdf.Html.Tests.Fixtures." + name)!, Encoding.UTF8);
        var answers = new List<(string, List<string>)>();
        var isOf = part is null;

        while (reader.ReadLine() is { } line)
        {
            if (line.StartsWith("== ", StringComparison.Ordinal))
            {
                isOf = line[3..] == part;
            }
            else if (isOf && line.StartsWith("-- ", StringComparison.Ordinal))
            {
                answers.Add((line[3..], []));
            }
            else if (isOf && !line.StartsWith("# Chromium ", StringComparison.Ordinal))
            {
                answers[^1].Item2.Add(line);
            }
        }

        return answers;
    }
}
