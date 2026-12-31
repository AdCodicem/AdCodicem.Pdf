using System.Buffers;
using System.Runtime.CompilerServices;
using System.Text.Unicode;

namespace AdCodicem.Pdf.Barcodes;

/// <summary>A PDF417 (ISO/IEC 15438): rows of bars stacked on each other, for a text or bytes, which a laser scanner reads as a camera does.</summary>
/// <remarks>
/// <para>
/// The fewest codewords its compactions allow are written, and the rows are three modules high, the least the standard asks for. The same content and
/// options always give the same bars.
/// </para>
/// <para>
/// ASCII is written as it is. A text with anything else is written in UTF-8, and says so unless <see cref="Pdf417Options.DeclareEncoding"/> is false.
/// </para>
/// </remarks>
public sealed record Pdf417 : MatrixBarcode
{
    /// <summary>The light margin on each side, in modules (ISO/IEC 15438, 5.8.3).</summary>
    internal const int Margin = 2;

    /// <summary>How many modules high a row is: the least the standard has (5.8.2).</summary>
    internal const int RowModules = 3;

    private Pdf417(Pdf417Encoder.Symbol symbol, bool isCompact)
        : base(symbol.Modules)
    {
        (Rows, Columns, CorrectionLevel, IsCompact) = (symbol.Rows, symbol.Columns, symbol.Level, isCompact);
    }

    /// <summary>Gets how many rows it has, 3 to 90.</summary>
    public int Rows { get; }

    /// <summary>Gets how many columns of codewords it has, asked or chosen.</summary>
    public Pdf417ColumnCount Columns { get; }

    /// <summary>Gets its level of correction, asked or chosen.</summary>
    public Pdf417CorrectionLevel CorrectionLevel { get; }

    /// <summary>Gets whether it is a compact PDF417, without the end of its rows.</summary>
    public bool IsCompact { get; }

    internal override int QuietZone => Margin;

    internal override int RowHeight => RowModules;

    /// <summary>Encodes a text.</summary>
    /// <param name="text">The text.</param>
    /// <param name="options">How it is encoded; <see cref="Pdf417Options.Default"/> when null.</param>
    /// <returns>The code.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="text"/> is empty, has half a surrogate pair, or takes more than the code asked holds: 1,850 letters, 2,710 digits or 1,108 bytes of
    /// UTF-8 at most.
    /// </exception>
    [OverloadResolutionPriority(1)]
    public static Pdf417 Create(string text, Pdf417Options? options = null)
    {
        ArgumentNullException.ThrowIfNull(text);

        // Before the text is encoded, whose bytes are as many or more.
        if (text.Length > Pdf417Compaction.MaximumLength)
        {
            throw Pdf417Encoder.TooLong(text.Length, "characters", nameof(text));
        }

        var rented = ArrayPool<byte>.Shared.Rent(text.Length * 3);

        try
        {
            if (Utf8.FromUtf16(text, rented, out var read, out var written, replaceInvalidSequences: false) != OperationStatus.Done)
            {
                throw new ArgumentException(
                    FormattableString.Invariant($"The text has half a surrogate pair, U+{(int)text[read]:X4} at {read}, which UTF-8 cannot say."), nameof(text));
            }

            options ??= Pdf417Options.Default;
            return Encode(rented.AsSpan(0, written), options, options.DeclareEncoding && written > text.Length, nameof(text));
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    /// <summary>Encodes a text as <see cref="Create(string, Pdf417Options?)"/> does.</summary>
    /// <param name="text">The text.</param>
    /// <param name="options">Sets the options, from <see cref="Pdf417Options.Default"/>.</param>
    /// <returns>The code.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> or <paramref name="options"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="text"/> is one it refuses.</exception>
    public static Pdf417 Create(string text, Action<Pdf417OptionsBuilder> options) => Create(text, Pdf417OptionsBuilder.Apply(options));

    /// <summary>Encodes bytes, which a reader gives back as they are.</summary>
    /// <param name="content">The bytes.</param>
    /// <param name="options">How it is encoded; <see cref="Pdf417Options.Default"/> when null.</param>
    /// <returns>The code.</returns>
    /// <exception cref="ArgumentException">
    /// <paramref name="content"/> is empty, as a null array is, or takes more than the code asked holds: 1,108 bytes at most, more where they are ASCII.
    /// </exception>
    [OverloadResolutionPriority(1)]
    public static Pdf417 Create(ReadOnlySpan<byte> content, Pdf417Options? options = null) =>
        Encode(content, options ?? Pdf417Options.Default, declaresUtf8: false, nameof(content));

    /// <summary>Encodes bytes as <see cref="Create(ReadOnlySpan{byte}, Pdf417Options?)"/> does.</summary>
    /// <param name="content">The bytes.</param>
    /// <param name="options">Sets the options, from <see cref="Pdf417Options.Default"/>.</param>
    /// <returns>The code.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="content"/> is one it refuses.</exception>
    public static Pdf417 Create(ReadOnlySpan<byte> content, Action<Pdf417OptionsBuilder> options) => Create(content, Pdf417OptionsBuilder.Apply(options));

    private static Pdf417 Encode(ReadOnlySpan<byte> content, Pdf417Options options, bool declaresUtf8, string name) =>
        new(Pdf417Encoder.Encode(content, options, declaresUtf8, name), options.IsCompact);
}
