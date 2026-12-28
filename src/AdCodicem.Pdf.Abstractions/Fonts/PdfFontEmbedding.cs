namespace AdCodicem.Pdf.Fonts;

/// <summary>What a face's license lets a document that embeds it be used for, as the face states it (OpenType, <c>OS/2</c>, <c>fsType</c>).</summary>
public enum PdfFontEmbedding
{
    /// <summary>The face may be embedded, and installed from the document.</summary>
    Installable,

    /// <summary>The face may be embedded in a document that is edited.</summary>
    Editable,

    /// <summary>The face may be embedded in a document that is viewed and printed.</summary>
    PreviewAndPrint,

    /// <summary>The face may not be embedded without its owner's permission.</summary>
    Restricted,
}
