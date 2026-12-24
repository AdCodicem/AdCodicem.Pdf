using System.Globalization;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>M07's links between pieces on the corpus: those a split makes lead from a part's file to another's, and those of files assembled lead into the volume, read by pikepdf and pdf.js.</summary>
[Collection(PythonRefereeCollection.Name)]
public class CorpusLinkTests(PythonRefereeContainer referee, PdfJsRefereeContainer viewer, RefereeOutput output) : IClassFixture<PdfJsRefereeContainer>
{
    [Fact]
    public async Task Links_across_parts_become_remote_and_come_back_on_reassembly()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        const string file = "vendor/opf-format-corpus/pdfmaker707-word-va-esig-developer-guide.pdf";
        var pikepdf = new PikepdfReferee(referee);
        var source = (await pikepdf.NavigationAsync(Corpus.PathOf(file)))[0].View;
        var parts = CorpusSplitTests.Split(output, file, PdfSplitStrategy.ByOutline(), "links");
        string[] paths = [.. parts.Select(part => part.Path)];
        var internals = await pikepdf.NavigationAsync(paths);
        var remotes = await pikepdf.RemoteLinksAsync(paths);
        var holder = new Dictionary<int, int>();

        foreach (var (part, _) in parts)
        {
            foreach (var page in part.Pages)
            {
                holder.Add((int)page, part.Index);
            }
        }

        var (crossing, total) = (0, 0);

        for (var at = 0; at < parts.Count; at++)
        {
            var pages = parts[at].Part.Pages;
            remotes[at].Problems.Should().Be(0, parts[at].Part.Title);
            var remote = remotes[at].Links.ToLookup(link => link.Page);

            for (var page = 0; page < pages.Count; page++)
            {
                var across = remote[page].GetEnumerator();
                var (before, after) = (source.Links[(int)pages[page]], internals[at].View.Links[page]);
                after.Should().HaveCount(before.Count, "no link is lost");

                for (var link = 0; link < before.Count; link++)
                {
                    if (before[link].Page is not { } target)
                    {
                        after[link].Should().Be(before[link]);
                        continue;
                    }

                    total++;
                    var held = holder[target];

                    if (held == at)
                    {
                        after[link].Page.Should().Be(target - (int)pages[0]);
                        continue;
                    }

                    crossing++;
                    across.MoveNext().Should().BeTrue("the link leads to another file");
                    across.Current.File.Should().Be(parts[held].Part.FileName);
                    remotes[held].Names.Should().Contain(across.Current.Name!, target - (int)parts[held].Part.Pages[0]);
                }

                across.MoveNext().Should().BeFalse();
            }
        }

        total.Should().Be(80);
        crossing.Should().BeGreaterThan(0);

        var (volume, report) = Assemble("reassembled", parts.Select(part => (part.Path, part.Part.FileName)));
        var (whole, problems, _) = (await pikepdf.NavigationAsync(volume))[0];
        problems.Should().Be(0);
        whole.Links.Should().BeEquivalentTo(source.Links, options => options.WithStrictOrdering(), "every link opens the page it did before the split");
        report.Entries.Where(entry => entry.Code == PdfOperationCode.LinkMadeInternal && entry.PageIndex is not null).Should().HaveCount(crossing);
        report.Entries.Should().NotContain(entry => entry.Code == PdfOperationCode.LinkDestinationMissing || entry.Code == PdfOperationCode.LinkUnresolved);

        Assert.SkipWhen(viewer.Unavailable is not null, viewer.Unavailable ?? string.Empty);
        var views = await new PdfJsReferee(viewer).NavigationAsync(paths);

        for (var at = 0; at < parts.Count; at++)
        {
            views[at].Links.SelectMany(links => links).Count(link => link.Uri is { } uri && parts.Any(part => uri.StartsWith(part.Part.FileName + "#", StringComparison.Ordinal)))
                .Should().Be(remotes[at].Links.Count, string.Create(CultureInfo.InvariantCulture, $"pdf.js opens the same files from part {at + 1}"));
        }
    }

    [Fact]
    public async Task A_link_to_another_piece_becomes_internal()
    {
        const string folder = "vendor/opf-format-corpus/";
        var (volume, report) = Assemble("launched", [
            (Corpus.PathOf(folder + "pdfmaker9-word-distiller-external-link.pdf"), "external-link.pdf"),
            (Corpus.PathOf(folder + "pdfmaker9-word-distiller-pdfa1b-test-document.pdf"), "text_only_pdfa1b.pdf")]);

        report.Entries.Should().ContainSingle(entry => entry.Code == PdfOperationCode.LinkMadeInternal);
        await OpensAsync(volume, [[1], .. Pages(volume, from: 1)]);
    }

    [Fact]
    public async Task Remote_links_between_pieces_become_internal()
    {
        string[] pieces = ["libreoffice-linked-pleading-fr.pdf", "libreoffice-linked-contract-fr.pdf", "chromium-linked-letter-fr.pdf"];
        var (volume, report) = Assemble("linked", pieces.Select(Piece));
        var (explicitly, explicitReport) = Assemble("linked-by-page", [(Corpus.PathOf("documents/contract/qpdf-linked-pleading-fr-page-destinations.pdf"), pieces[0]), Piece(pieces[1]), Piece(pieces[2])]);

        // The pleading's pages are 0 and 1, the contract's 2 to 4, the letter's 5 and 6. LibreOffice writes a link to a page as
        // a name no document defines, page3D2, which is read as the page it tells: the links open what explicit ones do.
        await OpensAsync(volume, [[2, null, 6, 4, 3], [], [], [4], [1], [3, 4], [0]]);
        await OpensAsync(explicitly, [[2, null, 6, 4, 3], [], [], [4], [1], [3, 4], [0]]);
        Codes(report).Should().Equal((PdfOperationCode.LinkMadeInternal, 8), (PdfOperationCode.LinkDestinationMissing, 0), (PdfOperationCode.LinkUnresolved, 1));
        Codes(explicitReport).Should().Equal((PdfOperationCode.LinkMadeInternal, 8), (PdfOperationCode.LinkDestinationMissing, 0), (PdfOperationCode.LinkUnresolved, 1));
        report.Entries.Single(entry => entry.Code == PdfOperationCode.LinkUnresolved).Message.Should().Contain("'constat-a-venir.pdf'");

        static (string, string) Piece(string name) => (Corpus.PathOf("documents/contract/" + name), name);

        static IEnumerable<(PdfOperationCode, int)> Codes(PdfOperationReport report) =>
            new[] { PdfOperationCode.LinkMadeInternal, PdfOperationCode.LinkDestinationMissing, PdfOperationCode.LinkUnresolved }
                .Select(code => (code, report.Entries.Count(entry => entry.Code == code)));
    }

    /// <summary>Checks that the links of each page of <paramref name="volume"/> open the page given, null for none of its own, in pikepdf and in pdf.js.</summary>
    private async Task OpensAsync(string volume, int?[][] opens)
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var (view, problems, _) = (await new PikepdfReferee(referee).NavigationAsync(volume))[0];
        problems.Should().Be(0);
        Opened(view).Should().BeEquivalentTo(opens, options => options.WithStrictOrdering());

        Assert.SkipWhen(viewer.Unavailable is not null, viewer.Unavailable ?? string.Empty);
        Opened((await new PdfJsReferee(viewer).NavigationAsync(volume))[0]).Should().BeEquivalentTo(opens, options => options.WithStrictOrdering());

        static IEnumerable<IEnumerable<int?>> Opened(NavigationView view) => view.Links.Select(links => links.Select(link => link.Page));
    }

    /// <summary>No link, for each page of <paramref name="volume"/> from <paramref name="from"/> on.</summary>
    private static IEnumerable<int?[]> Pages(string volume, int from)
    {
        using var document = new PdfReader().Open(volume);
        return [.. Enumerable.Repeat(Array.Empty<int?>(), document.Pages.Count - from)];
    }

    /// <summary>Assembles <paramref name="pieces"/>, each a file and the name the others link to it by.</summary>
    private (string Path, PdfOperationReport Report) Assemble(string name, IEnumerable<(string Path, string Name)> pieces)
    {
        var assembler = new PdfAssembler();
        var path = output.PathOf($"pieces-{name}.pdf");
        using var file = File.Create(path);
        return (path, assembler.Write(assembler.Analyze([.. pieces.Select(piece => PdfAssemblyPart.FromFile(piece.Path, part => part.KnownAs(piece.Name)))]), file));
    }
}
