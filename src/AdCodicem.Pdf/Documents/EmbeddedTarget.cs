using System.Runtime.InteropServices;
using System.Security.Cryptography;
using AdCodicem.Pdf.IO;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The document a go-to of an embedded file (<c>GoToE</c>, ISO 32000-1, 12.6.4.4) opens, by the name a part of the volume may
/// answer to (M07, <i>Links between pieces</i>).
/// </summary>
/// <remarks>
/// <para>
/// <b>The chain.</b> <c>/T</c> leads a document at a time: to a file embedded in it (<c>/R /C</c>), named in its
/// <c>/EmbeddedFiles</c> (<c>/N</c>) or held by an annotation of a page (<c>/P</c> and <c>/A</c>), or to the document it is
/// embedded in (<c>/R /P</c>). A file embedded in the part itself goes by the name its file specification gives; one of another
/// document, which is not opened, by the name the chain gives. A document reached by no name — the one the part is embedded
/// in — is none of the parts.
/// </para>
/// <para>
/// <b>Bounds.</b> No embedded file is opened. A chain is read to its end with a set of the links met, and one that comes back on
/// itself leads nowhere. Where each link held as an object of its own leads is kept, so that actions sharing the end of a
/// chain read it once; so are the names of the part's files, those of the annotations of each array of them, and where its named
/// destinations lead. A long name is held as its digest.
/// </para>
/// </remarks>
internal sealed class EmbeddedTarget(DestinationMap map, PdfDocument document)
{
    private static readonly PdfName A = PdfName.Get("A");
    private static readonly PdfName C = PdfName.Get("C");
    private static readonly PdfName EmbeddedFiles = PdfName.Get("EmbeddedFiles");
    private static readonly PdfName Fs = PdfName.Get("FS");
    private static readonly PdfName N = PdfName.Get("N");
    private static readonly PdfName Nm = PdfName.Get("NM");
    private static readonly PdfName P = PdfName.Get("P");
    private static readonly PdfName R = PdfName.Get("R");
    private static readonly PdfName T = PdfName.Get("T");

    /// <summary>The longest text held as it is, in characters; a longer one is held as its digest (<see cref="Key(PdfString)"/>).</summary>
    private const int MaxHeld = 256;

    private readonly Dictionary<PdfObjectId, Way> _ways = [];

    /// <summary>What each link that chains share gives of the part's own files.</summary>
    private readonly Dictionary<PdfDictionary, (PdfObject Name, PdfObject? Shared)?> _links = new(ReferenceEqualityComparer.Instance);

    /// <summary>What each key of a file held as an object of its own gives.</summary>
    private readonly Dictionary<PdfObjectId, Keyed> _keys = [];

    /// <summary>The annotations of each array of them by their names: by the array's object or its page's, or, where neither is an object, by the page's index.</summary>
    private readonly Dictionary<(long Holder, int Page), Dictionary<string, PdfObject>> _annotations = new(SeededComparer.Instance);

    private Dictionary<string, PdfObject>? _files;
    private DestinationReader? _destinations;

    /// <summary>The page each named destination asked for leads to, by the object its name is; null for none.</summary>
    private readonly Dictionary<PdfObjectId, int?> _pages = [];

    /// <summary>The key of each name held as an object of its own; null for what is no string.</summary>
    private readonly Dictionary<PdfObjectId, string?> _names = [];

    /// <summary>
    /// Gives the name of the file the chain <paramref name="target"/> leads to, from the part's document or,
    /// <paramref name="elsewhere"/>, from another file: the string, as what gives it holds it, and what several chains share that
    /// gives it, null where nothing does. Null where the chain leads to no file that has a name.
    /// </summary>
    public (PdfObject Name, PdfObject? Shared)? Read(PdfObject? target, bool elsewhere)
    {
        var way = Follow(target);

        if (way.Named is not { } named)
        {
            return null;
        }

        return way.Ups == 0 && way.Depth == 1 && !elsewhere && (way.IsHeld ? Shared(named) : Own(named)) is { } own ? own
            : named.GetRaw(N) is { } name ? (name, way.IsHeld ? named : null)
            : null;
    }

    /// <summary>Tells whether the chain <paramref name="target"/> is of no link: the action opens the file it gives beside it.</summary>
    public static bool IsNone(PdfObject? target) => target.AsDictionary() is null;

    /// <summary>
    /// Gives where the chain <paramref name="target"/> leads, folded from its end: how many documents up, then how many down,
    /// and the link that names the last.
    /// </summary>
    private Way Follow(PdfObject? target)
    {
        var links = new List<(PdfDictionary Link, PdfReference? Held, PdfObjectId? Key)>();
        var met = new HashSet<PdfObjectId>();
        var way = default(Way);

        for (var next = target; next is not null;)
        {
            var held = next as PdfReference;
            PdfObjectId? key = null;

            if (held is not null)
            {
                if (map.TryRecall(held, _ways, out key, out var known))
                {
                    way = known;
                    break;
                }

                if (!met.Add(key ?? held.Id))
                {
                    way = Way.Cut;
                    break;
                }
            }

            if ((held is null ? next : map.Chain.Value(held, key)).AsDictionary() is not { } link)
            {
                break;
            }

            document.Reader.Monitor.Check();
            links.Add((link, held, key));
            next = link.GetRaw(T);
        }

        for (var at = links.Count - 1; at >= 0; at--)
        {
            var (link, held, key) = links[at];
            var relation = link.GetName(R);
            way = way.IsCut ? way
                : relation == P ? way with { Ups = way.Ups + 1 }
                : relation != C ? Way.Cut
                : way.Ups > 0 ? way with { Ups = way.Ups - 1 }
                : new Way(0, way.Depth + 1, way.Named ?? link, IsCut: false, way.Named is null ? held is not null : way.IsHeld);

            if (held is not null)
            {
                ReferenceChain.Remember(held, _ways, key, way);
            }
        }

        return way;
    }

    /// <summary>Gives what <see cref="Own"/> does of <paramref name="link"/>, an object of its own, read once.</summary>
    private (PdfObject Name, PdfObject? Shared)? Shared(PdfDictionary link)
    {
        if (!_links.TryGetValue(link, out var own))
        {
            _links.Add(link, own = Own(link));
        }

        return own;
    }

    /// <summary>
    /// Gives the name of the file embedded in the part's document that <paramref name="link"/> leads to, and the file or the
    /// annotation that gives it; null for none, the name the link gives, if any, standing.
    /// </summary>
    private (PdfObject Name, PdfObject? Shared)? Own(PdfDictionary link)
    {
        var key = link.GetRaw(N);

        if (key is PdfReference reference)
        {
            if (!map.TryRecall(reference, _keys, out var id, out var file))
            {
                key = map.Chain.Value(reference, id);
                file = new Keyed(key is PdfString, OfKey(key));
                ReferenceChain.Remember(reference, _keys, id, file);
            }

            if (file.IsKey)
            {
                return file.File;
            }
        }
        else if (key is PdfString)
        {
            return OfKey(key);
        }

        var page = link.Get(P) switch
        {
            PdfInteger { Value: >= 0 } index when index.Value < document.Pages.Count => (int)index.Value,
            PdfString name => PageOf(name, link.GetRaw(P)),
            _ => null,
        };

        if (page is not { } at || document.Pages[(PdfPageIndex)at].Dictionary.GetRaw(PdfName.Annots) is not { } annots)
        {
            return null;
        }

        var annotation = link.Get(A) switch
        {
            PdfInteger { Value: >= 0 } index when annots.AsArray() is { } array && index.Value < array.Count => array[(int)index.Value],
            PdfString => Annotations(annots, at).GetValueOrDefault(Key(link.GetRaw(A))!),
            _ => null,
        };
        return annotation is null ? null : FileName(annotation.AsDictionary()?.Get(Fs), annotation);
    }

    private (PdfObject Name, PdfObject? Shared)? OfKey(PdfObject? key) =>
        key is PdfString text && Files().TryGetValue(Key(text), out var held) ? FileName(held.Resolve(), held) : null;

    /// <summary>Gives the page the destination <paramref name="name"/>, which a link holds as <paramref name="held"/>, leads to; null for none.</summary>
    private int? PageOf(PdfString name, PdfObject? held)
    {
        if (held is not PdfReference reference)
        {
            return Read(name);
        }

        if (!map.TryRecall(reference, _pages, out var id, out var page))
        {
            page = Read(name);
            ReferenceChain.Remember(reference, _pages, id, page);
        }

        return page;

        int? Read(PdfString text) => (_destinations ??= new DestinationReader(document)).Read(text) is { } read ? read.Page.Value : null;
    }

    /// <summary>Gives the key of the string <paramref name="name"/>, as what names something holds it; null for what is no string.</summary>
    private string? Key(PdfObject? name)
    {
        if (name is not PdfReference reference)
        {
            return name is PdfString direct ? Key(direct) : null;
        }

        if (!map.TryRecall(reference, _names, out var id, out var key))
        {
            key = map.Chain.Value(reference, id) is PdfString read ? Key(read) : null;
            ReferenceChain.Remember(reference, _names, id, key);
        }

        return key;
    }

    /// <summary>
    /// Gives what <paramref name="name"/> is looked up by: its text, or the digest of a long one, so that what is held of the
    /// names of a file does not grow with their length.
    /// </summary>
    private static string Key(PdfString name) =>
        name.ToText() is var text && text.Length > MaxHeld ? "\0" + Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(text.AsSpan()))) : text;

    private static (PdfObject Name, PdfObject? Shared)? FileName(PdfObject? specification, PdfObject holder) =>
        LinkedFile.Named(specification) is { IsAddress: false } named ? (named.Text, holder) : null;

    /// <summary>Gives the part's embedded files by the text of their keys, read once.</summary>
    private Dictionary<string, PdfObject> Files()
    {
        if (_files is null)
        {
            _files = new Dictionary<string, PdfObject>(StringComparer.Ordinal);

            foreach (var (key, value) in NameTreeReader.Read(document, document.Catalog.GetDictionary(PdfName.Names)?.GetRaw(EmbeddedFiles), out _))
            {
                _ = _files.TryAdd(Key(key), value);
            }
        }

        return _files;
    }

    /// <summary>Gives the annotations of the array <paramref name="annots"/> by their names (<c>/NM</c>), read once, for page <paramref name="page"/> or the pages that share it.</summary>
    private Dictionary<string, PdfObject> Annotations(PdfObject annots, int page)
    {
        var holder = annots is PdfReference reference ? map.Chain.Holder(reference) ?? reference.Id : document.Pages.Listed()[page].Id;
        var id = holder.Number > 0 ? (((long)holder.Number << 16) | (uint)holder.Generation, -1) : (0L, page);

        if (!_annotations.TryGetValue(id, out var named))
        {
            _annotations.Add(id, named = new Dictionary<string, PdfObject>(StringComparer.Ordinal));

            foreach (var annotation in annots.AsArray() ?? [])
            {
                document.Reader.Monitor.Check();

                if (Key(annotation.AsDictionary()?.GetRaw(Nm)) is { } name)
                {
                    _ = named.TryAdd(name, annotation);
                }
            }
        }

        return named;
    }

    /// <summary>What the key of a file gives: whether it is one, and the name of the file, null for none.</summary>
    private readonly record struct Keyed(bool IsKey, (PdfObject Name, PdfObject? Shared)? File);

    /// <summary>Where the rest of a chain leads: documents up, then down, and the link that names the last, null where it goes down none, and whether that link is an object of its own, which chains share.</summary>
    private readonly record struct Way(int Ups, int Depth, PdfDictionary? Named, bool IsCut, bool IsHeld = false)
    {
        /// <summary>Gets a chain that leads nowhere, or whose end is not known.</summary>
        public static Way Cut { get; } = new() { IsCut = true };
    }
}
