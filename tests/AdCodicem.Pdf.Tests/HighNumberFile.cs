namespace AdCodicem.Pdf.Tests;

/// <summary>
/// A one-page file that carries one attachment, <c>a.txt</c>, and whose cross-reference stream names an object of a high
/// number and declares a size: an incremental update numbers its own objects above both, and finds no number left where they
/// reach the last there is.
/// </summary>
internal static class HighNumberFile
{
    /// <summary>The file, its stream naming object <paramref name="high"/> and declaring <paramref name="size"/>.</summary>
    public static byte[] Of(int high, long size)
    {
        var file = new MemoryStream();
        var offsets = new List<long>();

        Write("%PDF-1.5\n");
        Object("1 0 obj\n<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles << /Names [(a.txt) 4 0 R] >> >> >>\nendobj\n");
        Object("2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n");
        Object("3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 800] >>\nendobj\n");
        Object("4 0 obj\n<< /Type /Filespec /F (a.txt) /UF (a.txt) /EF << /F 5 0 R >> >>\nendobj\n");
        Object("5 0 obj\n<< /Type /EmbeddedFile /Length 5 >>\nstream\nhello\nendstream\nendobj\n");
        var highAt = file.Position;
        Write($"{high} 0 obj\nnull\nendobj\n");
        var stream = file.Position;
        offsets.Add(stream);
        offsets.Add(highAt);
        var rows = new List<byte> { 0, 0, 0, 0, 0, 0xFF, 0xFF };

        foreach (var offset in offsets)
        {
            rows.AddRange([1, (byte)(offset >> 24), (byte)(offset >> 16), (byte)(offset >> 8), (byte)offset, 0, 0]);
        }

        Write($"6 0 obj\n<< /Type /XRef /Size {size} /W [1 4 2] /Index [0 7 {high} 1] /Root 1 0 R /Length {rows.Count} >>\nstream\n");
        file.Write([.. rows]);
        Write($"\nendstream\nendobj\nstartxref\n{stream}\n%%EOF\n");
        return file.ToArray();

        void Object(string text)
        {
            offsets.Add(file.Position);
            Write(text);
        }

        void Write(string text) => file.Write(System.Text.Encoding.ASCII.GetBytes(text));
    }
}
