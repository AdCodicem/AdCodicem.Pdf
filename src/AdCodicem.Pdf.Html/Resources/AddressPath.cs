using System.Text;

namespace AdCodicem.Pdf.Html.Resources;

/// <summary>The path of an address, its steps taken as a browser takes them (URL Standard, 4.4, path state).</summary>
/// <remarks>
/// It departs from the standard where a path hides where it leads: a step written <c>%2e%2e</c> is not taken, and <see cref="HtmlResourceAddress"/> refuses it; and the
/// empty names of a <c>base</c> are dropped before the steps of what is relative to it are taken, since no folder has one.
/// </remarks>
internal static class AddressPath
{
    /// <summary>Follows a path from a folder. A step above the root stays at the root.</summary>
    /// <param name="folder">The path it starts from, up to its last separator; what comes after is the file that names the other.</param>
    /// <param name="path">The path, whose separators may be those of Windows, as in a browser.</param>
    /// <returns>The path from the root, with no separator at its start, no empty name and no step.</returns>
    public static string Follow(string folder, ReadOnlySpan<char> path)
    {
        if (path.IsEmpty)
        {
            // A query or a fragment alone: the file itself.
            return folder;
        }

        var followed = new StringBuilder(folder.Length + path.Length);

        if (path[0] is not ('/' or '\\'))
        {
            followed.Append(folder.AsSpan(0, folder.LastIndexOf('/') + 1));
        }

        while (!path.IsEmpty)
        {
            var end = path.IndexOfAny('/', '\\');
            var name = end < 0 ? path : path[..end];
            path = end < 0 ? [] : path[(end + 1)..];

            switch (name)
            {
                case ".":
                    break;

                case "..":
                    StepUp(followed);
                    break;

                default:
                    followed.Append(name);

                    if (end >= 0)
                    {
                        followed.Append('/');
                    }

                    break;
            }
        }

        return WithoutEmptyNames(followed);
    }

    /// <summary>Drops the empty names once the steps are taken, since a step up leaves one as it leaves any other.</summary>
    private static string WithoutEmptyNames(StringBuilder path)
    {
        var text = path.ToString();
        path.Clear();

        foreach (var character in text)
        {
            if (character != '/' || (path.Length > 0 && path[^1] != '/'))
            {
                path.Append(character);
            }
        }

        return path.ToString();
    }

    /// <summary>Gives the names of a path, decoded.</summary>
    /// <param name="path">The path of a file, as <see cref="Follow"/> gives it.</param>
    /// <returns>The names, from the root.</returns>
    public static IReadOnlyList<string> NamesOf(string path) => Array.ConvertAll(path.Split('/'), Uri.UnescapeDataString);

    private static void StepUp(StringBuilder path)
    {
        // The separator at the end is that of the folder left.
        var length = Math.Max(path.Length - 1, 0);

        while (length > 0 && path[length - 1] != '/')
        {
            length--;
        }

        path.Length = length;
    }
}
