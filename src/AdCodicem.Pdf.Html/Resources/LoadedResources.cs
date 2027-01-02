using AdCodicem.Pdf.Html.Rendering;

namespace AdCodicem.Pdf.Html.Resources;

/// <summary>What was loaded for a document, which stays for each time it is laid out: nobody is asked twice, and an address gives the same bytes.</summary>
/// <param name="options">The places allowed.</param>
internal sealed class LoadedResources(HtmlResourceOptions options)
{
    /// <summary>Gets the places that are asked, in their order.</summary>
    internal IReadOnlyList<IResourcePlace> Places { get; } = [.. options.Places.Select(static place => (IResourcePlace)(place switch
    {
        HtmlFolderPlace folder => new FolderPlace(folder.Path),
        HtmlEmbeddedPlace embedded => new EmbeddedPlace(embedded.Assembly, embedded.Prefix),
        HtmlResolverPlace own => new ResolverPlace(own.Resolver),
    }))];

    /// <summary>Gets what became of each resource asked for. The kind counts: a resolver may give as an image what it refuses to attach.</summary>
    /// <remarks>So does whether the address resolves: one that does not is as it was written, which may be what another resolves to.</remarks>
    internal Dictionary<(string Address, bool IsResolved, HtmlResourceKind Kind), LoadedEntry> Entries { get; } = [];

    /// <summary>Gets what the result says of them, in the order they were asked for.</summary>
    internal List<HtmlResourceUse> Uses { get; } = [];

    /// <summary>Gets or sets how many bytes were read for them, those of what was then left out or failed too.</summary>
    internal long Length { get; set; }
}

/// <summary>What became of a resource.</summary>
/// <param name="Outcome">What the result says of it.</param>
internal closed record LoadedEntry(HtmlResourceOutcome Outcome);

/// <summary>It came.</summary>
/// <param name="Outcome">What the result says of it.</param>
/// <param name="Resource">What it holds.</param>
internal sealed record Came(HtmlResourceOutcome Outcome, LoadedResource Resource) : LoadedEntry(Outcome);

/// <summary>It did not come, which is reported at each place that names it.</summary>
/// <param name="Outcome">What the result says of it.</param>
internal sealed record NotCome(HtmlResourceOutcome Outcome) : LoadedEntry(Outcome);

/// <summary>It came and was left out for its length, which is reported once, at the first place that names it.</summary>
/// <param name="Outcome">What the result says of it.</param>
/// <param name="Tell">Reports it.</param>
internal sealed record TooLong(HtmlResourceOutcome Outcome, Action<LimitGuard, HtmlLocation> Tell) : LoadedEntry(Outcome);
