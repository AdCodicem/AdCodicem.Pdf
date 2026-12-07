namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>Holds what <see cref="RefereeRepairs"/> takes from a referee's standard error to the lines poppler and MuPDF
/// print: what they found wrong in the file, never what they say about the run.</summary>
public class RefereeRepairsTests
{
    [Fact]
    public void Poppler_s_syntax_errors_and_warnings_and_its_reconstruction_are_repairs()
    {
        const string stderr =
            "Syntax Warning: May not be a PDF file (continuing anyway)\n" +
            "Syntax Error (1234): Unknown operator 'Qx'\r\n" +
            "Syntax Error: Couldn't find trailer dictionary\n" +
            "Internal Error: xref num 5 not found but needed, try to reconstruct\n";

        RefereeRepairs.FromPoppler(stderr).Should().Equal(
            "Syntax Warning: May not be a PDF file (continuing anyway)",
            "Syntax Error (1234): Unknown operator 'Qx'",
            "Syntax Error: Couldn't find trailer dictionary",
            "Internal Error: xref num 5 not found but needed, try to reconstruct");
    }

    [Fact]
    public void What_poppler_says_about_the_run_is_no_repair()
    {
        const string stderr =
            "Command Line Error: Incorrect password\n" +
            "I/O Error: Couldn't open file '/output/missing.pdf'\n" +
            "Config Error: No display font for 'Symbol'\n" +
            "Permission Error: Copying of text from this document is not allowed.\n" +
            "  Syntax Error: an indented line is not one poppler prints\n" +
            "\n";

        RefereeRepairs.FromPoppler(stderr).Should().BeEmpty();
    }

    [Fact]
    public void MuPDF_s_warnings_and_errors_of_every_kind_are_repairs_and_nothing_else_is()
    {
        const string stderr =
            "warning: trying to repair broken xref\r\n" +
            "format error: cannot recognize xref format\n" +
            "error: cannot find startxref\n" +
            "Syntax Error: poppler's prefix is not MuPDF's\n" +
            "PDF-1.7\n" +
            "  warning: an indented line is not one MuPDF prints\n" +
            "  error: nor is this one\n" +
            "warning: ... repeated 3 times...\n" +
            "what an error: inside a line says is not MuPDF's prefix\n";

        RefereeRepairs.FromMupdf(stderr).Should().Equal(
            "warning: trying to repair broken xref",
            "format error: cannot recognize xref format",
            "error: cannot find startxref");
    }

    [Fact]
    public void A_referee_that_says_nothing_repaired_nothing()
    {
        RefereeRepairs.FromPoppler(string.Empty).Should().BeEmpty();
        RefereeRepairs.FromMupdf(string.Empty).Should().BeEmpty();
    }
}
