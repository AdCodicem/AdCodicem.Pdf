using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.TestSupport;

/// <summary>
/// A content stream's operations as the library reads them, one a line, written as <c>pikepdf_referee.py</c> writes what qpdf
/// reads (<c>_operation_lines</c>): the operands, then the operator — a number as the bits of a double, a name and a string as
/// their bytes in hexadecimal, an inline image as its entries, their names in full, and its data.
/// </summary>
public static class ContentLines
{
    /// <summary>Gets what ISO 32000-1, 7.2.2 names white space.</summary>
    private static ReadOnlySpan<byte> WhiteSpace => "\0\t\n\f\r "u8;

    /// <summary>Reads <paramref name="content"/>, decoded and joined.</summary>
    public static List<string> Of(ReadOnlyMemory<byte> content, PdfDiagnostics diagnostics)
    {
        var lines = new List<string>();
        using var reader = new PdfContentReader(content, diagnostics);

        while (reader.Read())
        {
            // qpdf counts the white space before EI in the data, whatever the image says of its length: neither side gives it.
            lines.Add(reader.Operator.SequenceEqual("BI"u8)
                ? ImageLine(reader.ToDictionary(reader.Image), content.Span[reader.Image.DataStart..reader.Image.DataEnd])
                : Line(Encoding.Latin1.GetString(reader.Operator), Operands(reader)));
        }

        return lines;
    }

    private static PdfObject[] Operands(PdfContentReader reader)
    {
        var operands = new PdfObject[reader.Operands.Length];

        for (var i = 0; i < operands.Length; i++)
        {
            operands[i] = reader.ToObject(reader.Operands[i]);
        }

        return operands;
    }

    /// <summary>Gives the digest the referee gives of its lines.</summary>
    public static string Digest(List<string> lines) => Convert.ToHexStringLower(SHA256.HashData(Encoding.Latin1.GetBytes(string.Join('\n', lines))));

    /// <summary>Gives an operation as a line: its operands, then its operator.</summary>
    public static string Line(string operation, params ReadOnlySpan<PdfObject> operands)
    {
        var line = new StringBuilder();

        foreach (var operand in operands)
        {
            Write(line, operand);
            line.Append(' ');
        }

        return line.Append(operation).ToString();
    }

    /// <summary>Gives an inline image as a line: its entries, their names in full, then its data without the white space it ends in.</summary>
    public static string ImageLine(PdfDictionary entries, ReadOnlySpan<byte> data) =>
        Line($"{Convert.ToHexStringLower(data.TrimEnd(WhiteSpace))} BI", entries);

    private static void Write(StringBuilder line, PdfObject value)
    {
        switch (value)
        {
            case PdfNull:
                line.Append("null");
                break;
            case PdfBoolean boolean:
                line.Append(boolean.Value ? "true" : "false");
                break;
            case PdfInteger integer:
                Write(line, (double)integer.Value);
                break;
            case PdfReal real:
                Write(line, real.Value);
                break;
            case PdfName name:
                line.Append('/').Append(Convert.ToHexStringLower(Encoding.Latin1.GetBytes(name.Value)));
                break;
            case PdfString text:
                line.Append('s').Append(Convert.ToHexStringLower(text.Bytes.Span));
                break;
            case PdfArray array:
                line.Append('[');

                for (var i = 0; i < array.Count; i++)
                {
                    line.Append(i > 0 ? " " : string.Empty);
                    Write(line, array[i]);
                }

                line.Append(']');
                break;
            case PdfDictionary dictionary:
                line.Append('<').AppendJoin(' ', dictionary.Select(Entry).Order(StringComparer.Ordinal)).Append('>');
                break;
            case PdfReference:
                // Content may hold none (ISO 32000-1, 7.8.2): it leads to nothing.
                line.Append("null");
                break;
            default:
                throw new InvalidOperationException($"A content stream holds a {value.GetType().Name}.");
        }
    }

    private static void Write(StringBuilder line, double value)
    {
        Span<byte> bits = stackalloc byte[8];
        BinaryPrimitives.WriteDoubleBigEndian(bits, value);
        line.Append('n').Append(Convert.ToHexStringLower(bits));
    }

    private static string Entry(KeyValuePair<PdfName, PdfObject> entry)
    {
        var line = new StringBuilder();
        Write(line, entry.Key);
        Write(line.Append(' '), entry.Value);
        return line.ToString();
    }
}
