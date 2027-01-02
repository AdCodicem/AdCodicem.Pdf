using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Html.Resources;

namespace AdCodicem.Pdf.Html.Tests.Resources;

/// <summary>What a <c>data:</c> address holds (Fetch Standard, 6).</summary>
public class DataDecoderTests
{
    [Theory]
    [InlineData("data:text/css,a%20b", "text/css", "a b")]
    [InlineData("data:text/css;charset=utf-8,a,b", "text/css", "a,b")]
    [InlineData("data:,a", "text/plain", "a")]
    [InlineData("data:;charset=x,a", "text/plain", "a")]
    [InlineData("data:nonsense,a", "text/plain", "a")]
    [InlineData("data: text/css ,é", "text/css", "é")]
    [InlineData("data:text/css,%C3%A9", "text/css", "é")]
    [InlineData("data:text/css,100%", "text/css", "100%")]
    [InlineData("data:text/css,%4", "text/css", "%4")]
    [InlineData("data:text/css,%4g%g4%aF%", "text/css", "%4g%g4\uFFFD%")]
    [InlineData("data:text/css,", "text/css", "")]
    [InlineData("data:text/css;base64,YWJj", "text/css", "abc")]
    [InlineData("data:text/css;BASE64,YWJjZA==", "text/css", "abcd")]
    [InlineData("data:text/css; base64,YWJjZA", "text/css", "abcd")]
    [InlineData("data:text/css;base64,YWJjZGU=", "text/css", "abcde")]
    [InlineData("data:text/css;base64,YWJjZGU", "text/css", "abcde")]
    [InlineData("data:text/css;base64, YW%20Jj%0AZGU%3D", "text/css", "abcde")]
    [InlineData("data:text/css;base64,YW%09Jj", "text/css", "abc")]
    [InlineData("data:text/css;base64,YW%0CJj", "text/css", "abc")]
    [InlineData("data:text/css;base64,YW%0DJj", "text/css", "abc")]
    [InlineData("data:text/css;base64,YR", "text/css", "a")]
    [InlineData("data:;base64,YQ", "text/plain", "a")]
    [InlineData("data:text/css;base64,", "text/css", "")]
    [InlineData("data:text/css;notbase64,YQ", "text/css", "YQ")]
    [InlineData("data:base64,YQ", "text/plain", "YQ")]
    public void A_data_address_is_decoded(string address, string mediaType, string text)
    {
        var resource = DataDecoder.Decode(new DataAddress(address));

        resource!.MediaType.Should().Be((PdfMediaType)mediaType);
        Encoding.UTF8.GetString(resource.Bytes.Span).Should().Be(text);
    }

    [Theory]
    [InlineData("", "")]
    [InlineData(";charset=utf-8", "utf-8")]
    [InlineData("; CHARSET=utf-8 ;a=b", "utf-8")]
    [InlineData(";a;b=c;charset=x;charset=y", "x")]
    [InlineData(";charset=;charset=y", "y")]
    [InlineData(";a;charset=x", "x")]
    [InlineData(";charset", "")]
    [InlineData(";charset=", "")]
    [InlineData(";charset=\"utf-8\"z;a", "utf-8")]
    [InlineData(";charset=\"utf-8", "utf-8")]
    [InlineData(";a=\";charset=x\";charset=y", "y")]
    [InlineData(";notcharset=x", "")]
    [InlineData(";charset=x;base64", "x")]
    [InlineData(";charset =x;charset=y", "y")]
    [InlineData(";charset=\"ut\\f-8\"", "utf-8")]
    [InlineData(";charset=\"a\\", "a\\")]
    [InlineData(";a=\"\\\";charset=x\";charset=y", "y")]
    [InlineData(";charset=\"\";charset=y", "")]
    [InlineData(";charset=a b;charset=y", "a b")]
    public void The_encoding_of_a_data_address_is_the_first_its_type_names(string parameters, string expected) =>
        DataDecoder.Decode(new DataAddress($"data:text/css{parameters},"))!.Charset.Should().Be(expected);

    [Theory]
    [InlineData("data:text/css")]
    [InlineData("data:")]
    [InlineData("data:text/css;base64,Y")]
    [InlineData("data:text/css;base64,YWJjZ")]
    [InlineData("data:text/css;base64,YQ=")]
    [InlineData("data:text/css;base64,Y===")]
    [InlineData("data:text/css;base64,YQ==YQ==")]
    [InlineData("data:text/css;base64,YW-_")]
    [InlineData("data:text/css;base64,Y-")]
    public void A_data_address_with_no_comma_or_no_base64_is_none(string address) =>
        DataDecoder.Decode(new DataAddress(address)).Should().BeNull();
}
