using System.Globalization;
using System.Reflection;
using System.Text;

namespace AdCodicem.Pdf.Html.Resources;

/// <summary>The resources embedded in an assembly (<see cref="HtmlEmbeddedPlace"/>).</summary>
/// <param name="assembly">The assembly.</param>
/// <param name="prefix">What their names start with.</param>
internal sealed class EmbeddedPlace(Assembly assembly, string prefix) : IResourcePlace
{
    /// <inheritdoc/>
    public ValueTask<PlaceAnswer> AskAsync(ResourceAddress address, HtmlResourceRequest request, CancellationToken cancellationToken) =>
        ValueTask.FromResult<PlaceAnswer>(address switch
        {
            PlacedAddress placed => assembly.GetManifestResourceStream(NameOf(placed.Names)) is { } stream ? new HtmlResourceContent(stream) : new HtmlResourceMissing(),
            FileAddress or OtherAddress or DataAddress or RefusedAddress or UnreadableAddress => new ResourceElsewhere(),
        });

    /// <summary>
    /// Gives the name the build gives a file: the folders it is in, made identifiers, and its own name as it is, separated by periods.
    /// </summary>
    private string NameOf(IReadOnlyList<string> names)
    {
        var name = new StringBuilder(prefix);

        for (var index = 0; index < names.Count - 1; index++)
        {
            var start = name.Length;

            foreach (var part in names[index].Split('.'))
            {
                AppendIdentifier(name, part);
                name.Append('.');
            }

            // A folder that comes to an underscore alone has two.
            if (name.Length == start + 2 && name[start] == '_')
            {
                name.Insert(start, '_');
            }
        }

        return name.Append(names[^1]).ToString();
    }

    /// <summary>Appends a name of a folder as an identifier: what one cannot have is an underscore, which also goes before a digit that starts it.</summary>
    private static void AppendIdentifier(StringBuilder name, string part)
    {
        for (var index = 0; index < part.Length; index++)
        {
            var isLetter = char.IsLetter(part[index]) || char.GetUnicodeCategory(part[index]) == UnicodeCategory.ConnectorPunctuation;
            var isOther = !isLetter && char.GetUnicodeCategory(part[index]) is UnicodeCategory.DecimalDigitNumber or UnicodeCategory.NonSpacingMark
                or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark;

            if (isLetter || (isOther && index > 0))
            {
                name.Append(part[index]);
            }
            else
            {
                name.Append('_');

                if (isOther)
                {
                    name.Append(part[index]);
                }
            }
        }
    }
}
