using System.Globalization;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Annotations;

/// <summary>
/// The place in the logical structure of a tagged document of an annotation about to be put on one of its pages (ISO 32000-1, 14.7.4.3; ISO 14289-1,
/// 7.18): an element of its own, at the end of the last element of the page, and its entry in the parent tree.
/// </summary>
/// <remarks>
/// <para>
/// The last element of the page is the last its entry of the parent tree names that the root of the structure leads to. Where that one cannot hold an annotation — a figure, a heading, the
/// span of a paragraph, or whatever is below an element a text stands for —, the annotation's element comes after it, in the nearest element above it
/// that can. A page no element is on has it at the end of the document.
/// </para>
/// <para>
/// The window of an annotation, its popup, is in the element of the annotation, whose text it shows: veraPDF's profile of PDF/UA-1 asks an <c>Annot</c>
/// element and a text of every annotation but links, fields and printer's marks. PDF/UA-2 (ISO 14289-2, 8.9.2) has it out of the structure, and with it
/// what no viewer shows: both are left out of that of a PDF 2.0 document.
/// </para>
/// <para>
/// The element of an annotation that is no link is an <c>Annot</c>, which PDF has since 1.5. A document that claims PDF/A-1a, of PDF 1.4, has it a
/// <c>Note</c>, a text the page refers to: ISO 19005-1, 6.8.3.4, takes no type PDF 1.4 lacks that the document maps to none.
/// </para>
/// <para>
/// A certified document keeps its structure: where its certification lets annotations be added (DocMDP, P 3), it lets nothing else change, and the
/// annotation is put beside the structure, which is reported.
/// </para>
/// <para>
/// What is read is on the way from the page to the root of the structure, never the structure itself, however large. It is read when the place is found,
/// before the edit begins; what is written then is refused by nothing.
/// </para>
/// </remarks>
internal sealed class AnnotationTag
{
    /// <summary>The most elements between a page's content and the root, past which the place found so far is taken: nothing is lost where a file has more.</summary>
    private const int MaxDepth = 512;

    /// <summary>The most entries of a page's looked at for its last element: a valid file has its elements there, and null where it has none.</summary>
    private const int MaxLooked = 1024;

    /// <summary>The most elements looked at for the place of one annotation: a valid file's first leads to the root.</summary>
    private const int MaxWalked = 4096;

    /// <summary>The most a type is mapped to another: a valid file maps one to a standard type in a few.</summary>
    private const int MaxMapped = 32;

    /// <summary>The most an element holds to be looked at for the page it is of: one that holds more is taken for the page's.</summary>
    private const int MaxContent = 64;

    private static readonly PdfName ActualText = PdfName.Get("ActualText");
    private static readonly PdfName Alt = PdfName.Get("Alt");
    private static readonly PdfName DocMdp = PdfName.Get("DocMDP");
    private static readonly PdfName K = PdfName.Get("K");
    private static readonly PdfName Link = PdfName.Get("Link");
    private static readonly PdfName Note = PdfName.Get("Note");
    private static readonly PdfName NS = PdfName.Get("NS");
    private static readonly PdfName Obj = PdfName.Get("Obj");
    private static readonly PdfName ObjectReference = PdfName.Get("OBJR");
    private static readonly PdfName ParentTreeKey = PdfName.Get("ParentTree");
    private static readonly PdfName ParentTreeNextKey = PdfName.Get("ParentTreeNextKey");
    private static readonly PdfName Perms = PdfName.Get("Perms");
    private static readonly PdfName Pg = PdfName.Get("Pg");
    private static readonly PdfName RoleMap = PdfName.Get("RoleMap");
    private static readonly PdfName RoleMapNS = PdfName.Get("RoleMapNS");
    private static readonly PdfName S = PdfName.Get("S");
    private static readonly PdfName StructElem = PdfName.Get("StructElem");
    private static readonly PdfName StructParent = PdfName.Get("StructParent");
    private static readonly PdfName StructParents = PdfName.Get("StructParents");
    private static readonly PdfName Tabs = PdfName.Get("Tabs");

    private readonly PdfDocument _document;

    /// <summary>Whether the document is certified, and its structure stays as it is.</summary>
    private readonly bool _isHeld;

    /// <summary>Whether the structure is one of PDF 2.0, without popups nor what no viewer shows.</summary>
    private readonly bool _isPdf20;
    private readonly PdfObjectId _page;
    private readonly Root _root = null!;
    private readonly ParentTree _tree = null!;
    private readonly StructuredPages _pages = null!;
    private readonly long _key;

    /// <summary>The element that will hold the annotation's, null for the root; the place there; and the element it comes after, null at the end.</summary>
    private readonly (PdfObjectId? Holder, int At, PdfObjectId? After) _place;

    /// <summary>Leaves the structure of a certified document as it is: none of it is read.</summary>
    private AnnotationTag(PdfDocument document, PdfObjectId page) => (_document, _page, _isHeld) = (document, page, true);

    private AnnotationTag(PdfDocument document, PdfObjectId page, PdfDictionary dictionary, Root root)
    {
        _document = document;
        _isPdf20 = document.Version is { } version && version.CompareTo(PdfVersion.Pdf20) >= 0;
        _page = page;
        _root = root;
        _tree = new ParentTree(document, root.Dictionary.GetRaw(ParentTreeKey));

        if (root.Id == page || _tree.Writes(page) || (PageLabelEditor.CatalogId(document) is { } catalog && (root.Id == catalog || _tree.Writes(catalog))))
        {
            throw new InvalidOperationException("The page, or the document's catalog, is an object of its structure too: what is added has no place there.");
        }

        _pages = document.Annotations.Structured();
        _key = NextKey();
        _place = PlaceOf(dictionary);
    }

    /// <summary>Tells whether <paramref name="document"/> has a logical structure, in which what is added has a place.</summary>
    public static bool IsTagged(PdfDocument document) => document.Catalog.GetDictionary(PdfName.StructTreeRoot) is not null;

    /// <summary>Tells whether <paramref name="document"/> has a logical structure that what is added is placed in.</summary>
    public static bool Places(PdfDocument document) => IsTagged(document) && !IsCertified(document);

    /// <summary>Tells whether <paramref name="document"/> has a logical structure its certification lets nothing change.</summary>
    public static bool Holds(PdfDocument document) => IsTagged(document) && IsCertified(document);

    /// <summary>Tells whether <paramref name="document"/> is certified: what its certification lets it take is annotations at most.</summary>
    public static bool IsCertified(PdfDocument document) => document.Catalog.GetDictionary(Perms).GetDictionary(DocMdp) is not null;

    /// <summary>Finds the place of an annotation about to be put on a page; null in a document without structure.</summary>
    /// <param name="document">The document.</param>
    /// <param name="page">The page's object.</param>
    /// <param name="dictionary">What it is.</param>
    /// <exception cref="InvalidOperationException">The structure takes no element more: an object of it is the page or the catalog too, no object holds the catalog, or its parent tree has the largest key there is.</exception>
    public static AnnotationTag? For(PdfDocument document, PdfObjectId page, PdfDictionary dictionary) =>
        !IsTagged(document) ? null
            : IsCertified(document) ? new AnnotationTag(document, page)
            : Root.Of(document) is { } root ? new AnnotationTag(document, page, dictionary, root) : null;

    /// <summary>Has <paramref name="annotation"/>, not put yet, name its place, where it has one.</summary>
    public void Mark(PdfDictionary annotation)
    {
        if (!_isHeld && (!_isPdf20 || !IsUnseen(annotation)))
        {
            annotation.Set(StructParent, PdfInteger.Create(_key));
        }
    }

    /// <summary>Has <paramref name="window"/>, the popup of the annotation <see cref="Mark"/> marked, name the same place and say the same, where it is in the structure.</summary>
    /// <param name="window">The popup, not put yet.</param>
    /// <param name="annotation">The annotation.</param>
    public void MarkWindow(PdfDictionary window, PdfDictionary annotation)
    {
        if (!_isHeld && !_isPdf20)
        {
            window.Set(StructParent, PdfInteger.Create(_key + 1));
            window.Set(AnnotationKeys.Contents, annotation.GetRaw(AnnotationKeys.Contents)!);
        }
    }

    /// <summary>Has <paramref name="page"/>, being changed, give its annotations in the order of the structure.</summary>
    public void Order(PdfDictionary page)
    {
        if (_isHeld)
        {
            return;
        }

        // One a mark gave it goes with the mark, and what the mark needs does.
        if (_document.Changes?.TakeOrderByMark(_page.Number, out _) == true || page.GetName(Tabs) != S)
        {
            page.Set(Tabs, S);
            _document.Require(15, "the tab order of a tagged page");
        }
    }

    /// <summary>Has <paramref name="page"/>, being given a mark, give its annotations in the order of the structure, until the mark is taken back: the version a mark needs has it.</summary>
    public void OrderForMark(PdfDictionary page)
    {
        if (!_isHeld && page.GetName(Tabs) != S)
        {
            _document.Changes!.OrderByMark(_page.Number, page.GetRaw(Tabs));
            page.Set(Tabs, S);
        }
    }

    /// <summary>Has <paramref name="page"/>, whose order a mark gave it, give its annotations in <paramref name="order"/>, null for none, unless it was given another since.</summary>
    public static void GiveBackOrder(PdfDictionary page, PdfObject? order)
    {
        if (page.GetName(Tabs) != S)
        {
            return;
        }

        if (order is not null)
        {
            page.Set(Tabs, order);
        }
        else
        {
            _ = page.Remove(Tabs);
        }
    }

    /// <summary>Puts <paramref name="annotation"/>, which <see cref="Mark"/> marked, in its place, and reports it; nothing where it has none.</summary>
    /// <param name="index">The page.</param>
    /// <param name="annotation">The annotation.</param>
    /// <param name="isLink">Whether it is a link.</param>
    /// <param name="window">Its popup, which <see cref="MarkWindow"/> marked; null for none.</param>
    public void Put(PdfPageIndex index, PdfReference annotation, bool isLink, PdfReference? window = null)
    {
        if (_isHeld)
        {
            _document.Report(new PdfOperationEntry(
                PdfOperationCode.AnnotateTagOmitted,
                string.Create(CultureInfo.InvariantCulture, $"The document is tagged and certified: the annotation put on page {index} is not in its structure, which the certification lets nothing change."),
                index,
                annotation.Id));
            return;
        }

        if (!annotation.AsDictionary()!.ContainsKey(StructParent))
        {
            return;
        }

        var top = _root.Reference is null ? _root.Owned(_document) : _root;
        var holder = _place.Holder is { } id ? (PdfDictionary)_document.GetObject(id) : _root.Dictionary;
        var isWindowIn = window is not null && !_isPdf20;
        var element = new PdfDictionary(6);
        element.Set(PdfName.Type, StructElem);
        element.Set(S, isLink ? Link : _document.Claims.Read().Claims.LacksAnnot ? Note : AnnotationKeys.Annot);
        element.Set(AnnotationKeys.P, _place.Holder is { } above ? _document.ReferenceTo(above) : top.Reference!);
        element.Set(Pg, _document.ReferenceTo(_page));
        element.Set(K, new PdfArray(isWindowIn ? [To(annotation), To(window!)] : [To(annotation)]));

        // Its type is one of the namespace of what holds it, where that is PDF 2.0's; else of that of the elements that name none, which has it too.
        if (holder.GetDictionary(NS).Get(NS) is PdfString space && space.Bytes.Span.SequenceEqual("http://iso.org/pdf2/ssn"u8))
        {
            element.Set(NS, holder.GetRaw(NS)!);
        }

        var added = _document.AddObject(element);
        var kids = KidsOf(holder).CloneToExtend();
        kids.Insert(_place.At, added);
        var root = _place.Holder is null ? _root.Dictionary.CloneWithout(K) : _root.Dictionary.Clone();

        if (_place.After is { } before)
        {
            _pages.LastPlaced[(_page, before)] = added.Id;
        }

        if (_place.Holder is { } changed)
        {
            var held = holder.CloneWithout(K);
            held.Set(K, kids);
            _document.SetObject(changed, held);
        }
        else
        {
            root.Set(K, kids);
        }

        var tree = _tree.Append(_key, added);

        if (isWindowIn)
        {
            tree = new ParentTree(_document, tree ?? root.GetRaw(ParentTreeKey)).Append(_key + 1, added);
        }

        if (tree is not null)
        {
            root.Set(ParentTreeKey, tree);
        }

        if (root.ContainsKey(ParentTreeNextKey))
        {
            root.Set(ParentTreeNextKey, PdfInteger.Create(_key + (isWindowIn ? 2 : 1)));
        }

        if (tree is not null || _place.Holder is null || root.ContainsKey(ParentTreeNextKey))
        {
            top.Write(_document, root);
        }

        _document.Report(new PdfOperationEntry(
            PdfOperationCode.AnnotateTagAppended,
            string.Create(CultureInfo.InvariantCulture, $"The document is tagged: the annotation was placed at the end of what the structure has of page {index}, not beside what it is about."),
            index,
            annotation.Id));

        static PdfDictionary To(PdfReference named)
        {
            var content = new PdfDictionary(2);
            content.Set(PdfName.Type, ObjectReference);
            content.Set(Obj, named);
            return content;
        }
    }

    /// <summary>Tells whether no viewer shows an annotation, even under the pointer (ISO 32000-2, 12.5.3).</summary>
    private static bool IsUnseen(PdfDictionary annotation) =>
        ((PdfAnnotationFlags)annotation.GetInteger(AnnotationKeys.F, 0) & (PdfAnnotationFlags.NoView | PdfAnnotationFlags.ToggleNoView)) == PdfAnnotationFlags.NoView;

    /// <summary>
    /// Takes the element <see cref="Put"/> gave <paramref name="annotation"/>, a mark of this library which was taken off its page, out of the structure;
    /// nothing where it has none that holds it alone.
    /// </summary>
    /// <returns>Whether it was taken out.</returns>
    public static bool Take(PdfDocument document, PdfObjectId annotation)
    {
        if (document.GetObject(annotation).AsDictionary() is not { } dictionary
            || dictionary.GetRaw(StructParent).AsInteger() is not { } key
            || Root.Of(document) is not { Reference: not null } root)
        {
            return false;
        }

        var tree = new ParentTree(document, root.Dictionary.GetRaw(ParentTreeKey));

        if (tree.Find(key) is not PdfReference reference
            || document.GetObject(reference.Id) is not PdfDictionary element
            || KidsOf(element) is not [var content] || (content.AsDictionary().GetRaw(Obj) as PdfReference)?.Target() != annotation)
        {
            return false;
        }

        var changed = root.Dictionary.Clone();
        var written = tree.Remove(key);

        if (written is not null)
        {
            changed.Set(ParentTreeKey, written);
        }

        var isRoot = (element.GetRaw(AnnotationKeys.P) as PdfReference)?.Target() is not { } above || above == root.Id;
        var holder = isRoot ? changed : document.GetObject(((PdfReference)element.GetRaw(AnnotationKeys.P)!).Target()).AsDictionary()?.Clone();

        if (holder is not null)
        {
            var kids = KidsOf(holder).Clone();

            for (var at = kids.Count - 1; at >= 0; at--)
            {
                if ((kids[at] as PdfReference)?.Id == reference.Id)
                {
                    kids.RemoveAt(at);
                }
            }

            holder.Set(K, kids);

            if (!isRoot)
            {
                document.SetObject(((PdfReference)element.GetRaw(AnnotationKeys.P)!).Target(), holder);
            }
        }

        if (isRoot || written is not null)
        {
            root.Write(document, changed);
        }

        document.RemoveObject(reference.Id);
        return true;
    }

    private static PdfArray KidsOf(PdfDictionary element) => element.GetRaw(K) switch
    {
        null => new PdfArray(1),
        var held => held.Resolve() switch
        {
            PdfNull => new PdfArray(1),
            PdfArray kids => kids,
            PdfDictionary own when held is not PdfReference => new PdfArray([own.Clone()]),
            _ => new PdfArray([held]),
        },
    };

    private long NextKey()
    {
        var largest = _tree.Largest;

        if (_root.Dictionary.GetRaw(ParentTreeNextKey).AsInteger() is { } next && next - 1 > largest && next < int.MaxValue - 1)
        {
            // What the file says is next is often behind what its tree has, never ahead of it in vain.
            largest = next - 1;
        }

        largest = Math.Max(largest, _pages.LargestKey);

        return largest < int.MaxValue - 1
            ? largest + 1
            : throw new InvalidOperationException("The parent tree of the document's structure has the largest keys there are: what is added has no place there.");
    }

    private (PdfObjectId? Holder, int At, PdfObjectId? After) PlaceOf(PdfDictionary page)
    {
        var walked = new HashSet<PdfObjectId>();

        if (page.GetRaw(StructParents).AsInteger() is { } key && EntryOf(key).AsArray() is { } elements)
        {
            for (var (at, looked) = (elements.Count - 1, 0); at >= 0 && looked < MaxLooked && walked.Count < MaxWalked; at--)
            {
                if (elements[at] is PdfReference reference)
                {
                    looked++;

                    if (reference.AsDictionary() is { } element && !IsForeign(element) && Above(reference.Target(), walked) is { } place)
                    {
                        return place;
                    }
                }
            }
        }

        var kids = KidsOf(_root.Dictionary);

        return kids is [.., PdfReference last] && last.Target() is var end && _document.GetObject(end) is PdfDictionary whole && HoldingOf(whole) == Holding.Annotations && TypeOf(whole) is not "P"
            ? (end, KidsOf(whole).Count, null)
            : (null, kids.Count, null);
    }

    /// <summary>Gives the entry of the parent tree a page names, looked for once where there is none.</summary>
    private PdfObject? EntryOf(long key)
    {
        if (_pages.Missing.Contains(key))
        {
            return null;
        }

        var entry = _tree.Find(key);

        if (entry is null)
        {
            _ = _pages.Missing.Add(key);
        }

        return entry;
    }

    /// <summary>
    /// Gives the place nearest after <paramref name="last"/>, in what holds it, that an annotation may have; null where what holds it does not lead to the
    /// root, as in the parts InDesign leaves out of the structure while its parent tree names them.
    /// </summary>
    /// <param name="last">An element of the page.</param>
    /// <param name="walked">The elements looked at from those after it, which lead nowhere; this one's are added.</param>
    private (PdfObjectId? Holder, int At, PdfObjectId? After)? Above(PdfObjectId last, HashSet<PdfObjectId> walked)
    {
        (PdfObjectId Id, PdfObjectId? Below)? place = null;
        PdfObjectId? below = null;
        var id = last;

        for (var depth = 0; depth < MaxDepth; depth++)
        {
            if (!walked.Add(id) || _document.GetObject(id) is not PdfDictionary element)
            {
                return null;
            }

            switch (HoldingOf(element))
            {
                case Holding.Nothing:
                    place = null;
                    break;
                case Holding.Annotations:
                    place ??= (id, below);
                    break;
                case Holding.Elements:
                    break;
            }

            if ((element.GetRaw(AnnotationKeys.P) as PdfReference)?.Target() is not { } above)
            {
                return null;
            }

            if (above == _root.Id && _root.Reference is not null)
            {
                // Where nothing on the way holds an annotation, the root does, after what the page has there.
                place ??= (above, id);
                break;
            }

            (below, id) = (id, above);
        }

        return place is not { } found ? null
            : found.Id == _root.Id ? (null, After(KidsOf(_root.Dictionary), found.Below), found.Below)
            : (found.Id, After(KidsOf((PdfDictionary)_document.GetObject(found.Id)), found.Below), found.Below);
    }

    /// <summary>Gives the place after <paramref name="element"/> among <paramref name="kids"/>, and after the annotations of the page there; the end where it is not there, or null.</summary>
    private int After(PdfArray kids, PdfObjectId? element)
    {
        if (element is not { } sought)
        {
            return kids.Count;
        }

        var placed = _pages.LastPlaced.TryGetValue((_page, sought), out var last) ? last : sought;

        for (var at = kids.Count - 1; at >= 0; at--)
        {
            // By number alone: what it leads to would be read, for as many as the element has.
            if (kids[at] is PdfReference reference && (reference.Id == placed || reference.Id == sought))
            {
                do
                {
                    at++;
                }
                while (at < kids.Count && IsOfAnnotation(kids[at]));

                return at;
            }
        }

        return kids.Count;
    }

    /// <summary>Tells whether <paramref name="kid"/> is the element of an annotation of the page, or of one before it, which is read first.</summary>
    private bool IsOfAnnotation(PdfObject kid) =>
        kid.AsDictionary() is { } element
        && element.GetName(S)?.Value is "Annot" or "Link" or "Note"
        && element.GetRaw(Pg) is PdfReference page && _pages.IsUpTo(page.Target(), _page)
        && StartsWithObject(element);

    private static bool StartsWithObject(PdfDictionary element) => KidsOf(element) is [var content, ..] && content.AsDictionary().GetRaw(Obj) is not null;

    private Holding HoldingOf(PdfDictionary element) => element.ContainsKey(Alt) || element.ContainsKey(ActualText) ? Holding.Nothing : TypeOf(element) switch
    {
        "Note" when StartsWithObject(element) => Holding.Nothing,
        "Document" or "DocumentFragment" or "Part" or "Art" or "Sect" or "Div" or "NonStruct" or "BlockQuote" or "Aside" or "P" or "Note" or "FENote" or "Caption"
            or "LBody" or "TH" or "TD" => Holding.Annotations,
        "Link" or "Annot" or "Form" or "Figure" or "Formula" or "Artifact" => Holding.Nothing,
        _ => Holding.Elements,
    };

    /// <summary>Gives the standard type of an element, or the last its type is mapped to.</summary>
    private string? TypeOf(PdfDictionary element)
    {
        var type = element.GetName(S);
        var space = element.GetDictionary(NS);

        for (var mapped = 0; mapped < MaxMapped && type is not null; mapped++)
        {
            switch ((space is null ? _root.Dictionary.GetDictionary(RoleMap) : space.GetDictionary(RoleMapNS)).Get(type))
            {
                case PdfName standard when space is not null || standard != type:
                    (type, space) = (standard, null);
                    break;
                case PdfArray { Count: 2 } other when space is not null && other[0].Resolve() is PdfName named && other[1].AsDictionary() is { } its:
                    (type, space) = (named, its);
                    break;
                default:
                    return type.Value;
            }
        }

        return type?.Value;
    }

    /// <summary>Tells whether an element the page's entry names is of other pages alone, the entry being one the page had in another document.</summary>
    private bool IsForeign(PdfDictionary element)
    {
        if ((element.GetRaw(Pg) as PdfReference)?.Target() is not { } page || page == _page || KidsOf(element) is not { Count: <= MaxContent } kids)
        {
            return false;
        }

        foreach (var kid in kids)
        {
            if (kid.AsDictionary() is { } content && (content.GetRaw(Pg) as PdfReference)?.Target() == _page)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>What may be put in an element.</summary>
    private enum Holding
    {
        /// <summary>Elements of some kinds, an annotation's not among them, such as the rows of a table.</summary>
        Elements,

        /// <summary>An annotation's element.</summary>
        Annotations,

        /// <summary>No annotation, in it or in what it holds: a text stands for all of it, or it is one thing.</summary>
        Nothing,
    }

    /// <summary>The root of a document's structure.</summary>
    /// <param name="Dictionary">What it is.</param>
    /// <param name="Reference">What refers to it.</param>
    private sealed record Root(PdfDictionary Dictionary, PdfReference? Reference)
    {
        public PdfObjectId Id { get; } = Reference?.Target() ?? default;

        public static Root? Of(PdfDocument document) => document.Catalog.GetDictionary(PdfName.StructTreeRoot) is not { } root ? null
            : document.Catalog.GetRaw(PdfName.StructTreeRoot) is PdfReference reference ? new Root(root, reference)
            : PageLabelEditor.CatalogId(document) is not null ? new Root(root, null)
            : throw new InvalidOperationException("The document's trailer names no catalog to give the root of its structure to: what is added has no place there.");

        /// <summary>Makes a root the catalog holds an object of its own, which elements name.</summary>
        public Root Owned(PdfDocument document)
        {
            var id = PageLabelEditor.CatalogId(document)!.Value;
            var reference = document.AddObject(Dictionary);
            var catalog = ((PdfDictionary)document.GetObject(id)).Clone();
            catalog.Set(PdfName.StructTreeRoot, reference);
            document.SetObject(id, catalog);
            return new Root(Dictionary, reference);
        }

        public void Write(PdfDocument document, PdfDictionary changed) => document.SetObject(Id, changed);
    }
}
