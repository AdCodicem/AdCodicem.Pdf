namespace AdCodicem.Pdf.Layers;

/// <summary>How the layers a content waits on decide together whether it is shown (<see cref="PdfLayerCondition.Rule"/>).</summary>
public enum PdfLayerRule
{
    /// <summary>The content is shown where one of the layers is, at least.</summary>
    AnyShown,

    /// <summary>The content is shown where all the layers are.</summary>
    AllShown,

    /// <summary>The content is shown where one of the layers is hidden, at least.</summary>
    AnyHidden,

    /// <summary>The content is shown where all the layers are hidden.</summary>
    AllHidden,

    /// <summary>
    /// A visibility expression joins the layers (PDF 1.6): <see cref="PdfLayerVisibility.Shows(PdfLayerCondition)"/> evaluates it, and it
    /// is not given otherwise.
    /// </summary>
    Expression,
}
