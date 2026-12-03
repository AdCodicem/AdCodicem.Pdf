namespace AdCodicem.Pdf.Validation;

/// <summary>Where the font census finds a resource dictionary in the object that holds it.</summary>
internal enum FontHolder
{
    /// <summary>No holder: the font is an object of its own.</summary>
    None,

    /// <summary>The object's <c>/Resources</c>: a node of the page tree, a form, a tiling pattern or a Type 3 font.</summary>
    Resources,

    /// <summary>A page: its <c>/Resources</c>, and the appearance streams of its annotations.</summary>
    Page,

    /// <summary>The catalog: the interactive form's default resources, <c>/AcroForm /DR</c>.</summary>
    Catalog,

    /// <summary>A resource dictionary written as an object: the font is under its <c>/Font</c>.</summary>
    ResourcesObject,

    /// <summary>A <c>/Font</c> dictionary written as an object: the font is its entry.</summary>
    FontDictionary,
}
