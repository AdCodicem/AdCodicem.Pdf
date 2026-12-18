using System.Buffers;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Tests;

/// <summary>
/// The structural key the copier gives a value (M06, <i>Deep copy and deduplication</i>): the SHA-256 of its canonical form,
/// written out here by hand, whatever the pieces the form reaches the hash in and whatever was keyed before it (#1067).
/// </summary>
public class StructuralKeyTests
{
    // The form is hashed 4,096 bytes at a time: a string's tag and length take 9, so 4,087 bytes fill the buffer exactly,
    // 4,088 have it hashed first, and 4,096 or more go to the hash by themselves.
    [Theory]
    [InlineData(0)]
    [InlineData(4_087)]
    [InlineData(4_088)]
    [InlineData(4_095)]
    [InlineData(4_096)]
    [InlineData(10_000)]
    public void A_string_is_keyed_on_its_tag_its_length_and_its_bytes_whatever_its_length(int length)
    {
        var bytes = Bytes(length, seed: 1);

        Key((copier, _) => copier.KeyOfValue(new PdfString(bytes)))
            .Should().Be(new Form().Tag('s').Word(length).Raw(bytes).Key);
    }

    [Fact]
    public void An_array_whose_strings_fill_the_buffer_several_times_is_keyed_on_each_in_order()
    {
        var first = Bytes(3_000, seed: 1);
        var second = Bytes(3_000, seed: 2);
        var third = Bytes(3_000, seed: 3);
        var array = new PdfArray([new PdfString(first), new PdfString(second), new PdfString(third)]);

        Key((copier, _) => copier.KeyOfValue(array)).Should().Be(new Form()
            .Tag('a').Word(3)
            .Tag('s').Word(first.Length).Raw(first)
            .Tag('s').Word(second.Length).Raw(second)
            .Tag('s').Word(third.Length).Raw(third)
            .Key);
    }

    [Fact]
    public void A_dictionary_whose_names_straddle_the_buffer_is_keyed_on_its_entries_in_the_order_of_their_names()
    {
        // Three names of 1,802 bytes each, after the dictionary's 9: the third crosses the buffer's edge.
        var a = "A" + new string('x', 900);
        var b = "B" + new string('y', 900);
        var c = "C" + new string('z', 900);
        var dictionary = new PdfDictionary(3);
        dictionary.Set(PdfName.Get(c), PdfInteger.Create(3));
        dictionary.Set(PdfName.Get(a), PdfInteger.Create(1));
        dictionary.Set(PdfName.Get(b), PdfInteger.Create(2));

        Key((copier, _) => copier.KeyOfValue(dictionary)).Should().Be(new Form()
            .Tag('D').Word(3)
            .Name(a).Tag('i').Word(1)
            .Name(b).Tag('i').Word(2)
            .Name(c).Tag('i').Word(3)
            .Key);
    }

    [Fact]
    public void A_stream_is_keyed_on_its_dictionary_without_its_length_then_on_its_data_as_encoded()
    {
        var data = Bytes(6_000, seed: 4);
        var file = Builder().Stream(4, "/Foo 1", data).BuildClassic(rootNumber: 1);

        Key((copier, document) => copier.KeyOfValue(Kid(document)), file).Should().Be(new Form()
            .Tag('S')
            .Tag('D').Word(1).Name("Foo").Tag('i').Word(1)
            .Word(data.Length).Raw(data)
            .Key);
    }

    [Fact]
    public void A_value_keyed_after_one_that_has_no_key_is_keyed_as_if_it_were_alone()
    {
        // Object 4's form is appended up to its reference to object 9, which the file lacks, then dropped.
        var file = Builder().WithObject(4, $"[<{new string('A', 200)}> 9 0 R]").BuildClassic(rootNumber: 1);

        Key((copier, document) =>
        {
            copier.KeyOfValue(Kid(document)).Should().BeNull();
            return copier.KeyOfValue(new PdfString("abc"u8.ToArray()));
        }, file).Should().Be(new Form().Tag('s').Word(3).Raw("abc"u8).Key);
    }

    [Fact]
    public void A_name_whose_character_straddles_the_buffer_s_last_byte_is_keyed_on_every_byte_of_it()
    {
        // The array's tag and count take 9 bytes, the two-byte string 11, the name's tag and length 9: its characters start
        // at an odd offset, and the 2,034th lies across the buffer's edge.
        var text = Bytes(2, seed: 1);
        var name = new string('n', 2_040);
        var array = new PdfArray([new PdfString(text), PdfName.Get(name)]);

        Key((copier, _) => copier.KeyOfValue(array)).Should().Be(new Form()
            .Tag('a').Word(2)
            .Tag('s').Word(text.Length).Raw(text)
            .Name(name)
            .Key);
    }

    [Fact]
    public void Keys_give_their_buffer_back_once_and_write_nothing_into_it_after()
    {
        using var document = new PdfReader().Open(Builder().WithObject(4, "null").BuildClassic(rootNumber: 1));
        using var writer = new PdfWriter(new MemoryStream(), "1.7");
        using var copier = new PdfObjectCopier(document, document.Reader, writer, objectStreams: false, [], [], [], []);

        // The pool gives a thread back the array it last returned: the keys rent the probe, and give it back.
        var probe = ArrayPool<byte>.Shared.Rent(4_096);
        ArrayPool<byte>.Shared.Return(probe);
        var keys = new StructuralKeys(copier);
        keys.Dispose();
        keys.Dispose();

        var first = ArrayPool<byte>.Shared.Rent(4_096);
        var second = ArrayPool<byte>.Shared.Rent(4_096);
        Array.Clear(first);
        var keyed = () => keys.KeyOfValue(new PdfString(Bytes(16, seed: 1)));

        first.Should().BeSameAs(probe, "the keys give their buffer back");
        second.Should().NotBeSameAs(first, "they give it back once");
        keyed.Should().Throw<ObjectDisposedException>();
        first.Should().OnlyContain(b => b == 0, "disposed keys write nothing into an array the pool has given someone else");
        ArrayPool<byte>.Shared.Return(first);
        ArrayPool<byte>.Shared.Return(second);
    }

    /// <summary>What <paramref name="key"/> gives with a copier of <paramref name="file"/>, or of a file of one page.</summary>
    private static ObjectKey? Key(Func<PdfObjectCopier, PdfDocument, ObjectKey?> key, byte[]? file = null)
    {
        using var document = new PdfReader().Open(file ?? Builder().WithObject(4, "null").BuildClassic(rootNumber: 1));
        using var writer = new PdfWriter(new MemoryStream(), "1.7");
        using var copier = new PdfObjectCopier(document, document.Reader, writer, objectStreams: false, [], [], [], []);
        return key(copier, document);
    }

    /// <summary>The reference to object 4 that object 5 holds, as the file writes it.</summary>
    private static PdfObject Kid(PdfDocument document) =>
        ((PdfArray)((PdfDictionary)document.GetObject(new PdfObjectId(5))).GetRaw(PdfName.Kids)!)[0];

    private static TestPdfBuilder Builder() => new TestPdfBuilder()
        .WithObject(1, "<< /Type /Catalog /Pages 2 0 R >>")
        .WithObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 10 10] >>")
        .WithObject(3, "<< /Type /Page /Parent 2 0 R >>")
        .WithObject(5, "<< /Kids [4 0 R] >>");

    private static byte[] Bytes(int length, byte seed)
    {
        var bytes = new byte[length];

        for (var i = 0; i < length; i++)
        {
            bytes[i] = (byte)(seed + i * 31);
        }

        return bytes;
    }

    /// <summary>A canonical form written out by hand, as <see cref="StructuralKeys"/> documents it: the oracle keys are held to.</summary>
    private sealed class Form
    {
        private readonly List<byte> _bytes = [];

        public ObjectKey Key => ObjectKey.From(SHA256.HashData([.. _bytes]));

        public Form Tag(char tag)
        {
            _bytes.Add((byte)tag);
            return this;
        }

        public Form Word(long word)
        {
            Span<byte> bytes = stackalloc byte[sizeof(long)];
            BinaryPrimitives.WriteInt64BigEndian(bytes, word);
            return Raw(bytes);
        }

        public Form Raw(ReadOnlySpan<byte> bytes)
        {
            _bytes.AddRange(bytes);
            return this;
        }

        public Form Name(string name) => Tag('N').Word(name.Length).Raw(Encoding.BigEndianUnicode.GetBytes(name));
    }
}
