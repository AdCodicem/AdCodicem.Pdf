using System.Runtime.CompilerServices;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>A QR Code (ISO/IEC 18004, model 2): any text or any bytes, read by every phone.</summary>
/// <remarks>
/// <para>
/// A content is cut into digits, capitals and bytes where that makes it shorter, and the code has the smallest version that holds it at the level of
/// correction asked: the same content and options always give the same modules.
/// </para>
/// <para>
/// A text is written in UTF-8, and says so where it is not in ASCII alone (<see cref="QrCodeOptions.DeclareEncoding"/>). Kanji have no mode of their
/// own: they are written in UTF-8 as any text.
/// </para>
/// <para>With GS1 data, it is a GS1 QR code, which says so to a scanner.</para>
/// </remarks>
public sealed record QrCode : MatrixBarcode
{
    private QrCode(QrCodeSymbol symbol, QrCodeCorrection correction)
        : base(symbol.Modules)
    {
        Version = QrCodeVersion.Create(symbol.Version);
        Correction = correction;
        Mask = symbol.Mask;
    }

    /// <summary>Gets the version of the code, its size.</summary>
    public QrCodeVersion Version { get; }

    /// <summary>Gets the level of correction.</summary>
    public QrCodeCorrection Correction { get; }

    /// <summary>Gets the mask that breaks up the patterns a scanner would mistake, 0 to 7: the one the rules of the standard choose.</summary>
    public int Mask { get; }

    internal override int QuietZone => 4;

    /// <summary>Encodes a text.</summary>
    /// <param name="text">The text.</param>
    /// <param name="options">How it is encoded; <see cref="QrCodeOptions.Default"/> when null.</param>
    /// <returns>The code.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="text"/> is empty, longer than a code of the level holds, or has a lone surrogate.</exception>
    [OverloadResolutionPriority(1)]
    public static QrCode Create(string text, QrCodeOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        options ??= QrCodeOptions.Default;
        return new(QrCodeEncoder.Encode(text, options), options.Correction);
    }

    /// <summary>Encodes a text as <see cref="Create(string, QrCodeOptions?)"/> does.</summary>
    /// <param name="text">The text.</param>
    /// <param name="options">Sets how it is encoded, from <see cref="QrCodeOptions.Default"/>.</param>
    /// <returns>The code.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> or <paramref name="options"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="text"/> is refused.</exception>
    public static QrCode Create(string text, Action<QrCodeOptionsBuilder> options) => Create(text, QrCodeOptionsBuilder.Apply(options));

    /// <summary>Encodes bytes as they are: what they mean is between who writes the code and who reads it.</summary>
    /// <param name="content">The bytes.</param>
    /// <param name="options">How they are encoded; <see cref="QrCodeOptions.Default"/> when null.</param>
    /// <returns>The code.</returns>
    /// <exception cref="ArgumentException"><paramref name="content"/> is empty, or longer than a code of the level holds.</exception>
    [OverloadResolutionPriority(1)]
    public static QrCode Create(ReadOnlySpan<byte> content, QrCodeOptions? options = null)
    {
        options ??= QrCodeOptions.Default;
        return new(QrCodeEncoder.Encode(content, options), options.Correction);
    }

    /// <summary>Encodes bytes as <see cref="Create(ReadOnlySpan{byte}, QrCodeOptions?)"/> does.</summary>
    /// <param name="content">The bytes.</param>
    /// <param name="options">Sets how they are encoded, from <see cref="QrCodeOptions.Default"/>.</param>
    /// <returns>The code.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="content"/> is refused.</exception>
    public static QrCode Create(ReadOnlySpan<byte> content, Action<QrCodeOptionsBuilder> options) => Create(content, QrCodeOptionsBuilder.Apply(options));

    /// <summary>Encodes GS1 data, as a GS1 QR code.</summary>
    /// <param name="data">The data. It is in ASCII, so that <see cref="QrCodeOptions.DeclareEncoding"/> changes nothing.</param>
    /// <param name="options">How it is encoded; <see cref="QrCodeOptions.Default"/> when null.</param>
    /// <returns>The code.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="data"/> is longer than a code of the level holds.</exception>
    public static QrCode Create(Gs1Data data, QrCodeOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        options ??= QrCodeOptions.Default;
        return new(QrCodeEncoder.EncodeGs1(data.ElementString, options), options.Correction);
    }

    /// <summary>Encodes GS1 data as <see cref="Create(Gs1Data, QrCodeOptions?)"/> does.</summary>
    /// <param name="data">The data.</param>
    /// <param name="options">Sets how it is encoded, from <see cref="QrCodeOptions.Default"/>.</param>
    /// <returns>The code.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> or <paramref name="options"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="data"/> is refused.</exception>
    public static QrCode Create(Gs1Data data, Action<QrCodeOptionsBuilder> options) => Create(data, QrCodeOptionsBuilder.Apply(options));
}
