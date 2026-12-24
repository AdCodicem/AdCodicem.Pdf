namespace AdCodicem.Pdf.Documents;

/// <summary>An image file whose frames are the pages of a part: a case of <see cref="PdfAssemblyPartSource"/>.</summary>
public sealed record PdfImagePart
{
    /// <summary>Names the image file of <paramref name="source"/>, made pages as <paramref name="options"/> say.</summary>
    /// <param name="source">The image file.</param>
    /// <param name="options">How it becomes pages; <see cref="PdfImagePageOptions.Default"/> when null.</param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is its type's default, which names no file.</exception>
    public PdfImagePart(PdfImageSource source, PdfImagePageOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(source.Value, nameof(source));
        Source = source;
        Options = options ?? PdfImagePageOptions.Default;
    }

    /// <summary>Gets the image file.</summary>
    public PdfImageSource Source { get; }

    /// <summary>Gets how it becomes pages.</summary>
    public PdfImagePageOptions Options { get; }
}
