namespace AdCodicem.Pdf.Annotations;

/// <summary>Which annotations flattening draws, by what their flags say of where they are seen (<see cref="PdfAnnotationFlags"/>). A hidden one never is.</summary>
public enum PdfFlattenMode
{
    /// <summary>Those seen somewhere, on a screen or on paper. The default.</summary>
    Everything,

    /// <summary>Those a printer draws: the ones that ask to be printed (<see cref="PdfAnnotationFlags.Print"/>).</summary>
    AsPrinted,

    /// <summary>Those a screen shows: all but the ones that ask not to be (<see cref="PdfAnnotationFlags.NoView"/>).</summary>
    AsShown,
}
