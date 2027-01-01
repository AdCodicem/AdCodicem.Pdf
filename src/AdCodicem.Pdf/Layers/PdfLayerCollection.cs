using System.Collections;
using System.Globalization;
using AdCodicem.Pdf.Diagnostics;
using AdCodicem.Pdf.Documents;
using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Layers;

/// <inheritdoc cref="IPdfLayerCollection"/>
public sealed class PdfLayerCollection : IPdfLayerCollection
{
    private readonly PdfDocument _document;

    /// <summary>What was last read, and the state of the change set, of the index and of the walks' cuts it was read in, the edits left aside or not; null until asked for.</summary>
    private (LayerReader Reader, long State, bool IsFile, bool Rebuilt, int Cuts)? _read;

    internal PdfLayerCollection(PdfDocument document) => _document = document;

    /// <inheritdoc/>
    public int Count => Reader.Layers.Count;

    /// <inheritdoc/>
    public PdfLayerConfiguration Default => Reader.Default;

    /// <inheritdoc/>
    public IReadOnlyList<PdfLayerConfiguration> Configurations => Reader.Configurations;

    /// <summary>Gets what reads the layers of the document as it is now.</summary>
    internal LayerReader Reader
    {
        get
        {
            _document.ThrowIfUnreadable();
            var file = _document.Reader;

            if (_read is { } kept && kept.State == _document.ChangeState && kept.IsFile == _document.LeavesEditsAside && kept.Rebuilt == file.IndexRebuilt
                && (kept.Cuts == file.WalkCuts || file.WalkDepth > 0))
            {
                return kept.Reader;
            }

            // Read within a walk of the library, a cut its guard makes is that walk's: what was read serves it, and is not kept. What is read later through what is
            // kept may meet one as well: it is read again once that walk is over.
            var (cuts, within, rebuilt) = (file.WalkCuts, file.WalkDepth > 0, file.IndexRebuilt);
            file.BeginWalk("reading of the layers");

            try
            {
                var reader = LayerReader.Read(_document);

                if (!within || file.WalkCuts == cuts)
                {
                    _read = (reader, _document.ChangeState, _document.LeavesEditsAside, rebuilt, file.WalkCuts);
                }

                return reader;
            }
            finally
            {
                file.EndWalk();
            }
        }
    }

    /// <inheritdoc/>
    public PdfLayerVisibility VisibilityFor(PdfLayerEvent @event, PdfLayerConfiguration? configuration = null, PdfLayerContext? context = null)
    {
        if (!Enum.IsDefined(@event))
        {
            throw new ArgumentOutOfRangeException(nameof(@event), @event, "The value is not what a document is opened for.");
        }

        var reader = Reader;

        if ((configuration ?? reader.Default).Source is not LayerConfigurationReader source || !ReferenceEquals(source.Reader.Owner, reader.Owner))
        {
            throw new ArgumentException("The configuration is another document's.", nameof(configuration));
        }

        return source.VisibilityFor(@event, context ?? PdfLayerContext.Default);
    }

    /// <inheritdoc/>
    public PdfLayer Add(string name, PdfLayerOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(name);
        _ = PdfLayerName.Create(name);
        options ??= PdfLayerOptions.Default;

        if (!options.IsVisible && options.Visibility != PdfVisibility.EverywhereAlike)
        {
            throw new ArgumentException("The layer is hidden, and seen on the screen alone or on paper alone, which would show it there: leave one of the two out.", nameof(options));
        }

        _document.ThrowIfUnreadable();
        ThrowIfEncrypted();
        _document.SettleIndex();

        if (Reader.Layers.Any(layer => string.Equals(layer.Name, name, StringComparison.Ordinal)))
        {
            throw new ArgumentException($"The document has a layer named \"{name}\" already.", nameof(name));
        }

        var claims = _document.Claims.Read().Claims;

        foreach (var (claim, standard, part, broken) in new[]
        {
            (claims.PdfA, "19005", claims.PdfAPart, LayerClaims.PdfABreak(claims, options)),
            (claims.PdfUA, "14289", claims.PdfUAPart, LayerClaims.PdfUABreak(claims, options)),
        })
        {
            if (broken is var (reason, clause))
            {
                throw new PdfConformanceException(string.Create(
                    CultureInfo.InvariantCulture, $"The document claims {claim}, which the layer \"{name}\" would break: {reason} (ISO {standard}-{part}, {clause})."));
            }
        }

        var added = LayerEditor.Add(_document, name, options).Id;
        _document.Require(PdfVersionRequirements.OptionalContent, "a layer");
        return Reader.Layers.First(layer => layer.Id == added);
    }

    /// <inheritdoc/>
    public void Remove(PdfLayer layer)
    {
        var reader = Editable();
        LayerEdits.Decide(_document, reader, new() { [Listed(reader, layer)] = false }, ignored: new HashSet<PdfObjectId>());
    }

    /// <summary>
    /// Removes every layer of a name, as <see cref="Remove"/> does one: the document is read once, however many there are. A layer that may still be waited on stays, hidden.
    /// </summary>
    /// <param name="name">The name, whole and with its case.</param>
    /// <returns>How many layers have the name; none is removed where it is zero.</returns>
    internal int RemoveNamed(string name)
    {
        var reader = Editable();
        var named = new Dictionary<PdfObjectId, bool>();

        foreach (var layer in reader.Layers)
        {
            if (string.Equals(layer.Name, name, StringComparison.Ordinal))
            {
                named[layer.Id] = false;
            }
        }

        if (named.Count > 0)
        {
            LayerEdits.Decide(_document, reader, named, ignored: new HashSet<PdfObjectId>());
        }

        return named.Count;
    }

    /// <inheritdoc/>
    public void Flatten(PdfLayerEvent @event)
    {
        var reader = Editable();
        var shown = VisibilityFor(@event);

        if (reader.Layers.Count > 0)
        {
            LayerEdits.Decide(_document, reader, new(reader.Layers.Select(layer => KeyValuePair.Create(layer.Id, shown.Shows(layer)))), shown.Ignored);
        }
    }

    /// <inheritdoc/>
    public void Flatten(PdfLayer layer, PdfLayerEvent @event)
    {
        var reader = Editable();
        var id = Listed(reader, layer);
        var shown = VisibilityFor(@event);
        LayerEdits.Decide(_document, reader, new() { [id] = shown.Shows(layer) }, shown.Ignored);
    }

    /// <inheritdoc/>
    public void RemoveUnused()
    {
        var reader = Editable();

        if (reader.Layers.Count > 0)
        {
            LayerEdits.RemoveUnused(_document, reader);
        }
    }

    private LayerReader Editable()
    {
        var reader = Reader;
        _document.ThrowIfReadOnly();
        ThrowIfEncrypted();
        return reader;
    }

    private void ThrowIfEncrypted()
    {
        if (_document.IsEncrypted)
        {
            throw new PdfEncryptedException("The document is encrypted: its layers are not changed, since the library cannot save it yet.");
        }
    }

    /// <summary>Gives the object of <paramref name="layer"/>, one of those the document has now.</summary>
    private static PdfObjectId Listed(LayerReader reader, PdfLayer layer)
    {
        ArgumentNullException.ThrowIfNull(layer);
        return ReferenceEquals(layer.Owner, reader.Owner) && reader.Layers.Any(listed => listed.Id == layer.Id)
            ? layer.Id
            : throw new ArgumentException("The layer is another document's, or was removed.", nameof(layer));
    }

    /// <summary>Gives what a content waits on that names <paramref name="content"/>, as <see cref="LayerReader.ConditionOf(PdfObject)"/> does.</summary>
    /// <remarks>What asks for many asks <see cref="Reader"/> once instead, within a walk of its own.</remarks>
    internal PdfLayerCondition? ConditionOf(PdfObject content)
    {
        var reader = Reader;
        return reader.Walk("reading of what a content waits on", () => reader.ConditionOf(content));
    }

    /// <summary>Gives an enumerator over the layers, in the order the document declares them.</summary>
    /// <returns>The enumerator.</returns>
    public IEnumerator<PdfLayer> GetEnumerator() => Reader.Layers.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
