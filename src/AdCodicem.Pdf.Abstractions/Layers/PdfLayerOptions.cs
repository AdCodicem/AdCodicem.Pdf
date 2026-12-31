using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Layers;

/// <summary>How a layer is added to a document (<see cref="IPdfLayerCollection.Add"/>).</summary>
public sealed record PdfLayerOptions
{
    /// <summary>Gets the options of a layer that is seen everywhere, unlocked and listed in a viewer's panel.</summary>
    public static PdfLayerOptions Default { get; } = new();

    /// <summary>Gets where what the layer holds is seen, while the layer is visible: everywhere by default.</summary>
    /// <remarks>
    /// Anything else is said to viewers as a usage they apply by themselves (<c>/AS</c>). One that does not know usages shows and prints the layer. It asks for a layer that
    /// is visible: a usage shows where it applies what the document hides.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is not one of <see cref="PdfVisibility"/>'s.</exception>
    public PdfVisibility Visibility
    {
        get;
        init => field = Enum.IsDefined(value)
            ? value
            : throw new ArgumentOutOfRangeException(nameof(Visibility), value, "The value is not where a layer is seen.");
    }

    /// <summary>Gets whether viewers open the document with the layer visible, the default. A hidden one is neither shown nor printed until the reader shows it.</summary>
    public bool IsVisible { get; init; } = true;

    /// <summary>Gets whether viewers keep their reader from showing or hiding the layer; not by default.</summary>
    public bool IsLocked { get; init; }

    /// <summary>Gets whether viewers list the layer in their panel, the default.</summary>
    public bool IsListedInPanel { get; init; } = true;

    /// <summary>Gives a builder that starts from <see cref="Default"/>.</summary>
    /// <returns>The builder.</returns>
    public static PdfLayerOptionsBuilder CreateBuilder() => new(Default);

    /// <summary>Gives a builder that starts from these options, which stay as they are.</summary>
    /// <returns>The builder.</returns>
    public PdfLayerOptionsBuilder ToBuilder() => new(this);
}
