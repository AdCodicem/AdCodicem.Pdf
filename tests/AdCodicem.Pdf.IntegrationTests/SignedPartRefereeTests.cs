namespace AdCodicem.Pdf.IntegrationTests;

/// <summary>
/// M06's tenth slice held to pyHanko: a volume merged from signed and certified parts (<see cref="SignedVolume"/>) holds no
/// signature pyHanko can validate, and the original attached to each signed part validates as its source does, every
/// signature intact.
/// </summary>
[Collection(PythonRefereeCollection.Name)]
public class SignedPartRefereeTests(PythonRefereeContainer referee, RefereeOutput output)
{
    private readonly PyHankoReferee _pyHanko = new(referee);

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
}
