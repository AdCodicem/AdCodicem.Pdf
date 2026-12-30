using System.Globalization;
using AdCodicem.Pdf.Barcodes;

namespace AdCodicem.Pdf.Tests.Barcodes;

/// <summary>What GS1's dictionary has checked of a value: each linter on what it takes, at its bounds, and on what it refuses, with the place it says.</summary>
/// <remarks>Each goes through an Application Identifier that has it. A value's place counts from its first character.</remarks>
public class Gs1LintersTests
{
    private const string Sscc = "(00)395011015300000011";
    private const string Gtin = "(01)09506000134352";
    private const string Patient = "(8018)950110153000000014";

    [Theory]
    [InlineData(Gtin)]                                              // csum, gcppos2
    [InlineData(Sscc)]
    [InlineData("(8013)1987654Ad4X4bL5ttr2310c2K")]                 // csumalpha, the example of the General Specifications, 7.9.5; gcppos1
    [InlineData("(8013)9506ZLQ")]
    [InlineData(Sscc + "(4309)18000000003600000000")]               // latitude, longitude
    [InlineData(Sscc + "(4309)00000000000000000000")]
    [InlineData(Sscc + "(4300)A%20B%aF")]                           // pcenc
    [InlineData(Sscc + "(4321)0(4322)1")]                           // yesno
    [InlineData(Sscc + "(4324)0001010000")]                         // yymmd0, hhmi9999
    [InlineData(Sscc + "(4324)0012002359")]
    [InlineData(Sscc + "(4324)0002299999")]
    [InlineData(Sscc + "(4326)240229")]                             // yymmdd
    [InlineData(Sscc + "(4330)000123-")]                            // hyphen
    [InlineData(Sscc + "(4330)000123")]
    [InlineData(Sscc + "(4307)FR(4308)33612345678")]                // iso3166alpha2
    [InlineData(Sscc + "(7041)BME")]                                // packagetype
    [InlineData(Gtin + "(7003)2002290000")]                         // hhmi
    [InlineData(Gtin + "(7011)200229")]
    [InlineData(Gtin + "(422)250")]                                 // iso3166
    [InlineData(Gtin + "(7030)999A")]                               // iso3166999
    [InlineData(Gtin + "(7030)004A")]
    [InlineData("(7040)1ABC")]                                      // importeridx
    [InlineData("(7040)1AB-")]
    [InlineData("(7040)1AB_")]
    [InlineData(Gtin + "(3932)97812")]                              // iso4217, and what (3932) needs, below
    [InlineData(Patient + "(7241)01")]                              // mediatype
    [InlineData(Patient + "(7241)99")]
    [InlineData(Patient + "(7250)19000228")]                        // yyyymmdd
    [InlineData(Patient + "(7250)00000229")]
    [InlineData(Patient + "(7250)99991231")]                        // the date of who has none
    [InlineData(Patient + "(7250)96000229")]
    [InlineData(Patient + "(7252)9")]                               // iso5218
    [InlineData(Patient + "(7259)SMITH(7258)1/1")]                  // posinseqslash
    [InlineData(Patient + "(7259)SMITH(7258)2/9")]
    [InlineData(Gtin + "(8001)00010000100190")]                     // nonzero, winding
    [InlineData("(8003)09506000134352")]                            // zero
    [InlineData("(8006)095060001343520202")]                        // pieceoftotal
    [InlineData("(8006)095060001343520199")]
    [InlineData("(415)9506000134352(8020)A(8007)GB82WEST12345698765432")] // iban
    [InlineData("(415)9506000134352(8020)A(8007)XK051212012345678906")]
    [InlineData("(415)9506000134352(8020)A(8007)FR411234567")]                  // eleven characters, the fewest
    [InlineData(Gtin + "(8008)20022923")]                           // hh, mi, ss
    [InlineData(Gtin + "(8008)200229235959")]
    [InlineData("(8010)9506ABC(8011)1")]                            // nozeroprefix
    [InlineData(Gtin + "(21)1(8030)QQ")]                            // base64url
    [InlineData(Gtin + "(21)1(8030)QQ==")]
    [InlineData(Gtin + "(21)1(8030)QUI=")]
    [InlineData(Gtin + "(21)1(8030)-_-_")]
    public void A_value_its_linters_take_is_taken(string text)
    {
        // An amount in a currency is for a trade item of variable measure.
        text = text.Contains("(3932)", StringComparison.Ordinal) ? text + "(3100)000001" : text;

        Gs1Data.Parse(text).Text.Should().Be(text);
    }

    [Theory]
    [InlineData("(01)09506000134353", 13, "check digit of these digits is 2, and 3")]
    [InlineData("(8013)1987654Ad4X4bL5ttr2310cK2", 23, "check characters are 2K, and K2")]
    [InlineData("(8013)A", 1, "ends with two check characters")]
    [InlineData("(8013)987", 1, "check characters are")]
    [InlineData("(8010)950", 3, "company prefix, 4 digits")]
    [InlineData("(8010)950A", 3, "company prefix, 4 digits")]
    [InlineData("(8010)A506", 0, "company prefix, 4 digits")]
    [InlineData(Sscc + "(4309)18000000010000000000", 0, "latitude is 1800000000 at most")]
    [InlineData(Sscc + "(4309)00000000003600000001", 10, "longitude is 3600000000 at most")]
    [InlineData(Sscc + "(4300)A%2", 1, "two hexadecimal digits")]
    [InlineData(Sscc + "(4300)A%", 1, "two hexadecimal digits")]
    [InlineData(Sscc + "(4300)%G0", 0, "two hexadecimal digits")]
    [InlineData(Sscc + "(4300)AB%0G", 2, "two hexadecimal digits")]
    [InlineData(Sscc + "(4300)%%20", 0, "two hexadecimal digits")]
    [InlineData(Sscc + "(4321)2", 0, "2 is not 0 for no or 1 for yes")]
    [InlineData(Sscc + "(4324)0100010000", 2, "00 is no month")]
    [InlineData(Sscc + "(4324)0113010000", 2, "13 is no month")]
    [InlineData(Sscc + "(4324)0102290000", 4, "29 is no day")]
    [InlineData(Sscc + "(4324)0104310000", 4, "31 is no day")]
    [InlineData(Sscc + "(4324)0101012400", 6, "24 is no hour")]
    [InlineData(Sscc + "(4324)0101012360", 8, "60 is no minute")]
    [InlineData(Sscc + "(4324)0101019998", 6, "99 is no hour")]
    [InlineData(Sscc + "(4326)240200", 4, "00 is no day")]
    [InlineData(Sscc + "(4330)0001230", 6, "hyphen alone")]
    [InlineData(Sscc + "(4307)fr", 0, "fr is not the two letters of a country")]
    [InlineData(Sscc + "(4307)XK", 0, "XK is not the two letters of a country")]
    [InlineData(Sscc + "(7041)BM E", 2, "U+0020 is not among")]
    [InlineData(Sscc + "(7041)E", 0, "E is not a type of package")]
    [InlineData(Gtin + "(7003)2002292400", 6, "24 is no hour")]
    [InlineData(Gtin + "(422)999", 0, "999 is not the number of a country")]
    [InlineData(Gtin + "(7030)998A", 0, "998 is not the number of a country")]
    [InlineData("(7040)1AB.", 3, "importer's index")]
    [InlineData(Gtin + "(3932)00012", 0, "000 is not the number of a currency")]
    [InlineData(Patient + "(7241)11", 0, "11 is not a type of medium")]
    [InlineData(Patient + "(7250)19000229", 6, "29 is no day")]
    [InlineData(Patient + "(7250)19001301", 4, "13 is no month")]
    [InlineData(Patient + "(7252)3", 0, "3 is not a sex")]
    [InlineData(Patient + "(7259)SMITH(7258)123", 0, "such as 1/3")]
    [InlineData(Patient + "(7259)SMITH(7258)0/1", 0, "such as 1/3")]
    [InlineData(Patient + "(7259)SMITH(7258)1/0", 2, "such as 1/3")]
    [InlineData(Patient + "(7259)SMITH(7258)/12", 0, "such as 1/3")]
    [InlineData(Patient + "(7259)SMITH(7258)12/", 3, "such as 1/3")]
    [InlineData(Patient + "(7259)SMITH(7258)A/1", 0, "such as 1/3")]
    [InlineData(Patient + "(7259)SMITH(7258)1/A", 2, "such as 1/3")]
    [InlineData(Patient + "(7259)SMITH(7258)2/1", 0, "no place 2 of 1")]
    [InlineData(Gtin + "(8001)00000000100190", 0, "not zero")]
    [InlineData(Gtin + "(8001)00010000000190", 4, "not zero")]
    [InlineData(Gtin + "(8001)00010000100120", 12, "2 is not the way a roll is wound")]
    [InlineData("(8003)19506000134352", 0, "zero here")]
    [InlineData("(8006)095060001343520002", 14, "numbered from 1")]
    [InlineData("(8006)095060001343520302", 14, "no piece 03 of 02")]
    [InlineData("(415)9506000134352(8020)A(8007)GB82WEST12345698765433", 2, "check digits of this IBAN")]
    [InlineData("(415)9506000134352(8020)A(8007)GB82west12345698765432", 4, "digits and capitals alone")]
    [InlineData("(415)9506000134352(8020)A(8007)ZZ82WEST12345698765432", 0, "ZZ is not the two letters")]
    [InlineData("(415)9506000134352(8020)A(8007)GB82WEST12", 10, "11 characters at least")]
    [InlineData(Gtin + "(8008)20022924", 6, "24 is no hour")]
    [InlineData(Gtin + "(8008)2002292360", 8, "60 is no minute")]
    [InlineData(Gtin + "(8008)200229235960", 10, "60 is no second")]
    [InlineData("(8010)9506ABC(8011)01", 0, "not start with a zero")]
    [InlineData(Gtin + "(21)1(8030)Q", 0, "alone in its group")]
    [InlineData(Gtin + "(21)1(8030)QQ=", 2, "complete a group")]
    [InlineData(Gtin + "(21)1(8030)Q===", 1, "complete a group")]
    [InlineData(Gtin + "(21)1(8030)====", 0, "complete a group")]
    [InlineData(Gtin + "(21)1(8030)QR", 1, "bits past the last byte")]
    [InlineData(Gtin + "(21)1(8030)QUJ=", 2, "bits past the last byte")]
    [InlineData(Gtin + "(21)1(8030)Q=Q=", 1, "at the end of base64url")]
    [InlineData(Gtin + "(21)1(8030)Q+", 1, "U+002B is not among")]
    public void A_value_a_linter_refuses_is_refused_where_it_is_wrong(string text, int place, string message)
    {
        // The value is the last, and starts after the last parenthesis.
        var fault = Gs1Data.Check(text).Value.Should().BeOfType<Gs1Fault>().Subject;

        fault.Position.Should().Be(text.LastIndexOf(')') + 1 + place);
        fault.Message.Should().Contain(message);
    }

    [Fact]
    public void A_number_with_a_letter_is_told_from_one_without_where_one_is_asked()
    {
        Gs1Linters.Hasnondigit("12A").Should().BeNull();
        Gs1Linters.Hasnondigit("123")!.Value.Message.Should().Contain("no digit");
    }

    [Fact]
    public void A_place_is_compared_with_the_count_as_a_number()
    {
        // The one AI that has a place gives it one digit, and as many to the count: no text reaches these.
        Gs1Linters.Posinseqslash("9/10").Should().BeNull();
        Gs1Linters.Posinseqslash("10/9")!.Value.Message.Should().Contain("no place 10 of 9");
        Gs1Linters.Posinseqslash("12/11")!.Value.Message.Should().Contain("no place 12 of 11");
    }

    [Theory]
    [InlineData("0" + "123456" + "654321" + "1" + "5" + "1" + "9" + "0" + "123")]
    [InlineData("6" + "123456789012" + "654321" + "5" + "12345" + "5" + "12345" + "4" + "123")]
    [InlineData("0123456654321151901231" + "0" + "11" + "0" + "456" + "0" + "123456")]     // 1: a second purchase
    [InlineData("0123456654321151901231" + "3" + "11" + "9" + "456" + "9")]                 // without a company of its own
    [InlineData("0123456654321151901232" + "11" + "1" + "456" + "6" + "123456789012")]      // 2: a third
    [InlineData("0123456654321151901233" + "260630")]                                       // 3: its end
    [InlineData("0123456654321151901234" + "260630")]                                       // 4: its start
    [InlineData("0123456654321151901233" + "260630" + "4" + "260630")]
    [InlineData("0123456654321151901235" + "0" + "123456")]                                 // 5: a serial number
    [InlineData("0123456654321151901235" + "9" + "123456789012345")]
    [InlineData("0123456654321151901236" + "1" + "9506123")]                                // 6: a retailer
    [InlineData("0123456654321151901236" + "7" + "9506123456789")]
    [InlineData("0123456654321151901239" + "0" + "0" + "0" + "0")]                          // 9: how it is used
    [InlineData("0123456654321151901239" + "6" + "2" + "9" + "1")]
    [InlineData("0123456654321151901231" + "3119456" + "9" + "2" + "114456" + "9" + "3260630" + "4260601" + "50123456")]
    public void A_coupon_of_known_fields_is_taken(string value) => Gs1Data.Parse("(8110)" + value).ElementString.Should().Be("8110" + value);

    [Theory]
    [InlineData("7123456654321151901230", 0, "7 is no length of the company prefix")]
    [InlineData("012345", 6, "company prefix has 6 digits, and 5 are left")]
    [InlineData("0123456654", 10, "offer code has 6 digits, and 3 are left")]
    [InlineData("01234566543210", 13, "0 is no length of the save value")]
    [InlineData("01234566543216", 13, "6 is no length of the save value")]
    [InlineData("0123456654321156", 15, "6 is no length of the first purchase's requirement")]
    [InlineData("01234566543211511", 17, "first purchase's requirement code has 1 digits, and 0 are left")]
    [InlineData("012345665432115115123", 17, "5 is no first purchase's requirement code")]
    [InlineData("0123456654321151112", 19, "first purchase's family code has 3 digits, and 1 are left")]
    [InlineData("01234566543211519012314", 22, "4 is no additional purchase rule")]
    [InlineData("01234566543211519012310110456", 29, "length of the second purchase's company prefix has 1 digits, and 0 are left")]
    [InlineData("01234566543211519012310110456" + "7", 29, "7 is no length of the second purchase's company prefix")]
    [InlineData("0123456654321151901233260231", 26, "expiration date is wrong: 31 is no day")]
    [InlineData("0123456654321151901233261301", 24, "expiration date is wrong: 13 is no month")]
    [InlineData("0123456654321151901234260600", 26, "start date is wrong: 00 is no day")]
    [InlineData("0123456654321151901233" + "260630" + "4" + "260701", 29, "starts after it expires")]
    [InlineData("0123456654321151901233" + "2606", 26, "expiration date has 6 digits, and 4 are left")]
    [InlineData("0123456654321151901233" + "260630" + "4" + "261301", 31, "start date is wrong: 13 is no month")]
    [InlineData("01234566543211519012350", 23, "serial number has 6 digits, and 0 are left")]
    [InlineData("01234566543211519012360", 22, "0 is no length of the retailer's number")]
    [InlineData("01234566543211519012368", 22, "8 is no length of the retailer's number")]
    [InlineData("01234566543211519012393", 22, "3 is no save value code")]
    [InlineData("012345665432115190123903", 23, "3 is no item")]
    [InlineData("01234566543211519012390002", 25, "2 is no flag against multiplying")]
    [InlineData("01234566543211519012390000" + "1", 26, "no field of a coupon starts here")]
    [InlineData("01234566543211519012370", 21, "no field of a coupon starts here")]
    [InlineData("0123456654321151901234260630" + "3260630", 28, "no field of a coupon starts here")]
    [InlineData("01234566543211519A123", 17, "digits alone")]
    public void A_coupon_is_refused_at_its_first_wrong_field(string value, int place, string message)
    {
        var fault = Gs1Data.Check("(8110)" + value).Value.Should().BeOfType<Gs1Fault>().Subject;

        (fault.Position - 6).Should().Be(place);
        fault.Message.Should().StartWith("(8110): ").And.Contain(message);
    }

    [Theory]
    [InlineData("0" + "0" + "123456" + "654321" + "0" + "123456", null, "")]
    [InlineData("1" + "6" + "123456789012" + "654321" + "9" + "123456789012345", null, "")]
    [InlineData("2" + "0" + "123456" + "654321" + "0" + "123456", 0, "2 is no format")]
    [InlineData("0" + "7" + "1234567890123" + "654321" + "0" + "123456", 1, "7 is no length of the funder")]
    [InlineData("0" + "0" + "123456" + "65432", 13, "offer code has 6 digits, and 5 are left")]
    [InlineData("0" + "0" + "123456" + "654321" + "1" + "123456", 21, "serial number has 7 digits, and 6 are left")]
    [InlineData("0" + "0" + "123456" + "654321" + "0" + "1234567", 21, "no field of a coupon starts here")]
    public void A_coupon_by_its_offer_is_checked_field_by_field(string value, int? place, string message)
    {
        switch (Gs1Data.Check("(8112)" + value))
        {
            case Gs1Fault fault:
                (fault.Position - 6).Should().Be(place, fault.Message);
                fault.Message.Should().Contain(message);
                break;
            case Gs1Data data:
                place.Should().BeNull(data.Text);
                break;
            case null:
                Assert.Fail("A check gives the data or the fault.");
                break;
        }
    }

    [Fact]
    public void No_date_depends_on_the_culture_or_the_day()
    {
        var before = CultureInfo.CurrentCulture;

        try
        {
            // Its calendar has other years, and other lengths of months.
            CultureInfo.CurrentCulture = new("ar-SA");
            Gs1Data.Check(Sscc + "(4326)000229").Value.Should().BeOfType<Gs1Data>();
            Gs1Data.Check(Sscc + "(4326)010131").Value.Should().BeOfType<Gs1Data>();
            Gs1Data.Check(Sscc + "(4326)010229").Value.Should().BeOfType<Gs1Fault>().Subject.Message.Should().Be("REL DATE (4326): 29 is no day of that month.");
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }
}
