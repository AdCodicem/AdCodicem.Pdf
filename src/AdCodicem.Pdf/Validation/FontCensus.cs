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
    /// <summary>The objects read: holders, resource dictionaries and their sub-dictionaries, annotations, streams named.</summary>
    private readonly HashSet<int> _read = new(SeededComparer.Instance);

    /// <summary>The references asked for in a role, by number, role and generation (<see cref="Asked"/>).</summary>
    private readonly HashSet<(long, int)> _asked = new(SeededComparer.Instance);
    private readonly Stack<(int Number, FontHolder Kind)> _work = new();
    private readonly SortedDictionary<int, PdfObjectId> _fonts = [];
    private readonly List<FontEntry> _written = [];

    private FontCensus(PdfDocument document) => _reader = document.Reader;

    /// <summary>Gets the fonts found, in the order the remarks give.</summary>
    public IReadOnlyList<FontEntry> Fonts { get; private set; } = [];

    /// <summary>Counts the fonts of <paramref name="document"/>, whose page tree <paramref name="pages"/> walked.</summary>
    /// <param name="document">The document.</param>
    /// <param name="pages">Its page tree, walked.</param>
    /// <param name="formResources">Whether to count the interactive form's default resources, which no page draws with as it stands.</param>
    public static FontCensus Run(PdfDocument document, PageTreeWalk pages, bool formResources = true)
    {
        var census = new FontCensus(document);
        census.Walk(document, pages, formResources);
        return census;
    }

    private void Walk(PdfDocument document, PageTreeWalk pages, bool formResources)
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
        if (formResources && document.Trailer.GetRaw(PdfName.Root) is PdfReference root)
        {
            Claim(root.Id.Number, FontHolder.Catalog);
        }

        Drain();

        var fonts = new List<FontEntry>(_fonts.Count + _written.Count);

        foreach (var (_, id) in _fonts)
        {
            fonts.Add(new FontEntry(id, 0, FontHolder.None));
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
            // A unit of the validation's work: the operation's token is checked before it (ADR 61).
            _reader.Monitor.Check();
            var holder = Load(_reader, item.Number);
            var dictionary = holder switch
            {
                PdfStream stream => stream.Dictionary,
                PdfDictionary plain => plain,
                _ => null,
            };

            var resources = item.Kind == FontHolder.Catalog
                ? dictionary.GetRaw(AcroForm).AsDictionary().GetRaw(DefaultResources)
                : dictionary.GetRaw(PdfName.Resources);
            ReadResources(item.Number, item.Kind == FontHolder.Page ? FontHolder.Resources : item.Kind, resources, nested: false);

            if (item.Kind == FontHolder.Page)
            {
                ReadAnnotations(dictionary);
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

    /// <summary>
    /// Records the fonts a resource dictionary names, and claims the forms, patterns and Type 3 fonts that hold more: each
    /// dictionary written as an object read once, whatever names it — the <c>/Resources</c>, and its <c>/Font</c>,
    /// <c>/XObject</c> and <c>/Pattern</c> —, so that pages that share one cost it once.
    /// </summary>
    /// <param name="owner">The object that holds <paramref name="raw"/> as <paramref name="kind"/> says.</param>
    /// <param name="kind">Where <paramref name="owner"/> holds it.</param>
    /// <param name="raw">The resource dictionary as written: a reference, a dictionary, or anything else.</param>
    /// <param name="nested">
    /// Whether the dictionary is a Type 3 font's written inside another resource dictionary: the fonts written in it have no
    /// object to be found again from, and are not recorded; those it names as objects are.
    /// </param>
    private void ReadResources(int owner, FontHolder kind, PdfObject? raw, bool nested)
    {
        if (raw is PdfReference resourcesReference)
        {
            if (!First(resourcesReference.Id.Number))
            {
                return;
            }

            owner = resourcesReference.Id.Number;
            kind = FontHolder.ResourcesObject;

            // Its written fonts can be found again from it, wherever it is named.
            nested = false;
        }

        if (raw.AsDictionary() is not { } resources)
        {
            return;
        }

        var fontsRaw = resources.GetRaw(PdfName.Font);
        var fontsOwner = owner;
        var fontsKind = kind;

        if (fontsRaw is PdfReference fontsReference)
        {
            fontsOwner = fontsReference.Id.Number;
            fontsKind = FontHolder.FontDictionary;
            fontsRaw = First(fontsOwner) ? fontsRaw : null;

            // Its written fonts can be found again from it, wherever it is named.
            nested = false;
        }

        if (fontsRaw.AsDictionary() is { } fonts)
        {
            foreach (var (key, value) in fonts)
            {
                if (value is PdfReference reference)
                {
                    // A font that names no object the file holds, or one that is no dictionary, is the object rules' to judge.
                    if (Asked(reference.Id, Role.Font) && _reader.GetObject(reference.Id) is PdfDictionary font)
                    {
                        _fonts[reference.Id.Number] = reference.Id;

                        if (font.GetName(PdfName.Subtype) == Type3 && First(reference.Id.Number))
                        {
                            _work.Push((reference.Id.Number, FontHolder.Resources));
                        }
                    }
                }
                else if (value is PdfDictionary written && !nested)
                {
                    _written.Add(new FontEntry(default, fontsOwner, fontsKind, key));

                    // A Type 3 font written here holds resources of its own, read in place: what they name as objects.
                    if (written.GetName(PdfName.Subtype) == Type3)
                    {
                        ReadResources(fontsOwner, fontsKind, written.GetRaw(PdfName.Resources), nested: true);
                    }
                }
            }
        }

        ClaimStreams(resources.GetRaw(PdfName.XObject), Role.XObject, IsForm);
        ClaimStreams(resources.GetRaw(Pattern), Role.Pattern, IsTilingPattern);
    }

    /// <summary>
    /// Claims each stream a dictionary of named resources names that <paramref name="holds"/> says holds resources, the
    /// dictionary and each object it names read once.
    /// </summary>
    private void ClaimStreams(PdfObject? raw, Role role, Func<PdfStream, bool> holds)
    {
        if (raw is PdfReference reference && !First(reference.Id.Number))
        {
            return;
        }

        if (raw.AsDictionary() is not { } entries)
        {
            return;
        }

        foreach (var (_, value) in entries)
        {
            // Asked once a role, and marked read only once it is known to hold resources: a stream or a font named in another
            // role is read in that role.
            if (value is PdfReference each && Asked(each.Id, role) && _reader.GetObject(each.Id) is PdfStream stream &&
                holds(stream) && First(each.Id.Number))
            {
                _work.Push((each.Id.Number, FontHolder.Resources));
            }
        }
    }

    /// <summary>Claims the appearance streams of each annotation <paramref name="page"/> lists, each object read once.</summary>
    private void ReadAnnotations(PdfDictionary? page)
    {
        var raw = page.GetRaw(PdfName.Annots);

        if ((raw is PdfReference annotsReference && !First(annotsReference.Id.Number)) || raw.AsArray() is not { } annotations)
        {
            return;
        }

        for (var index = 0; index < annotations.Count; index++)
        {
            var element = annotations[index];

            if (element is PdfReference annotationReference && !First(annotationReference.Id.Number))
            {
                continue;
            }

            var appearanceRaw = element.AsDictionary().GetRaw(Appearance);

            if ((appearanceRaw is PdfReference appearanceReference && !First(appearanceReference.Id.Number)) ||
                appearanceRaw.AsDictionary() is not { } appearance)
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

                    case PdfDictionary byState:
                        ClaimStates(byState);
                        break;
                }
            }
        }
    }

    /// <summary>Claims an appearance stream, or each stream a dictionary of appearance states written as an object names.</summary>
    private void ClaimAppearance(PdfReference reference)
    {
        if (!First(reference.Id.Number))
        {
            return;
        }

        switch (_reader.GetObject(reference.Id))
        {
            case PdfStream:
                _work.Push((reference.Id.Number, FontHolder.Resources));
                break;

            case PdfDictionary states:
                ClaimStates(states);
                break;
        }
    }

    /// <summary>Claims each appearance stream a dictionary of appearance states names.</summary>
    private void ClaimStates(PdfDictionary states)
    {
        foreach (var (_, value) in states)
        {
            if (value is PdfReference each && Asked(each.Id, Role.Appearance) && _reader.GetObject(each.Id) is PdfStream && First(each.Id.Number))
            {
                _work.Push((each.Id.Number, FontHolder.Resources));
            }
        }
    }

    private void Claim(int number, FontHolder kind)
    {
        if (First(number))
        {
            _work.Push((number, kind));
        }
    }

    /// <summary>
    /// Says whether reference <paramref name="id"/> is asked for the first time in <paramref name="role"/>: each reference is
    /// read at most once a role, whatever names it — one under a generation its object does not carry, which reads as null,
    /// spending no other's turn —, so that one of the wrong type named by many dictionaries costs one read.
    /// </summary>
    private bool Asked(PdfObjectId id, Role role) => id.Number > 0 && _asked.Add((((long)id.Number << 2) | (long)role, id.Generation));

    /// <summary>Marks object <paramref name="number"/> read, and says whether it was not yet.</summary>
    private bool First(int number) => number > 0 && _read.Add(number);

    /// <summary>Reads object <paramref name="number"/> under the generation it carries.</summary>
    internal static PdfObject Load(PdfFileReader reader, int number) =>
        reader.GetObject(new PdfObjectId(number, reader.TryGetCarriedGeneration(number, out var generation) ? generation : 0));

    private static bool IsForm(PdfStream stream) => stream.Dictionary.GetName(PdfName.Subtype) == Form;

    private static bool IsTilingPattern(PdfStream stream) => stream.Dictionary.GetInteger(PatternType) == 1;

    /// <summary>The roles an object named by a resource or an appearance dictionary is asked in.</summary>
    private enum Role
    {
        XObject,
        Pattern,
        Appearance,
        Font,
    }
}
