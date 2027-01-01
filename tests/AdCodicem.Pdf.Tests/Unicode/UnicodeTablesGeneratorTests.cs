using AdCodicem.Pdf.UnicodeTables;

namespace AdCodicem.Pdf.Tests.Unicode;

/// <summary>The committed tables of Unicode are what their generator makes of the vendored files (ADR 44).</summary>
public class UnicodeTablesGeneratorTests
{
    [Fact]
    public void The_committed_tables_are_what_the_generator_writes()
    {
        var files = Generator.Generate(Generator.FindRepository(AppContext.BaseDirectory));

        files.Should().HaveCount(7);

        foreach (var (path, text) in files)
        {
            (File.ReadAllText(path).ReplaceLineEndings("\n") == text).Should().BeTrue(
                $"{Path.GetFileName(path)} is what `dotnet run --project tools/AdCodicem.Pdf.UnicodeTables -- generate` writes");
        }
    }
}
