using AdCodicem.Pdf.Objects;

namespace AdCodicem.Pdf.Documents;

/// <summary>
/// Merges how the parts ask a viewer to show them (<c>/ViewerPreferences</c>, <c>/PageMode</c>, <c>/PageLayout</c>; M06,
/// *Catalog structures*): the base's, each typed value the caller gives replacing its key (<see cref="AssemblySettings"/>),
/// every other key of the preferences kept; the other parts', which describe documents the output no longer is, left out.
/// </summary>
/// <remarks>
/// The base's preferences are carried key by key into a dictionary of the catalog's own, so that the caller's values can be
/// set over them, and what they replace is never carried. Preferences the base writes as something other than a dictionary
/// are carried as they are, unless the caller gives preferences. The base's <c>/PrintPageRange</c>, unless the caller gives
/// one, keeps the base's page numbers, which are the output's where the base comes first, whole.
/// </remarks>
internal sealed class ViewerPreferencesMerge : CatalogMerge
{
    private PdfDictionary? _given;
    private PdfDictionary? _preferences;
    private PdfObject? _other;
    private PdfObject? _mode;
    private PdfObject? _layout;

    /// <inheritdoc/>
    public override bool Owns(PdfName key) =>
        key == ViewerPreferencesEntries.Key || key == ViewerPreferencesEntries.PageModeKey || key == ViewerPreferencesEntries.PageLayoutKey;

    /// <inheritdoc/>
    public override void Collect(in CatalogPart part, CatalogOutput output)
    {
        if (!part.Source.IsBase)
        {
            return;
        }

        var settings = output.Settings;
        var given = Given(settings);

        if (part.Source.Catalog.GetRaw(ViewerPreferencesEntries.Key) is { } value)
        {
            if (value.Resolve() is PdfDictionary preferences)
            {
                _preferences = new PdfDictionary(preferences.Count);

                foreach (var (key, entry) in preferences)
                {
                    if (given?.ContainsKey(key) != true && part.Copier.Carry(entry, part.Buffer) is not PdfNull and var carried)
                    {
                        _preferences.Set(key, carried);
                    }
                }
            }
            else if (given is null)
            {
                _other = Carried(part, value);
            }
        }

        if (settings.PageMode is null)
        {
            _mode = Carried(part, part.Source.Catalog.GetRaw(ViewerPreferencesEntries.PageModeKey));
        }

        if (settings.PageLayout is null)
        {
            _layout = Carried(part, part.Source.Catalog.GetRaw(ViewerPreferencesEntries.PageLayoutKey));
        }
    }

    /// <inheritdoc/>
    public override void Write(CatalogOutput output)
    {
        var settings = output.Settings;

        if (Given(settings) is { } given)
        {
            _preferences ??= new PdfDictionary(given.Count);

            foreach (var (key, value) in given)
            {
                _preferences.Set(key, value);
            }
        }

        if (_preferences is { Count: > 0 })
        {
            output.Catalog.Set(ViewerPreferencesEntries.Key, _preferences);
        }
        else if (_other is not null)
        {
            output.Catalog.Set(ViewerPreferencesEntries.Key, _other);
        }

        Write(output, ViewerPreferencesEntries.PageModeKey, settings.PageMode?.Value, _mode);
        Write(output, ViewerPreferencesEntries.PageLayoutKey, settings.PageLayout?.Value, _layout);
    }

    private static PdfObject? Carried(in CatalogPart part, PdfObject? value) =>
        value is not null && part.Copier.Carry(value, part.Buffer) is not PdfNull and var carried ? carried : null;

    private static void Write(CatalogOutput output, PdfName key, string? given, PdfObject? kept)
    {
        if (given is not null)
        {
            output.Catalog.Set(key, PdfName.Get(given));
        }
        else if (kept is not null)
        {
            output.Catalog.Set(key, kept);
        }
    }

    /// <summary>The entries the caller's preferences set, built once; null where the caller sets none.</summary>
    private PdfDictionary? Given(AssemblySettings settings)
    {
        if (_given is null && settings.ViewerPreferences is { } preferences)
        {
            _given = new PdfDictionary();
            ViewerPreferencesEntries.Apply(_given, preferences);
        }

        return _given is { Count: > 0 } ? _given : null;
    }
}
