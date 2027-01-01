using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Html;

/// <summary>A resource that is given: a case of <see cref="HtmlResourceAnswer"/>.</summary>
/// <remarks>
/// The engine reads the stream once, up to the limits in force, and disposes of it, whatever becomes of the render. An <see cref="IOException"/> or an
/// <see cref="InvalidDataException"/> it throws while it is read is a resource that failed; any other exception ends the render, as one of the resolver's does.
/// </remarks>
public sealed class HtmlResourceContent
{
    /// <summary>Gives a resource.</summary>
    /// <param name="stream">Its bytes, from where the stream stands. The engine disposes of it.</param>
    /// <param name="mediaType">What they are, as whoever holds them says; when null, what the bytes themselves show.</param>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="stream"/> does not read, or <paramref name="mediaType"/> is the default value, which is no type.</exception>
    public HtmlResourceContent(Stream stream, PdfMediaType? mediaType = null)
    {
        ArgumentNullException.ThrowIfNull(stream);
        Stream = stream.CanRead ? stream : throw new ArgumentException("The stream does not read.", nameof(stream));
        MediaType = mediaType is not { Value.Length: 0 } ? mediaType : throw new ArgumentException("The value is the default one, which is no media type.", nameof(mediaType));
    }

    /// <summary>Gets the resource's bytes.</summary>
    public Stream Stream { get; }

    /// <summary>Gets what the bytes are, as whoever holds them says; null where it does not say.</summary>
    public PdfMediaType? MediaType { get; }

    /// <summary>Gives a resource whose bytes are in memory.</summary>
    /// <param name="bytes">Its bytes, which are not copied: they must not change until the render ends.</param>
    /// <param name="mediaType">What they are; when null, what the bytes themselves show.</param>
    /// <returns>The resource.</returns>
    /// <exception cref="ArgumentException"><paramref name="mediaType"/> is the default value, which is no type.</exception>
    public static HtmlResourceContent FromBytes(ReadOnlyMemory<byte> bytes, PdfMediaType? mediaType = null) => new(new ReadOnlyMemoryStream(bytes), mediaType);
}
