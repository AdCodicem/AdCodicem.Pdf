using System.Text;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Reads what a document does as it opens (<see cref="IPdfDocument.OpenAction"/>), and writes the destination an assembly is
/// given (<see cref="PdfAssemblyOptions.OpenAction"/>).
/// </summary>
/// <remarks>
/// The read follows what a file gives through bounded steps alone: a reference is resolved as far as
/// <see cref="PdfReference.Resolve"/> follows it, a go-to action's <c>/D</c> is read once — a named destination's value, and
/// that value's <c>/D</c>, once each, never a chain of names —, the page a reference names is looked for among the pages the
/// page tree lists, and the <c>/Dests</c> name tree is walked as <see cref="NameTreeReader"/> walks every tree, once.
/// </remarks>
internal static class OpenActionReader
{
    private static readonly PdfName OpenAction = PdfName.Get("OpenAction");
    private static readonly PdfName GoTo = PdfName.Get("GoTo");
    private static readonly PdfName S = PdfName.Get("S");
    private static readonly PdfName D = PdfName.Get("D");

    /// <summary>Gives what <paramref name="document"/> does as it opens; null where it gives nothing a viewer opens at or runs.</summary>
    public static PdfOpenAction? Read(PdfDocument document)
    {
        switch (document.Catalog.GetRaw(OpenAction)?.Resolve())
        {
            case PdfArray destination:
                return Explicit(document, destination) is { } opened ? new PdfOpenAction(opened) : null;

            case PdfDictionary action:
                var type = action.GetName(S);
                return new PdfOpenAction(action, type, type == GoTo ? Destination(document, action.GetRaw(D)) : null);

            default:
                return null;
        }
    }

    /// <summary>
    /// Gives the destination <paramref name="destination"/> as an array of the output: <paramref name="page"/> the page
    /// written at its index, its fit's name, and the numbers that fit takes, null where one is not given.
    /// </summary>
    public static PdfArray Written(PdfDestination destination, PdfObject page)
    {
        var fit = destination.Fit;
        double?[] numbers = fit.Value switch
        {
            "XYZ" => [destination.Left, destination.Top, destination.Zoom],
            "FitH" or "FitBH" => [destination.Top],
            "FitV" or "FitBV" => [destination.Left],
            "FitR" => [destination.Left, destination.Bottom, destination.Right, destination.Top],
            _ => [],
        };
        var array = new PdfArray(2 + numbers.Length) { page, PdfName.Get(fit.Value) };

        foreach (var number in numbers)
        {
            array.Add(number is { } value ? PdfPageCollection.Number(value) : PdfNull.Instance);
        }

        return array;
    }

    /// <summary>
    /// Gives where a go-to action's <paramref name="value"/> leads: an explicit destination, or a named one looked up — its
    /// value an explicit destination, or a dictionary whose <c>/D</c> is one.
    /// </summary>
    private static PdfDestination? Destination(PdfDocument document, PdfObject? value)
    {
        var resolved = value?.Resolve();

        if (resolved is PdfName or PdfString)
        {
            resolved = Named(document, resolved)?.Resolve();
            resolved = resolved is PdfDictionary dictionary ? dictionary.GetRaw(D)?.Resolve() : resolved;
        }

        return resolved is PdfArray array ? Explicit(document, array) : null;
    }

    /// <summary>
    /// Gives the explicit destination <paramref name="array"/>: null where its page is none the page tree lists, a reference
    /// to a page object or an index within the document.
    /// </summary>
    private static PdfDestination? Explicit(PdfDocument document, PdfArray array)
    {
        if (array.Count == 0 || PageOf(document, array[0]) is not { } page)
        {
            return null;
        }

        if (array.Count < 2 || array[1].Resolve() is not PdfName name || !PdfDestinationFit.TryCreate(name.Value, out var fit))
        {
            return new PdfDestination(page) { Fit = PdfDestinationFit.XYZ };
        }

        var read = new PdfDestination(page) { Fit = fit };
        return fit.Value switch
        {
            "XYZ" => read with { Left = Number(array, 2), Top = Number(array, 3), Zoom = Number(array, 4) is >= 0 and var zoom ? zoom : null },
            "FitH" or "FitBH" => read with { Top = Number(array, 2) },
            "FitV" or "FitBV" => read with { Left = Number(array, 2) },
            "FitR" => read with { Left = Number(array, 2), Bottom = Number(array, 3), Right = Number(array, 4), Top = Number(array, 5) },
            _ => read,
        };
    }

    /// <summary>Gives the index of the page <paramref name="value"/> names, by its object or by its index; null for none.</summary>
    private static PdfPageIndex? PageOf(PdfDocument document, PdfObject value)
    {
        var list = document.Pages.Listed();

        if (value is PdfReference reference)
        {
            for (var index = 0; index < list.Count; index++)
            {
                if (list[index].Id == reference.Id)
                {
                    return PdfPageIndex.Create(index);
                }
            }

            return null;
        }

        return value is PdfInteger { Value: >= 0 } integer && integer.Value < list.Count ? PdfPageIndex.Create((int)integer.Value) : null;
    }

    /// <summary>Gives the operand at <paramref name="index"/> where it is a finite number; null otherwise.</summary>
    private static double? Number(PdfArray array, int index) =>
        index < array.Count && array[index].AsNumber() is { } value && double.IsFinite(value) ? value : null;

    /// <summary>
    /// Gives the value of the named destination <paramref name="name"/>, a name or a string, as viewers look it up: by its bytes
    /// among the keys of its kind — the catalog's <c>/Dests</c> for a name, the <c>/Dests</c> name tree for a string —, then of
    /// the other kind, then by the text it reads as, a string's key before a name's. The tree is walked only where
    /// <c>/Dests</c> does not hold a name's bytes.
    /// </summary>
    private static PdfObject? Named(PdfDocument document, PdfObject name)
    {
        var catalog = document.Catalog;
        var dests = catalog.GetDictionary(PdfName.Dests);
        var key = name is PdfName named ? named.Value : DestinationMap.Key((PdfString)name);

        if (name is PdfName && InDests(dests, key, byText: false) is { } found)
        {
            return found;
        }

        var tree = catalog.GetDictionary(PdfName.Names)?.GetRaw(PdfName.Dests) is { } root
            ? NameTreeReader.Read(document, root, PdfName.Dests)
            : [];

        if ((InTree(tree, key, byText: false) ?? (name is PdfString ? InDests(dests, key, byText: false) : null)) is { } held)
        {
            return held;
        }

        var text = NameKeys.TextOf(key);
        return InTree(tree, text, byText: true) ?? InDests(dests, text, byText: true);
    }

    /// <summary>Gives the value of the first key of <c>/Dests</c> whose bytes, or the text they read as, are <paramref name="key"/>.</summary>
    /// <remarks>Each key is compared rather than <paramref name="key"/> made a name: a name made is held for the process's life.</remarks>
    private static PdfObject? InDests(PdfDictionary? dests, string key, bool byText)
    {
        if (dests is not null)
        {
            foreach (var (held, value) in dests)
            {
                if ((byText ? NameKeys.TextOf(held.Value) : held.Value) == key)
                {
                    return value;
                }
            }
        }

        return null;
    }

    /// <summary>Gives the value of the tree's first key whose bytes, or the text they read as, are <paramref name="key"/>.</summary>
    private static PdfObject? InTree(List<(PdfString Key, PdfObject Value)> tree, string key, bool byText)
    {
        foreach (var (held, value) in tree)
        {
            var bytes = Encoding.Latin1.GetString(held.Bytes.Span);

            if ((byText ? NameKeys.TextOf(bytes) : bytes) == key)
            {
                return value;
            }
        }

        return null;
    }
}
