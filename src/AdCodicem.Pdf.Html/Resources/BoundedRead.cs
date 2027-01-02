namespace AdCodicem.Pdf.Html.Resources;

/// <summary>Reads a stream whole, up to a length.</summary>
internal static class BoundedRead
{
    /// <summary>What a stream that does not say its length is read into at first.</summary>
    private const int FirstLength = 16 * 1024;

    /// <summary>Reads what is left of a stream.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="limit">The most bytes it may have.</param>
    /// <param name="count">Is told of the bytes read as they are, kept or not, and even where the reading then fails.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>The bytes; null where there are more than that, one byte past which is all that is read.</returns>
    public static async ValueTask<byte[]?> ReadAsync(Stream stream, int limit, Action<int> count, CancellationToken cancellationToken)
    {
        limit = Math.Min(limit, Array.MaxLength);

        // A length the stream says is not believed: it sizes the first buffer, within the limit, and spares reading what is too long.
        var said = stream.CanSeek ? Math.Max(stream.Length - stream.Position, 0) : FirstLength;

        if (stream.CanSeek && said > limit)
        {
            return null;
        }

        var bytes = new byte[Math.Min(said, limit)];
        var read = 0;
        var next = new byte[1];

        while (true)
        {
            while (read < bytes.Length && await stream.ReadAsync(bytes.AsMemory(read), cancellationToken).ConfigureAwait(false) is > 0 and var more)
            {
                count(more);
                read += more;
            }

            // A buffer that is full tells nothing of what follows: one byte more does.
            if (read < bytes.Length || await stream.ReadAsync(next, cancellationToken).ConfigureAwait(false) == 0)
            {
                Array.Resize(ref bytes, read);
                return bytes;
            }

            count(1);

            if (bytes.Length == limit)
            {
                return null;
            }

            Array.Resize(ref bytes, (int)Math.Min(Math.Max(bytes.Length * 2L, FirstLength), limit));
            bytes[read++] = next[0];
        }
    }
}
