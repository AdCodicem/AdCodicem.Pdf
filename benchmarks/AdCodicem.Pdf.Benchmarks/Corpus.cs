namespace AdCodicem.Pdf.Benchmarks;

/// <summary>Finds the committed corpus the benchmarks read real documents from.</summary>
internal static class Corpus
{
    /// <summary>Gets the corpus directory, <c>tests/corpus</c> under the repository root.</summary>
    public static string Root
    {
        get
        {
            // BenchmarkDotNet runs each benchmark from a generated project under bin/, so the repository is found
            // by walking up to the solution file rather than from a fixed relative path.
            for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            {
                if (File.Exists(Path.Combine(directory.FullName, "AdCodicem.Pdf.slnx")))
                {
                    return Path.Combine(directory.FullName, "tests", "corpus");
                }
            }

            throw new DirectoryNotFoundException("The repository root (AdCodicem.Pdf.slnx) was not found above " + AppContext.BaseDirectory);
        }
    }
}
