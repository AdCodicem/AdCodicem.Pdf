using System.Runtime.CompilerServices;
using AdCodicem.Pdf.Documents;

namespace AdCodicem.Pdf.Annotations;

/// <summary>
/// Builds a <see cref="PdfAnnotationFilter"/> a condition at a time, from the filter that sets none (<see cref="PdfAnnotationFilter.CreateBuilder"/>)
/// or from another (<see cref="PdfAnnotationFilter.ToBuilder"/>). An annotation taken meets every condition set; a condition set again takes the
/// place of the one before it.
/// </summary>
/// <remarks>A builder is not safe to share between threads; what <see cref="Build"/> gives is.</remarks>
public sealed class PdfAnnotationFilterBuilder
{
    private PdfAnnotationFilter _filter;

    internal PdfAnnotationFilterBuilder(PdfAnnotationFilter filter) => _filter = filter;

    /// <summary>Takes the annotations of these pages alone (<see cref="PdfAnnotationFilter.Pages"/>).</summary>
    /// <param name="pages">The pages: <c>OnPages(0..3, 5, ^1)</c>, or <c>OnPages(PdfPageSelection.Parse("1-3,6,z"))</c>.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="pages"/> is null.</exception>
    public PdfAnnotationFilterBuilder OnPages(params PdfPageSelection pages)
    {
        ArgumentNullException.ThrowIfNull(pages);
        _filter = _filter with { Pages = pages };
        return this;
    }

    /// <summary>Takes the annotations of every page (<see cref="PdfAnnotationFilter.Pages"/>).</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAnnotationFilterBuilder OnEveryPage()
    {
        _filter = _filter with { Pages = PdfPageSelection.EveryPage };
        return this;
    }

    /// <summary>Takes the annotations of these kinds alone (<see cref="PdfAnnotationFilter.Subtypes"/>), links included where they are named.</summary>
    /// <param name="subtypes">The kinds.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentException">No kind is given, or one is the default value.</exception>
    public PdfAnnotationFilterBuilder OfSubtype(params ReadOnlySpan<PdfAnnotationSubtype> subtypes)
    {
        ThrowIfEmpty(subtypes.IsEmpty, "No subtype is given: a filter takes every kind of annotation unless some are named.", nameof(subtypes));
        _filter = _filter with { Subtypes = subtypes.ToArray() };
        return this;
    }

    /// <summary>Takes the annotations of every kind but links and the faces of form fields (<see cref="PdfAnnotationFilter.Subtypes"/>).</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAnnotationFilterBuilder OfAnySubtype()
    {
        _filter = _filter with { Subtypes = [] };
        return this;
    }

    /// <summary>Takes the annotations these authors signed alone (<see cref="PdfAnnotationFilter.Authors"/>).</summary>
    /// <param name="authors">The authors, as the annotations name them.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException">An author is null.</exception>
    /// <exception cref="ArgumentException">No author is given.</exception>
    public PdfAnnotationFilterBuilder By(params ReadOnlySpan<string> authors)
    {
        ThrowIfEmpty(authors.IsEmpty, "No author is given: a filter takes every author's annotations unless some are named.", nameof(authors));
        _filter = _filter with { Authors = authors.ToArray() };
        return this;
    }

    /// <summary>Takes the annotations of every author, and those that name none (<see cref="PdfAnnotationFilter.Authors"/>).</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAnnotationFilterBuilder ByAnyone()
    {
        _filter = _filter with { Authors = [] };
        return this;
    }

    /// <summary>Takes the annotations changed before an instant alone (<see cref="PdfAnnotationFilter.Before"/>).</summary>
    /// <param name="date">The instant, which is not taken.</param>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAnnotationFilterBuilder Before(DateTimeOffset date)
    {
        _filter = _filter with { Before = date };
        return this;
    }

    /// <summary>Takes the annotations changed after an instant alone (<see cref="PdfAnnotationFilter.After"/>).</summary>
    /// <param name="date">The instant, which is not taken.</param>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAnnotationFilterBuilder After(DateTimeOffset date)
    {
        _filter = _filter with { After = date };
        return this;
    }

    /// <summary>Takes the annotations whenever they were changed, and those that do not say (<see cref="PdfAnnotationFilter.Before"/>, <see cref="PdfAnnotationFilter.After"/>).</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAnnotationFilterBuilder AtAnyTime()
    {
        _filter = _filter with { Before = null, After = null };
        return this;
    }

    /// <summary>Takes the annotations a condition of the caller's holds for alone (<see cref="PdfAnnotationFilter.Condition"/>).</summary>
    /// <param name="condition">Says whether an annotation that meets the other conditions is taken. It changes nothing in the document.</param>
    /// <returns>This builder, to chain another call.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="condition"/> is null.</exception>
    public PdfAnnotationFilterBuilder Matching(Func<PdfAnnotation, bool> condition)
    {
        ArgumentNullException.ThrowIfNull(condition);
        _filter = _filter with { Condition = condition };
        return this;
    }

    /// <summary>Asks no condition of the caller's (<see cref="PdfAnnotationFilter.Condition"/>).</summary>
    /// <returns>This builder, to chain another call.</returns>
    public PdfAnnotationFilterBuilder WithoutCondition()
    {
        _filter = _filter with { Condition = null };
        return this;
    }

    /// <summary>Gives the filter as this builder holds it; a later call on the builder changes nothing in it.</summary>
    /// <returns>The immutable record.</returns>
    public PdfAnnotationFilter Build() => _filter;

    /// <summary>Gives what <paramref name="configure"/> makes of <paramref name="filter"/>.</summary>
    /// <param name="filter">The filter it starts from.</param>
    /// <param name="configure">Sets the conditions.</param>
    /// <param name="name">What the caller names <paramref name="configure"/>, for its refusal.</param>
    internal static PdfAnnotationFilter Apply(PdfAnnotationFilter filter, Action<PdfAnnotationFilterBuilder> configure, [CallerArgumentExpression(nameof(configure))] string? name = null)
    {
        ArgumentNullException.ThrowIfNull(configure, name);
        var builder = new PdfAnnotationFilterBuilder(filter);
        configure(builder);
        return builder.Build();
    }

    private static void ThrowIfEmpty(bool isEmpty, string message, string parameter)
    {
        if (isEmpty)
        {
            throw new ArgumentException(message, parameter);
        }
    }
}
