using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Fonts.Registry;

/// <summary>A font decoded in memory whose bytes are copied to who reads them, never lent: what is read of it does not keep the whole of it.</summary>
/// <param name="font">The font, which this disposes of and lets go of.</param>
internal sealed class DecodedFontSource(PdfFileSource font) : PdfFileSource
{
    private PdfFileSource? _font = font;

    /// <inheritdoc/>
    public override long Length { get; } = font.Length;

    /// <inheritdoc/>
    public override int Read(long offset, Span<byte> buffer)
    {
        ObjectDisposedException.ThrowIf(_font is null, this);
        return _font.Read(offset, buffer);
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        _font?.Dispose();
        _font = null;
        base.Dispose(disposing);
    }
}
