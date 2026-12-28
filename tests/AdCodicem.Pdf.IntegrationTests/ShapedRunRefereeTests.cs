namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>The runs of glyphs the tests draw are what HarfBuzz makes of their texts: the script that wrote them writes them again.</summary>
[Collection(PythonRefereeCollection.Name)]
public class ShapedRunRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    [Fact]
    public async Task The_committed_runs_are_what_harfbuzz_makes_of_their_texts()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var fonts = Path.GetDirectoryName(TestFonts.PathOf(ShapedRuns.File))!;
        var directory = Directory.CreateDirectory(output.PathOf($"shaped-{Guid.NewGuid():N}")).FullName;
        File.Copy(Path.Combine(fonts, "build", "shape_runs.py"), Path.Combine(directory, "shape_runs.py"));

        foreach (var file in TestFonts.Faces.Select(face => face.File).Distinct())
        {
            File.Copy(TestFonts.PathOf(file), Path.Combine(directory, file));
        }

        var mounted = referee.Map(directory);
        var (exitCode, runs, errors) = await referee.RunAsync(PythonRefereeContainer.Python, "-I", $"{mounted}/shape_runs.py", mounted);

        exitCode.Should().Be(0, errors);
        runs.Should().Be(await File.ReadAllTextAsync(TestFonts.PathOf(ShapedRuns.File), TestContext.Current.CancellationToken));
    }
}
