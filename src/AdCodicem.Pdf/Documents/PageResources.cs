using AdCodicem.Pdf.Content;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Gives each page a save adds to a resource dictionary of its own: what its effective one holds, referred to as it was, and what the
/// marks need, under names neither it nor the page's content has.
/// </summary>
/// <remarks>
/// <para>
/// The dictionary the page had may be one it inherits, or an object other pages name: it is never changed. A category of
/// resources the marks add to is copied with what they add; one that is an object of its own, and is not added to, stays so.
/// </para>
/// <para>
/// A category larger than <see cref="Small"/> is written once, as an object the pages that share it, and add the same, share as
/// before: a document of five thousand scans that names every image from one dictionary would otherwise hold it five thousand
/// times. What is written again is weighed by its size against <see cref="PdfReaderLimits.MaxContentCheckLength"/>, and so are the
/// names of large categories read again and what is loaded again for a page, past which the save is refused: a page cannot do without its resources.
/// </para>
/// </remarks>
/// <param name="writer">What writes the document.</param>
/// <param name="reader">What loads the resources, and counts what it loads again.</param>
/// <param name="map">What maps the references of the resources written.</param>
/// <param name="grouped">Whether the objects that are no stream go in object streams.</param>
internal sealed class PageResources(PdfWriter writer, PdfFileReader reader, IPdfReferenceMap map, bool grouped)
{
    /// <summary>What every name given starts with, after which come the letters of its category and its number: <c>/AdcF1</c>.</summary>
    public const string Prefix = "Adc";

    /// <summary>The most values a category written in the page's own dictionary holds.</summary>
    internal const int Small = 64;

    /// <summary>The most bytes, about, a category written in the page's own dictionary takes.</summary>
    internal const int SmallSize = 8192;

    /// <summary>How many large categories are remembered, and how many ways each was added to.</summary>
    private const int Remembered = 8;

    /// <summary>What a value written weighs beside its text, in bytes: about what a reference or a number takes.</summary>
    private const int ValueCost = 16;

    /// <summary>How many characters a line of a mark says before each weighs what laying it out holds; as many as a page's label may have by default.</summary>
    private const int LongText = 4096;

    /// <summary>What each character past <see cref="LongText"/> weighs.</summary>
    private const int LongTextCost = 4096;

    /// <summary>What a stream a list names weighs beside its reference: a page has a few, and a list a file repeats may have a hundred thousand.</summary>
    private const long StreamCost = 112;

    private readonly PdfWriter _writer = writer;
    private readonly PdfFileReader _reader = reader;
    private readonly PdfLimitGuard _guard = reader.Guard;
    private readonly IPdfReferenceMap _map = map;
    private readonly bool _grouped = grouped;
    private readonly Queue<Large> _large = new(Remembered);

    /// <summary>The last objects that are a large category, or hold one, by what names them: the reader lets go of an object after some thousands of others, and gives it again as another value.</summary>
    private readonly Queue<(PdfObjectId Id, PdfObject Value)> _held = new(Remembered);
    private long _copied;
    private long _reloaded;

    /// <summary>Gives what names the resources of the marks of a page.</summary>
    /// <param name="effective">The page's effective <c>/Resources</c>, or null for none.</param>
    /// <param name="taken">The names its content holds (<see cref="PdfResourceScope.Taken"/>).</param>
    /// <param name="loaded">What loading the page, <paramref name="effective"/> and what the page's <c>/Contents</c> names took, where they were loaded before.</param>
    /// <exception cref="PdfLimitExceededException">The names read again for the pages passed the limit.</exception>
    public PdfResourceScope Begin(PdfObject? effective, ReadOnlySpan<long> taken, long loaded)
    {
        _reloaded = _reader.ReloadingCost - loaded;
        var scope = new PdfResourceScope(Prefix);
        scope.Skip(taken);

        if (Resolved(effective) is not PdfDictionary resources)
        {
            return scope;
        }

        // The others hold no name a name given could be taken for.
        foreach (var key in scope.Keys)
        {
            if (Resolved(resources.GetRaw(key)) is not PdfDictionary category)
            {
                continue;
            }

            if (Find(category) is { } large)
            {
                scope.Skip(large.Taken);
                continue;
            }

            if (category.Count > Small)
            {
                Weigh(category.Count * (long)ValueCost);
                scope.Skip(Remember(category).Taken);
                Hold(effective, resources);
                Hold(resources.GetRaw(key), category);
                continue;
            }

            foreach (var (name, _) in category)
            {
                scope.Skip(name.Value);
            }
        }

        return scope;
    }

    /// <summary>Gives the page's own dictionary, with what the marks need.</summary>
    /// <param name="effective">What <see cref="Begin"/> was given.</param>
    /// <param name="added">What the marks name, by category.</param>
    /// <exception cref="PdfLimitExceededException">The dictionaries copied for the pages passed the limit.</exception>
    public PdfDictionary Finish(PdfObject? effective, PdfDictionary added)
    {
        var resources = Resolved(effective) as PdfDictionary;
        var own = new PdfDictionary((resources?.Count ?? 0) + added.Count) { IsCut = resources?.IsCut == true };

        if (resources is not null)
        {
            foreach (var (key, value) in resources)
            {
                Weigh(ValueCost + key.Value.Length);
                own.Set(key, added.ContainsKey(key) ? value : Placed(value));
            }
        }

        foreach (var (key, value) in added)
        {
            own.Set(key, Extended(Resolved(own.GetRaw(key)) as PdfDictionary, (PdfDictionary)value));
        }

        // What was loaded again to come here, as an object of a page's own is not.
        Weigh(_reader.ReloadingCost - _reloaded);
        return own;
    }

    /// <summary>
    /// Gives a category, or another value of a page's, as it was, or, where it is written in the dictionary and large, the object written for it.
    /// </summary>
    /// <exception cref="PdfLimitExceededException">What was written again passed the limit.</exception>
    public PdfObject Placed(PdfObject value) =>
        value is PdfReference || IsSmall(value) ? value : Shared(value);

    private PdfObject Extended(PdfDictionary? category, PdfDictionary added)
    {
        if (category is null)
        {
            return added;
        }

        return IsSmall(category) ? Joined(category, added) : Shared(category, added);
    }

    /// <summary>Weighs a list of content streams, an object several pages may name, which the save writes in one of them.</summary>
    /// <param name="streams">The list.</param>
    /// <exception cref="PdfLimitExceededException">What was written again passed the limit.</exception>
    public void WeighList(PdfArray streams) => Weigh((streams.Count * StreamCost) + Measure(streams, long.MaxValue).Size);

    /// <summary>
    /// Weighs <paramref name="length"/> characters of the file that a mark's text says on a page, after the <paramref name="before"/>
    /// it says already. Laying out a line holds hundreds of bytes for each of its characters: those past the length of any line
    /// a page shows weigh far more, so that one title of megabytes is refused as many short ones are.
    /// </summary>
    /// <exception cref="PdfLimitExceededException">What was written again passed the limit.</exception>
    public void WeighText(int before, int length) => Weigh(WeightOfText(before, length));

    /// <summary>Gives what <paramref name="length"/> characters of a mark's text weigh after the <paramref name="before"/> it says already (<see cref="WeighText"/>).</summary>
    public static long WeightOfText(int before, int length)
    {
        var past = Math.Min(length, Math.Max(0, (long)before + length - LongText));
        return (length * (long)ValueCost) + (past * LongTextCost);
    }

    /// <summary>Gives about how many bytes <paramref name="value"/> takes, the containers written in it included.</summary>
    public static long WeightOf(PdfObject value) => Measure(value, long.MaxValue).Size;

    /// <summary>Whether <paramref name="value"/> is written where it is, for each page, and weighs it then.</summary>
    private bool IsSmall(PdfObject value)
    {
        // A large one remembered need not be measured again.
        if (Find(value) is not null || Measure(value, Small) is not { Count: <= Small, Size: <= SmallSize } small)
        {
            return false;
        }

        Weigh(small.Size);
        return true;
    }

    /// <summary>Gives the object that holds <paramref name="value"/> with <paramref name="added"/>, written where none does yet.</summary>
    private PdfReference Shared(PdfObject value, PdfDictionary? added = null)
    {
        var large = Find(value) ?? Remember(value);

        foreach (var (with, written) in large.Written)
        {
            if (AreSame(with, added))
            {
                return written;
            }
        }

        Weigh(Measure(value, long.MaxValue).Size);
        var id = _writer.Reserve();
        _writer.WriteObject(id, added is null ? value : Joined((PdfDictionary)value, added), _map, _grouped);

        if (large.Written.Count == Remembered)
        {
            large.Written.RemoveAt(0);
        }

        var reference = PdfObjectCopier.Own(id);
        large.Written.Add((added, reference));
        return reference;
    }

    private void Hold(PdfObject? named, PdfObject value)
    {
        if (named is not PdfReference reference || _held.Any(held => held.Id == reference.Id))
        {
            return;
        }

        if (_held.Count == Remembered)
        {
            _ = _held.Dequeue();
        }

        _held.Enqueue((reference.Id, value));
    }

    private PdfObject? Resolved(PdfObject? named)
    {
        if (named is PdfReference reference)
        {
            foreach (var (id, value) in _held)
            {
                if (id == reference.Id)
                {
                    return value;
                }
            }
        }

        return named?.Resolve();
    }

    private Large Remember(PdfObject value)
    {
        if (_large.Count == Remembered)
        {
            _ = _large.Dequeue();
        }

        var large = new Large(value, TakenBy(value), []);
        _large.Enqueue(large);
        return large;
    }

    private Large? Find(PdfObject value)
    {
        foreach (var large in _large)
        {
            if (ReferenceEquals(large.Source, value))
            {
                return large;
            }
        }

        return null;
    }

    private static PdfDictionary Joined(PdfDictionary category, PdfDictionary added)
    {
        var joined = new PdfDictionary(category.Count + added.Count) { IsCut = category.IsCut };

        foreach (var (name, value) in category)
        {
            joined.Set(name, value);
        }

        foreach (var (name, value) in added)
        {
            joined.Set(name, value);
        }

        return joined;
    }

    private static long[] TakenBy(PdfObject value)
    {
        var scope = new PdfResourceScope(Prefix);

        if (value is PdfDictionary category)
        {
            foreach (var (name, _) in category)
            {
                scope.Skip(name.Value);
            }
        }

        return scope.Taken;
    }

    /// <summary>
    /// Counts the values <paramref name="value"/> holds, those of the containers written in it included, those containers, and about how many
    /// bytes they take, until past <paramref name="most"/> values.
    /// </summary>
    internal static (long Count, long Containers, long Size) Measure(PdfObject value, long most)
    {
        var count = 0L;
        var containers = 0L;
        var size = SizeOf(value);
        var open = new Stack<PdfObject>();
        open.Push(value);

        while (count <= most && open.TryPop(out var container))
        {
            switch (container)
            {
                case PdfDictionary dictionary:
                    count += dictionary.Count;

                    // Past the most, what they hold does not change the answer.
                    if (count <= most)
                    {
                        foreach (var (name, held) in dictionary)
                        {
                            size += name.Value.Length;
                            Hold(held);
                        }
                    }

                    break;
                case PdfArray array:
                    count += array.Count;

                    if (count <= most)
                    {
                        foreach (var held in array)
                        {
                            Hold(held);
                        }
                    }

                    break;
            }
        }

        return (count, containers, size);

        void Hold(PdfObject held)
        {
            size += SizeOf(held);

            if (held is PdfDictionary or PdfArray)
            {
                containers++;
                open.Push(held);
            }
        }
    }

    private static long SizeOf(PdfObject value) => ValueCost + value switch
    {
        PdfString text => text.Length,
        PdfName name => name.Value.Length,

        // Written with no exponent: 1E300 takes three hundred digits.
        PdfReal { Value: not 0 } real => (long)Math.Abs(Math.Log10(Math.Abs(real.Value))),
        _ => 0,
    };

    /// <summary>
    /// Whether two additions name the same objects by the same names. One of the document and one the save wrote are not the same, whatever their
    /// numbers: a mark kept names the first, a new one the second.
    /// </summary>
    private static bool AreSame(PdfDictionary? left, PdfDictionary? right)
    {
        if (left is null || right is null || left.Count != right.Count)
        {
            return left is null && right is null;
        }

        foreach (var (name, value) in left)
        {
            if (value is not PdfReference reference || right.GetRaw(name) is not PdfReference other || reference.Id != other.Id
                || !ReferenceEquals(reference.Source, other.Source))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Weighs <paramref name="size"/> bytes the save writes or reads again for a page.</summary>
    /// <exception cref="PdfLimitExceededException">What was written or read again passed the limit.</exception>
    public void Weigh(long size)
    {
        _copied += size;

        if (_copied > PageContentScan.Most(_guard))
        {
            throw _guard.Refusal(
                PdfLimit.ContentCheck,
                "The resources and the lists of content streams of the pages marked, and the title and labels their marks say, which the file may hold once for many of them, are more than the save may write in each, or than it may read again for each.");
        }
    }

    /// <summary>A large category: the value it is, by its identity, the names it holds, and the objects written of it.</summary>
    private sealed record Large(PdfObject Source, long[] Taken, List<(PdfDictionary? Added, PdfReference Written)> Written);
}
