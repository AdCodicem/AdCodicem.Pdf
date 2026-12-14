using System.Security.Cryptography;
using System.Text;
using AdCodicem.Pdf.IO;
using FsCheck;
using FsCheck.Fluent;

namespace AdCodicem.Pdf.Tests;

/// <summary>The managed MD5 an embedded file's <c>/CheckSum</c> is computed with (M06, slice 8).</summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage(
    "Security",
    "CA5351:Do Not Use Broken Cryptographic Algorithms",
    Justification = "The BCL's MD5 is the reference the managed one is checked against; /CheckSum is a checksum, not security.")]
public sealed class Md5Tests
{
    private static Config Settings => Config.QuickThrowOnFailure.WithMaxTest(200).WithReplay(0x5EED_1729UL, 0x9E37_79B9_7F4A_7C15UL).WithQuietOnSuccess(true);

    [Theory]
    [InlineData("", "d41d8cd98f00b204e9800998ecf8427e")]
    [InlineData("a", "0cc175b9c0f1b6a831c399e269772661")]
    [InlineData("abc", "900150983cd24fb0d6963f7d28e17f72")]
    [InlineData("message digest", "f96b697d7cb7938d525a2f31aaf161d0")]
    [InlineData("abcdefghijklmnopqrstuvwxyz", "c3fcd3d76192e4007dfb496cca67e13b")]
    [InlineData("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789", "d174ab98d277d9f5a5611c2c9f419d9f")]
    [InlineData("12345678901234567890123456789012345678901234567890123456789012345678901234567890", "57edf4a22be3c955ac49da2e2107b67a")]
    public void The_test_suite_of_RFC_1321_gives_its_hashes(string text, string hash)
    {
        Convert.ToHexStringLower(Md5.Hash(Encoding.ASCII.GetBytes(text))).Should().Be(hash);
    }

    [Theory]
    [InlineData(55)]
    [InlineData(56)]
    [InlineData(63)]
    [InlineData(64)]
    [InlineData(65)]
    [InlineData(119)]
    [InlineData(120)]
    public void Data_whose_padding_crosses_a_block_gives_the_hash_of_another_implementation(int length)
    {
        var data = Enumerable.Range(0, length).Select(i => (byte)(i * 7)).ToArray();

        Md5.Hash(data).Should().Equal(MD5.HashData(data));
    }

    [Fact]
    public void Any_data_given_in_any_pieces_gives_the_hash_of_another_implementation()
    {
        var cases = Gen.Zip(ArbMap.Default.ArbFor<byte[]>().Generator, Gen.Choose(1, 200));

        Check.One(Settings, Prop.ForAll(cases.ToArbitrary(), pair =>
        {
            var (data, piece) = pair;
            var md5 = new Md5();

            for (var start = 0; start < data.Length; start += piece)
            {
                md5.Append(data.AsSpan(start, Math.Min(piece, data.Length - start)));
            }

            var hash = new byte[Md5.HashLength];
            md5.Finish(hash);
            return hash.AsSpan().SequenceEqual(MD5.HashData(data)) && md5.Length == data.Length;
        }));
    }

    [Fact]
    public void A_hash_is_finished_once_and_takes_nothing_after()
    {
        var md5 = new Md5();
        md5.Finish(new byte[Md5.HashLength]);

        ((Action)(() => md5.Append("a"u8))).Should().Throw<InvalidOperationException>();
        ((Action)(() => md5.Finish(new byte[Md5.HashLength]))).Should().Throw<InvalidOperationException>();
        ((Action)(() => new Md5().Finish(new byte[15]))).Should().Throw<ArgumentException>();
    }
}
