using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.TestSupport;

namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M06's tenth slice held to pyHanko: a volume merged from signed and certified parts (<see cref="SignedVolume"/>) holds no
/// signature pyHanko can validate, and the original attached to each signed part validates as its source does, every
/// signature intact. A copy of pages holds no signature dictionary at all, which qpdf counts through every object.
/// </summary>
[Collection(PythonRefereeCollection.Name)]
public class SignedPartRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    private readonly PyHankoReferee _pyHanko = new(referee);
    private readonly PikepdfReferee _pikepdf = new(referee);

    [Fact]
    public async Task No_signature_in_a_merged_volume_is_reported_valid()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var volume = SignedVolume.Write(output, "signed-volume-carried.pdf");

        // pyHanko reads the signatures the form's fields hold, and finds none to validate, none it could call valid; pdfsig,
        // which reads the widgets of the pages too, finds each of them unsigned (AttachedOriginalRefereeTests).
        (await _pyHanko.IntegrityAsync(volume)).Should().BeEmpty();
    }

    [Fact]
    public async Task Each_attached_original_validates_as_intact()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        var volume = SignedVolume.Write(output, "signed-volume-attached.pdf");
        var attached = await _pyHanko.AttachedAsync(volume);

        attached.Select(file => file.Name).Should().BeEquivalentTo(SignedVolume.Signed.Select(Path.GetFileName));

        foreach (var file in SignedVolume.Signed)
        {
            var original = attached.Single(attachment => attachment.Name == Path.GetFileName(file));
            original.Length.Should().Be(new FileInfo(Corpus.PathOf(file)).Length, $"{file} is attached whole");
            original.Signatures.Should().NotBeEmpty().And.OnlyContain(signature => signature.Intact && signature.Valid, $"each signature of {file} covers its original");
            original.Signatures.Should().Equal(await _pyHanko.IntegrityAsync(file), $"the original of {file} validates as the file itself does");
        }
    }

    /// <summary>
    /// The signed documents of the volume, and one whose signatures no reader of its form finds — the kid of a field an action
    /// names, a widget written direct whose type is inherited (#925, #1014) —: qpdf finds signatures in each, none in its copy.
    /// </summary>
    [Fact]
    public async Task No_copy_of_the_pages_of_a_signed_document_holds_a_signature_dictionary()
    {
        Assert.SkipWhen(referee.Unavailable is not null, referee.Unavailable ?? string.Empty);
        const string Signature = "<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /adbe.pkcs7.detached /ByteRange [0 10 20 30] /Contents <00> >>";
        var loose = output.PathOf("signatures-out-of-the-form.pdf");
        await File.WriteAllBytesAsync(
            loose,
            new TestPdfBuilder()
                .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
                .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 9 9] >>")
                .WithObject(3, $"<< /Type /Page /Parent 2 0 R /Annots [4 0 R << /Subtype /Widget /Rect [0 0 1 1] /Parent 5 0 R /V {Signature} >>] >>")
                .WithObject(4, "<< /Subtype /Widget /FT /Btn /Rect [0 0 1 1] /A << /S /ResetForm /Fields [5 0 R] >> >>")
                .WithObject(5, $"<< /FT /Sig /T (P) /Kids [<< /T (Kid) /V {Signature} >>] >>")
                .BuildClassic(rootNumber: 1),
            TestContext.Current.CancellationToken);
        string[] sources = [.. SignedVolume.Signed.Select(Corpus.PathOf), loose];
        var copies = new List<string>();

        foreach (var source in sources)
        {
            using var document = new PdfReader().Open(source, cancellationToken: TestContext.Current.CancellationToken);
            var copy = output.PathOf($"copied-{Path.GetFileName(source)}");
            await using var stream = File.Create(copy);
            // The first is certified: an extraction copies it where the caller allows the certification voided.
            var options = new PdfSaveOptions { Signatures = PdfSignaturePolicy.AllowInvalidatingSignatures };
            PdfPageIndex[] pages = [.. Enumerable.Range(0, document.Pages.Count).Select(page => (PdfPageIndex)page)];
            _ = document.Pages.Extract(stream, pages, options, cancellationToken: TestContext.Current.CancellationToken);
            copies.Add(copy);
        }

        (await _pikepdf.SignatureDictionariesAsync(sources)).Should().OnlyContain(count => count > 0, "each source is signed");
        (await _pikepdf.SignatureDictionariesAsync(copies)).Should().OnlyContain(count => count == 0);
    }
}
