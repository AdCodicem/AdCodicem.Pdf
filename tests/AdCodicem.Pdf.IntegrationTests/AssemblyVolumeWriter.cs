using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Writes a volume of <see cref="AssemblyVolumes"/>: its documents merged by the library, every page of each.</summary>
internal static class AssemblyVolumeWriter
{
    /// <summary>Merges <paramref name="files"/>, corpus-relative, into <paramref name="path"/>, and gives the path.</summary>
    public static string Merge(IReadOnlyList<string> files, string path)
    {
        var sources = new List<PdfDocument>();

        try
        {
            foreach (var file in files)
            {
                sources.Add(new PdfReader(CorpusOptions.For(Corpus.Get(file))).Open(Corpus.PathOf(file)));
            }

            var parts = new PageAssemblyWriter.Part[sources.Count];

            for (var part = 0; part < parts.Length; part++)
            {
                parts[part] = new(sources[part], [.. Enumerable.Range(0, sources[part].Pages.Count)]);
            }

            using var stream = File.Create(path);
            _ = PageAssemblyWriter.Write(parts, stream, null, default);
            return path;
        }
        finally
        {
            foreach (var source in sources)
            {
                source.Dispose();
            }
        }
    }
}
