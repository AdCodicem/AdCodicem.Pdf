using System.Text.RegularExpressions;
using AdCodicem.Pdf.Html.Tests.Layout;

namespace AdCodicem.Pdf.Html.Tests;

/// <summary>The documents of web-platform-tests that are in the repository.</summary>
internal static partial class WebPlatformTests
{
    private static readonly string Suite = Path.Combine(Corpus.Root, "sources", "third-party", "web-platform-tests");

    /// <summary>Gives each document whose reference is there with it, and the reference. One of floats or of positions is compared with what is drawn, not said, there.</summary>
    internal static IEnumerable<(string Name, string Html, string Reference)> Pairs() => All().Where(one => one.Reference is not null && !IsPaged(one.Name) && !IsPlaced(one.Name) && !IsOfTables(one.Name)).Select(one => (one.Name, one.Html, one.Reference!));

    /// <summary>Gives each document that is laid out on pages, or on columns, with the page it is compared with.</summary>
    internal static IEnumerable<(string Name, string Html, string Reference)> Paged() => All().Where(one => one.Reference is not null && IsPaged(one.Name)).Select(one => (one.Name, one.Html, one.Reference!));

    /// <summary>Gives the documents that have none there, which are held to what Chromium makes of them, and those that many share one with: it says less than where each block is.</summary>
    internal static IEnumerable<(string Name, string Html)> Alone()
    {
        var all = All().Where(one => !IsOfTables(one.Name)).ToList();
        var references = all.Select(one => one.Reference).ToHashSet();

        return all.Where(one => (one.Reference is null || one.IsShared) && !IsPaged(one.Name) && !references.Contains(one.Html)).Select(one => (one.Name, one.Html));
    }

    /// <summary>Gives the documents that are of tables, which are held to what Chromium makes of them.</summary>
    internal static IEnumerable<(string Name, string Html)> Tables() => All().Where(static one => IsOfTables(one.Name)).Select(static one => (one.Name, one.Html));

    private static bool IsOfTables(string name) => name.Split(Path.DirectorySeparatorChar) is [_, "css-tables", ..] or [_, _, "tables", ..];

    private static bool IsPaged(string name) => name.Split(Path.DirectorySeparatorChar) is [_, "css-break" or "css-page" or "reference", ..] or [_, _, "pagination", ..];

    private static bool IsPlaced(string name) => name.Split(Path.DirectorySeparatorChar) is [_, _, "abspos" or "floats" or "floats-clear" or "positioning" or "zindex" or "zorder", ..];

    private static IEnumerable<(string Name, string Html, string? Reference, bool IsShared)> All()
    {
        foreach (var file in Directory.EnumerateFiles(Path.Combine(Suite, "css"), "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            var html = File.ReadAllText(file);
            var link = Match().Match(html);
            var address = link.Success ? Address().Match(link.Value).Groups[1].Value : string.Empty;
            var reference = Path.Combine(Path.GetDirectoryName(file)!, address);

            yield return (Path.GetRelativePath(Suite, file), html, File.Exists(reference) ? File.ReadAllText(reference) : null, address.Contains("/reference/", StringComparison.Ordinal));
        }
    }

    [GeneratedRegex("""<link[^>]*rel=["']?match\b[^>]*>""", RegexOptions.CultureInvariant)]
    private static partial Regex Match();

    [GeneratedRegex("""href=["']?([^"' >]+)""", RegexOptions.CultureInvariant)]
    private static partial Regex Address();
}
