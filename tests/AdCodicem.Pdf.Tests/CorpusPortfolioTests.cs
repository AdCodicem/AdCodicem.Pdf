using System.Security.Cryptography;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Tests;

/// <summary>M07's portfolios on the corpus (#1121): read as a value, and unpacked into one volume.</summary>
public sealed class CorpusPortfolioTests
{
    private const string Committed = "documents/contract/qpdf-portfolio-fr-folders.pdf";
    private const string Acrobat = "remote/opf-format-corpus/acrobat9-portfolio-signed-3d.pdf";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void A_committed_portfolio_is_read_with_its_fields_folders_and_sort()
    {
        using var document = new PdfReader().Open(Corpus.PathOf(Committed));

        var portfolio = document.Portfolio!;

        portfolio.Members.Select(member => member.ToString()).Should().Equal(
            "Conclusions.pdf", "Décompte.csv", "Contrat de prestation.pdf", "Facture F-2026-0481.pdf", "Reçu numérisé.pdf", "Photographie.jpg");
        portfolio.Sort.Should().ContainSingle().Which.Field.Key.Should().Be("Numero");
        portfolio.InitialMember!.ToString().Should().Be("Conclusions.pdf");
        portfolio.Fields.Should().Contain(field => !field.IsVisible);
        portfolio.Members.Single(member => member.ToString() == "Facture F-2026-0481.pdf").Values["Montant"].Should().Be(new PdfPortfolioNumber(1000) { Prefix = "EUR " });
        document.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void A_committed_portfolio_unpacks()
    {
        using var document = new PdfReader().Open(Corpus.PathOf(Committed));
        var unpacker = new PdfUnpacker();
        using var plan = unpacker.Analyze(document, cancellationToken: Token);
        using var output = new MemoryStream();

        var report = unpacker.Write(plan, output, cancellationToken: Token);

        using var volume = new PdfReader().Open(output.ToArray());
        volume.Pages.Count.Should().Be(plan.PageCount);
        Shown(volume.Outline.Items, 0).Should().Equal(
            "0 Pièce n° 1", "1 Conclusions en demande", "1 Dispositif", "0 Pièces", "1 Pièce n° 2", "1 Pièce n° 3", "1 Constat", "2 Pièce n° 4");
        volume.Attachments.Select(attachment => attachment.Key).Should().BeEquivalentTo("Décompte.csv", "Photographie.jpg");
        Bytes(volume.Attachments).Should().BeEquivalentTo(Bytes(document.Attachments.Where(attachment => attachment.FileName is "Décompte.csv" or "Photographie.jpg")));
        report.Entries.Select(entry => entry.Code).Should().Contain([PdfOperationCode.PortfolioCoverDropped, PdfOperationCode.PortfolioMemberAttached]);
        volume.Diagnostics.Should().BeEmpty();
    }

    [Fact]
    public void Unpacked_twice_a_portfolio_gives_the_same_bytes()
    {
        Unpacked().Should().Equal(Unpacked());

        static byte[] Unpacked()
        {
            using var document = new PdfReader().Open(Corpus.PathOf(Committed));
            var unpacker = new PdfUnpacker(options => options.KeepCoverPages().TitleFrom("Numero"));
            using var plan = unpacker.Analyze(document, cancellationToken: Token);
            using var output = new MemoryStream();
            unpacker.Write(plan, output, cancellationToken: Token);
            return output.ToArray();
        }
    }

    /// <summary>Acrobat 9's portfolio: five PDFs in folder 0, one of them certified, and 3D models among their annotations.</summary>
    [Fact]
    public void The_portfolio_unpacks_into_one_bookmarked_volume()
    {
        Assert.SkipUnless(File.Exists(Corpus.PathOf(Acrobat)), "The remote corpus is not fetched.");
        using var document = new PdfReader().Open(Corpus.PathOf(Acrobat));
        var unpacker = new PdfUnpacker();
        using var plan = unpacker.Analyze(document, cancellationToken: Token);
        using var output = new MemoryStream();

        var report = unpacker.Write(plan, output, cancellationToken: Token);

        using var volume = new PdfReader().Open(output.ToArray());
        plan.Members.Should().HaveCount(5).And.OnlyContain(member => member.Outcome is PdfUnpackedPages);
        volume.Pages.Count.Should().Be(plan.PageCount);
        volume.Outline.Items.Select(item => item.Title).Should().Equal(plan.Members.Select(member => member.Title), "one bookmark a member, none for a top folder");
        report.Entries.Select(entry => entry.Code).Should().Contain(
        [
            PdfOperationCode.PortfolioCoverDropped,
            PdfOperationCode.PortfolioNavigatorIgnored,
            PdfOperationCode.CertificationVoided,
            PdfOperationCode.SignatureNotCarried,
            PdfOperationCode.ActiveContentCarried,
        ]);
        report.Entries.Count(entry => entry.Message.Contains("multimedia annotations", StringComparison.Ordinal)).Should().Be(3, "the members that hold 3D models carry them");
        var original = volume.Attachments.Where(attachment => attachment.Level == PdfAttachmentLevel.Document && attachment.Relationship == PdfAssociatedFileRelationship.Source).Should().ContainSingle().Which;
        Bytes(document.Attachments).Should().Contain(Bytes([original]).Single(), "the certified member is attached as the portfolio held it");
    }

    private static List<string> Bytes(IEnumerable<PdfAttachment> attachments)
    {
        var hashes = new List<string>();

        foreach (var attachment in attachments)
        {
            using var stream = attachment.OpenRead();
            hashes.Add(Convert.ToHexString(SHA256.HashData(stream)));
        }

        return hashes;
    }

    private static IEnumerable<string> Shown(IReadOnlyList<PdfOutlineItem> items, int depth) =>
        items.SelectMany(item => (string[])[$"{depth} {item.Title}", .. Shown(item.Children, depth + 1)]);
}
