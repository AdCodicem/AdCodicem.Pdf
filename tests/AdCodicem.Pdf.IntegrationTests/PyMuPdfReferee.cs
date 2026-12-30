namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>What <c>pymupdf_referee.py</c> says of a document we wrote from one of the corpus.</summary>
internal static class PyMuPdfReferee
{
    /// <summary>
    /// Gives the script's answer to <paramref name="question"/>, about what was written from <paramref name="file"/>. Where it has none,
    /// asks <paramref name="ofInput"/>, about the file as it came: one MuPDF cannot read either says nothing of what we wrote, and the
    /// test is skipped.
    /// </summary>
    public static async Task<string> AskAsync(PythonRefereeContainer referee, string file, string[] ofInput, string[] question)
    {
        var (exitCode, stdout, stderr) = await referee.RunScriptAsync("pymupdf_referee.py", question).ConfigureAwait(false);

        if (exitCode != 0)
        {
            var (alone, _, reason) = await referee.RunScriptAsync("pymupdf_referee.py", ofInput).ConfigureAwait(false);
            Assert.SkipWhen(alone != 0, $"MuPDF cannot read {file} as it came, exit code {alone}: {reason.TrimEnd().Split('\n')[^1]}");
        }

        exitCode.Should().Be(0, $"MuPDF reads {file}, and has to read what was written from it: {stderr}");
        return stdout;
    }
}
