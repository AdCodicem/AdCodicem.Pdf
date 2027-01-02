using System.Reflection;

namespace AdCodicem.Pdf.Html;

/// <summary>
/// Builds an <see cref="HtmlResourceOptions"/> a call at a time, from its defaults (<see cref="HtmlResourceOptions.CreateBuilder"/>) or from an
/// instance (<see cref="HtmlResourceOptions.ToBuilder"/>).
/// </summary>
/// <remarks>
/// Each call adds a place, asked after those before it. A value the place refuses is refused by the call that gives it. A builder is not safe to share
/// between threads; what <see cref="Build"/> gives is.
/// </remarks>
public sealed class HtmlResourceOptionsBuilder
{
    private HtmlResourceOptions _options;

    internal HtmlResourceOptionsBuilder(HtmlResourceOptions options) => _options = options;

    /// <summary>Allows the files under a folder (<see cref="HtmlFolderPlace"/>).</summary>
    /// <param name="path">The folder.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="path"/> is empty, or has the character U+0000.</exception>
    public HtmlResourceOptionsBuilder AllowFolder(string path) => Allow(new HtmlFolderPlace(path));

    /// <summary>Allows the resources of an assembly whose names start with a prefix (<see cref="HtmlEmbeddedPlace"/>).</summary>
    /// <param name="assembly">The assembly.</param>
    /// <param name="prefix">What their names start with, such as <c>MyApp.Templates.</c>.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="prefix"/> is empty: it would allow every resource of the assembly.</exception>
    public HtmlResourceOptionsBuilder AllowEmbedded(Assembly assembly, string prefix) => Allow(new HtmlEmbeddedPlace(assembly, prefix));

    /// <summary>Allows what a resolver of the application's own answers (<see cref="HtmlResolverPlace"/>).</summary>
    /// <param name="resolver">The resolver.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="resolver"/> is null.</exception>
    public HtmlResourceOptionsBuilder AskResolver(IHtmlResourceResolver resolver) => Allow(new HtmlResolverPlace(resolver));

    /// <summary>Gives the options as this builder holds them; a later call on the builder changes nothing in them.</summary>
    /// <returns>The immutable record.</returns>
    public HtmlResourceOptions Build() => _options;

    /// <summary>Gives what <paramref name="configure"/> makes of <paramref name="options"/>.</summary>
    internal static HtmlResourceOptions Apply(HtmlResourceOptions options, Action<HtmlResourceOptionsBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var builder = new HtmlResourceOptionsBuilder(options);
        configure(builder);
        return builder.Build();
    }

    private HtmlResourceOptionsBuilder Allow(HtmlResourcePlace place)
    {
        _options = _options with { Places = [.. _options.Places, place] };
        return this;
    }
}
