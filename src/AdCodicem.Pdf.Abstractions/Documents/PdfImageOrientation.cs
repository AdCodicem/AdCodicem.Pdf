namespace AdCodicem.Pdf.Documents;

/// <summary>Which way up an image is drawn on its page.</summary>
public enum PdfImageOrientation
{
    /// <summary>
    /// As the orientation the file states asks — the EXIF tag of a photograph, one of eight values, four of them mirror
    /// images —, applied by the page's transformation matrix: the image's bytes stay as they are. A file that states none is
    /// drawn as it is stored.
    /// </summary>
    Exif = 0,

    /// <summary>As the file stores its rows and columns, whatever orientation it states.</summary>
    AsStored,
}
