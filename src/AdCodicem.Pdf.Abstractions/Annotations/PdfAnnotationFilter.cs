using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>Which annotations of a document an operation takes: those that meet every condition it sets. Immutable, and safe to share.</summary>
/// <remarks>
/// With no condition, every annotation is taken but links and the faces of form fields: a link is taken only where <see cref="Subtypes"/> names it,
/// and a form field's face is refused by the operations, since a field would lose it. A popup goes with the annotation it shows, whatever the
/// conditions, and is judged by them only where it has none, or where <see cref="Subtypes"/> names it.
/// </remarks>
public sealed record PdfAnnotationFilter
{
    /// <summary>Gets the filter that sets no condition.</summary>
    public static PdfAnnotationFilter Default { get; } = new();

    /// <summary>Gets the pages whose annotations are taken: every page by default. The order names nothing.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public PdfPageSelection Pages
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            field = value;
        }
    } = PdfPageSelection.EveryPage;

    /// <summary>Gets the kinds of annotation taken, one of which an annotation is; empty for every kind but links and the faces of form fields.</summary>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    /// <exception cref="ArgumentException">A kind is the default value.</exception>
    public IReadOnlyList<PdfAnnotationSubtype> Subtypes
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            PdfAnnotationSubtype[] subtypes = [.. value];

            foreach (var subtype in subtypes)
            {
                if (string.IsNullOrEmpty(subtype.Value))
                {
                    throw new ArgumentException("A subtype is the default value, which names no kind of annotation.", nameof(value));
                }
            }

            field = new ValueList<PdfAnnotationSubtype>(subtypes);
        }
    } = ValueList<PdfAnnotationSubtype>.Empty;

    /// <summary>
    /// Gets the authors whose annotations are taken, compared character by character with <see cref="PdfMarkupAnnotation.Author"/>; empty for every
    /// author, and for annotations that name none.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value, or an author, is null.</exception>
    public IReadOnlyList<string> Authors
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            string[] authors = [.. value];

            foreach (var author in authors)
            {
                ArgumentNullException.ThrowIfNull(author, nameof(value));
            }

            field = new ValueList<string>(authors);
        }
    } = ValueList<string>.Empty;

    /// <summary>
    /// Gets the instant annotations taken were changed after; null for any. An annotation's instant is <see cref="PdfAnnotation.Modified"/>, or
    /// <see cref="PdfMarkupAnnotation.Created"/> where it has none; one with neither is not taken.
    /// </summary>
    public DateTimeOffset? After { get; init; }

    /// <summary>Gets the instant annotations taken were changed before; null for any. It is compared as <see cref="After"/> is.</summary>
    public DateTimeOffset? Before { get; init; }

    /// <summary>Gets what an annotation that meets every other condition is asked last, true for one to take; null for nothing.</summary>
    public Func<PdfAnnotation, bool>? Condition { get; init; }

    /// <summary>Starts a filter from the one that sets no condition.</summary>
    /// <returns>The builder.</returns>
    public static PdfAnnotationFilterBuilder CreateBuilder() => new(Default);

    /// <summary>Starts a filter from this one.</summary>
    /// <returns>A builder that holds what this filter holds.</returns>
    public PdfAnnotationFilterBuilder ToBuilder() => new(this);

    /// <summary>Tells whether <paramref name="annotation"/>, of a page the filter takes, meets the other conditions.</summary>
    internal bool Takes(PdfAnnotation annotation)
    {
        if (Subtypes.Count == 0 ? annotation is PdfLinkAnnotation or PdfWidgetAnnotation : annotation.Subtype is not { } subtype || !Subtypes.Contains(subtype))
        {
            return false;
        }

        if (Authors.Count > 0 && (annotation is not PdfMarkupAnnotation { Author: { } author } || !Authors.Contains(author, StringComparer.Ordinal)))
        {
            return false;
        }

        if (After is not null || Before is not null)
        {
            if ((annotation.Modified ?? (annotation as PdfMarkupAnnotation)?.Created) is not { } date || date <= After || date >= Before)
            {
                return false;
            }
        }

        return Condition?.Invoke(annotation) ?? true;
    }
}
