using System.Reflection;

namespace AdCodicem.Pdf.Html;

/// <summary>The resources embedded in an assembly: a case of <see cref="HtmlResourcePlace"/>.</summary>
/// <remarks>
/// A relative address is looked for as the name the build gives a file: the folders of <c>images/logo.svg</c> are separated by periods after the prefix,
/// <c>MyApp.Templates.images.logo.svg</c>. The build puts a file whose name ends with a language, such as <c>logo.fr.svg</c>, in an assembly of that language,
/// where it is not looked for, unless the project says <c>WithCulture="false"</c> of it.
/// </remarks>
public sealed record HtmlEmbeddedPlace : HtmlResourcePlace
{
    /// <summary>Allows the resources of <paramref name="assembly"/> whose names start with <paramref name="prefix"/>.</summary>
    /// <param name="assembly">The assembly.</param>
    /// <param name="prefix">What their names start with, such as <c>MyApp.Templates.</c>.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="prefix"/> is empty: it would allow every resource of the assembly.</exception>
    public HtmlEmbeddedPlace(Assembly assembly, string prefix)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        ArgumentException.ThrowIfNullOrEmpty(prefix);
        (Assembly, Prefix) = (assembly, prefix);
    }

    /// <summary>Gets the assembly.</summary>
    public Assembly Assembly { get; }

    /// <summary>Gets what the names of the resources start with.</summary>
    public string Prefix { get; }
}
