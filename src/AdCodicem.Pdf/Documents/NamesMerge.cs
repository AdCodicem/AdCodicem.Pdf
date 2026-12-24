using System.Globalization;
using System.Text;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Merges the trees of the parts' <c>/Names</c> no other merge owns (M06, *Catalog structures*): <c>/AP</c>,
/// <c>/Templates</c>, <c>/Pages</c>, <c>/Renditions</c>, <c>/AlternatePresentations</c> and <c>/JavaScript</c> by key, a
/// later part's colliding key renamed; <c>/IDS</c> and <c>/URLS</c> unioned.
/// </summary>
/// <remarks>
/// <para>
/// <b>Renamed.</b> The first part in plan order keeps its keys, whatever the base; a later part's key whose text collides
/// with one kept takes the smallest free suffix, in its own encoding (<see cref="NameKeys"/>), reported
/// (<see cref="PdfOperationCode.NameRenamed"/>). Nothing in the file's objects names an entry of these trees by its key — a
/// script does, by its text, which the merge never rewrites —, so a renamed entry is found under its new key alone.
/// </para>
/// <para>
/// <b>Scripts.</b> The document's scripts (<c>/JavaScript</c>) are carried as the parts wrote them, never run
/// (ADR 37), and each part that has some is reported (<see cref="PdfOperationCode.ActiveContentCarried"/>).
/// </para>
/// <para>
/// <b>Web Capture.</b> <c>/IDS</c>, keyed by a digest of the content it identifies, and <c>/URLS</c>, keyed by the URL a
/// capture came from, are unioned: a key already kept stays as the part met first gave it. Their keys are compared and sorted
/// by their bytes: a digest is no text, and two digests that read alike once decoded are two contents.
/// </para>
/// <para>
/// Each part's trees merged by key are read in <see cref="Analyze"/>, through <see cref="NameTreeReader"/>'s bounded walk, and
/// only their keys kept, so that every key any part holds is known before one is given; each part's trees are read again
/// when it is carried. A key met again keeps its first value and a pair without a string key is left out, as a viewer's
/// search through the tree finds them, and what a tree's walk left out is reported among the part's diagnostics
/// (<see cref="PdfDiagnosticCode.NameTreeEntriesIgnored"/>); an entry whose value names nothing — a page not copied, an object
/// the file lacks — is left out too.
/// </para>
/// </remarks>
internal sealed class NamesMerge : CatalogMerge
{
    private static readonly PdfName JavaScript = PdfName.Get("JavaScript");

    /// <summary>The trees merged by key, a colliding key renamed.</summary>
    private static readonly PdfName[] RenamedTrees =
        [PdfName.Get("AP"), PdfName.Get("Templates"), PdfName.Pages, PdfName.Get("Renditions"), PdfName.Get("AlternatePresentations"), JavaScript];

    /// <summary>The trees unioned, a key kept as first met.</summary>
    private static readonly PdfName[] UnionedTrees = [PdfName.Get("IDS"), PdfName.Get("URLS")];

    private readonly List<Tree> _trees = [];

    /// <inheritdoc/>
    /// <remarks>It owns no key of the catalog: <c>/Names</c> is shared by its sub-keys.</remarks>
    public override bool Owns(PdfName key) => false;

    /// <inheritdoc/>
    public override bool Repeats(in CatalogSource part) => !part.IsOrigin;

    /// <inheritdoc/>
    public override bool OwnsName(PdfName key) => Array.IndexOf(RenamedTrees, key) >= 0 || Array.IndexOf(UnionedTrees, key) >= 0;

    /// <inheritdoc/>
    public override void Analyze(in CatalogSource part, CatalogOutput output)
    {
        if (part.Catalog.GetDictionary(PdfName.Names) is not { } names)
        {
            return;
        }

        foreach (var (key, value) in names)
        {
            // A unioned tree keeps the first part's key: nothing need be known of the later parts before.
            if (Array.IndexOf(RenamedTrees, key) >= 0)
            {
                TreeOf(key).Hold(NameTreeReader.Read(part.Document, value, key));
            }
        }
    }

    /// <inheritdoc/>
    public override void Collect(in CatalogPart part, CatalogOutput output)
    {
        if (part.Source.Catalog.GetDictionary(PdfName.Names) is not { } names)
        {
            return;
        }

        foreach (var (name, root) in names)
        {
            if (!OwnsName(name))
            {
                continue;
            }

            var tree = TreeOf(name);
            var carried = 0;

            foreach (var (key, value) in NameTreeReader.Read(part.Source.Document, root, name))
            {
                // A key a unioned tree holds already is not carried: what its value names is not written.
                if (tree.Kept(key))
                {
                    continue;
                }

                if (part.Copier.Carry(value, part.Buffer) is not PdfNull and var copied)
                {
                    var written = tree.Give(key, out var renamed);
                    tree.Output.Add((written, copied));
                    carried++;

                    if (renamed)
                    {
                        output.Report(
                            PdfOperationCode.NameRenamed,
                            $"The key {key} of the name tree /Names {name} collided with one kept: it was renamed {written}.",
                            part.Source.Reported);
                    }
                }
            }

            // The scripts of the document pages are inserted into stay its own: nothing carried them anywhere.
            if (name == JavaScript && carried > 0 && !part.Source.InPlace)
            {
                output.Report(
                    PdfOperationCode.ActiveContentCarried,
                    string.Create(CultureInfo.InvariantCulture, $"The document's scripts (/Names /JavaScript), {carried} of them, were carried as written; the library never runs them."),
                    part.Source.Reported);
            }
        }
    }

    /// <inheritdoc/>
    public override void Write(CatalogOutput output)
    {
        foreach (var tree in _trees)
        {
            if (tree.Output.Count == 0)
            {
                continue;
            }

            // A unioned tree's keys are no text: they are written in the order of their bytes, as ISO 32000 sorts a tree.
            NameTreeWriter.Sort(tree.Output, byBytes: tree.Unioned);
            var root = NameTreeWriter.Write(output.Writer, tree.Output, BalancedPageTree.OwnNumbers.Instance, output.ObjectStreams, byBytes: tree.Unioned);
            output.Names.Set(tree.Name, PdfObjectCopier.Own(root));
        }
    }

    private Tree TreeOf(PdfName name)
    {
        foreach (var tree in _trees)
        {
            if (tree.Name == name)
            {
                return tree;
            }
        }

        var added = new Tree(name, Array.IndexOf(UnionedTrees, name) >= 0);
        _trees.Add(added);
        return added;
    }

    /// <summary>One tree of <c>/Names</c>: the keys every part holds, and the pairs the output holds.</summary>
    private sealed class Tree(PdfName name, bool unioned)
    {
        /// <summary>
        /// The text of every key any part holds, in a tree merged by key; the keys kept, each a character per byte, in a unioned one.
        /// </summary>
        private readonly HashSet<string> _keys = new(StringComparer.Ordinal);

        private NameKeys? _given;

        public PdfName Name => name;

        /// <summary>Gets a value indicating whether the tree is unioned, its keys compared and sorted by their bytes.</summary>
        public bool Unioned => unioned;

        /// <summary>Gets the pairs the output holds, their keys as written.</summary>
        public List<(PdfString Key, PdfObject Value)> Output { get; } = [];

        /// <summary>Holds the keys of a part's pairs, read before any part is carried.</summary>
        public void Hold(List<(PdfString Key, PdfObject Value)> pairs)
        {
            foreach (var (key, _) in pairs)
            {
                _keys.Add(key.ToText());
            }
        }

        /// <summary>Whether <paramref name="key"/> is one a unioned tree keeps already.</summary>
        public bool Kept(PdfString key) => unioned && _keys.Contains(Encoding.Latin1.GetString(key.Bytes.Span));

        /// <summary>
        /// Gives the key <paramref name="key"/> is written under, and takes it: itself where it is free or the tree is unioned,
        /// a renamed one where its text collides in a tree merged by key.
        /// </summary>
        public PdfString Give(PdfString key, out bool renamed)
        {
            if (unioned)
            {
                renamed = false;
                _keys.Add(Encoding.Latin1.GetString(key.Bytes.Span));
                return key;
            }

            // Every part read, every key any holds is known: the keys are given from the first part carried on.
            _given ??= new NameKeys(_keys);
            var given = _given.Give(key, key.ToText());
            renamed = !ReferenceEquals(given, key);
            return given;
        }
    }
}
