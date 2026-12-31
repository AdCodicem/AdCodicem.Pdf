using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// What a page the library added to says of it (<see cref="Key"/>): the marks its content is drawn with, and the page as it was without them.
/// </summary>
/// <remarks>
/// <para>
/// A save puts one pair of streams around a page's content, whatever the number of marks (<see cref="PageEditWriter"/>). Each of the two has
/// this entry in its dictionary, a second-class name under the library's developer prefix (ISO 32000-2, Annex E): the prefix's says no more
/// than what it is; the suffix's is the record, which this type reads and writes. It goes where the stream goes, so that a page merged or
/// split is still ours to change.
/// </para>
/// <para>
/// The record: <c>/Contents</c> and <c>/Resources</c>, the values the page had, the second being what the page inherited where
/// <c>/Inherited</c> is true; <c>/Matrix</c> and <c>/Clip</c>, where its content goes (<see cref="PageTransform"/>); and <c>/Marks</c>, in the order they were
/// put: each its <c>/Id</c>, none for what a caller drew, its <c>/Depth</c>, the stream that draws it (<c>/Part</c>), where in it, decoded (<c>/Span</c>: a position and a length), the
/// resources it names, <c>/Separator</c>, true where the page is a separator page the mark's call inserted, and, where it draws pages of a document that has
/// some, the layers it brought (<c>/Layers</c>).
/// </para>
/// <para>
/// A mark that is an annotation has a record of its own in that annotation (<see cref="OfAnnotation"/>), and the page then has the entry as well, <c>true</c>: the
/// annotations of any other page are not read to look for marks. In a signed document, whose certification may let a page be given annotations and nothing else, the page
/// says nothing, and every annotation is read (<see cref="IsSigned"/>).
/// </para>
/// </remarks>
/// <param name="Contents">The page's own <c>/Contents</c>; null for none.</param>
/// <param name="Resources">The page's own <c>/Resources</c>, or those it inherited; null for none.</param>
/// <param name="IsInherited">Whether the page inherited its <c>/Resources</c>.</param>
/// <param name="Transform">Where the page's own content goes.</param>
/// <param name="Marks">The marks, the first put first.</param>
internal sealed record PageMarks(PdfObject? Contents, PdfObject? Resources, bool IsInherited, PageTransform Transform, PageMarks.Mark[] Marks)
{
    /// <summary>The largest scale read, and the inverse of the smallest: pages are a few units to some millions wide.</summary>
    private const double MostScale = 1e9;

    /// <summary>The version of the record: one the library does not know is none it changes.</summary>
    private const int Version = 1;

    private static readonly PdfName VersionKey = PdfName.Get("Version");
    private static readonly PdfName PartKey = PdfName.Get("Part");
    private static readonly PdfName Prefix = PdfName.Get("Prefix");
    private static readonly PdfName Suffix = PdfName.Get("Suffix");
    private static readonly PdfName Annotation = PdfName.Get("Annotation");
    private static readonly PdfName Inherited = PdfName.Get("Inherited");
    private static readonly PdfName Matrix = PdfName.Get("Matrix");
    private static readonly PdfName Clip = PdfName.Get("Clip");
    private static readonly PdfName Id = PdfName.Get("Id");
    private static readonly PdfName Depth = PdfName.Get("Depth");
    private static readonly PdfName Under = PdfName.Get("Under");
    private static readonly PdfName Over = PdfName.Get("Over");
    private static readonly PdfName Span = PdfName.Get("Span");
    private static readonly PdfName Separator = PdfName.Get("Separator");

    /// <summary>The entry of a stream's dictionary that says it is ours, of an annotation's that it is a mark, and of a page's that some of its annotations are.</summary>
    public static PdfName Key { get; } = PdfName.Get("ADCP_Marks");

    /// <summary>The entry of the suffix's record that lists what is said of each mark.</summary>
    public static PdfName MarksKey { get; } = PdfName.Get("Marks");

    /// <summary>The entry of what is said of a mark that lists the layers it brought.</summary>
    public static PdfName LayersKey { get; } = PdfName.Get("Layers");

    /// <summary>A mark a page has.</summary>
    /// <param name="Id">What it is known by; null for what a caller drew, which nothing names.</param>
    /// <param name="Depth">Whether it was asked over the page's content or under it.</param>
    /// <param name="Place">What draws it.</param>
    /// <param name="Resources">The resources it names, by category.</param>
    /// <param name="IsSeparator">Whether the page is a separator page, which the exhibit stamp the mark is inserted.</param>
    /// <param name="Layers">An array of a reference to each layer it brought into the document, or a reference to that.</param>
    internal sealed record Mark(PdfMarkId? Id, PdfMarkDepth Depth, Section Place, PdfDictionary Resources, bool IsSeparator, PdfObject Layers);

    /// <summary>A part of one of the two streams, decoded.</summary>
    /// <param name="IsInPrefix">Whether it is the prefix, the suffix otherwise.</param>
    /// <param name="Start">Where it starts.</param>
    /// <param name="Length">How many bytes it has.</param>
    internal readonly record struct Section(bool IsInPrefix, int Start, int Length);

    /// <summary>Gives the prefix's entry.</summary>
    public static PdfDictionary OfPrefix()
    {
        var marker = new PdfDictionary(1);
        marker.Set(PartKey, Prefix);
        return marker;
    }

    /// <summary>Whether <paramref name="stream"/> is a prefix of ours.</summary>
    public static bool IsPrefix(PdfStream stream) => stream.Dictionary.GetDictionary(Key)?.GetName(PartKey) == Prefix;

    /// <summary>Gives the entry of an annotation that a mark known as <paramref name="id"/> is (<see cref="MarkAnnotations"/>).</summary>
    /// <param name="id">What the mark is known by.</param>
    /// <param name="isSeparator">Whether the page is a separator page the mark's call inserted.</param>
    /// <param name="layers">The layers it brought, as those of a mark in a page's content.</param>
    public static PdfDictionary OfAnnotation(PdfMarkId id, bool isSeparator, PdfObject layers)
    {
        var record = new PdfDictionary(5);
        record.Set(PartKey, Annotation);
        record.Set(VersionKey, PdfInteger.Create(Version));
        record.Set(Id, PdfString.FromText(id.Value));
        Say(record, isSeparator, layers);
        return record;
    }

    /// <summary>Whether <paramref name="document"/> says it is signed, or certified.</summary>
    public static bool IsSigned(PdfDocument document) =>
        document.Catalog.GetDictionary(PdfName.Get("Perms")) is not null
        || (document.Catalog.GetDictionary(PdfName.Get("AcroForm")).GetInteger(PdfName.Get("SigFlags"), 0) & 1) != 0;

    /// <summary>Whether <paramref name="page"/> says that some of its annotations are marks.</summary>
    public static bool HasAnnotations(PdfDictionary page) => page.GetBoolean(Key, false);

    /// <summary>Whether <paramref name="annotation"/> says it is a mark, in a record of a version the library knows: what the record says is not read.</summary>
    public static bool IsAnnotation(PdfDictionary annotation) => RecordOf(annotation) is not null;

    /// <summary>Reads the mark <paramref name="annotation"/> is, which draws nothing in the page's content; null where it is none of ours.</summary>
    /// <remarks>The record is read where the library writes it, in the annotation itself (<see cref="Read(PdfDictionary)"/>): each annotation says no more than it holds.</remarks>
    public static Mark? ReadAnnotation(PdfDictionary annotation) =>
        RecordOf(annotation) is { } record && record.GetRaw(Id) is PdfString said && PdfMarkId.TryCreate(said.ToText(), out var id) && LayersOf(record) is { } layers
            ? new Mark(id, PdfMarkDepth.Over, default, new PdfDictionary(0), IsSeparatorOf(record), layers)
            : null;

    private static PdfDictionary? RecordOf(PdfDictionary annotation) =>
        annotation.GetRaw(Key) is PdfDictionary record && record.GetName(PartKey) == Annotation && record.Get(VersionKey) is PdfInteger { Value: Version } ? record : null;

    /// <summary>Gives the suffix's entry.</summary>
    public PdfDictionary ToRecord()
    {
        var record = new PdfDictionary(8);
        record.Set(PartKey, Suffix);
        record.Set(VersionKey, PdfInteger.Create(Version));

        if (Contents is not null)
        {
            record.Set(PdfName.Contents, Contents);
        }

        if (Resources is not null)
        {
            record.Set(PdfName.Resources, Resources);
        }

        if (IsInherited)
        {
            record.Set(Inherited, PdfBoolean.True);
        }

        if (Transform.Matrix is var matrix && matrix != PageMatrix.Identity)
        {
            record.Set(Matrix, Reals(matrix.A, matrix.B, matrix.C, matrix.D, matrix.E, matrix.F));
        }

        if (Transform.Clip is { } clip)
        {
            record.Set(Clip, Reals(clip.Left, clip.Bottom, clip.Right, clip.Top));
        }

        record.Set(MarksKey, new PdfArray(Array.ConvertAll(Marks, static PdfObject (mark) => Written(mark))));
        return record;
    }

    /// <summary>Reads the entry of a suffix of ours: null for any other value, whose streams are not ours to change.</summary>
    /// <remarks>
    /// The sections are not known to lie in the streams (<see cref="PageMarkReader"/>). What the library writes in the record itself is read there
    /// only: a reference would let a small file say much, once for each that names it.
    /// </remarks>
    public static PageMarks? Read(PdfDictionary record)
    {
        if (record.GetName(PartKey) != Suffix || record.Get(VersionKey) is not PdfInteger { Value: Version } || record.GetRaw(MarksKey) is not PdfArray list
            || TransformOf(record) is not { } transform)
        {
            return null;
        }

        var contents = PdfPage.Present(record.GetRaw(PdfName.Contents));
        var resources = PdfPage.Present(record.GetRaw(PdfName.Resources));

        var marks = new Mark[list.Count];

        for (var i = 0; i < marks.Length; i++)
        {
            if (list[i] is not PdfDictionary written || Read(written, out var mark) is false)
            {
                return null;
            }

            marks[i] = mark!;
        }

        return new PageMarks(contents, resources, record.GetBoolean(Inherited, false), transform, marks);
    }

    private static bool Read(PdfDictionary written, out Mark? mark)
    {
        mark = null;
        PdfMarkId? id = written.GetRaw(Id) is PdfString said && PdfMarkId.TryCreate(said.ToText(), out var known) ? known : null;

        if ((id is null && written.ContainsKey(Id))
            || written.GetRaw(Depth) is not PdfName depth || (depth != Under && depth != Over)
            || written.GetRaw(PartKey) is not PdfName part || (part != Prefix && part != Suffix)
            || written.GetRaw(Span) is not PdfArray { Count: 2 } span
            || span[0] is not PdfInteger { Value: >= 0 and <= int.MaxValue } start || span[1] is not PdfInteger { Value: >= 0 and <= int.MaxValue } length
            || written.GetRaw(PdfName.Resources) is not PdfDictionary resources || !AreOurs(resources)
            || LayersOf(written) is not { } layers)
        {
            return false;
        }

        mark = new Mark(
            id,
            depth == Under ? PdfMarkDepth.Under : PdfMarkDepth.Over,
            new Section(part == Prefix, (int)start.Value, (int)length.Value),
            resources,
            IsSeparatorOf(written),
            layers);
        return true;
    }

    private static bool IsSeparatorOf(PdfDictionary written) => written.GetRaw(Separator) is PdfBoolean { Value: true };

    /// <summary>Gives the layers a mark says it brought; null where it names anything else.</summary>
    private static PdfObject? LayersOf(PdfDictionary written) => written.GetRaw(LayersKey) switch
    {
        null => new PdfArray(0),
        PdfReference listed => listed,
        PdfArray list when list.All(static layer => layer is PdfReference) => list,
        _ => null,
    };

    private static PdfDictionary Written(Mark mark)
    {
        var written = new PdfDictionary(6);

        if (mark.Id is { } id)
        {
            written.Set(Id, PdfString.FromText(id.Value));
        }

        written.Set(Depth, mark.Depth == PdfMarkDepth.Under ? Under : Over);
        written.Set(PartKey, mark.Place.IsInPrefix ? Prefix : Suffix);
        written.Set(Span, new PdfArray([PdfInteger.Create(mark.Place.Start), PdfInteger.Create(mark.Place.Length)]));
        written.Set(PdfName.Resources, mark.Resources);

        Say(written, mark.IsSeparator, mark.Layers);
        return written;
    }

    private static void Say(PdfDictionary written, bool isSeparator, PdfObject layers)
    {
        if (isSeparator)
        {
            written.Set(Separator, PdfBoolean.True);
        }

        if (layers is not PdfArray { Count: 0 })
        {
            written.Set(LayersKey, layers);
        }
    }

    /// <summary>Whether every name is one the library gives: another would take the place of a resource of the page's.</summary>
    private static bool AreOurs(PdfDictionary resources)
    {
        foreach (var (_, value) in resources)
        {
            if (value is not PdfDictionary category)
            {
                return false;
            }

            foreach (var (name, _) in category)
            {
                if (!name.Value.StartsWith(PageResources.Prefix, StringComparison.Ordinal))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Gives what <paramref name="marks"/> name, by category.</summary>
    public static PdfDictionary NamedBy(IEnumerable<Mark> marks)
    {
        var named = new PdfDictionary();

        foreach (var mark in marks)
        {
            foreach (var (key, category) in mark.Resources)
            {
                if (named.GetRaw(key) is not PdfDictionary joined)
                {
                    named.Set(key, joined = new PdfDictionary());
                }

                foreach (var (name, value) in (PdfDictionary)category)
                {
                    joined.Set(name, value);
                }
            }
        }

        return named;
    }

    private static PageTransform? TransformOf(PdfDictionary record)
    {
        var matrix = PageMatrix.Identity;
        var clip = default(PdfRectangle?);

        if (record.Get(Matrix) is { } written and not PdfNull)
        {
            if (Numbers(written, 6) is not [var a, var b, var c, var d, var e, var f])
            {
                return null;
            }

            matrix = new PageMatrix(a, b, c, d, e, f);

            // As the library makes one: it scales alike in both directions, within reason, and turns by quarters.
            if (!((b == 0 && c == 0 && IsScale(a) && IsScale(d)) || (a == 0 && d == 0 && IsScale(b) && IsScale(c))))
            {
                return null;
            }
        }

        if (record.Get(Clip) is { } part and not PdfNull)
        {
            if (Numbers(part, 4) is not [var left, var bottom, var right, var top])
            {
                return null;
            }

            clip = new PdfRectangle(left, bottom, right, top);
        }

        return new PageTransform(matrix, clip);

        static bool IsScale(double value) => Math.Abs(value) is >= 1 / MostScale and <= MostScale;
    }

    private static double[]? Numbers(PdfObject value, int count)
    {
        if (value is not PdfArray array || array.Count != count)
        {
            return null;
        }

        var numbers = new double[count];

        for (var i = 0; i < count; i++)
        {
            var number = array[i].Resolve() switch
            {
                PdfInteger integer => integer.Value,
                PdfReal real => real.Value,
                _ => double.NaN,
            };

            if (!ContentNumber.IsWritable(number))
            {
                return null;
            }

            numbers[i] = number;
        }

        return numbers;
    }

    private static PdfArray Reals(params ReadOnlySpan<double> values)
    {
        var written = new PdfArray(values.Length);

        foreach (var value in values)
        {
            written.Add(new PdfReal(value));
        }

        return written;
    }
}
