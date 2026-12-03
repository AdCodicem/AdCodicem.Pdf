using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Validation;

/// <summary>
/// The fonts a <c>/Font</c> resource dictionary names anywhere the document draws: the pages and the nodes of the page tree,
/// the form XObjects and tiling patterns they use, Type 3 fonts' own resources, the appearance streams of the pages'
/// annotations, and the interactive form's default resources (<c>/AcroForm /DR</c>) — what the font rules judge.
/// </summary>
/// <remarks>
/// <para>
/// The census keeps object numbers, never values (#168, #309): of a font written as an object, its identifier; of a font
/// written in a resource dictionary, the object that holds the dictionary, how to find the dictionary from it, and its key,
/// so that a rule reads the font again through the document's cache. The objects whose resources it has still to read are
/// kept as numbers too, each read once whatever names it — a set of numbers stops a form that draws itself, or two that
/// draw each other —, so that what it holds follows the objects the file indexes, which <see cref="PdfReaderLimits.MaxIndexEntries"/>
/// bounds, and not their content. A resource dictionary is read where it is written: the page tree's nodes give what their
/// pages inherit, and are read as pages are.
/// </para>
/// <para>
/// The fonts are given in the order of their numbers, then those written in a resource dictionary, by the number of the
/// object that holds it and their key, so that the rules report in one order whatever was read before validating. A font's
/// descendant, a Type 0 font's CIDFont, is judged with it and not listed apart.
/// </para>
/// </remarks>
internal sealed class FontCensus
{
    private static readonly PdfName AcroForm = PdfName.Get("AcroForm");
    private static readonly PdfName DefaultResources = PdfName.Get("DR");
    private static readonly PdfName Appearance = PdfName.Get("AP");
    private static readonly PdfName Pattern = PdfName.Get("Pattern");
    private static readonly PdfName PatternType = PdfName.Get("PatternType");
    private static readonly PdfName Form = PdfName.Get("Form");
    private static readonly PdfName Type3 = PdfName.Get("Type3");
    private static readonly PdfName[] AppearanceStates = [PdfName.Get("N"), PdfName.Get("R"), PdfName.Get("D")];

    private readonly PdfFileReader _reader;
    private readonly HashSet<int> _read = new(SeededComparer.Instance);
    private readonly Stack<(int Number, FontHolder Kind)> _work = new();
    private readonly SortedDictionary<int, PdfObjectId> _fonts = [];
    private readonly List<FontEntry> _written = [];

    private FontCensus(PdfDocument document) => _reader = document.Reader;

    /// <summary>Gets the fonts found, in the order the remarks give.</summary>
    public IReadOnlyList<FontEntry> Fonts { get; private set; } = [];

    /// <summary>Counts the fonts of <paramref name="document"/>, whose page tree <paramref name="pages"/> walked.</summary>
    public static FontCensus Run(PdfDocument document, PageTreeWalk pages)
    {
        var census = new FontCensus(document);
        census.Walk(document, pages);
        return census;
    }

    private void Walk(PdfDocument document, PageTreeWalk pages)
    {
        // The holders the page tree walk met, in the order of their numbers: its nodes, then its pages.
        var holders = new List<int>(pages.Nodes.Count + pages.PageIndexes.Count);
        holders.AddRange(pages.Nodes);
        holders.Sort();
        var pageNumbers = new List<int>(pages.PageIndexes.Keys);
        pageNumbers.Sort();

        foreach (var number in holders)
        {
            Claim(number, FontHolder.Resources);
        }

        foreach (var number in pageNumbers)
        {
            Claim(number, FontHolder.Page);
        }

        // The interactive form's default resources, written in the catalog's /AcroForm, which the catalog's number holds.
        if (document.Trailer.GetRaw(PdfName.Root) is PdfReference root)
        {
            Claim(root.Id.Number, FontHolder.Catalog);
        }

        Drain();

        var fonts = new List<FontEntry>(_fonts.Count + _written.Count);

        foreach (var (_, id) in _fonts)
        {
            fonts.Add(new FontEntry(id, 0, FontHolder.None, null));
        }

        _written.Sort(static (left, right) => left.Holder != right.Holder
            ? left.Holder.CompareTo(right.Holder)
            : string.CompareOrdinal(left.Key!.Value, right.Key!.Value));
        fonts.AddRange(_written);
        Fonts = fonts;
    }

    /// <summary>Reads the resources of the objects claimed, and of those their resources lead to, each once.</summary>
    private void Drain()
    {
        while (_work.TryPop(out var item))
        {
            var holder = Load(_reader, item.Number);

            switch (item.Kind)
            {
                case FontHolder.Page:
                    ReadResources(item.Number, FontHolder.Resources, ResourcesOf(holder, FontHolder.Resources));
                    ReadAnnotations(holder);
                    break;

                case FontHolder.Catalog:
                    ReadResources(item.Number, FontHolder.Catalog, ResourcesOf(holder, FontHolder.Catalog));
                    break;

                default:
                    ReadResources(item.Number, item.Kind, ResourcesOf(holder, item.Kind));
                    break;
            }
        }
    }

    /// <summary>
    /// Gives the resource dictionary object <paramref name="holder"/> holds as a holder of <paramref name="kind"/>: a page's,
    /// a node's, a form's, a pattern's or a Type 3 font's <c>/Resources</c>, or the catalog's <c>/AcroForm /DR</c>.
    /// </summary>
    internal static PdfDictionary? ResourcesOf(PdfObject holder, FontHolder kind)
    {
        var dictionary = holder switch
        {
            PdfStream stream => stream.Dictionary,
            PdfDictionary plain => plain,
            _ => null,
        };

        return kind == FontHolder.Catalog
            ? dictionary.GetDictionary(AcroForm).GetDictionary(DefaultResources)
            : dictionary.GetDictionary(PdfName.Resources);
    }

    /// <summary>Records the fonts a resource dictionary names, and claims the forms, patterns and Type 3 fonts that hold more.</summary>
    private void ReadResources(int owner, FontHolder kind, PdfDictionary? resources)
    {
        if (resources is null)
        {
            return;
        }

        if (resources.GetRaw(PdfName.Font).AsDictionary() is { } fonts)
        {
            foreach (var (key, value) in fonts)
            {
                if (value is PdfReference reference)
                {
                    // A font that names no object the file holds, or one that is no dictionary, is the object rules' to judge.
                    if (!_fonts.ContainsKey(reference.Id.Number) && _reader.GetObject(reference.Id) is PdfDictionary font)
                    {
                        _fonts[reference.Id.Number] = reference.Id;
                        ClaimType3(reference.Id.Number, font);
                    }
                }
                else if (value is PdfDictionary)
                {
                    _written.Add(new FontEntry(default, owner, kind, key));
                }
            }
        }

        ClaimStreams(resources.GetRaw(PdfName.XObject).AsDictionary(), FontHolder.Resources, IsForm);
        ClaimStreams(resources.GetRaw(Pattern).AsDictionary(), FontHolder.Resources, IsTilingPattern);
    }

    /// <summary>Claims each stream <paramref name="entries"/> names that <paramref name="holds"/> says holds resources.</summary>
    private void ClaimStreams(PdfDictionary? entries, FontHolder kind, Func<PdfStream, bool> holds)
    {
        if (entries is null)
        {
            return;
        }

        foreach (var (_, value) in entries)
        {
            if (value is PdfReference reference && !_read.Contains(reference.Id.Number) &&
                _reader.GetObject(reference.Id) is PdfStream stream && holds(stream))
            {
                Claim(reference.Id.Number, kind);
            }
        }
    }

    /// <summary>Claims the appearance streams of each annotation <paramref name="page"/> lists.</summary>
    private void ReadAnnotations(PdfObject page)
    {
        if ((page as PdfDictionary).GetRaw(PdfName.Annots).AsArray() is not { } annotations)
        {
            return;
        }

        for (var index = 0; index < annotations.Count; index++)
        {
            if (annotations.Resolved(index) is not PdfDictionary annotation ||
                annotation.GetRaw(Appearance).AsDictionary() is not { } appearance)
            {
                continue;
            }

            foreach (var state in AppearanceStates)
            {
                switch (appearance.GetRaw(state))
                {
                    case PdfReference reference:
                        ClaimAppearance(reference);
                        break;

                    case var states when states.AsDictionary() is { } byState:
                        foreach (var (_, value) in byState)
                        {
                            if (value is PdfReference each)
                            {
                                ClaimAppearance(each);
                            }
                        }

                        break;
                }
            }
        }
    }

    /// <summary>Claims an appearance stream, or each stream a dictionary of appearance states written as an object names.</summary>
    private void ClaimAppearance(PdfReference reference)
    {
        if (_read.Contains(reference.Id.Number))
        {
            return;
        }

        switch (_reader.GetObject(reference.Id))
        {
            case PdfStream:
                Claim(reference.Id.Number, FontHolder.Resources);
                break;

            case PdfDictionary states:
                foreach (var (_, value) in states)
                {
                    if (value is PdfReference each && !_read.Contains(each.Id.Number) && _reader.GetObject(each.Id) is PdfStream)
                    {
                        Claim(each.Id.Number, FontHolder.Resources);
                    }
                }

                break;
        }
    }

    private void ClaimType3(int number, PdfDictionary font)
    {
        if (font.GetName(PdfName.Subtype) == Type3)
        {
            Claim(number, FontHolder.Resources);
        }
    }

    private void Claim(int number, FontHolder kind)
    {
        if (number > 0 && _read.Add(number))
        {
            _work.Push((number, kind));
        }
    }

    /// <summary>Reads object <paramref name="number"/> under the generation it carries.</summary>
    internal static PdfObject Load(PdfFileReader reader, int number) =>
        reader.GetObject(new PdfObjectId(number, reader.TryGetCarriedGeneration(number, out var generation) ? generation : 0));

    private static bool IsForm(PdfStream stream) => stream.Dictionary.GetName(PdfName.Subtype) == Form;

    private static bool IsTilingPattern(PdfStream stream) => stream.Dictionary.GetInteger(PatternType) == 1;
}
