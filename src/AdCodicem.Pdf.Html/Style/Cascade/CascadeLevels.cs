namespace AdCodicem.Pdf.Html.Style;

/// <summary>The places of the cascade that are in no stylesheet of the document (CSS Cascade 5, sections 6.1 and 6.5).</summary>
internal static class CascadeLevels
{
    /// <summary>The engine's own stylesheet.</summary>
    internal static readonly CascadeLevel UserAgent = new(CascadeOrigin.UserAgent, 0);

    /// <summary>What attributes such as <c>align</c> and <c>bgcolor</c> say, before every stylesheet: <c>revert</c> leaves them out with those, and <c>revert-layer</c> goes back to them.</summary>
    internal static readonly CascadeLevel Hints = new(CascadeOrigin.Author, -1);

    /// <summary>The <c>style</c> attribute, after every stylesheet whatever its importance.</summary>
    internal static readonly CascadeLevel Attribute = new(CascadeOrigin.Author, int.MaxValue);

    /// <summary>Gives the place of a layer of the document's stylesheets.</summary>
    /// <param name="rank">The layer's rank, from 0.</param>
    /// <returns>The place.</returns>
    internal static CascadeLevel OfLayer(int rank) => new(CascadeOrigin.Author, rank);
}
