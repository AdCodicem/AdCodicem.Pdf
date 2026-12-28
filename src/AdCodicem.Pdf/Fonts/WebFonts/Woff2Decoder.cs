using System.Buffers;
using System.Buffers.Binary;

namespace AdCodicem.Pdf.Fonts.WebFonts;

/// <summary>
/// Decodes WOFF 2.0 (W3C Recommendation, 8 August 2024): a font or a collection whose tables, some of them transformed, are
/// one Brotli stream.
/// </summary>
internal static class Woff2Decoder
{
    private const int HeaderLength = 48;

    /// <summary>The tag index that says a tag of four characters follows.</summary>
    private const int OtherTag = 63;

    /// <summary>The tags a directory names by their index (WOFF 2.0, section 4.1).</summary>
    private static ReadOnlySpan<byte> KnownTags =>
        "cmapheadhheahmtxmaxpnameOS/2postcvt fpgmglyflocaprepCFF VORGEBDTEBLCgasphdmxkernLTSHPCLTVDMXvheavmtxBASEGDEFGPOSGSUBEBSCJSTFMATHCBDTCBLCCOLRCPALSVG sbixacntavarbdatblocbslncvarfdscfeatfmtxfvargvarhstyjustlcarmortmorxopbdproptrakZapfSilfGlatGlocFeatSill"u8;

    /// <summary>Decodes <paramref name="data"/>.</summary>
    public static WebFontDecoding Decode(ReadOnlySpan<byte> data, int maxLength, BrotliDecompression brotli)
    {
        var reader = new FontDataReader(data);
        reader.ReadUInt32();
        var flavor = reader.ReadUInt32();
        reader.ReadUInt32();
        int count = reader.ReadUInt16();
        reader.ReadUInt16();
        reader.ReadUInt32();
        var compressed = reader.ReadUInt32();
        reader.Read(HeaderLength - reader.Position);
        var tables = ReadDirectory(ref reader, count, maxLength, out var length);
        uint? collection = flavor == SfntTags.Collection ? reader.ReadUInt32() : null;
        var fonts = collection is null ? [new Woff2Font(flavor, [.. Enumerable.Range(0, count)])] : ReadFonts(ref reader, tables.Length, maxLength);
        var source = reader.Read(compressed);
        var decompressed = ArrayPool<byte>.Shared.Rent(Math.Max(1, length));

        try
        {
            if (!brotli(source, decompressed.AsSpan(0, length)))
            {
                throw WebFontException.Malformed("does not decompress to the length its tables give");
            }

            using var builder = new SfntBuilder(maxLength);
            return new Woff2Builder(decompressed.AsMemory(0, length), tables, builder).Build(fonts, collection);
        }
        catch (PlatformNotSupportedException)
        {
            return new WebFontFault(WebFontFaultKind.Unsupported, "is compressed by Brotli, which this runtime does not have");
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(decompressed);
        }
    }

    private static Woff2Table[] ReadDirectory(ref FontDataReader reader, int count, int maxLength, out int length)
    {
        // An entry takes two bytes at least.
        var tables = new Woff2Table[count > reader.Left / 2 ? throw WebFontException.Malformed("ends inside its directory") : count];
        length = 0;

        for (var i = 0; i < count; i++)
        {
            var flags = reader.ReadByte();
            var known = flags & 0x3F;
            var tag = known == OtherTag
                ? reader.ReadUInt32()
                : BinaryPrimitives.ReadUInt32BigEndian(KnownTags[(4 * known)..]);
            var version = flags >> 6;

            // Of glyf and loca, 0 is the transform and 3 the table as it is; of every other table, 0 is the table as it is.
            var outlines = tag is SfntTags.Glyf or SfntTags.Loca;
            var transformed = outlines ? version != 3 : version != 0;

            if (transformed && !(outlines ? version == 0 : tag == SfntTags.Hmtx && version == 1))
            {
                throw WebFontException.Malformed("has a table under a transform that does not exist");
            }

            var original = reader.ReadBase128();
            var stored = transformed ? reader.ReadBase128() : original;

            if (transformed && tag == SfntTags.Loca && stored != 0)
            {
                throw WebFontException.Malformed("gives data to a loca table it says is made from glyf");
            }

            if (stored > maxLength - length)
            {
                throw WebFontException.TooLong(maxLength);
            }

            tables[i] = new Woff2Table(tag, transformed, length, (int)stored);
            length += (int)stored;
        }

        return tables;
    }

    private static Woff2Font[] ReadFonts(ref FontDataReader reader, int tables, int maxLength)
    {
        // A font takes five bytes at least: how many tables it has, and its flavor.
        var count = reader.ReadPacked();
        var fonts = new Woff2Font[count > reader.Left / 5 ? throw WebFontException.Malformed("ends inside its directory of fonts") : count];

        // What the fonts' own directories take, which an index of one byte makes sixteen of: counted before the indices are kept.
        var directories = 0L;

        for (var i = 0; i < count; i++)
        {
            var length = reader.ReadPacked();
            var flavor = reader.ReadUInt32();
            directories += SfntBuilder.HeaderLength + ((long)length * SfntBuilder.EntryLength);

            if (directories > maxLength)
            {
                throw WebFontException.TooLong(maxLength);
            }

            var indices = new int[length > reader.Left ? throw WebFontException.Malformed("ends inside its directory of fonts") : length];

            for (var j = 0; j < length; j++)
            {
                var index = reader.ReadPacked();
                indices[j] = index < tables ? index : throw WebFontException.Malformed("has a font of a table that is not there");
            }

            fonts[i] = new Woff2Font(flavor, indices);
        }

        return fonts;
    }
}
