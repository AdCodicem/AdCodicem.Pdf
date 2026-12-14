using System.Globalization;
using System.Text.Json;

namespace AdCodicem.Pdf.TestSupport;

/// <summary>
/// Where a document's bookmarks and links lead, as one reader sees them — the library, pikepdf or pdf.js —, and what a merge
/// owes them: every part's bookmarks and links in the volume, opening the page their source named, shifted by the part's
/// offset (M06's fourth slice).
/// </summary>
/// <param name="Outline">The outline items, depth first, in the order a reader lists them.</param>
/// <param name="Links">Each page's link annotations, in their order.</param>
/// <param name="Rotations">Each page's rotation, in degrees.</param>
public sealed record NavigationView(IReadOnlyList<NavigationBookmark> Outline, IReadOnlyList<IReadOnlyList<NavigationLink>> Links, IReadOnlyList<int> Rotations)
{
    /// <summary>
    /// Reads a referee's answer for one document: <c>outline</c>, an array of <c>{title, depth, page}</c>; <c>links</c>, an
    /// array per page of <c>{page, uri}</c>; <c>rotations</c>, an array of degrees.
    /// </summary>
    public static NavigationView FromJson(JsonElement answer)
    {
        var outline = new List<NavigationBookmark>();
        var links = new List<IReadOnlyList<NavigationLink>>();
        var rotations = new List<int>();

        foreach (var item in answer.GetProperty("outline").EnumerateArray())
        {
            outline.Add(new(item.GetProperty("title").GetString()!, item.GetProperty("depth").GetInt32(), PageOf(item)));
        }

        foreach (var page in answer.GetProperty("links").EnumerateArray())
        {
            var listed = new List<NavigationLink>();

            foreach (var link in page.EnumerateArray())
            {
                listed.Add(new(PageOf(link), link.GetProperty("uri").GetString()));
            }

            links.Add(listed);
        }

        foreach (var rotation in answer.GetProperty("rotations").EnumerateArray())
        {
            rotations.Add(rotation.GetInt32());
        }

        return new(outline, links, rotations);
    }

    /// <summary>
    /// What keeps <paramref name="volume"/> from being <paramref name="parts"/> merged whole, in order: a page more or fewer;
    /// a page whose links are not its source page's, each opening the page its source opened, shifted by the part's offset,
    /// with the source's links that go nowhere removed; a page turned otherwise; an outline that is not the parts' outlines
    /// one after the other, each item at its depth, opening its source page shifted. A source bookmark that opens no page is a
    /// fault too: the volume cannot be held to what the source does not say.
    /// </summary>
    /// <returns>One line per fault; none when the volume keeps every part's navigation.</returns>
    public static List<string> Faults(NavigationView volume, IReadOnlyList<NavigationView> parts)
    {
        var faults = new List<string>();
        var expected = new List<NavigationBookmark>();
        var offset = 0;

        for (var part = 0; part < parts.Count; part++)
        {
            var source = parts[part];

            foreach (var item in source.Outline)
            {
                if (item.Page is null)
                {
                    faults.Add(Line($"part {part}: the bookmark \"{item.Title}\" opens no page of its document"));
                }

                expected.Add(item with { Page = item.Page + offset });
            }

            for (var page = 0; page < source.Links.Count && offset + page < volume.Links.Count; page++)
            {
                var kept = new List<NavigationLink>();

                foreach (var link in source.Links[page])
                {
                    if (link.Page is not null || link.Uri is not null)
                    {
                        kept.Add(link with { Page = link.Page + offset });
                    }
                }

                if (!kept.SequenceEqual(volume.Links[offset + page]))
                {
                    faults.Add(Line($"part {part}, page {page}: links {Show(kept)} became {Show(volume.Links[offset + page])} on page {offset + page}"));
                }

                if (source.Rotations[page] != volume.Rotations[offset + page])
                {
                    faults.Add(Line($"part {part}, page {page}: turned {source.Rotations[page]}°, {volume.Rotations[offset + page]}° in the volume"));
                }
            }

            offset += source.Links.Count;
        }

        if (volume.Links.Count != offset)
        {
            faults.Add(Line($"the volume has {volume.Links.Count} pages, its parts {offset}"));
        }

        for (var index = 0; index < Math.Max(expected.Count, volume.Outline.Count); index++)
        {
            var (wanted, found) = (index < expected.Count ? expected[index] : (NavigationBookmark?)null, index < volume.Outline.Count ? volume.Outline[index] : (NavigationBookmark?)null);

            if (wanted != found)
            {
                faults.Add(Line($"bookmark {index}: {wanted?.ToString() ?? "none"} expected, {found?.ToString() ?? "none"} in the volume"));
                break;
            }
        }

        return faults;
    }

    private static int? PageOf(JsonElement value) =>
        value.GetProperty("page") is { ValueKind: JsonValueKind.Number } page ? page.GetInt32() : null;

    private static string Show(IReadOnlyList<NavigationLink> links) => "[" + string.Join(", ", links) + "]";

    private static string Line(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
