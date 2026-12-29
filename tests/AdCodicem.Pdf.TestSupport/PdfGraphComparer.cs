using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.TestSupport;

/// <summary>
/// Compares the object graphs of two documents from their trailers: what a rewrite must keep, whatever numbers it gave the
/// objects.
/// </summary>
/// <remarks>
/// <para>
/// The walk starts at the trailers' <c>/Root</c> and <c>/Info</c> and pairs each indirect object of one document with the
/// object of the other at the same place: the pairing must be one to one, so that an object two places share in one is
/// shared in the other. Dictionaries compare their entries by key, arrays their elements in order, streams their
/// dictionaries — <c>/Length</c> aside, which a rewrite writes as the true length — and their encoded bytes; a reference to
/// nothing compares equal to <c>null</c>, which is what it means, and a dictionary entry whose value is either equal to no
/// entry. A direct stream, or a catalog or information dictionary the trailer holds direct, compares equal to a reference to
/// the same value, which is how a rewrite writes them, so long as no other place names the object it was written as; any
/// other reference against a direct value is a difference.
/// </para>
/// <para>
/// The walk keeps a stack of its own, never recursing, and visits each indirect object once, so that a graph of any depth
/// or with cycles is compared whole; each place is kept as one step beside the place it was reached from, its path spelled
/// only for the difference returned, so that a deep graph costs memory in proportion to its size. It reads the documents'
/// objects, which their readers may report on.
/// </para>
/// </remarks>
public static class PdfGraphComparer
{
    private static readonly PdfName Version = PdfName.Get("Version");
    private static readonly PdfName Metadata = PdfName.Get("Metadata");

    /// <summary>
    /// Compares the graph of <paramref name="expected"/> with that of <paramref name="actual"/>, and returns where they first
    /// differ, or null when they are the same graph.
    /// </summary>
    /// <param name="expected">The document the other was written from.</param>
    /// <param name="actual">The document written.</param>
    /// <param name="catalogVersionDropped">Whether the catalog's <c>/Version</c> may be missing from <paramref name="actual"/>.</param>
    /// <param name="metadataRewritten">
    /// Whether the save rewrote the document's metadata — carried <c>/Info</c> into XMP for 2.0 output, or brought the two
    /// forms in step, as <c>write.metadata-moved-to-xmp</c>, <c>-synchronized</c> or <c>-conflict</c> says —: the trailer's
    /// <c>/Info</c> and the catalog's <c>/Metadata</c> are then left out, which the metadata tests check instead.
    /// </param>
    /// <param name="marked">
    /// The pages of <paramref name="expected"/> marks were put on, each with its effective <c>/Resources</c>: their content must be
    /// what it was between two streams, and their resources hold what they did, with others whose names start with <c>Adc</c>.
    /// </param>
    public static string? Compare(
        PdfDocument expected, PdfDocument actual, bool catalogVersionDropped = false, bool metadataRewritten = false, IReadOnlyDictionary<PdfObjectId, PdfObject?>? marked = null)
    {
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(actual);

        var forward = new Dictionary<PdfObjectId, PdfObjectId>();
        var backward = new Dictionary<PdfObjectId, PdfObjectId>();

        // The objects of the actual document a direct value of the expected one was written as, each that value's alone.
        var fromDirect = new HashSet<PdfObjectId>();
        var pending = new Stack<(PdfObject? Expected, PdfObject? Actual, int Step, bool InStream)>();
        var steps = new List<(int From, string Step)>();
        var root = expected.Trailer.GetRaw(PdfName.Root);

        if (!metadataRewritten)
        {
            pending.Push((expected.Trailer.GetRaw(PdfName.Info), actual.Trailer.GetRaw(PdfName.Info), AddStep(steps, -1, "/Info"), false));
        }

        pending.Push((root, actual.Trailer.GetRaw(PdfName.Root), AddStep(steps, -1, "/Root"), false));

        while (pending.TryPop(out var item))
        {
            var (left, right, step, inStream) = item;
            var page = default(PdfObjectId);

            if (left is PdfReference a && right is PdfReference b)
            {
                var known = forward.TryGetValue(a.Id, out var pairedWith);

                if (known != backward.ContainsKey(b.Id) || (known && pairedWith != b.Id) || fromDirect.Contains(b.Id))
                {
                    return $"{PathOf(steps, step)}: {a.Id} pairs with {b.Id}, where the graphs were paired otherwise before.";
                }

                if (known)
                {
                    continue;
                }

                page = a.Id;
                left = expected.GetObject(a.Id);
                right = actual.GetObject(b.Id);

                // A null is a null however it is reached: a rewrite writes a reference to nothing an array holds as a
                // reference to an object whose value is null, which no pairing holds to one object of the other side.
                if (left is PdfNull && right is PdfNull)
                {
                    continue;
                }

                forward.Add(a.Id, b.Id);
                backward.Add(b.Id, a.Id);
                step = AddStep(steps, step, $"({a.Id})");

                // An object whose value is a reference: the pair of values is compared as references are.
                if (left is PdfReference || right is PdfReference)
                {
                    pending.Push((left, right, step, inStream));
                    continue;
                }
            }
            else if (left is PdfReference || right is PdfReference)
            {
                // A rewrite writes a reference to nothing as null, and as an object of its own a stream an invalid file holds
                // direct or a catalog or information dictionary its trailer holds direct; any other mix is a difference.
                var accepted = left is PdfReference
                    ? (left.Resolved() is null or PdfNull) && (right is null or PdfNull)
                    : left is PdfStream || (left is PdfDictionary && steps[step].From < 0);

                if (!accepted)
                {
                    return $"{PathOf(steps, step)}: {(left is PdfReference ? "a reference" : "a direct value")} against {(right is PdfReference ? "a reference" : "a direct value")}.";
                }

                // A direct value written as an object of its own is that object's alone: shared with another place, it would
                // pair two values with one object.
                if (right is PdfReference written && (backward.ContainsKey(written.Id) || !fromDirect.Add(written.Id)))
                {
                    return $"{PathOf(steps, step)}: a direct value written as {written.Id}, which another place names, where the graphs were paired otherwise before.";
                }

                left = left?.Resolved();
                right = right?.Resolved();
            }

            left ??= PdfNull.Instance;
            right ??= PdfNull.Instance;

            switch (left, right)
            {
                case (PdfStream x, PdfStream y):
                    if (!x.GetRawBytes().Span.SequenceEqual(y.GetRawBytes().Span))
                    {
                        return $"{PathOf(steps, step)}: the streams' encoded bytes differ, {x.RawLength} bytes against {y.RawLength}.";
                    }

                    pending.Push((x.Dictionary, y.Dictionary, step, true));
                    break;

                case (PdfDictionary x, PdfDictionary y):
                    var catalog = ReferenceEquals(x, root.Resolved());
                    var isCatalog = catalogVersionDropped && catalog;
                    var skipMetadata = metadataRewritten && catalog;

                    PdfObject? resources = null;
                    var isMarked = marked?.TryGetValue(page, out resources) == true;

                    if (isMarked && MarksOf(x, y, resources, step) is { } difference)
                    {
                        return difference;
                    }

                    foreach (var (key, value) in x)
                    {
                        if ((isMarked && (key == PdfName.Contents || key == PdfName.Resources)) || (inStream && key == PdfName.Length) || (isCatalog && key == Version && !y.ContainsKey(Version)) || (skipMetadata && key == Metadata))
                        {
                            continue;
                        }

                        // An entry whose value is null, or a reference to nothing, is no entry (ISO 32000-1, 7.3.7).
                        if (!y.TryGetValue(key, out var other))
                        {
                            if (value.Resolved() is PdfNull)
                            {
                                continue;
                            }

                            return $"{PathOf(steps, step)}: {key} is missing.";
                        }

                        pending.Push((value, other, AddStep(steps, step, key.ToString()), false));
                    }

                    foreach (var (key, _) in y)
                    {
                        if (!x.ContainsKey(key) && !(isMarked && (key == PdfName.Contents || key == PdfName.Resources)) && !(inStream && key == PdfName.Length) && !(skipMetadata && key == Metadata))
                        {
                            return $"{PathOf(steps, step)}: {key} is added.";
                        }
                    }

                    break;

                case (PdfArray x, PdfArray y):
                    if (x.Count != y.Count)
                    {
                        return $"{PathOf(steps, step)}: {x.Count} elements against {y.Count}.";
                    }

                    for (var i = x.Count - 1; i >= 0; i--)
                    {
                        pending.Push((x[i], y[i], AddStep(steps, step, $"[{i}]"), false));
                    }

                    break;

                default:
                    if (!SameScalar(left, right))
                    {
                        return $"{PathOf(steps, step)}: {left} against {right}.";
                    }

                    break;
            }
        }

        return null;

        // What a page marked holds beside the marks: pushed as any value is, or the first difference of its own.
        string? MarksOf(PdfDictionary x, PdfDictionary y, PdfObject? resources, int step)
        {
            PdfObject[] pieces = x.GetRaw(PdfName.Contents) switch
            {
                { } stream when stream.Resolved() is PdfStream => [stream],
                { } array when array.Resolved() is PdfArray several => [.. several],
                _ => [],
            };
            var contents = y.GetRaw(PdfName.Contents).Resolved() as PdfArray;

            if (contents?.Count != (pieces.Length == 0 ? 1 : pieces.Length + 2))
            {
                return $"{PathOf(steps, step)}: {pieces.Length} streams of content are {contents?.Count} with the marks.";
            }

            for (var i = 0; i < pieces.Length; i++)
            {
                pending.Push((pieces[i], contents[i + 1], AddStep(steps, step, $"/Contents [{i}]"), false));
            }

            var had = resources?.Resolved() as PdfDictionary ?? new PdfDictionary();

            if (y.GetRaw(PdfName.Resources) is not PdfDictionary has)
            {
                return $"{PathOf(steps, step)}: the page marked has no resources of its own.";
            }

            foreach (var (key, value) in had)
            {
                var other = has.GetRaw(key);
                var at = AddStep(steps, step, $"/Resources {key}");

                if (value.Resolved() is not PdfDictionary category || other.Resolved() is not PdfDictionary now || (value is PdfReference == other is PdfReference && !now.Any(entry => entry.Key.Value.StartsWith("Adc", StringComparison.Ordinal) && !category.ContainsKey(entry.Key))))
                {
                    if (value.Resolved() is PdfDictionary || !IsMarks(other.Resolved()))
                    {
                        pending.Push((value, other, at, false));
                    }

                    continue;
                }

                foreach (var (name, _) in now)
                {
                    if (!category.ContainsKey(name) && !name.Value.StartsWith("Adc", StringComparison.Ordinal))
                    {
                        return $"{PathOf(steps, at)}: {name} is added.";
                    }
                }

                foreach (var (name, resource) in category)
                {
                    pending.Push((resource, now.GetRaw(name), AddStep(steps, at, name.ToString()), false));
                }
            }

            foreach (var (key, value) in has)
            {
                if (!had.ContainsKey(key) && !IsMarks(value.Resolved()))
                {
                    return $"{PathOf(steps, step)}: the resources {key} are added.";
                }
            }

            return null;
        }

        static bool IsMarks(PdfObject? category) =>
            category is PdfDictionary { Count: > 0 } added && added.All(entry => entry.Key.Value.StartsWith("Adc", StringComparison.Ordinal));
    }

    /// <summary>Adds the step <paramref name="text"/> taken from step <paramref name="from"/>, -1 for the trailer, and returns its index.</summary>
    private static int AddStep(List<(int From, string Step)> steps, int from, string text)
    {
        steps.Add((from, text));
        return steps.Count - 1;
    }

    /// <summary>Spells the path to step <paramref name="step"/>, from the trailer: <c>/Root (1 0 R) /Extra [2]</c>.</summary>
    private static string PathOf(List<(int From, string Step)> steps, int step)
    {
        var parts = new List<string>();

        for (var at = step; at >= 0; at = steps[at].From)
        {
            parts.Add(steps[at].Step);
        }

        parts.Reverse();
        return string.Join(' ', parts);
    }

    private static bool SameScalar(PdfObject left, PdfObject right) => (left, right) switch
    {
        (PdfNull, PdfNull) => true,
        (PdfBoolean a, PdfBoolean b) => a.Value == b.Value,
        (PdfInteger a, PdfInteger b) => a.Value == b.Value,
        (PdfReal a, PdfReal b) => BitConverter.DoubleToInt64Bits(a.Value) == BitConverter.DoubleToInt64Bits(b.Value),
        (PdfName a, PdfName b) => ReferenceEquals(a, b),
        (PdfString a, PdfString b) => a.Bytes.Span.SequenceEqual(b.Bytes.Span),
        _ => false,
    };
}
