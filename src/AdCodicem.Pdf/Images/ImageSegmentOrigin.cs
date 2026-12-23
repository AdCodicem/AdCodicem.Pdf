namespace AdCodicem.Pdf.Images;

/// <summary>Where the bytes of a stretch of the document written around an image come from.</summary>
internal enum ImageSegmentOrigin
{
    /// <summary>The text of the document's objects, held in memory.</summary>
    Text = 0,

    /// <summary>The image file, where they lie.</summary>
    File,

    /// <summary>Data made of the image file as it is read.</summary>
    Computed,
}
