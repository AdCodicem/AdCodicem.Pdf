using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;

namespace AdCodicem.Pdf.Fonts.Registry;

/// <summary>What a registered font is read from, opened once for all the documents that draw with it at the same time.</summary>
/// <remarks>
/// A caller has nothing to dispose of in a document it gives up, whose lease is then never given back. So nothing but the leases holds what is
/// open: such documents keep one file open between them, until they are collected.
/// </remarks>
/// <param name="open">Opens what the font was registered from.</param>
internal sealed class SharedFontSource(Func<PdfFileSource> open)
{
    private readonly Lock _lock = new();
    private readonly WeakReference<Opened?> _opened = new(null);

    /// <summary>Gives the font, decoded where it is a web font, until the lease is disposed of; any number of threads read it at once.</summary>
    /// <param name="guard">The guards the font is read under.</param>
    /// <exception cref="IOException">The font file can no longer be read.</exception>
    /// <exception cref="PdfFontFormatException">The font file no longer holds the font.</exception>
    public Lease Take(PdfLimitGuard guard)
    {
        lock (_lock)
        {
            if (!_opened.TryGetTarget(out var opened) || !IsWhole(opened.Font))
            {
                _opened.SetTarget(opened = new Opened(Read(guard)));
            }

            opened.Leases++;
            return new Lease(this, opened);
        }
    }

    /// <summary>Tells whether the font can still be read to its end: a file may be cut, or its share gone, while a document holds it.</summary>
    private static bool IsWhole(PdfFileSource font)
    {
        try
        {
            Span<byte> last = stackalloc byte[1];
            return font.Read(font.Length - 1, last) == 1;
        }
        catch (IOException)
        {
            return false;
        }
    }

    private PdfFileSource Read(PdfLimitGuard guard)
    {
        var source = open();
        var font = default(PdfFileSource);

        try
        {
            // What is wrong with the font was reported when it was registered.
            font = WebFontSource.Open(source, guard, new PdfDiagnostics())
                ?? throw new PdfFontFormatException("The web font registered can no longer be decompressed.");
            return font;
        }
        finally
        {
            // Decoded, the font is in memory.
            if (font != source)
            {
                source.Dispose();
            }
        }
    }

    private void Return(Opened opened)
    {
        lock (_lock)
        {
            if (--opened.Leases > 0)
            {
                return;
            }

            // Another may have been opened since, where this one could no longer be read.
            if (_opened.TryGetTarget(out var current) && current == opened)
            {
                _opened.SetTarget(null);
            }

            opened.Font.Dispose();
        }
    }

    /// <summary>A document's part in what is open.</summary>
    internal sealed class Lease(SharedFontSource shared, Opened opened) : IDisposable
    {
        private bool _isReturned;

        /// <summary>Gets the font.</summary>
        public PdfFileSource Font => opened.Font;

        /// <inheritdoc/>
        public void Dispose()
        {
            if (!_isReturned)
            {
                _isReturned = true;
                shared.Return(opened);
            }
        }
    }

    /// <summary>What is open.</summary>
    internal sealed class Opened(PdfFileSource font)
    {
        public PdfFileSource Font { get; } = font;

        public int Leases { get; set; }
    }
}
