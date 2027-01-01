namespace AdCodicem.Pdf.Html;

/// <summary>Where the images, the stylesheets and the fonts of documents may come from. Immutable, and safe to share.</summary>
/// <remarks>
/// Nothing is loaded that is not allowed here, but for what a <c>data:</c> address holds in itself. A document is often made with what others typed: an
/// address in it can name a file of the server or a machine of its network.
/// </remarks>
public sealed record HtmlResourceOptions
{
    /// <summary>Gets the options that allow nothing.</summary>
    public static HtmlResourceOptions Default { get; } = new();

    /// <summary>
    /// Gets the places allowed, in the order they are asked; none by default. A relative address is looked for in each until one has it.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">One of the places is null.</exception>
    public IReadOnlyList<HtmlResourcePlace> Places
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Places));
            HtmlResourcePlace[] places = [.. value];
            field = Array.TrueForAll(places, place => place is not null) ? Array.AsReadOnly(places) : throw new ArgumentException("One of the places is null.", nameof(Places));
        }
    } = [];

    /// <summary>Gives a builder that starts from <see cref="Default"/>.</summary>
    /// <returns>The builder.</returns>
    public static HtmlResourceOptionsBuilder CreateBuilder() => new(Default);

    /// <summary>Gives a builder that starts from these options, which stay as they are.</summary>
    /// <returns>The builder.</returns>
    public HtmlResourceOptionsBuilder ToBuilder() => new(this);
}
