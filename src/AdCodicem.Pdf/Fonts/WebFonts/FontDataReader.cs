using System.Buffers.Binary;

namespace AdCodicem.Pdf.Fonts.WebFonts;

/// <summary>Reads the big-endian values of a web font in order. A read past the end ends the decoding (<see cref="WebFontException"/>).</summary>
/// <param name="data">The data.</param>
internal ref struct FontDataReader(ReadOnlySpan<byte> data)
{
    private readonly ReadOnlySpan<byte> _data = data;

    /// <summary>Gets how many bytes were read.</summary>
    public int Position { get; private set; }

    /// <summary>Gets how many bytes are left.</summary>
    public readonly int Left => _data.Length - Position;

    /// <summary>Reads <paramref name="length"/> bytes.</summary>
    public ReadOnlySpan<byte> Read(long length)
    {
        if (length > Left)
        {
            throw WebFontException.Malformed("ends before the data it announces");
        }

        var read = _data.Slice(Position, (int)length);
        Position += (int)length;
        return read;
    }

    /// <summary>Reads a byte.</summary>
    public byte ReadByte() => Read(1)[0];

    /// <summary>Reads a number of 16 bits.</summary>
    public ushort ReadUInt16() => BinaryPrimitives.ReadUInt16BigEndian(Read(sizeof(ushort)));

    /// <summary>Reads a number of 32 bits.</summary>
    public uint ReadUInt32() => BinaryPrimitives.ReadUInt32BigEndian(Read(sizeof(uint)));

    /// <summary>Reads a <c>255UInt16</c>, a number of 16 bits in one to three bytes (WOFF 2.0, section 6.1.1).</summary>
    public int ReadPacked()
    {
        const int Word = 253;
        const int MoreTwice = 254;
        const int More = 255;
        const int LowestCode = 253;

        var code = ReadByte();
        return code switch
        {
            Word => ReadUInt16(),
            More => ReadByte() + LowestCode,
            MoreTwice => ReadByte() + (2 * LowestCode),
            _ => code,
        };
    }

    /// <summary>Reads a <c>UIntBase128</c>, a number of 32 bits in one to five bytes of seven bits each (WOFF 2.0, section 4.1).</summary>
    public uint ReadBase128()
    {
        const int MostBytes = 5;
        uint value = 0;

        for (var i = 0; i < MostBytes; i++)
        {
            var next = ReadByte();

            if ((i == 0 && next == 0x80) || (value & 0xFE00_0000) != 0)
            {
                break;
            }

            value = (value << 7) | (uint)(next & 0x7F);

            if ((next & 0x80) == 0)
            {
                return value;
            }
        }

        throw WebFontException.Malformed("holds a length that is not written as one");
    }
}
