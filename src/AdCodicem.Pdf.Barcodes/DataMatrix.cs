using System.Runtime.CompilerServices;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>A Data Matrix (ISO/IEC 16022, ECC 200): any text or any bytes, a short one in less room than a QR Code, for a label or a small part.</summary>
/// <remarks>
/// <para>
/// The content is written in the encodations of the standard that make it shortest, and the code has the smallest size of its shape that holds it: the same content
/// and options always give the same modules. Its correction, which the size sets, has no level to choose.
/// </para>
/// <para>
/// A text is written in UTF-8, and says so where it is not in ASCII alone (<see cref="DataMatrixOptions.DeclareEncoding"/>).
/// </para>
/// <para>With GS1 data, it is a GS1 DataMatrix, which says so to a scanner.</para>
/// <para>
/// The largest size, 144 by 144, which more than 2,608 digits or 1,302 bytes take, has its correction in the order of the standard: some readers, old hand-held ones
/// most often, read only another order there. A smaller content, or two codes, avoid it.
/// </para>
/// </remarks>
public sealed record DataMatrix : MatrixBarcode
{
    private DataMatrix(ModuleMatrix modules)
        : base(modules)
    {
    }

    /// <summary>Gets how many modules high it is, without the quiet zone.</summary>
    public int Rows => Modules.Rows;

    /// <summary>Gets how many modules wide it is, without the quiet zone.</summary>
    public int Columns => Modules.Columns;

    internal override int QuietZone => 1;

    /// <summary>Encodes a text.</summary>
    /// <param name="text">The text.</param>
    /// <param name="options">How it is encoded; <see cref="DataMatrixOptions.Default"/> when null.</param>
    /// <returns>The code.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="text"/> is empty, longer than a code of the shape holds, or has a lone surrogate.</exception>
    [OverloadResolutionPriority(1)]
    public static DataMatrix Create(string text, DataMatrixOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        return new(DataMatrixEncoder.Encode(text, options ?? DataMatrixOptions.Default));
    }

    /// <summary>Encodes a text as <see cref="Create(string, DataMatrixOptions?)"/> does.</summary>
    /// <param name="text">The text.</param>
    /// <param name="options">Sets how it is encoded, from <see cref="DataMatrixOptions.Default"/>.</param>
    /// <returns>The code.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> or <paramref name="options"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="text"/> is refused.</exception>
    public static DataMatrix Create(string text, Action<DataMatrixOptionsBuilder> options) => Create(text, DataMatrixOptionsBuilder.Apply(options));

    /// <summary>Encodes bytes as they are: what they mean is between who writes the code and who reads it.</summary>
    /// <param name="content">The bytes.</param>
    /// <param name="options">How they are encoded; <see cref="DataMatrixOptions.Default"/> when null.</param>
    /// <returns>The code.</returns>
    /// <exception cref="ArgumentException"><paramref name="content"/> is empty, or longer than a code of the shape holds.</exception>
    [OverloadResolutionPriority(1)]
    public static DataMatrix Create(ReadOnlySpan<byte> content, DataMatrixOptions? options = null) =>
        new(DataMatrixEncoder.Encode(content, options ?? DataMatrixOptions.Default));

    /// <summary>Encodes bytes as <see cref="Create(ReadOnlySpan{byte}, DataMatrixOptions?)"/> does.</summary>
    /// <param name="content">The bytes.</param>
    /// <param name="options">Sets how they are encoded, from <see cref="DataMatrixOptions.Default"/>.</param>
    /// <returns>The code.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="content"/> is refused.</exception>
    public static DataMatrix Create(ReadOnlySpan<byte> content, Action<DataMatrixOptionsBuilder> options) => Create(content, DataMatrixOptionsBuilder.Apply(options));

    /// <summary>Encodes GS1 data, as a GS1 DataMatrix.</summary>
    /// <param name="data">The data. It is in ASCII, so that <see cref="DataMatrixOptions.DeclareEncoding"/> changes nothing.</param>
    /// <param name="options">How it is encoded; <see cref="DataMatrixOptions.Default"/> when null.</param>
    /// <returns>The code.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="data"/> is longer than a code of the shape holds.</exception>
    public static DataMatrix Create(Gs1Data data, DataMatrixOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        return new(DataMatrixEncoder.EncodeGs1(data.ElementString, options ?? DataMatrixOptions.Default));
    }

    /// <summary>Encodes GS1 data as <see cref="Create(Gs1Data, DataMatrixOptions?)"/> does.</summary>
    /// <param name="data">The data.</param>
    /// <param name="options">Sets how it is encoded, from <see cref="DataMatrixOptions.Default"/>.</param>
    /// <returns>The code.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> or <paramref name="options"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="data"/> is refused.</exception>
    public static DataMatrix Create(Gs1Data data, Action<DataMatrixOptionsBuilder> options) => Create(data, DataMatrixOptionsBuilder.Apply(options));
}
