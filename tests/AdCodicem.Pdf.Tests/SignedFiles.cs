using System.Globalization;
using System.Text;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// Small files shaped as signed ones: a signature field whose value, object 5, writes a <c>/ByteRange</c> of fixed width
/// patched once the file is built, as a signing tool patches it, to leave out exactly the dictionary's own <c>/Contents</c>.
/// </summary>
internal static class SignedFiles
{
    /// <summary>The room a range of four values takes, each ten digits wide.</summary>
    public const string RangeSlot = "[0000000000 0000000000 0000000000 0000000000]";

    /// <summary>The signature dictionary's entries before its <c>/ByteRange</c>.</summary>
    public const string Head = "/Type /Sig /Filter /Adobe.PPKLite /SubFilter /adbe.pkcs7.detached";

    /// <summary>A catalog with one signature field, object 4, whose value is object 5.</summary>
    public static TestPdfBuilder Builder(string catalogEntries = "/AcroForm << /Fields [4 0 R] >>", string field = "<< /FT /Sig /T (Signature1) /V 5 0 R >>") =>
        new TestPdfBuilder()
            .WithObject(1, $"<< /Type /Catalog /Pages 2 0 R {catalogEntries} >>")
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] >>")
            .WithObject(4, field);

    /// <summary>
    /// A signature dictionary whose range is the slot to patch and whose <c>/Contents</c> is <paramref name="contents"/>, with
    /// <paramref name="entries"/> after it.
    /// </summary>
    public static string Dictionary(string contents = "<3082ABCD>", string entries = "") =>
        $"<< {Head} /ByteRange {RangeSlot} /Contents {contents} {entries}>>";

    /// <summary>A file signed over its whole length: object 5 is <see cref="Dictionary"/>, its range patched to cover the file.</summary>
    public static byte[] WholeFile(string contents = "<3082ABCD>", string entries = "")
    {
        var bytes = Builder().WithObject(5, Dictionary(contents, entries)).BuildClassic(1);
        return Cover(bytes, bytes.Length);
    }

    /// <summary>
    /// Patches the first range slot of <paramref name="bytes"/> to leave out the first <c>/Contents</c> string after it and to
    /// cover up to <paramref name="end"/>.
    /// </summary>
    public static byte[] Cover(byte[] bytes, long end)
    {
        var (start, stop) = ContentsOf(bytes);
        return Patch(bytes, 0, start, stop, end - stop);
    }

    /// <summary>Where the first <c>/Contents</c> string after the first range starts and ends, its delimiters included.</summary>
    public static (int Start, int End) ContentsOf(byte[] bytes)
    {
        var text = Encoding.Latin1.GetString(bytes);
        var slot = text.IndexOf("/ByteRange [", StringComparison.Ordinal);
        var start = text.IndexOf('<', text.IndexOf("/Contents", slot, StringComparison.Ordinal));
        var end = text.IndexOf('>', start) + 1;
        return (start, end);
    }

    /// <summary>Writes four values into the first range slot of <paramref name="bytes"/>.</summary>
    public static byte[] Patch(byte[] bytes, long a, long b, long c, long d)
    {
        var text = Encoding.Latin1.GetString(bytes);
        var slot = text.IndexOf("/ByteRange [", StringComparison.Ordinal) + "/ByteRange ".Length;
        var values = string.Create(CultureInfo.InvariantCulture, $"[{a:D10} {b:D10} {c:D10} {d:D10}]");
        values.Length.Should().Be(RangeSlot.Length, "a patched range keeps every offset in place");
        var patched = (byte[])bytes.Clone();
        Encoding.ASCII.GetBytes(values).CopyTo(patched, slot);
        return patched;
    }
}
