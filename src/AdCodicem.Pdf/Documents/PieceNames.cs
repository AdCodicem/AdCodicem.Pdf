namespace AdCodicem.Pdf.Documents;

/// <summary>
/// The names the parts of a volume answer to (M07, <i>Links between pieces</i>): each part's own file name and those its options
/// give it, among which the file a link opens is looked for (<see cref="LinkedFile"/>).
/// </summary>
/// <remarks>
/// Two files are one where their names are, whatever the case, or, compared by <c>relativePaths</c>, where every segment of
/// their paths is: a relative path is then followed from the folder of each name of the part that holds the link. The folders
/// of the names are a tree, which a link's path is walked through, so that what a link costs is the length of what it writes,
/// whatever the length of the names, which a portfolio gives its members. A name two documents answer to names neither: which
/// one a link means cannot be known. Two parts of one document are one answer, the document's first part.
/// </remarks>
internal sealed class PieceNames(bool relativePaths)
{
    /// <summary>What a name two documents answer to stands for.</summary>
    internal const int Ambiguous = -1;

    /// <summary>What the name of a file that is none of the parts stands for: nothing where it alone has it, but no part is then alone to.</summary>
    internal const int Outside = -2;

    /// <summary>The documents by the name of their file, wherever it is.</summary>
    private readonly Dictionary<string, int> _files = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The folder of each group of a portfolio's members met; null for one no path has.</summary>
    private readonly Dictionary<OutlineGroup, Folder?> _groups = new(ReferenceEqualityComparer.Instance);

    /// <summary>The folder every name starts from.</summary>
    private readonly Folder _root = new();

    /// <summary>Has the document whose first part is <paramref name="origin"/> answer to <paramref name="name"/>, a file name or a path.</summary>
    public void Add(string name, int origin)
    {
        if (LinkedFile.Segments(name) is not [.. var folders, var file])
        {
            return;
        }

        Answer(_files, file, origin);

        if (relativePaths)
        {
            var folder = _root;

            foreach (var segment in folders)
            {
                folder = folder.Down(segment) ?? folder.Add(segment);
            }

            Answer(folder.Files, file, origin);
        }
    }

    /// <summary>
    /// Has <paramref name="file"/>, a file of a portfolio in <paramref name="group"/> that is none of the parts, be
    /// <see cref="Outside"/>: a link to it leads to no part of its name.
    /// </summary>
    public void AddOutside(string file, OutlineGroup? group)
    {
        if (LinkedFile.FileNameOf(file) is not { } name || LinkedFile.Segments(name) is not [var composed])
        {
            return;
        }

        Answer(_files, composed, Outside);

        if (relativePaths && FolderOf(group) is { } folder)
        {
            Answer(folder.Files, composed, Outside);
        }
    }

    /// <summary>Gives the folder of <paramref name="group"/>, made once with those above it; null where no path has it.</summary>
    private Folder? FolderOf(OutlineGroup? group)
    {
        var above = new Stack<OutlineGroup>();
        Folder? folder = _root;

        for (; group is not null && !_groups.TryGetValue(group, out folder); group = group.Parent)
        {
            above.Push(group);
        }

        folder = group is null ? _root : folder;

        foreach (var below in above)
        {
            folder = folder is null || below.Folder is not { } name || LinkedFile.Segments(name) is not [var segment] ? null
                : folder.Down(segment) ?? folder.Add(segment);
            _groups.Add(below, folder);
        }

        return folder;
    }

    /// <summary>Gives the folders the relative paths of a part that answers to <paramref name="names"/> are followed from.</summary>
    /// <param name="names">Names given to <see cref="Add"/> before.</param>
    public Folder[] FoldersOf(IReadOnlyList<string> names) => !relativePaths ? []
        : [.. names.Select(name => LinkedFile.Segments(name)).Where(path => path is not []).Select(path => Walk(_root, path)).OfType<Folder>().DefaultIfEmpty(_root)];

    /// <summary>
    /// Gives the first part of the document that answers to <paramref name="file"/>, <see cref="Ambiguous"/> where several do;
    /// null where none does.
    /// </summary>
    /// <param name="file">The file a link opens.</param>
    /// <param name="holder">The folders of the part that holds the link (<see cref="FoldersOf"/>).</param>
    public int? Find(LinkedFile file, Folder[] holder)
    {
        if (file.Name is not { } last || file.IsTooLong)
        {
            return null;
        }

        // The name a document embeds a file under says no folder: it is compared alone.
        if (!relativePaths || file.IsEmbedded)
        {
            return _files.TryGetValue(last, out var named) && named != Outside ? named : null;
        }

        int? found = null;

        if (file.Path is [.., var name] path)
        {
            foreach (var from in file.IsWhole ? [_root] : holder)
            {
                if (Walk(from, path)?.Files.TryGetValue(name, out var origin) is true)
                {
                    found = found is null || found == origin ? origin : Ambiguous;
                }
            }
        }

        return found == Outside ? null : found;
    }

    private static void Answer(Dictionary<string, int> files, string name, int origin)
    {
        if (!files.TryAdd(name, origin) && files[name] != origin)
        {
            files[name] = Ambiguous;
        }
    }

    /// <summary>Gives the folder the file at <paramref name="path"/> is in, followed from <paramref name="folder"/>; null where no name has such a folder.</summary>
    private static Folder? Walk(Folder? folder, string[] path)
    {
        for (var i = 0; i < path.Length - 1 && folder is not null; i++)
        {
            folder = path[i] == ".." && folder.Up is { } up ? up : folder.Down(path[i]);
        }

        return folder;
    }

    /// <summary>A folder names have.</summary>
    /// <param name="up">The folder it is in; null for the one names start from, and for one above it, which is held below it as <c>..</c>.</param>
    internal sealed class Folder(Folder? up = null)
    {
        private Dictionary<string, Folder>? _folders;

        /// <summary>Gets the folder it is in; null where <c>..</c> climbs past the first.</summary>
        public Folder? Up { get; } = up;

        /// <summary>Gets the documents by the names of the files it holds.</summary>
        public Dictionary<string, int> Files { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Gives the folder <paramref name="name"/> in it; null for none.</summary>
        public Folder? Down(string name) => _folders?.GetValueOrDefault(name);

        /// <summary>Adds the folder <paramref name="name"/> to it.</summary>
        public Folder Add(string name)
        {
            var folder = name == ".." ? new Folder() : new Folder(this);
            (_folders ??= new Dictionary<string, Folder>(StringComparer.OrdinalIgnoreCase)).Add(name, folder);
            return folder;
        }
    }
}
