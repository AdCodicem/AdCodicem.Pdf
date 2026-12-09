using System.Globalization;
using System.Text;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// A small signed file with later revisions, for the change classification (M04 slice 7): a catalog, object 1, whose form
/// lists signature field 4 — signed by object 5, over the whole first revision — and text field 6, named <c>Name</c>; the
/// page tree, 2, and its page, 3, which lists both widgets and draws content stream 7 with font 8; <c>/Info</c>, 9.
/// </summary>
internal static class SignedHistory
{
    /// <summary>The page, object 3, as the first revision writes it: <paramref name="annotations"/> its <c>/Annots</c>.</summary>
    public static string Page(string annotations = "[4 0 R 6 0 R]", string contents = "7 0 R") =>
        $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents {contents} /Resources << /Font << /F1 8 0 R >> >> /Annots {annotations} >>";

    /// <summary>The catalog, object 1, as the first revision writes it, with <paramref name="entries"/> after its form.</summary>
    public static string Catalog(string fields = "[4 0 R 6 0 R]", string entries = "") =>
        $"<< /Type /Catalog /Pages 2 0 R /AcroForm << /Fields {fields} /SigFlags 3 >> {entries}>>";

    /// <summary>The text field, object 6, with <paramref name="entries"/>.</summary>
    public static string TextField(string entries = "") =>
        $"<< /FT /Tx /T (Name) /Type /Annot /Subtype /Widget /Rect [10 10 200 30] /P 3 0 R {entries}>>";

    /// <summary>
    /// The first revision, its signature over the whole of it: an approval signature, or, with <paramref name="docMdp"/>, a
    /// certification of that <c>/P</c> (<c>none</c> for one without <c>/TransformParams</c>), its field locking what
    /// <paramref name="fieldLock"/> says; its page <paramref name="page"/>, or <see cref="Page"/>'s.
    /// </summary>
    public static byte[] Signed(string? docMdp = null, string? fieldLock = null, string extraObjects = "", string catalogEntries = "", string contents = "<3082ABCD>", string? root = null, string? page = null)
    {
        var reference = docMdp switch
        {
            null => string.Empty,
            "none" => "/Reference [<< /Type /SigRef /TransformMethod /DocMDP >>]",
            _ => $"/Reference [<< /Type /SigRef /TransformMethod /DocMDP /TransformParams << /Type /TransformParams /P {docMdp} /V /1.2 >> /Data 1 0 R >>]",
        };
        var perms = docMdp is null ? string.Empty : "/Perms << /DocMDP 5 0 R >> ";
        var lockEntry = fieldLock is null ? string.Empty : $"/Lock << /Type /SigFieldLock {fieldLock} >> ";
        var builder = new TestPdfBuilder()
            .WithObject(1, Catalog(entries: perms + catalogEntries))
            .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>")
            .WithObject(3, page ?? Page())
            .WithObject(4, $"<< /FT /Sig /T (Signature1) /Type /Annot /Subtype /Widget /Rect [0 0 0 0] /P 3 0 R /V 5 0 R {lockEntry}>>")
            .WithObject(5, SignedFiles.Dictionary(contents, reference))
            .WithObject(6, TextField())
            .Stream(7, string.Empty, "BT /F1 12 Tf 72 700 Td (Signed text) Tj ET")
            .WithObject(8, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>")
            .WithObject(9, "<< /Producer (First) >>");

        foreach (var (number, body) in Split(extraObjects))
        {
            builder.WithObject(number, body);
        }

        var bytes = builder.BuildClassic(1, trailerEntries: "/Info 9 0 R");

        // A catalog written direct in the trailer, where root says so: the trailer follows the table, so no offset moves.
        if (root is not null)
        {
            bytes = Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(bytes).Replace("/Root 1 0 R", "/Root " + root, StringComparison.Ordinal));
        }

        return SignedFiles.Cover(bytes, bytes.Length);
    }

    /// <summary>
    /// Appends an update that defines <paramref name="objects"/> — <c>number: body</c> lines, a stream's body written
    /// whole — and frees <paramref name="freed"/>, its trailer naming <c>/Info 9 0 R</c>.
    /// </summary>
    public static byte[] Update(byte[] original, string objects, int[]? freed = null, string trailer = "/Info 9 0 R", string root = "1 0 R")
    {
        var text = new StringBuilder(Encoding.Latin1.GetString(original));
        var previous = PreviousStartXRef(text.ToString());
        var offsets = new SortedDictionary<int, long>();

        foreach (var (number, body) in Split(objects))
        {
            offsets[number] = text.Length;
            text.Append(CultureInfo.InvariantCulture, $"{number} 0 obj\n{body}\nendobj\n");
        }

        var at = text.Length;
        text.Append("xref\n");

        foreach (var number in freed ?? [])
        {
            text.Append(CultureInfo.InvariantCulture, $"{number} 1\n0000000000 00001 f \n");
        }

        foreach (var (number, offset) in offsets)
        {
            text.Append(CultureInfo.InvariantCulture, $"{number} 1\n{offset:D10} 00000 n \n");
        }

        var size = Math.Max(SizeOf(text.ToString()), offsets.Count == 0 ? 0 : offsets.Keys.Max() + 1);
        text.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {size} /Root {root} /Prev {previous} {trailer} >>\nstartxref\n{at}\n%%EOF\n");
        return Encoding.Latin1.GetBytes(text.ToString());
    }

    /// <summary>
    /// A stream object's body for <see cref="Update"/>: <paramref name="entries"/> in its dictionary, <paramref name="data"/>,
    /// a single line, its data; its line ends written <c>\n</c>, as an update's lines take them.
    /// </summary>
    public static string Stream(string data, string entries = "") =>
        string.Create(CultureInfo.InvariantCulture, $"<< {entries} /Length {data.Length} >>\\nstream\\n{data}\\nendstream");

    private static IEnumerable<(int Number, string Body)> Split(string objects)
    {
        foreach (var line in objects.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var colon = line.IndexOf(':', StringComparison.Ordinal);
            yield return (int.Parse(line.AsSpan(0, colon), CultureInfo.InvariantCulture), line[(colon + 1)..].Trim().Replace("\\n", "\n", StringComparison.Ordinal));
        }
    }

    private static long PreviousStartXRef(string text)
    {
        var index = text.LastIndexOf("startxref", StringComparison.Ordinal) + "startxref".Length;
        var rest = text[index..].TrimStart();
        return long.Parse(rest[..rest.IndexOfAny(['\r', '\n'])], CultureInfo.InvariantCulture);
    }

    private static int SizeOf(string text)
    {
        var index = text.LastIndexOf("/Size ", StringComparison.Ordinal) + "/Size ".Length;
        var end = text.IndexOfAny([' ', '/', '>', '\r', '\n'], index);
        return int.Parse(text.AsSpan(index, end - index), CultureInfo.InvariantCulture);
    }
}
