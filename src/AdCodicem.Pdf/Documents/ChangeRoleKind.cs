namespace AdCodicem.Pdf.Documents;

/// <summary>The structure that reaches an object in a revision, as the change classification walks it (<see cref="ChangeRoles"/>).</summary>
internal enum ChangeRoleKind : byte
{
    /// <summary>Reached by none of the structures that may change after a signature.</summary>
    None,

    /// <summary>The catalog.</summary>
    Catalog,

    /// <summary>A node of the page tree that is not a page, or an array of its kids.</summary>
    PageTree,

    /// <summary>A page.</summary>
    Page,

    /// <summary>A page's <c>/Annots</c> array.</summary>
    Annots,

    /// <summary>An annotation a page lists that the field tree does not reach, or its pop-up.</summary>
    Annotation,

    /// <summary>What an annotation's appearance refers to, at any depth.</summary>
    AnnotationPart,

    /// <summary>The interactive form dictionary.</summary>
    AcroForm,

    /// <summary>The form's <c>/Fields</c>, or a field's <c>/Kids</c>.</summary>
    FieldList,

    /// <summary>A field or a widget of the field tree.</summary>
    Field,

    /// <summary>A widget's appearance dictionary, an appearance state's dictionary, or an appearance stream.</summary>
    Appearance,

    /// <summary>
    /// What a field refers to beyond its appearances — its value, its lock, its seed values, an appearance's resources —, at any
    /// depth; and, held by no field, what the form's <c>/DR</c> refers to, and the XFA packets other than <c>datasets</c>.
    /// </summary>
    FieldPart,

    /// <summary>A signature field's value, or the signature <c>/Perms /DocMDP</c> names.</summary>
    SignatureValue,

    /// <summary>The document security store's dictionary.</summary>
    SecurityStore,

    /// <summary>The security store's <c>/VRI</c> dictionary.</summary>
    SecurityStoreIndex,

    /// <summary>What the security store and its <c>/VRI</c> refer to, at any depth: certificates, responses, lists, arrays.</summary>
    SecurityStorePart,

    /// <summary>The document information dictionary.</summary>
    Info,

    /// <summary>What the information dictionary refers to, at any depth.</summary>
    InfoPart,

    /// <summary>The catalog's metadata stream.</summary>
    Metadata,

    /// <summary>What the metadata stream's dictionary refers to, at any depth.</summary>
    MetadataPart,

    /// <summary>The form's default resources dictionary, <c>/DR</c>.</summary>
    FormResources,

    /// <summary>The catalog's <c>/Perms</c>.</summary>
    Permissions,

    /// <summary>A usage-rights signature <c>/Perms</c> names.</summary>
    UsageRights,

    /// <summary>The <c>datasets</c> packet of the form's <c>/XFA</c>, which filling an XFA form rewrites.</summary>
    FormData,
}
