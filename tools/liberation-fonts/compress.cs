// Writes the twelve faces of a Liberation release into src/AdCodicem.Pdf.Fonts/Faces, each its own bytes compressed with
// Brotli and nothing else (ADR 73). Run from the repository's root, on the folder the release's archive unpacks to:
//
//     dotnet run tools/liberation-fonts/compress.cs -- path/to/liberation-fonts-ttf-2.1.5
//
// LiberationFontTests holds each file, once decompressed, to the release's SHA-256.
using System.IO.Compression;

var source = args is [var folder] ? folder : throw new ArgumentException("Give the folder the release's archive unpacks to.");

foreach (var path in Directory.GetFiles(source, "*.ttf").Order(StringComparer.Ordinal))
{
    var face = File.ReadAllBytes(path);
    var compressed = new byte[BrotliEncoder.GetMaxCompressedLength(face.Length)];

    if (!BrotliEncoder.TryCompress(face, compressed, out var written, quality: 11, window: 24))
    {
        throw new InvalidOperationException($"{path} could not be compressed.");
    }

    File.WriteAllBytes(Path.Combine("src", "AdCodicem.Pdf.Fonts", "Faces", Path.GetFileName(path) + ".br"), compressed.AsSpan(0, written));
    Console.WriteLine($"{Path.GetFileName(path)}  {face.Length}  {written}");
}
