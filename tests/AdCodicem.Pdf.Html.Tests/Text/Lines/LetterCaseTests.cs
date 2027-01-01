namespace AdCodicem.Pdf.Html.Tests.Text.Lines;

/// <summary>The case a style asks for. What is expected is what Chromium shows.</summary>
public sealed class LetterCaseTests
{
    [Theory]
    [InlineData("none", "", "Straße ǆ", "Straße ǆ")]
    [InlineData("uppercase", "", "facture n° 3 — été", "FACTURE N° 3 — ÉTÉ")]
    [InlineData("uppercase", "", "Straße ﬁn ŉ", "STRASSE FIN ʼN")]
    [InlineData("uppercase", "", "𐐨 x", "𐐀 X")]
    [InlineData("uppercase", "tr", "istanbul ılık", "İSTANBUL ILIK")]
    [InlineData("uppercase", "az-Latn", "i", "İ")]
    [InlineData("uppercase", "", "i ı", "I I")]
    [InlineData("uppercase", "el", "Μάιος ρολόι ή ΐ ΰ άϋλος ώρα έως όρος ύλη ίσως ήρθε", "ΜΑΪΟΣ ΡΟΛΟΪ Ή Ϊ Ϋ ΑΫΛΟΣ ΩΡΑ ΕΩΣ ΟΡΟΣ ΥΛΗ ΙΣΩΣ ΗΡΘΕ")]
    [InlineData("uppercase", "", "Μάιος", "ΜΆΙΟΣ")]
    [InlineData("lowercase", "", "ÉTÉ 𐐀", "été 𐐨")]
    [InlineData("lowercase", "", "ΟΔΟΣ ΣΑΣ Σ ΟΔΟΣ.", "οδος σας σ οδος.")]
    [InlineData("lowercase", "tr", "ISTANBUL İL", "ıstanbul il")]
    [InlineData("lowercase", "", "İ", "i\u0307")]
    [InlineData("capitalize", "", "l'été de noël: 3rd “quoted” a-b c_d _e x.y", "L'été De Noël: 3rd “Quoted” A-B C_d _E X.Y")]
    [InlineData("capitalize", "", "ǆ ǉ ǌ ǳ ßa ﬁn", "ǅ ǈ ǋ ǲ Ssa Fin")]
    [InlineData("capitalize", "nl", "ijsland bijna IJ", "IJsland Bijna IJ")]
    [InlineData("capitalize", "", "ijsland", "Ijsland")]
    [InlineData("capitalize", "", "\u00ADword a\u00ADb a\u200Bb", "\u00ADWord A\u00ADb A\u200BB")]
    [InlineData("capitalize", "", "日a 本b 한c", "日A 本B 한C")]
    [InlineData("full-width", "", "abc", "abc")]
    [InlineData("capitalize", "", "ŉa ᾳα ẖa ﬅ ﬆa ᾀα", "ʼNa ᾼα H̱a St Sta ᾈα")]
    [InlineData("capitalize", "", "ǅa Ǆa ǈa Ǉa ǋa Ǌa ǲa Ǳa", "ǅa ǅa ǈa ǈa ǋa ǋa ǲa ǲa")]
    [InlineData("capitalize", "", "𝐀a कीa a\u20DDb", "𝐀a कीa A\u20DDb")]
    [InlineData("lowercase", "", "𝐀Σ Σ𝐀 ΑΣ\u0301 ΑΣ\u0301Α ΑΣ本 本Σ ΑΣ'Α Α'Σ Α.Σ", "𝐀ς σ𝐀 ας\u0301 ασ\u0301α ας本 本σ ασ'α α'ς α.ς")]
    [InlineData("uppercase", "el", "άι άυ ΆΙ ΆΥ αι ΐι ήλιος ή. ήτοι", "ΑΪ ΑΫ ΑΪ ΑΫ ΑΙ ΪΙ ΗΛΙΟΣ Ή. ΗΤΟΙ")]
    public void A_text_is_in_the_case_its_style_asks_for(string transform, string language, string text, string shown) =>
        LineBench.Break($"<div lang=\"{language}\" style=\"text-transform: {transform}; white-space: nowrap\">{text}</div>").Should().Be(shown);

    /// <summary>A word goes on from an element to the next.</summary>
    [Fact]
    public void A_word_in_several_elements_has_one_capital() =>
        LineBench.Break("<div style=\"text-transform: capitalize\">wo<b>rd</b> <i>an</i>other <b style=\"text-transform: none\">n</b>one <img style=\"width: 3px\">x</div>").Should().Be("Word Another none #X");

    /// <summary>A half of a letter of two units is no letter.</summary>
    [Theory]
    [InlineData("uppercase")]
    [InlineData("lowercase")]
    [InlineData("capitalize")]
    public void A_broken_letter_stays_as_it_is(string transform) => LineBench.Break($"<div style=\"text-transform: {transform}; white-space: nowrap\">\uD801 \uDC28</div>").Should().HaveLength(3);

    /// <summary>A capital of several letters is one letter of the document: no line ends in it, and the next line starts at the letter after it.</summary>
    [Fact]
    public void A_capital_of_several_letters_is_never_cut()
    {
        LineBench.Break("<div style=\"text-transform: uppercase; width: 1px; overflow-wrap: anywhere\">aßb ﬃ</div>").Should().Be("A|SS|B|FFI");

        using var bench = new LineBench();
        bench.LinesIn("<div style=\"text-transform: uppercase; width: 1px; overflow-wrap: anywhere\">aßb ﬃ</div>")
            .Select(static line => ((AdCodicem.Pdf.Html.Layout.LineFragment)line.Fragment).Next.Text).Should().Equal(1, 2, 4, 6);
    }

    /// <summary>Half of a character is no letter, and does not start a word.</summary>
    [Fact]
    public void Half_of_a_character_has_no_case()
    {
        LineBench.Break("<div style=\"text-transform: capitalize\">\uD800a \uDC00b</div>").Should().Be("\uD800A \uDC00B");
        LineBench.Break("<div style=\"text-transform: lowercase\">Α\uD800Σ ΑΣ\uD800</div>").Should().Be("α\uD800ς ας\uD800");
    }
}
